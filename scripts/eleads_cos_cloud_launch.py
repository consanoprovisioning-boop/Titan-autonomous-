#!/usr/bin/env python3
"""Cloud attach for the Eleads COS loop.

Refuses to open Eleads. Does not start the Windows host.
Does not invent a numbered timer tick. A login claim is not Verify.
"""

from __future__ import annotations

import argparse
import json
import re
import socket
from datetime import datetime, timedelta, timezone
from pathlib import Path
from zoneinfo import ZoneInfo

ALIENWARE_WORKER_ID = "1a1f1f15-72c4-4334-ad8b-f87d54efe73a"
RETIRED_ALIENWARE_WORKER_IDS = frozenset({"2bd89263-dc03-4936-9b04-6bc709799f66"})
KNOWN_WINDOWS_WORKER_IDS = frozenset({ALIENWARE_WORKER_ID}) | RETIRED_ALIENWARE_WORKER_IDS
OWNERSHIP_SCREEN_DAYS = 180
NY = ZoneInfo("America/New_York")
IDENTITY = "Bordine, Glenn"
ALLOWED_ROOFTOPS = frozenset({"28206", "28546"})
FORBIDDEN_ROOFTOP = "6220"
SPECIALISTS = (
    "queue",
    "profile",
    "drafting",
    "compliance",
    "appointment",
    "crm-proof",
    "audit",
)
DEFAULT_STATE = Path("/cursor/stores/self/eleads-valdosta-state.json")
DEFAULT_TICKLOG = Path("/cursor/stores/self/TICKLOG.md")
ELEADS_SESSION_NONE = "none-and-must-not-open-from-cloud"


class EleadsOpenRefused(RuntimeError):
    """This cloud host will not open Eleads."""


def open_eleads(*_args, **_kwargs) -> None:
    raise EleadsOpenRefused("Cloud host refuses to open Eleads.")


def rooftop_allowed(rooftop_id: str | None) -> bool:
    if rooftop_id is None:
        return False
    cleaned = rooftop_id.strip()
    if not cleaned or cleaned == FORBIDDEN_ROOFTOP or FORBIDDEN_ROOFTOP in cleaned:
        return False
    if "tko autogroup" in cleaned.casefold():
        return False
    return cleaned in ALLOWED_ROOFTOPS


def passes_ownership_screen(
    now: datetime,
    purchased_at: datetime | None,
    recent_inquiry: bool,
    model_year: int | None,
) -> bool:
    del model_year
    if recent_inquiry:
        return True
    if purchased_at is None:
        return False
    return (now - purchased_at) <= timedelta(days=OWNERSHIP_SCREEN_DAYS)


def sms_open(instant: datetime) -> bool:
    local = instant.astimezone(NY)
    minutes = local.hour * 60 + local.minute
    return 9 * 60 <= minutes < 19 * 60


_DAY_IN_CORRESPONDENCE = re.compile(
    r"\b(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|"
    r"mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun)\b|"
    r"\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\s+\d{1,2}\b",
    re.IGNORECASE,
)
# A bare "at 10" is a clock. "at 10,000" / "at 10 miles" are mileage, and "at 2.9" is a rate.
_CLOCK_TIME_IN_CORRESPONDENCE = re.compile(
    r"\b(?:[01]?\d|2[0-3]):[0-5]\d\b|"
    r"\b(?:1[0-2]|0?[1-9])(?::[0-5]\d)?\s*(?:a\.?m\.?|p\.?m\.?)\b|"
    r"\bat\s+(?:1[0-2]|0?[1-9])(?::[0-5]\d)?\b(?!,\d)(?!\.(?![0-5]\d\b)\d)(?!\s*miles?\b)",
    re.IGNORECASE,
)
_MERIDIEM = re.compile(r"(?:a\.?m\.?|p\.?m\.?)\b", re.IGNORECASE)


def _previous_word(text: str, index: int) -> str:
    i = index - 1
    while i >= 0 and text[i].isspace():
        i -= 1
    end = i
    while i >= 0 and text[i].isalpha():
        i -= 1
    if end < 0:
        return ""
    return text[i + 1 : end + 1]


def _is_look_at_vehicle_count(text: str, match: re.Match[str]) -> bool:
    value = match.group(0)
    if not value.casefold().startswith("at") or ":" in value:
        return False
    rest = text[match.end() :].lstrip()
    if _MERIDIEM.match(rest):
        return False
    word = _previous_word(text, match.start()).casefold()
    return word in {"look", "looks", "looked", "looking"}


def _has_clock_time(text: str) -> bool:
    return any(not _is_look_at_vehicle_count(text, match) for match in _CLOCK_TIME_IN_CORRESPONDENCE.finditer(text))


def appointment_set_allowed(correspondence: str | None) -> bool:
    if correspondence is None or not correspondence.strip():
        return False
    return _has_day(correspondence) and _has_clock_time(correspondence)


def _has_day(correspondence: str) -> bool:
    return _DAY_IN_CORRESPONDENCE.search(correspondence) is not None or _has_calendar_slash_date(correspondence)


def _has_calendar_slash_date(correspondence: str) -> bool:
    # 24/7 and 13/40 are not visit dates. A slash pair counts only as month/day.
    for match in re.finditer(r"\b(\d{1,2})/(\d{1,2})(?:/\d{2,4})?\b", correspondence):
        month = int(match.group(1))
        day = int(match.group(2))
        if 1 <= month <= 12 and 1 <= day <= 31:
            return True
    return False


def _worker_id(row: dict) -> str:
    return str(row.get("workerId") or "")


_LABEL_FIELDS = ("machineDisplayName", "displayName", "hostname", "machineId")


def _worker_label_blob(row: dict) -> str:
    return " ".join(str(row.get(key) or "") for key in _LABEL_FIELDS)


def _label_fields(row: dict) -> list[str]:
    values: list[str] = []
    for key in _LABEL_FIELDS:
        value = str(row.get(key) or "").strip()
        if value:
            values.append(value)
    return values


def _exact_machine_label(row: dict, machine: str) -> bool:
    want = machine.strip().casefold()
    if not want:
        return False
    return any(value.casefold() == want for value in _label_fields(row))


def _extended_machine_lookalike(row: dict, machine: str) -> bool:
    """A different PC whose name continues the receipt name with more letters or digits.

    GLENN-LAPTOP2 is not GLENN-LAPTOP. A hyphenated display suffix such as
    Alienware-18 is not this collision.
    """
    want = machine.strip().casefold()
    if not want:
        return False
    for value in _label_fields(row):
        text = value.casefold()
        start = 0
        while True:
            found = text.find(want, start)
            if found < 0:
                break
            after = found + len(want)
            before_ok = found == 0 or not text[found - 1].isalnum()
            if before_ok and after < len(text) and text[after].isalnum():
                return True
            start = found + 1
    return False


def _alienware_name(row: dict) -> bool:
    return "Alienware-18" in _worker_label_blob(row)


def _worker_host_blob(row: dict) -> str:
    return " ".join(
        str(row.get(key) or "")
        for key in ("displayName", "directory", "workspacePath", "machineDisplayName", "hostname")
    ).casefold()


def _has_windows_drive(blob: str) -> bool:
    import re

    if "\\\\" in blob:
        return True
    return re.search(r"(?:^|[\s\"'])[a-z]:[\\/]", blob) is not None


def _posix_root(blob: str, root: str) -> bool:
    start = 0
    while True:
        found = blob.find(root, start)
        if found < 0:
            return False
        after = found + len(root)
        boundary = after >= len(blob) or blob[after] in "/ \t"
        before = found == 0 or blob[found - 1].isspace()
        if boundary and before:
            return True
        start = found + 1


def worker_looks_like_linux_cloud(row: dict) -> bool:
    """True for a Linux, Mac, or other non-Windows host.

    A POSIX path with no Windows drive letter is not an enrolled Windows PC.
    """
    blob = _worker_host_blob(row)
    if any(marker in blob for marker in ("/home/", "/workspace", "/usr/", "linux", "ubuntu")):
        return True
    if _has_windows_drive(blob):
        return False
    if any(marker in blob for marker in ("darwin", "macos")):
        return True
    return any(
        _posix_root(blob, root)
        for root in ("/agent", "/users", "/root", "/private", "/opt", "/var", "/tmp", "/home", "/usr", "/workspace")
    )


def is_enrolled_windows_worker(row: dict | None) -> bool:
    if not isinstance(row, dict):
        return False
    worker_id = _worker_id(row)
    labels = _worker_label_blob(row)
    known = worker_id in KNOWN_WINDOWS_WORKER_IDS or "Alienware-18" in labels
    if known:
        return True
    if worker_directory_is_system32(row) or worker_looks_like_linux_cloud(row):
        return False
    return bool(worker_id)


def receipt_names_live_worker(receipt: dict | None) -> bool:
    if not isinstance(receipt, dict):
        return False
    # Titan Verify always writes Environment.MachineName and never workerId.
    # Cursor labels are often a display name, so machineName alone must not pin.
    return bool(str(receipt.get("workerId") or "").strip())


def worker_matches_receipt(row: dict | None, receipt: dict | None) -> bool:
    if not isinstance(row, dict) or not isinstance(receipt, dict):
        return False
    want_worker = str(receipt.get("workerId") or "").strip()
    want_machine = str(receipt.get("machineName") or "").strip().casefold()
    if not want_worker and not want_machine:
        return False
    worker_id = _worker_id(row)
    machine_id = str(row.get("machineId") or "")
    if want_worker and want_worker in {worker_id, machine_id}:
        return True
    # Exact field equality. A joined-label substring made GLENN-LAPTOP2 match GLENN-LAPTOP.
    if want_machine and _exact_machine_label(row, want_machine):
        return True
    return False


def windows_workers(snapshot: dict) -> list[dict]:
    workers = snapshot.get("workers") or []
    if not isinstance(workers, list):
        return []
    return [row for row in workers if is_enrolled_windows_worker(row)]


def live_windows_worker(snapshot: dict, receipt: dict | None = None) -> dict | None:
    rows = windows_workers(snapshot)
    if not rows:
        return None
    if isinstance(receipt, dict):
        for row in rows:
            if worker_matches_receipt(row, receipt):
                return row
        if receipt_names_live_worker(receipt):
            return None
        machine = str(receipt.get("machineName") or "").strip()
        # Exact matches already returned. A longer name such as GLENN-LAPTOP2 must
        # not fall through to Alienware or the first row and become v1.1-execute.
        if machine and any(_extended_machine_lookalike(row, machine) for row in rows):
            return None
    # A still-listed retired process must not hide the live Alienware worker.
    for row in rows:
        if _worker_id(row) == ALIENWARE_WORKER_ID:
            return row
    for row in rows:
        if _alienware_name(row) and _worker_id(row) not in RETIRED_ALIENWARE_WORKER_IDS:
            return row
    for row in rows:
        if _worker_id(row) in RETIRED_ALIENWARE_WORKER_IDS or _alienware_name(row):
            return row
    return rows[0]


def alienware_worker(snapshot: dict) -> dict | None:
    return live_windows_worker(snapshot)


def worker_is_online(snapshot: dict) -> bool:
    return live_windows_worker(snapshot) is not None


def worker_directory_is_system32(row: dict | None) -> bool:
    if not isinstance(row, dict):
        return False
    blob = " ".join(
        str(row.get(key) or "")
        for key in ("displayName", "directory", "workspacePath", "machineDisplayName")
    ).casefold()
    return "system32" in blob


def verify_receipt_ok(receipt: dict | None) -> bool:
    if not isinstance(receipt, dict):
        return False
    if receipt.get("loginClaim") and receipt.get("glennVerified") is not True:
        return False
    if receipt.get("glennVerified") is not True:
        return False
    if receipt.get("state") != "VerifiedIdle":
        return False
    if receipt.get("identity") != IDENTITY:
        return False
    host_id = receipt.get("hostId")
    if not isinstance(host_id, str) or not host_id.strip():
        return False
    return rooftop_allowed(receipt.get("rooftop") if isinstance(receipt.get("rooftop"), str) else None)


def load_json(path: Path | None) -> dict | None:
    if path is None or not path.is_file():
        return None
    return json.loads(path.read_text(encoding="utf-8"))


def specialist_results() -> list[dict]:
    return [
        {
            "specialist": name,
            "status": "not-run",
            "rooftop": "none",
            "items": [],
            "blocks": [],
            "evidence": [],
        }
        for name in SPECIALISTS
    ]


def build_state(snapshot: dict, receipt: dict | None, now: datetime) -> dict:
    candidates = windows_workers(snapshot)
    row = live_windows_worker(snapshot, receipt)
    online = row is not None
    seen_id = str(row.get("workerId") or ALIENWARE_WORKER_ID) if row else ALIENWARE_WORKER_ID
    machine_name = str((row or {}).get("machineDisplayName") or (row or {}).get("displayName") or "windows-pc")
    system32 = worker_directory_is_system32(row)
    named = receipt_names_live_worker(receipt)
    verified = (
        online
        and verify_receipt_ok(receipt)
        and not system32
        and (worker_matches_receipt(row, receipt) if named else True)
    )
    workers = snapshot.get("workers") or []
    worker_count = len(workers) if isinstance(workers, list) else 0
    extra_hosts = max(0, len(candidates) - 1)
    fleet_note = (
        f"One live Eleads session on {machine_name} ({seen_id}). "
        f"{extra_hosts} other enrolled PC(s) stay installed and do not send."
        if verified and extra_hosts
        else None
    )
    if verified:
        blockers: list[str] = []
        host = "windows-verified"
        mode = "v1.1-execute"
        session = "windows-cdp-9222-loopback"
    elif online and system32:
        blockers = [
            f"Windows worker {seen_id} is online in C:\\Windows\\system32. "
            "No agent will be placed there. Verify is not complete. "
            "Glenn must run CHECKIN.cmd from %LOCALAPPDATA%\\TitanChief\\app, "
            "sign in as Bordine, Glenn, run CHECKIN.cmd again, and leave Chrome open. "
            "This cloud host will not open Eleads."
        ]
        host = "cloud-linux"
        mode = "draft-blocked-local"
        session = ELEADS_SESSION_NONE
    elif online:
        blockers = [
            f"Windows worker {machine_name} ({seen_id}) is online. Verify is not complete. "
            "Glenn must double-click CHECKIN.cmd on that PC, sign in as Bordine, Glenn, "
            "double-click CHECKIN.cmd again, and leave Chrome open. "
            "Other enrolled PCs can stay installed. Verify one live session at a time. "
            "This cloud host will not open Eleads."
        ]
        host = "cloud-linux"
        mode = "draft-blocked-local"
        session = ELEADS_SESSION_NONE
    else:
        shown = "workers=[]" if worker_count == 0 else f"workers={worker_count}"
        blockers = [
            f"No enrolled Windows worker is online ({shown}). "
            f"Known Alienware-18 worker {ALIENWARE_WORKER_ID} is offline. "
            "Start Cursor worker on this PC or another Glenn PC with agent worker start --verbose "
            "and leave that window open. This cloud host will not open Eleads."
        ]
        host = "cloud-linux"
        mode = "draft-blocked-local"
        session = ELEADS_SESSION_NONE

    stamp = now.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    return {
        "cycleId": f"{'ready' if verified else 'blocked'}-{stamp}",
        "openedAtUtc": stamp,
        "checkedAtUtc": stamp,
        "host": host,
        "launcherHost": socket.gethostname(),
        "verify": verified,
        "glennVerified": verified,
        "mode": mode,
        "spawnedSpecialists": 0,
        "catalogSize": 51,
        "workOrder": None,
        "queue": [],
        "inspected": [],
        "drafts": [],
        "sends": [],
        "appointments": [],
        "crmProof": [],
        "blockers": blockers,
        "specialistResults": specialist_results(),
        "persistedBy": "core",
        "ownershipScreenDays": OWNERSHIP_SCREEN_DAYS,
        "eleadsSession": session,
        "workerId": seen_id,
        "liveWorkerId": seen_id if online else None,
        "onlineWorkerCount": len(candidates),
        "oneLiveSession": True,
        "fleetNote": fleet_note,
        "hostId": receipt.get("hostId") if isinstance(receipt, dict) else None,
        "workerOnline": online,
        "timerTick": None,
        "openedFromThisProcess": False,
    }


def same_blocker(previous: dict | None, state: dict) -> bool:
    if not previous:
        return False
    return previous.get("blockers") == state.get("blockers") and previous.get("verify") == state.get("verify")


def write_state(path: Path, state: dict, previous: dict | None) -> dict:
    if same_blocker(previous, state) and previous is not None:
        state = dict(state)
        state["cycleId"] = previous.get("cycleId", state["cycleId"])
        state["openedAtUtc"] = previous.get("openedAtUtc", state["openedAtUtc"])
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(state, indent=2) + "\n", encoding="utf-8")
    return state


def prepend_ticklog(path: Path, state: dict, previous: dict | None) -> None:
    if same_blocker(previous, state):
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    prior = path.read_text(encoding="utf-8") if path.is_file() else ""
    blocker = state["blockers"][0] if state["blockers"] else "Verified Windows session. No send from this cloud host."
    note = (
        f"## {state['checkedAtUtc']} launch-check\n"
        f"{blocker} No timer fired. This is not a numbered tick. "
        f"Eleads was not opened. sends=[].\n\n"
    )
    path.write_text(note + prior, encoding="utf-8")


def launch(
    workers_file: Path | None,
    verify_receipt: Path | None,
    state_file: Path,
    ticklog_file: Path,
    navigate: str | None,
    now: datetime | None = None,
) -> dict:
    if navigate:
        open_eleads(navigate)
    snapshot = load_json(workers_file) or {"workers": [], "source": "missing-snapshot-treated-as-offline"}
    receipt = load_json(verify_receipt)
    moment = now or datetime.now(timezone.utc)
    state = build_state(snapshot, receipt, moment)
    previous = load_json(state_file)
    state = write_state(state_file, state, previous)
    prepend_ticklog(ticklog_file, state, previous)
    return state


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Attach the Eleads COS loop without opening Eleads.")
    parser.add_argument("--workers-file", type=Path, default=None)
    parser.add_argument("--verify-receipt", type=Path, default=None)
    parser.add_argument("--state-file", type=Path, default=DEFAULT_STATE)
    parser.add_argument("--ticklog-file", type=Path, default=DEFAULT_TICKLOG)
    parser.add_argument("--navigate", default=None)
    args = parser.parse_args(argv)
    try:
        state = launch(
            args.workers_file,
            args.verify_receipt,
            args.state_file,
            args.ticklog_file,
            args.navigate,
        )
    except EleadsOpenRefused as exc:
        print(str(exc))
        return 2
    print(json.dumps({
        "mode": state["mode"],
        "verify": state["verify"],
        "workerOnline": state["workerOnline"],
        "eleadsSession": state["eleadsSession"],
    }, indent=2))
    return 0 if state["verify"] else 3


if __name__ == "__main__":
    raise SystemExit(main())
