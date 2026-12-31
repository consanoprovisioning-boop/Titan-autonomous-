# Titan Marketing Agent — local-first design

**Status:** Design only. This file is the specification. Do not treat it as shipped code.  
**Owner:** Glenn Bordine, Senior Sales Specialist, Valdosta Nissan rooftop **28206** (outreach also covers Valdosta Mitsubishi **28546**).  
**Identity on every public post:** Glenn Bordine / Valdosta Nissan (or Valdosta Mitsubishi when that source is enabled).  
**Forbidden:** The TKO Autogroup rooftop **6220**, any `TKO-VNI-FINANCE` system, any other later rooftop.  
**Runtime:** 100% local on Glenn’s enrolled Windows PCs, under the existing Titan host. Daily gather / draft / (optional) publish uses **zero** Grok Bot and **zero** Linux cloud agent usage.

This document uses **Phase 1 / 2 / 3** only for this new marketing agent. It does not relabel the live Eleads chief-of-staff loop in `docs/ops/eleads-valdosta.md`. Eleads Version 1.1 (“no approvals required” after Verify) does **not** authorize social publishing. Social posts default to a local draft-and-approval queue.

Filed governance that still applies to connector-style writes: `docs/ops/sources/TITAN-CHANGE-MULTIAGENT-001-v0.4.0.md` (Titan SDK connectors stay Draft or Blocked until a **named** Glenn approval turns a specific publisher on). This agent is a new Windows host verb family, not a Titan SDK connector and not a cloud job.

---

## 1. Purpose

Run a daily, local marketing pipeline on the same Windows PCs that already run Titan Chief of Staff:

1. Gather in-stock vehicle facts and photos from the **dealership websites** Glenn is allowed to represent.
2. Gather current promotional art / published offers from the matching **OEM** sites.
3. Normalize, cache, dedupe, and brand those assets on disk.
4. Generate per-platform captions from **verified published facts only**.
5. Drop drafts into a local approval queue Glenn can review on that PC.
6. Publish only after approval — or, after Glenn flips a config flag, on a local schedule.

Non-goals (this design, and Phase 1 especially):

- Do not open `eleadcrm.com`. Do not attach to Chrome CDP `127.0.0.1:9222`. Do not call `tick`, `checkin`, or Eleads `WorkTick`.
- Do not type, store, or log passwords. Do not put tokens in git.
- Do not invent stock, payments, APRs, savings, or “sold” claims. `Consent.PromisesForbiddenTerms` in `src/Titan.ChiefOfStaff/Consent.cs` already forbids invented money language on CRM drafts; marketing captions may quote a **published** offer only with the required disclaimer attached.
- Do not scrape, mention, or post for rooftop 6220 or TKO-VNI-FINANCE.
- Do not start `Titan.ChiefOfStaff.exe` from a Linux cloud agent (`EleadsOpenGuard.RefuseCloudOpen` pattern). Marketing verbs refuse the same host class.
- Do not spawn a 51-agent swarm. `titan/capability_registry.py` is cited in the filed v0.4.0 record and is **not in this repository**. Do not add it for marketing.

---

## 2. What “run by Titan, run locally” maps to in this repo

This repository has **no** separate supervisor process and **no** Python Titan Core. The live Windows architecture is:

| Role people say | What actually exists today | Marketing uses |
| --- | --- | --- |
| Suite launcher | `dist/titan-chief-win-x64/Titan.cmd` and `deploy/alienware-local-program/Titan.cmd` — `cmd.exe` wrapper that execs `Titan.ChiefOfStaff.exe %*` | Same wrapper. New verbs pass through unchanged. Add `MARKET.cmd` beside `TICK.cmd` / `CHECKIN.cmd`. |
| Live worker launcher | `LAUNCH-COS-LIVE.cmd` starts `agent worker start --verbose` in a new Command Prompt. It does **not** open Eleads. | Keep COS launcher Eleads-only. Add `LAUNCH-MARKET-LIVE.cmd` that does **not** start Chrome on 9222 and does **not** run CHECKIN. Daily marketing does not require the Cursor worker. |
| Host / “supervisor” | `src/Titan.ChiefOfStaff/Program.cs` verbs: `install \| status \| checkin \| tick \| report \| stop`. Kill switch, host identity, SQLite, heartbeat. | New verbs on the **same exe**: `market-status`, `market-gather`, `market-draft`, `market-queue`, `market-approve`, `market-publish`, `market-tick`, `market-stop`. |
| STOP / kill switch | `%LOCALAPPDATA%\TitanChief\kill.switch` must equal `armed` (`KillSwitch.IsArmed()`). `Titan.ChiefOfStaff.exe stop` does **not** disarm it. | Shared. If kill is not `armed`, every marketing verb exits `3` the same way `tick` does today. |
| Session lock | `%LOCALAPPDATA%\TitanChief\session.lock` — one live **Eleads** session (`SessionLock`). | **Separate** `%LOCALAPPDATA%\TitanChief\marketing.lock`. Marketing must never take the Eleads lock and never share Chrome 9222. |
| Enrollment | `INSTALL.cmd` copies to `%LOCALAPPDATA%\TitanChief\app\`, writes `host.json` / `host.secret` (Windows DPAPI via `ProtectedFile`), arms kill switch, runs `install`. Machine-bound. Do not copy `TitanChief` between PCs. | Same install. Marketing refuses to run until `HostIdentity.EnsureThisMachine` succeeds on **this** PC. |
| Cloud attach | `scripts/launch-eleads-cos-loop.sh` → `scripts/eleads_cos_cloud_launch.py`. Linux refuses Eleads. | **No cloud attach for marketing.** Daily runs are Task Scheduler → `Titan.ChiefOfStaff.exe market-tick` on the Windows PC. A Linux agent that calls a marketing verb must refuse (exit `2`). |
| Cursor worker | Optional Windows `agent worker start --verbose` (Alienware-18 id `1a1f1f15-72c4-4334-ad8b-f87d54efe73a`, or any other enrolled Glenn PC). | Optional for reviewing the queue in chat. Not on the daily path. |

Hard Windows rules copied from `docs/deploy/windows-hosts.md` and `docs/deploy/alienware-18.md`:

- `cmd.exe` only for launchers. No PowerShell self-extractors. No `Set-ExecutionPolicy Bypass`.
- Do not run `Titan.cmd` from `C:\Windows\system32`.
- Do not create Desktop or Start Menu shortcuts in the install path.
- Chrome DevTools for **Eleads** stays `127.0.0.1:9222` (`CdpEndpoint.Port = 9222`, loopback only; `HostSecurityTests` rejects `192.168.x`, `0.0.0.0`, and port `9333` for that endpoint). Marketing browser automation, if ever used, is a **different** loopback port and a **different** `--user-data-dir`.

---

## 3. Architecture

### 3.1 Logical pipeline

```text
                    kill.switch == armed
                    HostIdentity this-PC
                    Policy rooftops 28206/28546 only
                                |
                                v
  +-------------+    +------------------+    +----------------------+
  | Source      |    | Normalize &      |    | Caption / overlay    |
  | adapters    | -> | asset cache      | -> | generator            |
  | (dealer/OEM)|    | (SQLite + files) |    | (templates, no LLM   |
  +-------------+    +------------------+    | required on daily)   |
                                             +----------+-----------+
                                                        |
                                                        v
                                             +----------------------+
                                             | Approval queue       |
                                             | default: draft       |
                                             | toggle: scheduled    |
                                             | auto-post            |
                                             +----------+-----------+
                                                        |
                         +------------------------------+------------------------------+
                         v                              v                              v
               +-----------------+            +------------------+            +------------------+
               | Platform        |            | Local JSONL      |            | HostStore        |
               | publishers      |            | logs + metrics   |            | work_log rows    |
               | (modular)       |            |                  |            | queue=marketing  |
               +-----------------+            +------------------+            +------------------+
```

### 3.2 Mermaid — host placement (real processes)

```mermaid
flowchart TB
  subgraph windowsPC["Glenn Windows PC (enrolled TitanChief)"]
    kill["kill.switch armed"]
    host["Titan.ChiefOfStaff.exe"]
    sqliteCOS["host.sqlite + heartbeat.json + verify.json"]
    sqliteMkt["marketing.sqlite + marketing.config.json"]
    assets["marketing/assets + marketing/brand"]
    eleadsChrome["Chrome CDP 127.0.0.1:9222 Eleads only"]
    sched["Task Scheduler TitanMarketingDaily"]

    kill --> host
    sched -->|"market-tick"| host
    host --> sqliteCOS
    host --> sqliteMkt
    host --> assets
    host -.->|"NEVER"| eleadsChrome
  end

  subgraph optional["Optional, not the daily path"]
    worker["Cursor agent worker start --verbose"]
    cloud["Linux cloud launch-eleads-cos-loop.sh"]
  end

  worker -.->|"may read queue locally"| host
  cloud -->|"refuses Eleads AND marketing verbs"| host
```

### 3.3 Mermaid — data flow

```mermaid
flowchart LR
  NDealer["valdostanissan.com 28206"] --> Gather
  NOem["nissanusa.com sales-event"] --> Gather
  MDealer["valdostamitsubishi.com 28546 optional"] --> Gather
  MOem["mitsubishicars.com optional"] --> Gather
  Gather --> Cache["VIN/offer cache + image files"]
  Cache --> Dedupe["sold/removed VIN drop + cooldown"]
  Dedupe --> Caption["templates + VIP04201980 + disclaimers"]
  Caption --> Queue["draft queue"]
  Queue -->|"Glenn approve or auto flag"| Pub["publisher adapters"]
  Pub --> Logs["JSONL + work_log"]
```

Daily path after Phase 1: **Scrape/Gather → Normalize & Asset Cache → Content/Caption Generator → Approval Queue**. Scheduler and live publishers come later and stay behind the same kill switch.

---

## 4. Exact integration points

### 4.1 Paths on disk (Windows)

All marketing state lives **under** the existing data root. `HostPaths` today:

| Constant / property | Path |
| --- | --- |
| `HostPaths.DataRoot` | `%LOCALAPPDATA%\TitanChief\` |
| `HostPaths.AppDir` | `%LOCALAPPDATA%\TitanChief\app\` |
| `HostPaths.KillSwitch` | `%LOCALAPPDATA%\TitanChief\kill.switch` |
| `HostPaths.BrowserProfile` | `%LOCALAPPDATA%\TitanChief\browser` **Eleads Chrome only** |
| `HostPaths.Database` | `%LOCALAPPDATA%\TitanChief\host.sqlite` |
| `HostPaths.Heartbeat` | `%LOCALAPPDATA%\TitanChief\heartbeat.json` |
| `HostPaths.VerifyMarker` | `%LOCALAPPDATA%\TitanChief\verify.json` |
| `HostPaths.SessionLock` | `%LOCALAPPDATA%\TitanChief\session.lock` |
| `HostPaths.HostIdentity` | `%LOCALAPPDATA%\TitanChief\host.json` |
| `HostPaths.HostSecret` | `%LOCALAPPDATA%\TitanChief\host.secret` |

Add (do not reuse Eleads names):

| New path | Role |
| --- | --- |
| `%LOCALAPPDATA%\TitanChief\marketing.config.json` | Operator config. No secrets. Copied from the repo example on first `market-status` if missing. |
| `%LOCALAPPDATA%\TitanChief\marketing.sqlite` | Inventory, offers, assets, queue, publish receipts. Separate file so Eleads `HostStore` schema stays untouched. |
| `%LOCALAPPDATA%\TitanChief\marketing.lock` | Exclusive lock for a marketing tick. |
| `%LOCALAPPDATA%\TitanChief\marketing\assets\` | Normalized images/video keyed by SHA-256. |
| `%LOCALAPPDATA%\TitanChief\marketing\brand\` | Glenn-supplied overlays: business-card image, logo. **Never git.** |
| `%LOCALAPPDATA%\TitanChief\marketing\drafts\` | Human-readable draft packages (caption `.txt` + image copies) for review without SQL. |
| `%LOCALAPPDATA%\TitanChief\marketing\logs\YYYY-MM-DD.jsonl` | Append-only cycle log. |
| `%LOCALAPPDATA%\TitanChief\marketing\secrets\` | DPAPI-protected tokens (`ProtectedFile`). Never plaintext. |
| `%LOCALAPPDATA%\TitanChief\marketing\browser\` | Optional later Chrome profile for a **non-9222** CDP. Do not create in Phase 1. |

`HostPaths.IsAllowedOverride` already refuses a `--data` folder outside this user’s `TitanChief` directory or a temp test folder. Marketing must use the same `--data` flag and the same guard.

### 4.2 New host verbs (`Program.cs`)

Keep the existing switch. Add marketing verbs next to `tick` / `report` / `stop`. Suggested contract:

| Verb | Exit 0 | Fail closed |
| --- | --- | --- |
| `market-status` | Print kill, hostId, machine, enabled sources, queue counts, `publishMode`. | Exit 3 if kill not armed (same as `status` today). |
| `market-gather` | Run enabled source adapters. Upsert every VIN/offer this tick actually HTTP-read. Download new assets. Mark a VIN `removed` only after a **complete successful listing** for that source omitted it (§8.0). | Exit 2 on Linux. Exit 3 kill/host. Exit 7 if any source URL or body matches `Policy.IsForbiddenRooftop` / `6220` / `TKO Autogroup` / `TKO-VNI-FINANCE`. Incomplete gathers still upsert observed rows; they must not flip unseen `in_stock` → `removed`. |
| `market-draft` | Build today’s draft packages from cache. Write `drafts/` and queue rows `status=draft`. | No live publish. Does **not** supersede `approved` rows. If this tick’s facts make an `approved` caption stale, that approved row becomes `blocked` and a new `draft` is enqueued for Glenn to re-approve. |
| `market-queue` | List open drafts (id, VIN or offer id, platforms, created_at_et). | |
| `market-approve <id>` | Mark `approved` after Glenn’s local action. | Refuse if kill tripped or rooftop forbidden. |
| `market-publish <id>` | Call enabled publishers for an **approved** row. | Refuse unless `publishMode` allows it **and** the row is approved (or `scheduled-auto` is on **and** templates are marked approved). Manual publish after `market-approve` is Glenn at the keyboard and may run outside quiet hours. Auto-publish from `market-tick` may not. |
| `market-tick` | Gather → draft → maybe auto-publish. One idempotent cycle. | Auto-publish only when `scheduled-auto` is on, `EasternClock` is inside `postStartLocal`–`postEndLocal`, **and** it is not Sunday unless `sundayPosts` is true. Sunday and other closed windows still gather/draft; due rows stay `scheduled`. |
| `market-stop` | Release `marketing.lock`. Do **not** change `kill.switch`. Do **not** call Eleads `stop` (that currently writes heartbeat `AwaitingVerify` and would knock COS offline). | Marketing-only stop. |

Linux / cloud: every `market-*` verb calls a `MarketingOpenGuard.RefuseCloudRun` modeled on `EleadsOpenGuard.RefuseCloudOpen`. Message: this cloud Linux host refuses to run Titan Marketing.

`verify` stays rejected (`RejectVerifyWord`) — Command Prompt owns that word. Do not add a `market-verify` verb.

### 4.3 Launchers to add (cmd.exe, copied by `scripts/publish-win-x64.sh`)

Today the publish script copies `INSTALL.cmd`, `Titan.cmd`, `CHECKIN.cmd`, `TICK.cmd`, `START-HERE.txt`, `LAUNCH-COS-LIVE.cmd` from `deploy/alienware-local-program/` into `dist/titan-chief-win-x64/`.

Add and copy the same way:

- `deploy/alienware-local-program/MARKET.cmd` — runs `Titan.ChiefOfStaff.exe market-tick`
- `deploy/alienware-local-program/MARKET-QUEUE.cmd` — `market-queue`
- `deploy/alienware-local-program/LAUNCH-MARKET-LIVE.cmd` — optional worker start **without** CHECKIN, without Chrome 9222, without Eleads. Daily work does not need this file.

Do **not** change `LAUNCH-COS-LIVE.cmd` behavior. Do **not** share Eleads CHECKIN with marketing.

Windows Task Scheduler (Phase 3, or Phase 1 gather-only if Glenn wants unattended drafts). Put the **publish** tick **inside** the posting window (`quietHours.postStartLocal`–`postEndLocal`, default 09:00–19:00 ET). Do not schedule the only daily `market-tick` at 08:15 — that is before the window, so `scheduled-auto` would gather/draft and then refuse to publish.

```bat
schtasks /Create /TN "TitanMarketingDaily" /SC DAILY /ST 09:15 /TR "\"%LOCALAPPDATA%\TitanChief\app\Titan.ChiefOfStaff.exe\" market-tick" /RL LIMITED
```

`EasternClock` (America/New_York) inside the exe is the authority for quiet hours **and Sunday**, not the task’s timezone guess. `/SC DAILY` still fires on Sunday; the exe must not auto-publish that day unless `sundayPosts` is true. Gather and draft may run outside the window; live auto-publish may not. If a tick runs before `postStartLocal` or on a closed Sunday, due rows stay `scheduled`. The next **eligible** in-window `market-tick` may publish them only after the stale-row recheck in §7.1. An optional earlier gather-only task is allowed; it is not a substitute for the 09:15 (or later) weekday publish tick.

### 4.4 Shared policy hooks (must call, not copy-paste a second rooftop list)

Reuse, do not fork:

- `Policy.NissanId` (`28206`), `Policy.MitsubishiId` (`28546`), `Policy.ForbiddenTkoId` (`6220`)
- `Policy.IsAllowedRooftop` / `Policy.IsForbiddenRooftop` / `Policy.ContainsBoundedId`
- `Policy.Identity` (`Bordine, Glenn`) on any log that attributes a person
- `KillSwitch.IsArmed()`
- `HostIdentity.EnsureThisMachine`
- `ProtectedFile` for secrets (Windows DPAPI `DataProtectionScope.CurrentUser`, entropy `Titan.ChiefOfStaff.v1`)
- `HostStore.Log(...)` with `queue: "marketing"` so `report` shows recent marketing lines. `RefusePassword` already rejects any field containing `password`.
- `CustomerSeal` if a draft ever includes a customer name (it should not). Inventory keys are VINs, not people.
- `EasternClock` for all timestamps (`America/New_York` with `Eastern Standard Time` fallback)

Extend `Policy.IsForbiddenRooftop` (or add `Policy.IsForbiddenFinanceSystem`) to also match `TKO-VNI-FINANCE` as a bounded token. Today it matches `TKO Autogroup` and bounded `6220` only. Tests in `LaunchGuardTests` / `PolicyTests` must cover the new token and must keep `Opportunity 162203` and `62201` false positives from returning.

### 4.5 Chrome / Playwright

`Microsoft.Playwright` is already a package reference (`src/Titan.ChiefOfStaff/Titan.ChiefOfStaff.csproj`). Eleads uses it to **attach** to Glenn’s Chrome.

Marketing Phase 1 gather should prefer `HttpClient` against an **allowlisted** set of public URLs (HTML + JSON-LD / dealer inventory JSON if present). Playwright/Chromium **download is skipped** on the Linux publish host (`PLAYWRIGHT_SKIP_BROWSER_DOWNLOAD=1` in `scripts/publish-win-x64.sh`). Do not add a second browser stack in Phase 1.

If a dealer page requires a real browser in a later phase:

- Separate user-data-dir: `HostPaths` marketing browser folder, **not** `BrowserProfile`.
- Separate loopback port (recommended `127.0.0.1:9223`) in a new `MarketingCdpEndpoint` class. **Do not** change `CdpEndpoint.Port` or weaken `HostSecurityTests.Cdp_is_loopback_only`.
- Never navigate the Eleads Chrome. Never call `EleadsSession.AttachAsync`.
- Still refuse Linux.

### 4.6 Tests that must exist before implementation is “done”

Existing gates (do not break):

- `tests/Titan.ChiefOfStaff.Tests/` — xunit, run by `dotnet test Titan.ChiefOfStaff.sln -c Release` inside `scripts/publish-win-x64.sh` and `scripts/publish-win-x64.cmd`
- `tests/eleads_cos_launch_test.py` — cloud launcher guards

Add (Phase 1 code, not this design PR):

- `tests/Titan.ChiefOfStaff.Tests/MarketingPolicyTests.cs` — 6220 / TKO / TKO-VNI-FINANCE blocked; 28206/28546 allowed; source toggles; VIN cooldown; sold VIN cannot be drafted
- `tests/Titan.ChiefOfStaff.Tests/MarketingCaptionTests.cs` — VIP04201980 + $1,000 dealer discount only with disclaimer; no invented APR; Mitsubishi captions omitted when that source is off
- `tests/Titan.ChiefOfStaff.Tests/MarketingGuardTests.cs` — Linux refuse; kill switch; marketing stop does not flip Eleads heartbeat to `AwaitingVerify`; Eleads `session.lock` unused
- Python: extend `tests/eleads_cos_launch_test.py` or add `tests/marketing_launch_test.py` asserting `LAUNCH-COS-LIVE.cmd` still does not mention marketing Chrome, and that any new MARKET cmd does not call `checkin` or port 9222

---

## 5. Module / folder layout (proposed, not created in this PR)

```text
src/Titan.ChiefOfStaff/
  Program.cs                          # add market-* verbs
  HostPaths.cs                        # add Marketing* path properties
  Policy.cs                           # add TKO-VNI-FINANCE forbidden token
  Marketing/
    MarketingOpenGuard.cs             # refuse Linux / cloud
    MarketingConfig.cs                # load marketing.config.json
    MarketingStore.cs                 # marketing.sqlite
    MarketingTick.cs                  # gather → draft → optional publish
    MarketingLock.cs                  # marketing.lock
    Sources/
      ISourceAdapter.cs
      NissanDealerAdapter.cs          # valdostanissan.com  28206
      NissanOemAdapter.cs             # nissanusa.com
      MitsubishiDealerAdapter.cs      # valdostamitsubishi.com 28546 (config off by default)
      MitsubishiOemAdapter.cs         # mitsubishicars.com (config off by default)
    Assets/
      AssetCache.cs                   # hash, resize, overlay
      ImageNormalizer.cs
    Copy/
      CaptionTemplates.cs             # per-platform, local files
      Disclaimer.cs                   # required published-offer text
      OfferGuard.cs                   # no invented money language
    Queue/
      DraftQueue.cs
      Approval.cs
    Publishers/
      IPublisherAdapter.cs
      NullPublisher.cs                # Phase 1: writes draft files only
      MetaPagePublisher.cs            # Phase 2
      MetaInstagramPublisher.cs
      XPublisher.cs
      TikTokPublisher.cs
      LinkedInPublisher.cs
      YouTubeShortsPublisher.cs
      MarketplacePublisher.cs         # Phase 2+, highest ToS risk — off by default
    marketing.config.example.json     # committed example, no secrets
    templates/                        # committed caption skeletons
      facebook.txt
      instagram.txt
      x.txt
      ...
deploy/alienware-local-program/
  MARKET.cmd
  MARKET-QUEUE.cmd
  LAUNCH-MARKET-LIVE.cmd
docs/TITAN_MARKETING_AGENT_DESIGN.md  # this file
```

Keep a single `net8.0` exe. Do not add a second solution or a Node scraper. `global.json` pins SDK `8.0.426` with `latestFeature`.

---

## 6. Config schema

Committed example only: `src/Titan.ChiefOfStaff/Marketing/marketing.config.example.json`.  
Live file: `%LOCALAPPDATA%\TitanChief\marketing.config.json` (created on first run, never committed).

Secrets are **not** in this file. Token **names** (Credential Manager / DPAPI file stems) may be.

```json
{
  "schemaVersion": 1,
  "identity": "Bordine, Glenn",
  "timezone": "America/New_York",
  "publishMode": "draft-queue",
  "comment_publishMode": "draft-queue | scheduled-auto. scheduled-auto requires templatesApproved=true and at least one publisher enabled.",
  "templatesApproved": false,
  "quietHours": {
    "postStartLocal": "09:00",
    "postEndLocal": "19:00",
    "sundayPosts": false
  },
  "dealer": {
    "name": "Valdosta Nissan",
    "phone": "229.234.6781",
    "addressNissan": "3715 Inner Perimeter Rd, Valdosta, GA 31602",
    "addressMitsubishi": "3685 Inner Perimeter Rd, Valdosta, GA 31602"
  },
  "rooftops": {
    "allowed": ["28206", "28546"],
    "forbidden": ["6220"],
    "forbiddenNames": ["The TKO Autogroup", "TKO-VNI-FINANCE"]
  },
  "branding": {
    "dealerDiscountCode": "VIP04201980",
    "dealerDiscountAmountUsd": 1000,
    "dealerDiscountAppliesTo": "new-nissan-28206",
    "businessCardImage": "%LOCALAPPDATA%\\TitanChief\\marketing\\brand\\glenn-business-card.png",
    "logoImage": "%LOCALAPPDATA%\\TitanChief\\marketing\\brand\\valdosta-nissan-logo.png",
    "requirePublishedOfferDisclaimer": true
  },
  "rotation": {
    "maxPostsPerDayPerPlatform": 1,
    "vinCooldownDays": 14,
    "preferNewOverUsed": true,
    "skipPendingSale": true,
    "skipRemovedOrSold": true
  },
  "sources": {
    "nissanDealer": {
      "enabled": true,
      "rooftop": "28206",
      "baseUrl": "https://www.valdostanissan.com/",
      "newInventory": "https://www.valdostanissan.com/new-vehicles/",
      "usedInventory": "https://www.valdostanissan.com/used-vehicles/",
      "robotsTxt": "https://www.valdostanissan.com/robots.txt",
      "userAgent": "TitanMarketing/1.0 (+Valdosta Nissan rooftop 28206; local operator Glenn Bordine)"
    },
    "nissanOem": {
      "enabled": true,
      "baseUrl": "https://www.nissanusa.com/",
      "offers": "https://www.nissanusa.com/sales-event.html",
      "robotsTxt": "https://www.nissanusa.com/robots.txt"
    },
    "mitsubishiDealer": {
      "enabled": false,
      "rooftop": "28546",
      "baseUrl": "https://www.valdostamitsubishi.com/",
      "newInventory": "https://www.valdostamitsubishi.com/new-vehicles/",
      "usedInventory": "https://www.valdostamitsubishi.com/used-vehicles/",
      "robotsTxt": "https://www.valdostamitsubishi.com/robots.txt"
    },
    "mitsubishiOem": {
      "enabled": false,
      "baseUrl": "https://www.mitsubishicars.com/",
      "robotsTxt": "https://www.mitsubishicars.com/robots.txt"
    }
  },
  "platforms": {
    "facebookPage": { "enabled": false, "aspect": "1:1", "credentialName": "TitanMarketing/MetaPage" },
    "facebookMarketplace": { "enabled": false, "aspect": "1:1", "credentialName": "TitanMarketing/MetaPage", "notes": "No supported dealer posting API. Off until Glenn names a path." },
    "instagram": { "enabled": false, "aspect": "4:5", "credentialName": "TitanMarketing/MetaPage" },
    "x": { "enabled": false, "aspect": "16:9", "credentialName": "TitanMarketing/X" },
    "tiktok": { "enabled": false, "aspect": "9:16", "credentialName": "TitanMarketing/TikTok" },
    "linkedin": { "enabled": false, "aspect": "1.91:1", "credentialName": "TitanMarketing/LinkedIn" },
    "youtubeShorts": { "enabled": false, "aspect": "9:16", "credentialName": "TitanMarketing/YouTube" }
  },
  "http": {
    "minDelayMs": 1500,
    "maxConcurrency": 1,
    "honorRobotsTxt": true,
    "maxBytesPerImage": 8000000
  }
}
```

Loader rules:

- Unknown keys: ignore with a log line (forward compatible).
- `publishMode: scheduled-auto` with `templatesApproved: false` → treat as `draft-queue` and log the block.
- If a source `rooftop` is not in `Policy.AllowedRooftops`, refuse to enable it.
- If `baseUrl` host is not in the allowlist baked into the adapter (valdostanissan.com, nissanusa.com, valdostamitsubishi.com, mitsubishicars.com), refuse. No open-ended URL config.
- Glenn can turn Mitsubishi on later without a code change.

---

## 7. SQLite and JSONL state

### 7.1 `marketing.sqlite`

Separate from `host.sqlite` so Eleads `CREATE TABLE heartbeat / work_log` stays the source of truth for COS. Marketing still **also** writes a summary line to `work_log` (`queue=marketing`) for `Titan.ChiefOfStaff.exe report`.

```sql
CREATE TABLE IF NOT EXISTS vehicles (
  vin TEXT PRIMARY KEY,
  rooftop TEXT NOT NULL CHECK (rooftop IN ('28206','28546')),
  make TEXT NOT NULL,
  model TEXT,
  trim TEXT,
  year INTEGER,
  condition TEXT NOT NULL CHECK (condition IN ('new','used')),
  stock_number TEXT,
  price_cents INTEGER,
  msrp_cents INTEGER,
  vdp_url TEXT,
  pending_sale INTEGER NOT NULL DEFAULT 0,
  first_seen_et TEXT NOT NULL,
  last_seen_et TEXT NOT NULL,
  missing_since_et TEXT,
  status TEXT NOT NULL CHECK (status IN ('in_stock','pending_sale','removed'))
);

CREATE TABLE IF NOT EXISTS offers (
  offer_id TEXT PRIMARY KEY,
  source TEXT NOT NULL,
  rooftop TEXT,
  make TEXT,
  model TEXT,
  headline TEXT NOT NULL,
  body TEXT,
  disclaimer TEXT NOT NULL,
  expires_et TEXT,
  source_url TEXT NOT NULL,
  last_seen_et TEXT NOT NULL,
  status TEXT NOT NULL CHECK (status IN ('active','expired','removed'))
);

CREATE TABLE IF NOT EXISTS assets (
  sha256 TEXT PRIMARY KEY,
  kind TEXT NOT NULL CHECK (kind IN ('photo','promo','overlay','card')),
  vin TEXT,
  offer_id TEXT,
  source_url TEXT,
  local_path TEXT NOT NULL,
  width INTEGER,
  height INTEGER,
  bytes INTEGER,
  created_et TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS queue (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  created_et TEXT NOT NULL,
  vin TEXT,
  offer_id TEXT,
  rooftop TEXT NOT NULL,
  platforms TEXT NOT NULL,
  caption TEXT NOT NULL,
  caption_hash TEXT NOT NULL,
  quoted_price_cents INTEGER,
  disclaimer TEXT NOT NULL,
  asset_sha256s TEXT NOT NULL,
  status TEXT NOT NULL CHECK (status IN ('draft','approved','rejected','scheduled','published','failed','blocked','superseded')),
  blocked_reason TEXT,
  approved_et TEXT,
  published_et TEXT,
  idempotency_key TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS publishes (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  queue_id INTEGER NOT NULL,
  platform TEXT NOT NULL,
  provider_post_id TEXT,
  published_et TEXT,
  result TEXT NOT NULL,
  FOREIGN KEY (queue_id) REFERENCES queue(id)
);

CREATE TABLE IF NOT EXISTS vin_cooldowns (
  vin TEXT NOT NULL,
  platform TEXT NOT NULL,
  last_posted_et TEXT NOT NULL,
  PRIMARY KEY (vin, platform)
);
```

`idempotency_key` = `yyyy-MM-dd|vin-or-offer|platform|caption-hash`. Store `caption_hash` and `quoted_price_cents` (nullable) on the queue row. A second `market-tick` the same day does not enqueue a duplicate.

Open-queue uniqueness: at most **one** open `draft` or `scheduled` row per `(vin-or-offer, platform)`. A later automatic draft may mark older `draft` / `scheduled` rows `superseded`. It must **not** mark `approved` rows `superseded`. `approved` is Glenn’s lock: only `market-publish`, `market-approve` reversal (`rejected`), kill/rooftop block, or a **facts-changed block** (below) may leave that state. `published` / `failed` / `blocked` / `rejected` / `superseded` rows stay history.

If this tick’s gather shows an `approved` caption is no longer valid, set that row `blocked` with reason `facts-changed` and enqueue a **new** `draft` for re-approval. Do not auto-publish the replacement.

Before auto-publish of any `scheduled` row (including deferred), the in-window tick **rechecks against records this tick actually observed**. `last_seen_et` is updated only when this gather HTTP-read the VIN or offer. A failed, skipped, robots-blocked, or disabled source does **not** count as observed. Then all of these must hold:

- This tick observed the VIN and/or offer (same cycle; not merely `last_seen_et` younger than 36 hours)
- VIN still `in_stock`, not `pending_sale` / `removed`
- Offer still `active` and not past `expires_et`
- Regenerated caption (headline, figures, disclaimer, footnotes) hashes to the same `caption_hash` as the queued row. An updated but still-active offer with a new APR, cash amount, or footnote fails this check
- If the queued row’s `quoted_price_cents` is not null, the current website `price_cents` must be present **and** equal. A vanished price fails; do not skip the comparison
- Caption still fails `Policy.IsForbiddenRooftop` and still includes the disclaimer when required
- No newer open `draft` / `scheduled` row for the same pair; `approved` rows are never auto-published in `scheduled-auto` (that mode uses `scheduled` rows only)

Fail any of those → mark `blocked` (or `superseded` if a newer `draft`/`scheduled` won), do not call a publisher. If this tick did not observe the source, leave the row `scheduled` and skip publish (do not treat yesterday’s `in_stock` as current). A VIN or offer marked `removed` / `expired` from an incomplete gather is invalid state — do not write that transition, and do not use it to block or un-approve a row.

Refuse to insert a VIN or URL whose text matches `Policy.IsForbiddenRooftop` or `TKO-VNI-FINANCE`.

Do not store customer names. Do not store passwords. Price columns are **published website figures**, nullable if the VDP has no price.

### 7.2 JSONL cycle log

`%LOCALAPPDATA%\TitanChief\marketing\logs\2026-12-25.jsonl` — one object per cycle step:

```json
{
  "atEt": "2026-12-25T09:15:01-05:00",
  "verb": "market-tick",
  "hostId": "<from host.json>",
  "kill": "armed",
  "step": "gather|draft|queue|publish",
  "rooftop": "28206",
  "vinsSeen": 0,
  "vinsRemoved": 0,
  "draftsWritten": 0,
  "published": 0,
  "blocked": [],
  "mode": "draft-queue"
}
```

`published` stays `0` until a publisher returns a provider post id. A local draft file is not a publish (same evidence rule as Eleads: preview is not a send).

---

## 8. Source adapters

Each adapter implements `ISourceAdapter`:

```csharp
Task<GatherResult> GatherAsync(MarketingConfig cfg, CancellationToken ct);
```

`GatherResult` = vehicles, offers, asset URLs, `blocked` reasons, and `listingComplete` (bool). Adapters never publish.

### 8.0 Gather completeness (vehicles and offers)

Two different writes. Do not collapse them.

1. **Observe / upsert.** Every VIN or offer this tick actually HTTP-read and parsed is upserted now: price, `pending_sale`, headline, disclaimer, `last_seen_et`. A partial gather (page 1 of 5 OK, page 2 403) still upserts the records from page 1. Those records **were observed** this tick. Observed **in-stock** vehicles and **active** (not clock-expired) offers may be used for draft/recheck/auto-publish.
2. **Absence / removal.** Unseen rows stay as they were (`in_stock` / `active`, old `last_seen_et`). They were **not** observed this tick, so they cannot be auto-published. They become `removed` (vehicles) or `removed` (offers) only when `listingComplete` is true **and** the parsed listing omitted them.

`listingComplete` is true only when every configured listing URL for that adapter returned 2xx **and** parsed (all inventory pages/JSON for a dealer; the OEM hub **and** each linked current-event page on the same-host allowlist that the adapter is configured to follow). Robots skip, timeout, 403, empty unparsed body, or a truncated later page → `listingComplete=false`. An empty but successfully parsed complete listing (zero vehicles) is complete and may remove.

**Offer expiry is not scrape-only, and it wins over observation.** After every upsert, if `expires_et` is in the past, status is `expired` even if the site still lists the offer. Observation may refresh headline/disclaimer/`last_seen_et`; it must not restore `active`. Do not draft or publish an `expired` offer. Do not mark `removed` (gone from the site) unless `listingComplete`. A completed fetch that did not parse is not complete. A failed hub fetch does not keep an offer `active` past `expires_et`.

### 8.1 Valdosta Nissan dealer (28206) — on by default

- Site: `https://www.valdostanissan.com/`
- New: `/new-vehicles/`  Used: `/used-vehicles/`
- Public Dealer.com-style inventory (the live pages use `{{#flags.hasSoldVehicles}}` / `Pending Sale` markers). Prefer JSON-LD `Vehicle` objects or the site’s inventory XHR if it is same-origin public JSON. Fall back to HTML parse of VDP cards.
- Capture: VIN, stock, year, make, model, trim, condition, price if shown, photo URLs, VDP URL, pending-sale flag.
- Skip pending-sale when `skipPendingSale` is true.
- Follow §8.0: upsert observed VINs even on a partial gather; mark `removed` only when `listingComplete` omitted them. Never draft a VIN removed by a complete listing. Never caption “sold” (Eleads VOI rule: do not tell the public a vehicle sold; simply stop posting it).
- Honor `robots.txt`. Single-threaded, `minDelayMs` between requests.

### 8.2 Nissan USA OEM — on by default

- Offers hub: `https://www.nissanusa.com/sales-event.html` (and linked current-event pages on the same host).
- Follow §8.0. `listingComplete` requires the hub **and** those linked same-host event pages to return and parse. Clock-expire from `expires_et`; site-`removed` only on a complete listing that omitted the offer.
- Capture headline, published figures **only as they appear**, expiration if shown, and the **full disclaimer / footnote** text. If the footnote cannot be captured, drop the offer — do not post a cash/APR figure without it.
- Download official promo stills when they are on `nissanusa.com` (or a Nissan CDN host added to the adapter allowlist). Do not hotlink at publish time; cache locally.
- Regional variance: store `source_url` and never rewrite a national offer as “available at Valdosta Nissan” unless the dealer site also shows it.

### 8.3 Valdosta Mitsubishi dealer (28546) and Mitsubishi OEM — off by default

Glenn’s outreach covers both brands under the Valdosta Nissan 28206 relationship, but Mitsubishi sources stay **config-gated** so Nissan-only days are the default.

- Dealer: `https://www.valdostamitsubishi.com/` (3685 Inner Perimeter Rd). Same gather rules as Nissan dealer.
- OEM: `https://www.mitsubishicars.com/` current offers/pages on that host only.
- The Mitsubishi “Meet the Team” page lists Glenn as Nissan Sales Specialist and shows a `thetkogroup.com` email for other staff. That email domain is **not** rooftop 6220. Do not scrape team pages for TKO Autogroup content. Do not follow `thetkogroup.com` links. Adapter allowlist is hostname-based, not email-based.

### 8.4 Anti-bot / ToS for gathering

| Practice | Rule |
| --- | --- |
| robots.txt | Honor. If disallowed, skip that path and log `blocked`. |
| Rate | One request at a time, ≥ 1.5s delay, daily gather once. |
| Identity | Honest User-Agent naming Titan Marketing + rooftop + Glenn. No stealth UA. |
| Auth walls | Do not log into dealer DMS, OEM dealer portals, or TKO-VNI-FINANCE. Public pages only. |
| CAPTCHA / 403 | Stop that source for the day. Do not solve CAPTCHAs. |
| Site ToS | Public inventory marketing is ordinary dealer practice; still keep volume low and cache aggressively so we do not re-download the same photo. |
| Legal | Captions are advertising. Published-offer disclaimers stay attached. This file is not legal advice. |

---

## 9. Asset pipeline

1. Download to a temp file under `marketing/assets/tmp/`.
2. SHA-256. If that hash exists, reuse; delete temp.
3. Decode; strip EXIF GPS if present.
4. Produce per-platform derivatives (do not overwrite the original):

   | Platform | Target | Notes |
   | --- | --- | --- |
   | Facebook Page | 1080×1080 | 1:1 |
   | Instagram feed | 1080×1350 | 4:5 |
   | Instagram/TikTok/Shorts | 1080×1920 | 9:16 |
   | X | 1600×900 | 16:9 |
   | LinkedIn | 1200×627 | 1.91:1 |

5. Optional overlay: dealer logo corner + Glenn business-card image on a reserved bottom band. Overlay is a config path; if the file is missing, skip overlay and still draft (log `overlay skipped`).
6. Do not commit photos. `.gitignore` already ignores `bin/` / `obj/`; also ignore `**/marketing/brand/` if any sample sneaks into the repo. Live brand files stay in `%LOCALAPPDATA%`.

Dedup posting (not just files):

- Same VIN + platform within `vinCooldownDays` → do not enqueue.
- `status=removed` or `pending_sale` → do not enqueue.
- Same `idempotency_key` → no-op.

---

## 10. Captions, VIP04201980, and disclaimers

Templates are local text files with placeholders. Daily runs **do not call an LLM**. Optional later: a local template picker. External AI stays gated the way v0.4.0 gates Response Drafting (API key + explicit opt-in). Default off.

Placeholder set: `{Year} {Make} {Model} {Trim} {Stock} {VinLast8} {VdpUrl} {Phone} {DealerName} {DiscountCode} {DiscountAmount} {PublishedOffer} {Disclaimer} {Hashtags}`.

Rules:

- Quote website price only if `price_cents` is not null. Never invent a payment or APR. If an OEM offer includes a payment, reproduce the **entire** published disclaimer or drop the payment. If a queued caption quotes a price and a later gather has no price, that caption is invalid until rebuilt without the figure.
- `VIP04201980` / $1,000 dealer discount: insert only when `dealerDiscountAppliesTo` matches this vehicle (default: new Nissan on 28206). Always followed by the required published-offer disclaimer line (see below). Do not stack it on Mitsubishi unless Glenn changes config.
- Identity: Glenn Bordine, Valdosta Nissan, 229.234.6781, 3715 Inner Perimeter Rd. Mitsubishi posts (when enabled) use 3685 Inner Perimeter Rd and say Valdosta Mitsubishi.
- Hashtags: small fixed lists per platform in the template files. No trending-hashtag scrapers.
- Required disclaimer block (tune with dealership/compliance; this is the minimum the generator always appends when any price, APR, or VIP code is present):

  > Price and offers exclude tax, tag, title, and fees. VIP04201980 is a $1,000 Valdosta Nissan dealer discount on eligible in-stock new Nissan vehicles where advertised; cannot be combined unless the published offer says so. See dealer for full details. Offer may end without notice. Subject to availability on VIN listed.

- `OfferGuard` fails closed if caption contains `/mo`, `APR`, `$`, or the VIP code **without** the disclaimer block (`Consent.PromisesForbiddenTerms` is the Eleads analog; marketing needs its own because ads legitimately contain `$` when disclaimed).
- Every caption, disclaimer, URL, and hashtag must also fail `Policy.IsForbiddenRooftop` (and the `TKO-VNI-FINANCE` token). Do **not** put `6220`, `TKO Autogroup`, or `TKO-VNI-FINANCE` in public copy — the rooftop guard would block the draft, and customers should not see those identifiers. Internal `work_log` / JSONL may record `forbidden rooftop blocked` without echoing the public caption.
- Never say the unit is sold. Never use rooftop 6220. Never mention TKO-VNI-FINANCE.

Glenn’s business-card image is an **asset overlay / last carousel card**, not a substitute for the disclaimer text.

---

## 11. Approval queue vs scheduled auto-post

Default `publishMode: "draft-queue"`:

1. `market-tick` gathers and writes drafts.
2. Glenn reviews `%LOCALAPPDATA%\TitanChief\marketing\drafts\` or `MARKET-QUEUE.cmd`.
3. `market-approve <id>` then `market-publish <id>` (or a future local GUI). Nothing goes live without that.

`publishMode: "scheduled-auto"` (Phase 3, named Glenn toggle):

- Requires `templatesApproved: true`.
- Requires kill switch armed, this-PC identity, quiet hours (`EasternClock`, Sunday off by default, 09:00–19:00 ET to match the SMS window already in `Policy.SmsOpen` unless Glenn widens it for ads).
- `market-tick` always gathers/drafts when kill is armed. It auto-publishes **only** when all of these hold: `scheduled-auto` is on, `templatesApproved` is true, `EasternClock.Now()` is inside `postStartLocal`–`postEndLocal`, and it is **not Sunday** unless `sundayPosts` is true. A 09:15 Sunday tick is inside the clock window and must still skip auto-publish. Closed windows leave due rows `scheduled`; they are not `failed`.
- Recommended Windows task: one daily `TitanMarketingDaily` at **09:15** local. That invocation gathers, drafts, and auto-publishes only on eligible weekdays (and Saturday) inside the window. Do not rely on an 08:15-only task for auto-post. Do not treat Task Scheduler `/SC DAILY` as the Sunday gate — the exe is the gate.
- Before publishing a deferred `scheduled` row, run the full §7.1 recheck. This tick must have **observed** the VIN/offer. Caption hash (offer headline/figures/disclaimer) must still match. A quoted price must still be present and equal — a vanished price fails. `approved` rows are never superseded by `market-draft`; stale approvals become `blocked` and a new `draft` waits for Glenn. Stale or unobserved rows are `blocked` / left `scheduled`, not posted.
- Publishes at most `maxPostsPerDayPerPlatform`.
- Still skip removed/pending/cooldown VINs.
- A publisher error marks the row `failed` and does not retry the same key blindly.

This is intentionally stricter than Eleads V1.1. Public ads are not CRM follow-up. Flipping the flag is a **new** named decision, recorded in `docs/ops/CHANGELOG.md` when it happens — not implied by this design PR.

v0.4.0 D-007 (connector output Draft or Blocked) is the same idea: local draft is the authorized state until Glenn names a publisher.

---

## 12. Publisher adapters and auth

Phase 1 ships `NullPublisher` only (writes the draft package). Live adapters are stubs that throw `NotAuthorized` until Phase 2.

| Platform | Recommended auth | Browser posting | Notes |
| --- | --- | --- | --- |
| Facebook Page | Meta Graph API, Page token in Windows Credential Manager / DPAPI file `TitanMarketing/MetaPage`. App in Live mode, `pages_manage_posts`, `pages_read_engagement`. | Do not. | First live publisher after Glenn creates a Meta app for Valdosta Nissan. |
| Instagram | Same Meta app, IG Business/Creator linked to the Page. `instagram_content_publish`. | Do not. | Feed + Reels via Graph. |
| Facebook Marketplace | **No supported dealer vehicle posting API** for this use. | High ToS / ban risk. Stay **disabled**. If ever enabled, separate Chrome profile + port 9223, never Eleads 9222, and a written Glenn + dealership OK. | Prefer Commerce Manager / a certified automotive partner later, not Playwright. |
| X | X API v2 user context, OAuth 2.0 PKCE, token in DPAPI `TitanMarketing/X`. | Do not. | Paid posting tier may be required. |
| TikTok | TikTok Content Posting API, OAuth, DPAPI `TitanMarketing/TikTok`. | Do not. | Unofficial mobile automation is out of scope. |
| LinkedIn | LinkedIn Community Management API, organization URN, DPAPI `TitanMarketing/LinkedIn`. | Do not. | Personal-profile posting is not the dealership Page. Confirm org admin. |
| YouTube Shorts | YouTube Data API v3 `videos.insert`, OAuth, DPAPI `TitanMarketing/YouTube`. | Do not. | Quota and copyright on OEM footage: prefer dealer-shot or OEM-licensed stills; do not re-upload Nissan TV spots. |

Token handling:

- Same as `host.secret`: `ProtectedFile.WriteBytes` on Windows DPAPI current user.
- Optional: Windows Credential Manager target names listed in config (`cmdkey` is operator setup; Titan reads via DPAPI file the operator pastes once through a future `market-set-token` that **refuses** to echo the secret and refuses if the argument contains `password`).
- Never argv, never git, never `heartbeat.json`, never JSONL.
- `HostStore.RefusePassword` already throws if any logged field contains `password`. Keep that.

Rate limits and platform ToS: one post per platform per day by default. No engagement pods, no purchased reach, no scraping competitors’ social.

---

## 13. Safety controls (checklist)

| Control | Marketing behavior |
| --- | --- |
| `kill.switch` not `armed` | Exit 3. No gather, no draft, no publish. |
| `Titan.ChiefOfStaff.exe stop` (Eleads) | Leaves kill armed; sets COS heartbeat `AwaitingVerify`. **Marketing must not call this.** Use `market-stop`. |
| Linux cloud host | Refuse. |
| Rooftop 6220 / TKO Autogroup / TKO-VNI-FINANCE | Block source, URL, caption, and config. |
| Eleads Chrome 9222 | Never attach. |
| `session.lock` | Never take. |
| Copy of `%LOCALAPPDATA%\TitanChief` to another PC | `HostIdentity` mismatch; marketing refuses like CHECKIN does. |
| Secrets | DPAPI / Credential Manager only. |
| Evidence | Provider post id or it did not publish. |
| Sunday / quiet hours | No auto-post. Drafts may still be written. |

---

## 14. Phased implementation

### Phase 1 — first local ship (recommended next build)

Ship a **draft-only** Windows loop. No live social posts. No Grok Bot. No Eleads coupling.

Build:

- `HostPaths` marketing directories + `marketing.lock`
- `MarketingOpenGuard`, config loader, `marketing.sqlite`
- Nissan dealer + Nissan OEM adapters (allowlist, robots.txt, delay)
- Asset cache + hash dedupe (resize can be identity-copy in this phase if image lib is not yet added)
- Caption templates + VIP04201980 + disclaimer guard
- `NullPublisher` + `drafts/` folder + `market-*` verbs
- `MARKET.cmd` / `MARKET-QUEUE.cmd` + publish-script copy
- Tests listed in §4.6
- Glenn drops his business-card PNG into `marketing\brand\` himself; code reads the path if present

Done when: on an enrolled Windows PC with kill armed, `MARKET.cmd` produces today’s Nissan drafts from public pages, writes JSONL, shows them in `market-queue`, and cannot publish. Linux `market-tick` exits 2. 6220 input is rejected.

### Phase 2 — multi-platform publishers + Mitsubishi toggle

- Image derivatives + optional overlays
- Mitsubishi adapters behind config flags
- Meta Page + Instagram Graph publishers (tokens via DPAPI)
- Stub remaining publishers with explicit `enabled: false`
- `market-approve` / `market-publish` for one approved draft
- Marketplace remains off

Done when: Glenn can approve one Facebook Page draft on the Windows PC and Titan records a provider post id. Instagram follows if the IG account is linked.

### Phase 3 — local schedule and analytics

- Task Scheduler `TitanMarketingDaily`
- `publishMode: scheduled-auto` only after CHANGELOG named approval
- VIN rotation, per-platform caps, cooldown
- JSONL rollups: drafts vs publishes vs removed VINs (local file, not a cloud dashboard)
- Optional Cursor worker skill `.cursor/skills/titan-marketing-host/SKILL.md` for queue review **on Windows only**, mirroring `windows-titan-cos-host`

Done when: a weekday **09:15** local tick gathers, drafts, and (if the flag is on) publishes inside the posting window without any cloud agent. A tick before `postStartLocal` or on Sunday (`sundayPosts` false) still gathers/drafts and does not auto-publish. Deferred rows publish only after the §7.1 recheck, which requires this tick to have observed the VIN/offer.

---

## 15. Risks

| Risk | Treatment |
| --- | --- |
| Coupled to Eleads Chrome and knocking COS offline | Separate lock, separate Chrome, `market-stop` ≠ Eleads `stop`. Tests. |
| Advertising law / FTC / OEM trademark | Published facts + disclaimers only. No invented savings. VIP code only where configured. Not legal advice; dealership/compliance still owns the words. |
| Dealer.com / OEM HTML changes | Adapters isolated. Gather failure logs `blocked` and does **not** mark VINs `removed`. Last good snapshot is for cooldown only. Auto-publish requires this tick to have observed the VIN/offer (v0.4.0: no stale website facts). |
| Anti-bot blocks | Stop source for the day. No stealth. |
| Meta / X / TikTok ToS and Marketplace bans | Official APIs. Marketplace off. No credential sharing. |
| Token theft | DPAPI current-user, machine-bound host identity, do not copy TitanChief. |
| Cloud agent “helpfully” running marketing | Guard identical to Eleads cloud refuse. No `launch-marketing` cloud script. |
| Relabeling Eleads as a trial | This agent is new. Eleads stays the live COS loop. |
| Glenn’s V1.1 Eleads authorization misread as social auto-post | Default draft-queue. Auto-post is a separate named flag. |
| TKO leakage via shared OEM CDN or group email | Hostname allowlist. Forbidden-text scan on every caption and URL. |

---

## 16. Decisions this design already makes

1. Same `Titan.ChiefOfStaff.exe`, new verbs — not a second product and not a Grok Bot.
2. Daily path is local Task Scheduler / `MARKET.cmd`, not the Linux COS launcher.
3. Draft queue is the default; scheduled auto-post is a later named toggle.
4. Nissan sources on; Mitsubishi sources off until config says on.
5. Official platform APIs; Playwright Marketplace is out unless Glenn and the rooftop explicitly accept the ban risk.
6. No LLM on the daily path.
7. No Eleads Verify required for gather/draft (marketing is not CRM). Kill switch + this-PC enrollment **are** required.
8. Do not implement live scraping or posting in the same PR as this document.

---

## 17. Open items for Glenn (do not block Phase 1 drafts)

- Which Facebook Page / IG account is the Valdosta Nissan property Titan may use?
- Confirm VIP04201980 still applies only to new Nissan 28206, and the exact disclaimer legal wants.
- Drop the business-card PNG into `marketing\brand\` on the PC that will run it.
- When to enable Mitsubishi sources.
- Whether Sunday drafts are wanted (auto-post stays off Sunday by default).
- Named approval, later, to flip `publishMode` to `scheduled-auto`.
