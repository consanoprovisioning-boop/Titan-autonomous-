# Eleads Valdosta — decision / change log

## 2027-01-01 — PR #85 affirmative choice and driving-advice review

A phone-only refusal followed by an explicit affirmative text/email choice (for example, “don't call me, text me instead”) no longer becomes an SMS/email opt-out. Only the scoped contrast is ignored by the message-refusal matcher; original carrier, phone and all-contact checks and independent refusals remain intact. The never-channel clause no longer terminates at arbitrary conjunctions, so “never text and drive” is not an opt-out. Joined recognized channel nouns and visit/voice actions still preserve genuine refusals. Added positive and negative verified-profile regressions; rebuilt the x64 managed assembly/PDB and refreshed its checksum manifest against unchanged package dependencies. No live CRM access or sends occurred.

## 2026-12-31 — PR #85 comprehensive consent regression follow-up

The SMS/email refusal gate recognizes direct and reported opt-outs after punctuation, bullets, conjunctions, and reported commands; Unicode whitespace and wrapped lines; compound text-message verbs; channel lists with voice/in-person actions and per-action recipients; and requests not to send text messages. It preserves explicit carrier STOP, STOPALL and DNT (including reported STOP by text) while distinguishing an ordinary “stop by” visit. Intensified general contact refusals also hold. Descriptive history and phone-only refusals remain outside the SMS/email consent gate. Unverified organizer rows and incorrect assignment remain held by the existing policy. Regression cases exercise the consent predicate and verified-profile eligibility. The Windows x64 managed assembly and PDB were rebuilt against the unchanged distribution dependencies and the checksum manifest refreshed; no host launch or live CRM sends occurred.

## 2026-12-31 — Call-first channel refusals hold

A coordinated refusal that names call before text or email (“Don't call or text me”, “Never call, text, or email me”) now takes the same SMS/email consent hold as “Never text or call me”. Call-only wording stays outside that SMS/email block. A comma after “never text” also ends the refusal clause. The Windows x64 host, checksums, and launch exe hash were refreshed. No CRM session or customer sends occurred.

## 2026-12-31 — PR #84 Bugbot consent phrases

Coordinated never-channel refusals now hold when the list also names a voice channel (“Never text, email, or call me”). Intensified and combined SMS/email refusals from the review (“never email or text me”, “Don't ever email me”, curly-apostrophe “Don’t email or text me”) stay blocked. Descriptive notes that someone never texts or emails back still do not become opt-outs. Theory cases cover each reviewed phrase. The Windows x64 host, checksums, and launch exe hash were refreshed. No CRM session or customer sends occurred.

## 2026-12-30 — PR #84 consent review follow-up

Explicit refusal recognition now covers coordinated channels (including “never text or email me”), intensifiers (“don't ever email me”), and requests not to send messages. The “never” imperative is scoped to a clause or reported utterance and uses base-form channel verbs, so descriptive notes such as “he never texts me” or “they never email me” do not become opt-outs. Existing STOP/DNT, profile verification, exact assignment, ownership, and contact timing safeguards remain. Regression coverage checks both consent and verified-profile eligibility. The x64 managed assembly, symbols, and checksum manifest were refreshed against the unchanged package dependencies. No live CRM session or customer sends occurred.

## 2026-12-30 — PR #84 follow-up: profile evidence, not free text

Daily Organizer text is discovery only. No list row can establish assignment, prior Titan activity, or verified contact history, even if it contains an exact full name or a completion-note phrase. WorkOrder requires an explicitly verified profile/history and matches the assigned-consultant field exactly; it retains consent and ownership checks, the 72-hour hold and 96-hour evidence rules. The organizer tick reports held/profile-review rows rather than calling them qualified. Profile verification must read the actual CRM record and attributed history before setting the new evidence flag.

Related consent guards recognize explicit never-text/email/message requests, do-not-email, common contractions, STOPALL, and standalone DNT while avoiding false DNT matches in words like didnt and couldnt. This incorporates the source-level protection from PR #83 and related consent improvements. No CRM or live Windows session was used for these changes. The Windows x64 managed assembly was rebuilt with .NET 8 against the existing distribution dependency assemblies; the matching PDB and SHA256 manifest were refreshed. The launcher and dependency files were retained unchanged. The standard full publish/test suite still needs a successful NuGet restore.

## 2026-12-30 — Tick does not treat a customer named Glenn or a Titan truck as Glenn's lead

Daily Organizer tick copied each visible line into AssignedTo and treated any line containing Glenn or Bordine as Glenn-assigned. A customer named Glenn Adams, assigned to another consultant, skipped the 72h/96h hold. The same parser marked TitanTouched when the line named a Titan truck, which also skipped the 96h silence check. Assignment now requires Bordine, Glenn or Glenn Bordine. TitanTouched now requires the system completion stamp.

## 2026-12-14 — CHECKIN does not replace a real Chrome tab

When no Eleads tab is open, CHECKIN used to navigate the first Chrome tab to the login URL. A mail draft or another unsaved page in that tab was discarded. CHECKIN now reuses a blank or New Tab page, and otherwise opens the login in a new tab.

## 2026-10-18 — Windows COS operator (separate from the Linux cloud agent)

A Linux cloud agent cannot switch OS or start Eleads. The Windows operator is a different agent: `.cursor/agents/windows-titan-cos.md` and `.cursor/skills/windows-titan-cos-host/SKILL.md`. Glenn double-clicks `LAUNCH-COS-LIVE.cmd` on the Windows PC. That starts `agent worker start --verbose` locally. It does not open Eleads and does not type a password. Then CHECKIN / Verify as before.

## 2026-10-18 — Host hardening and more than one Windows PC

Titan on disk is harder to steal, and Glenn can install it on more than Alienware-18.

- Chrome DevTools binds to `127.0.0.1:9222` only. Titan refuses a remote debugging URL.
- Each PC enrolls on INSTALL. `host.json` / `host.secret` / `verify.json` are machine-bound (Windows DPAPI for the current user). Do not copy `%LOCALAPPDATA%\TitanChief` between PCs.
- Work-log customer keys are stored as a short hash, not the visible name.
- Cloud attach accepts any enrolled Windows worker. One live send session. Alienware-18 stays the preferred host when more than one worker is online and the Verify receipt does not name another PC.
- Runbook: `docs/deploy/windows-hosts.md`.

Consent, rooftops 28206/28546, identity Bordine, Glenn, and the filed source packet are unchanged.

## 2026-10-16 — CHECKIN reads every CDP page and frame

CHECKIN was attached to port 9222 and still returned exit 6 because it inspected only the first page and the main frame. A later Eleads tab, or a child frame on that tab, never counted. A blank first tab was sent to the login URL.

CHECKIN now enumerates every CDP page on port 9222, prefers an `eleadcrm.com` page, and reads every frame. Logged in still requires an Eleads URL, no Username+Password form, rooftop 28206 or 28546, and Bordine or Glenn. An open 6220 page is still rejected. The login URL is opened only when no Eleads page exists. Success writes `%LOCALAPPDATA%\TitanChief\verify.json` (`glennVerified`, `VerifiedIdle`, `Bordine, Glenn`, rooftop). The cloud launcher still refuses to open Eleads. Glenn must run the new CHECKIN on the Alienware before Verify is claimed.

## 2026-10-16 — Launch path for the Alienware host and cloud attach

The Cursor COS loop is launchable once Alienware-18 is online and Glenn has completed `CHECKIN.cmd` and Verify.

- Host source: `src/Titan.ChiefOfStaff/`. Win-x64 publish: `scripts/publish-win-x64.sh` (cmd equivalent: `scripts/publish-win-x64.cmd`). `INSTALL.cmd` copies files and arms `kill.switch`. It does not start the host and does not open Eleads.
- Cloud attach: `scripts/launch-eleads-cos-loop.sh`. It reads the worker snapshot, refuses to open Eleads, and records ready or blocked in `/cursor/stores/self/eleads-valdosta-state.json`. It does not invent a numbered timer tick. A login claim is not Verify.
- Live checks covered by `tests/eleads_cos_launch_test.py` and `tests/Titan.ChiefOfStaff.Tests/LaunchGuardTests.cs`: rooftop 6220 rejected, ownership screen 180 days, SMS 9:00–19:00 America/New_York, Appointment Set requires a day and a time, cloud host refuses to open Eleads.

This entry does not change consent, rooftop, identity, or the filed source packet.

The original Customer Traffic and Appointment Growth packet remains filed at `docs/ops/sources/` (`Eleads-operating-instructions.md`, `Eleads_Project_Goal.pdf`, `Eleads_project_Instructions_Goal.txt`). `Eleads.rtf` was not in this repository at the V1.1 start. Do not rewrite those source files to match later authorization.

Governing skill and live operating law: `.cursor/skills/eleads-valdosta-chief/SKILL.md` and `docs/ops/eleads-valdosta.md`. Continual loop for a Cursor agent with deployed sub-agents: `.cursor/skills/running-eleads-cos-loop/SKILL.md`.

## 2026-10-16 — 180-day ownership screen; Cursor COS loop

**Decision (Glenn):** live ownership screen is **180 days**. This replaces Version 1.1’s 14 months and the source packet’s filed 12 months for live work. A recent inquiry still overrides. Model year never proves ownership duration.

**Source packet:** not rewritten. `docs/ops/sources/Eleads-operating-instructions.md`, `Eleads_project_Instructions_Goal.txt`, and the PDF still say 12 months as filed history.

**Loop:** `.cursor/skills/running-eleads-cos-loop/SKILL.md` is the Cursor agent skill for the Eleads chief-of-staff continual loop. One Core deploys a small specialist set. Workflow: TITAN-CHANGE-MULTIAGENT-001 v0.4.0, filed at `docs/ops/sources/TITAN-CHANGE-MULTIAGENT-001-v0.4.0.md`. Titan SDK connector output stays Draft or Blocked and does not cancel V1.1 Eleads sends after a live Glenn-verified session. The 51 roles are a logical catalog. Do not spawn 51 model calls.

The live operator is a Cursor agent. The prior overlay skill that named a different chat product as the operator is removed.

## 2026-10-05 — Version 1.1 standing authorization

**Decision (Glenn Bordine, written):** “include autonomous workflow no approvals required.”

**Effect:** Version 1.1 replaces per-message / per-batch / per-task / per-appointment exact-draft pauses in the governing skill and live operating law. After a live Glenn-verified Eleads session on Alienware-18 (CHECKIN.cmd, then Verify, Chrome CDP 9222), routine eligible email/SMS, CRM notes, task create/reschedule/complete, and customer-confirmed appointment saves execute automatically.

**Preserved (not waived):**

- Consent / DNC / DNT / Stop / opt-out / hard bounce
- Rooftop + user verification (Valdosta Nissan 28206, Valdosta Mitsubishi 28546, Bordine, Glenn; never TKO Autogroup 6220)
- 72-hour other-consultant hold; 96-hour zero-contact for others’ unassigned
- Customer day-and-time commitment required before Appointment Set / reassignment
- No invented customers, stock, sends, appointments, or fabricated completions
- Cloud/Linux host boundary (never open eleadcrm.com from this agent; never start Titan.ChiefOfStaff.exe; never type/store the Eleads password)

**V1.1 operating numbers (Oct 5 record; ownership duration superseded 2026-10-16; source packet left as filed):**

- Ownership screen: **14 months** on this date only. Superseded for live work by **180 days** (see 2026-10-16). Recent inquiry still overrides; model year never proves duration.
- Past-customer review: **48 hours**
- New-lead target while connected: **60s RTF / under 4 min PDF**; record actual timing
- SMS: 9:00 AM–7:00 PM America/New_York only (narrower than PDF)
- Email: any hour after a live verified session
- Appointments: Mon/Wed/Thu/Fri 9:00–6:30; Sat 9:00–5:30; never Sunday; Tuesday only if the customer asks

## 2026-09-30 — Packet alignment (superseded for send/appointment pauses)

Glenn restated the Customer Traffic and Appointment Growth operating packet. The record at that time followed the packet’s 12-month ownership screen and exact-draft send approval, and withdrew standing Qualified send. That send/appointment-pause model was superseded by Version 1.1. The 12-month figure is not live law (see 2026-10-16). The source packet on disk is unchanged.
