#!/usr/bin/env python3
"""Focused launch guards for the Eleads COS loop."""

from __future__ import annotations

import json
import sys
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "scripts"))

import eleads_cos_cloud_launch as launch  # noqa: E402


def _cmd_line(script: str, startswith: str) -> str:
    matches = [line.strip() for line in script.splitlines() if line.strip().startswith(startswith)]
    if len(matches) != 1:
        raise AssertionError(matches)
    return matches[0]


def _cmd_k_command(start_line: str) -> str:
    """Child command after cmd.exe /K quote stripping (first and last quote removed)."""
    marker = " cmd /k "
    idx = start_line.lower().find(marker)
    if idx < 0:
        raise AssertionError(start_line)
    remainder = start_line[idx + len(marker):]
    if remainder.startswith('"') and remainder.endswith('"') and len(remainder) >= 2:
        return remainder[1:-1]
    return remainder


def _msvcrt_argv(command: str) -> list[str]:
    """Split a command the way the Microsoft C runtime splits argv.

    A backslash immediately before a quote escapes that quote. An odd number of
    backslashes leaves a literal quote inside the argument instead of ending it.
    """
    args: list[str] = []
    i = 0
    n = len(command)
    while i < n:
        while i < n and command[i] in " \t":
            i += 1
        if i >= n:
            break
        arg: list[str] = []
        in_quotes = False
        while i < n:
            ch = command[i]
            if ch == "\\":
                slashes = 0
                while i < n and command[i] == "\\":
                    slashes += 1
                    i += 1
                if i < n and command[i] == '"':
                    arg.append("\\" * (slashes // 2))
                    if slashes % 2 == 1:
                        arg.append('"')
                        i += 1
                    continue
                arg.append("\\" * slashes)
                continue
            if ch == '"':
                in_quotes = not in_quotes
                i += 1
                continue
            if ch in " \t" and not in_quotes:
                break
            arg.append(ch)
            i += 1
        args.append("".join(arg))
    return args


class LaunchGuardTests(unittest.TestCase):
    def test_rooftop_guard_rejects_6220(self) -> None:
        self.assertFalse(launch.rooftop_allowed("6220"))
        self.assertFalse(launch.rooftop_allowed("The TKO Autogroup (6220)"))
        self.assertFalse(launch.rooftop_allowed(""))
        self.assertFalse(launch.rooftop_allowed(None))
        self.assertTrue(launch.rooftop_allowed("28206"))
        self.assertTrue(launch.rooftop_allowed("28546"))

    def test_ownership_screen_is_180_days(self) -> None:
        now = datetime(2026, 10, 16, 12, 0, tzinfo=launch.NY)
        self.assertEqual(180, launch.OWNERSHIP_SCREEN_DAYS)
        self.assertTrue(launch.passes_ownership_screen(now, now - timedelta(days=180), False, None))
        self.assertFalse(launch.passes_ownership_screen(now, now - timedelta(days=181), False, None))
        self.assertTrue(launch.passes_ownership_screen(now, now - timedelta(days=400), True, 2014))
        self.assertFalse(launch.passes_ownership_screen(now, None, False, 2024))

    def test_sms_window_is_9_to_19_america_new_york(self) -> None:
        self.assertTrue(launch.sms_open(datetime(2026, 10, 16, 9, 0, tzinfo=launch.NY)))
        self.assertTrue(launch.sms_open(datetime(2026, 10, 16, 18, 59, tzinfo=launch.NY)))
        self.assertFalse(launch.sms_open(datetime(2026, 10, 16, 19, 0, tzinfo=launch.NY)))
        self.assertFalse(launch.sms_open(datetime(2026, 10, 16, 20, 0, tzinfo=launch.NY)))
        self.assertTrue(launch.sms_open(datetime(2026, 10, 16, 13, 0, tzinfo=timezone.utc)))
        self.assertFalse(launch.sms_open(datetime(2026, 10, 16, 23, 0, tzinfo=timezone.utc)))
        self.assertFalse(launch.sms_open(datetime(2026, 10, 17, 0, 0, tzinfo=timezone.utc)))
        self.assertEqual("America/New_York", launch.NY.key)

    def test_appointment_set_requires_day_and_time(self) -> None:
        self.assertFalse(launch.appointment_set_allowed("Maybe Saturday"))
        self.assertFalse(launch.appointment_set_allowed("Saturday"))
        self.assertFalse(launch.appointment_set_allowed("10:30 AM"))
        self.assertFalse(launch.appointment_set_allowed(""))
        self.assertFalse(launch.appointment_set_allowed(None))
        self.assertTrue(launch.appointment_set_allowed("Saturday at 10:30 AM"))
        self.assertTrue(launch.appointment_set_allowed("Wednesday at 2 pm"))
        self.assertFalse(launch.appointment_set_allowed("Can I look at 1 on Saturday?"))
        self.assertFalse(launch.appointment_set_allowed("Looking at 2 Titans on Friday"))
        self.assertFalse(launch.appointment_set_allowed("I looked at 3 cars Monday"))
        self.assertTrue(launch.appointment_set_allowed("I can look at 2 pm on Saturday"))
        self.assertTrue(launch.appointment_set_allowed("I'll look at 10:30 on Saturday"))
        self.assertTrue(launch.appointment_set_allowed("Saturday at 10"))
        self.assertTrue(launch.appointment_set_allowed("Saturday at 10, I'll be there"))
        self.assertFalse(launch.appointment_set_allowed("Saturday the trade is at 10,000 miles"))
        self.assertFalse(launch.appointment_set_allowed("Can we come Saturday? My trade is at 8,500 miles."))
        self.assertFalse(launch.appointment_set_allowed("I live at 10 miles out, so Saturday works."))
        self.assertFalse(launch.appointment_set_allowed("The Saturday special is priced at 2.9%"))
        self.assertFalse(launch.appointment_set_allowed("at 12,000 on Friday"))
        self.assertTrue(launch.appointment_set_allowed("See you 10/5 at 10am"))
        self.assertTrue(launch.appointment_set_allowed("Open 24/7, see you Saturday at 10am"))
        self.assertFalse(launch.appointment_set_allowed("We're available 24/7, call me at 3"))
        self.assertFalse(launch.appointment_set_allowed("Hours 13/40, call at 10"))

    def test_cloud_host_refuses_to_open_eleads(self) -> None:
        source = (ROOT / "scripts" / "eleads_cos_cloud_launch.py").read_text(encoding="utf-8")
        wrapper = (ROOT / "scripts" / "launch-eleads-cos-loop.sh").read_text(encoding="utf-8")
        for banned in ("urlopen", "webbrowser", "xdg-open", "curl ", "Titan.ChiefOfStaff.exe"):
            self.assertNotIn(banned, source)
            self.assertNotIn(banned, wrapper)
        with self.assertRaises(launch.EleadsOpenRefused):
            launch.open_eleads("https://www.eleadcrm.com/evo2/fresh/login.asp")
        code = launch.main([
            "--navigate",
            "https://www.eleadcrm.com/evo2/fresh/login.asp",
            "--state-file",
            "/tmp/eleads-must-not-write-state.json",
            "--ticklog-file",
            "/tmp/eleads-must-not-write-ticklog.md",
        ])
        self.assertEqual(2, code)
        self.assertFalse(Path("/tmp/eleads-must-not-write-state.json").exists())

    def test_offline_worker_records_blocked_without_a_numbered_tick(self) -> None:
        tmp = Path("/tmp/eleads-cos-launch-test")
        if tmp.exists():
            for child in tmp.iterdir():
                child.unlink()
        else:
            tmp.mkdir()
        workers = tmp / "workers.json"
        state_path = tmp / "state.json"
        ticklog = tmp / "TICKLOG.md"
        workers.write_text(json.dumps({"workers": [], "pools": []}), encoding="utf-8")
        code = launch.main([
            "--workers-file",
            str(workers),
            "--state-file",
            str(state_path),
            "--ticklog-file",
            str(ticklog),
        ])
        self.assertEqual(3, code)
        data = json.loads(state_path.read_text(encoding="utf-8"))
        self.assertFalse(data["verify"])
        self.assertFalse(data["glennVerified"])
        self.assertFalse(data["workerOnline"])
        self.assertEqual([], data["sends"])
        self.assertEqual([], data["queue"])
        self.assertEqual([], data["appointments"])
        self.assertEqual(180, data["ownershipScreenDays"])
        self.assertNotIn("ownershipScreenMonths", data)
        self.assertIsNone(data["timerTick"])
        self.assertEqual("none-and-must-not-open-from-cloud", data["eleadsSession"])
        self.assertEqual(0, data["spawnedSpecialists"])
        self.assertEqual(51, data["catalogSize"])
        self.assertEqual(7, len(data["specialistResults"]))
        self.assertTrue(all(row["status"] == "not-run" for row in data["specialistResults"]))
        self.assertIn("offline", data["blockers"][0])
        self.assertIn(launch.ALIENWARE_WORKER_ID, data["blockers"][0])
        text = ticklog.read_text(encoding="utf-8")
        self.assertIn("not a numbered tick", text)
        self.assertNotIn("tick 1", text.lower())
        again = launch.main([
            "--workers-file",
            str(workers),
            "--state-file",
            str(state_path),
            "--ticklog-file",
            str(ticklog),
        ])
        self.assertEqual(3, again)
        self.assertEqual(text, ticklog.read_text(encoding="utf-8"))
        self.assertEqual(data["cycleId"], json.loads(state_path.read_text(encoding="utf-8"))["cycleId"])

    def test_checkin_cmd_does_not_type_verify(self) -> None:
        checkin = (ROOT / "deploy/alienware-local-program/CHECKIN.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        install = (ROOT / "deploy/alienware-local-program/INSTALL.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        launch = (ROOT / "deploy/alienware-local-program/LAUNCH-COS-LIVE.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        for name, text in (("checkin", checkin), ("launch", launch)):
            del name
            for line in text.splitlines():
                stripped = line.strip().lower()
                self.assertNotEqual("verify", stripped)
                self.assertFalse(stripped.startswith("verify "))
        self.assertIn("checkin", checkin.lower())
        self.assertNotIn(".exe verify", checkin.lower())
        self.assertIn('titan.chiefofstaff.exe" install', install.lower())
        self.assertNotIn(".exe checkin", install.lower())
        self.assertNotIn(".exe tick", install.lower())
        self.assertNotIn(".exe verify", install.lower())
        self.assertIn("agent worker start --verbose", launch.lower())
        self.assertIn("not enrolled", launch.lower())
        self.assertNotIn("eleadcrm.com", launch.lower())
        self.assertNotIn("powershell.exe", launch.lower())
        self.assertNotIn("pwsh", launch.lower())
        self.assertNotIn("set-executionpolicy", launch.lower())
        self.assertIn("do not run", launch.lower())
        self.assertIn("system32", launch.lower())
        self.assertIn("host.json", launch.lower())

    def test_launch_cos_live_quotes_do_not_swallow_the_worker(self) -> None:
        """%~dp0 always ends in a backslash. A quote after that slash is escaped, so cd fails and agent never starts."""
        deploy = (ROOT / "deploy/alienware-local-program/LAUNCH-COS-LIVE.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        published = (ROOT / "dist/titan-chief-win-x64/LAUNCH-COS-LIVE.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        self.assertEqual(deploy, published)
        folder = r"C:\Users\Glenn Bordine\AppData\Local\TitanChief\app"
        for text in (deploy, published):
            self.assertNotIn('"%~dp0"', text)
            expanded = text.replace("%~dp0", folder + "\\")
            cd = _cmd_line(expanded, 'cd /d "')
            self.assertTrue(cd.startswith('cd /d "'))
            self.assertTrue(cd.endswith('"'))
            self.assertFalse(cd.endswith('\\"'))
            start = _cmd_line(expanded, 'start "')
            self.assertIn("/D ", start)
            self.assertNotIn(" && ", start)
            child = _cmd_k_command(start)
            self.assertEqual("agent worker start --verbose", child)

    def test_install_xcopy_destination_is_not_an_escaped_quote(self) -> None:
        """xcopy.exe uses the C runtime parser. A destination ending in backslash-quote
        is an escaped quote, so the copy target is invalid and INSTALL never enrolls."""
        deploy = (ROOT / "deploy/alienware-local-program/INSTALL.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        published = (ROOT / "dist/titan-chief-win-x64/INSTALL.cmd").read_bytes().replace(b"\r\n", b"\n").decode("ascii")
        self.assertEqual(deploy, published)
        app = r"C:\Users\Glenn Bordine\AppData\Local\TitanChief\app"
        src = r"C:\Users\Glenn Bordine\Desktop\titan-chief-win-x64"
        xcopy_lines = [line.strip() for line in deploy.splitlines() if line.strip().lower().startswith("xcopy ")]
        self.assertEqual(["xcopy /E /I /Y \"%SRC%\\*\" \"%APP%\""], xcopy_lines)
        expanded = xcopy_lines[0].replace("%SRC%", src).replace("%APP%", app)
        argv = _msvcrt_argv(expanded)
        self.assertEqual(["xcopy", "/E", "/I", "/Y", src + r"\*", app], argv)
        self.assertNotIn('"', argv[-1])

    def test_verify_receipt_matches_local_marker(self) -> None:
        self.assertTrue(launch.verify_receipt_ok({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "verifiedAt": "2026-10-16T12:00:00-04:00",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
        }))
        self.assertTrue(launch.verify_receipt_ok({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28546",
            "loginClaim": False,
            "hostId": "enrolled-host-b",
        }))
        self.assertFalse(launch.verify_receipt_ok({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
        }))
        self.assertFalse(launch.verify_receipt_ok({
            "glennVerified": False,
            "state": "AwaitingVerify",
            "identity": None,
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
        }))

    def test_live_worker_is_not_hidden_by_an_earlier_retired_row(self) -> None:
        retired = "2bd89263-dc03-4936-9b04-6bc709799f66"
        snapshot = {
            "workers": [
                {
                    "workerId": retired,
                    "displayName": "Alienware-18",
                    "machineDisplayName": "Alienware-18",
                },
                {
                    "workerId": launch.ALIENWARE_WORKER_ID,
                    "displayName": "Alienware-18",
                    "machineDisplayName": "Alienware-18",
                    "directory": r"C:\Users\Glenn\AppData\Local\TitanChief\app",
                },
            ]
        }
        receipt = {
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
        }
        state = launch.build_state(snapshot, receipt, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertEqual(launch.ALIENWARE_WORKER_ID, state["workerId"])
        self.assertTrue(state["workerOnline"])
        self.assertTrue(state["verify"])
        self.assertTrue(state["glennVerified"])
        self.assertEqual("v1.1-execute", state["mode"])
        self.assertEqual([], state["sends"])

    def test_live_system32_worker_stays_blocked_when_a_retired_row_looks_clean(self) -> None:
        snapshot = {
            "workers": [
                {
                    "workerId": "2bd89263-dc03-4936-9b04-6bc709799f66",
                    "displayName": "Alienware-18",
                    "directory": r"C:\Users\Glenn\safe",
                },
                {
                    "workerId": launch.ALIENWARE_WORKER_ID,
                    "machineDisplayName": "Alienware-18",
                    "directory": r"C:\Windows\system32",
                },
            ]
        }
        receipt = {
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
        }
        state = launch.build_state(snapshot, receipt, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertEqual(launch.ALIENWARE_WORKER_ID, state["workerId"])
        self.assertFalse(state["verify"])
        self.assertFalse(state["glennVerified"])
        self.assertEqual("draft-blocked-local", state["mode"])
        self.assertIn("system32", state["blockers"][0].casefold())
        self.assertEqual([], state["sends"])

    def test_retired_worker_still_counts_when_it_is_the_only_row(self) -> None:
        retired = "2bd89263-dc03-4936-9b04-6bc709799f66"
        snapshot = {
            "workers": [
                {
                    "workerId": retired,
                    "displayName": "Alienware-18",
                    "directory": r"C:\Windows\system32",
                }
            ]
        }
        self.assertEqual(retired, launch.alienware_worker(snapshot)["workerId"])
        state = launch.build_state(snapshot, None, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertTrue(state["workerOnline"])
        self.assertFalse(state["verify"])
        self.assertIn("system32", state["blockers"][0].casefold())

    def test_login_claim_is_not_verify(self) -> None:
        self.assertFalse(launch.verify_receipt_ok({
            "loginClaim": True,
            "loggedIn": True,
            "glennVerified": False,
            "state": "AwaitingVerify",
            "rooftop": "28206",
            "identity": "Bordine, Glenn",
        }))
        self.assertFalse(launch.verify_receipt_ok({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "rooftop": "6220",
            "identity": "Bordine, Glenn",
            "hostId": "enrolled-host-a",
        }))

    def test_second_windows_pc_can_be_the_live_session(self) -> None:
        tmp = Path("/tmp/eleads-cos-launch-laptop")
        tmp.mkdir(exist_ok=True)
        for child in tmp.iterdir():
            child.unlink()
        workers = tmp / "workers.json"
        receipt = tmp / "verify.json"
        state_path = tmp / "state.json"
        ticklog = tmp / "TICKLOG.md"
        workers.write_text(json.dumps({
            "workers": [{
                "workerId": "laptop-worker-1",
                "machineDisplayName": "GLENN-LAPTOP",
                "displayName": "office-pc",
            }]
        }), encoding="utf-8")
        receipt.write_text(json.dumps({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "laptop-host-id",
            "machineName": "GLENN-LAPTOP",
        }), encoding="utf-8")
        code = launch.main([
            "--workers-file", str(workers),
            "--verify-receipt", str(receipt),
            "--state-file", str(state_path),
            "--ticklog-file", str(ticklog),
        ])
        self.assertEqual(0, code)
        data = json.loads(state_path.read_text(encoding="utf-8"))
        self.assertTrue(data["verify"])
        self.assertEqual("windows-verified", data["host"])
        self.assertEqual("windows-cdp-9222-loopback", data["eleadsSession"])
        self.assertEqual("laptop-worker-1", data["liveWorkerId"])
        self.assertTrue(data["oneLiveSession"])
        self.assertEqual([], data["sends"])

    def test_one_live_session_when_two_pcs_are_online(self) -> None:
        snapshot = {
            "workers": [
                {"workerId": "laptop-worker-1", "machineDisplayName": "GLENN-LAPTOP"},
                {
                    "workerId": launch.ALIENWARE_WORKER_ID,
                    "machineDisplayName": "Alienware-18",
                },
            ]
        }
        preferred = launch.live_windows_worker(snapshot)
        self.assertEqual(launch.ALIENWARE_WORKER_ID, preferred["workerId"])
        receipt = {"hostId": "x", "machineName": "GLENN-LAPTOP", "workerId": "laptop-worker-1"}
        chosen = launch.live_windows_worker(snapshot, receipt)
        self.assertEqual("laptop-worker-1", chosen["workerId"])
        self.assertEqual(2, len(launch.windows_workers(snapshot)))
        missing = launch.live_windows_worker(
            {"workers": [snapshot["workers"][1]]},
            {"hostId": "laptop-host-id", "machineName": "GLENN-LAPTOP", "workerId": "laptop-worker-1"},
        )
        self.assertIsNone(missing)
        fallback = launch.live_windows_worker(
            {"workers": [snapshot["workers"][1]]},
            {"hostId": "alienware-host-id", "machineName": "DESKTOP-ALIENWARE"},
        )
        self.assertEqual(launch.ALIENWARE_WORKER_ID, fallback["workerId"])

    def test_verify_does_not_use_a_different_online_pc(self) -> None:
        tmp = Path("/tmp/eleads-cos-launch-named-host")
        tmp.mkdir(exist_ok=True)
        for child in tmp.iterdir():
            child.unlink()
        workers = tmp / "workers.json"
        receipt = tmp / "verify.json"
        state_path = tmp / "state.json"
        ticklog = tmp / "TICKLOG.md"
        workers.write_text(json.dumps({
            "workers": [{
                "workerId": launch.ALIENWARE_WORKER_ID,
                "machineDisplayName": "Alienware-18",
            }]
        }), encoding="utf-8")
        receipt.write_text(json.dumps({
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "laptop-host-id",
            "machineName": "GLENN-LAPTOP",
            "workerId": "laptop-worker-1",
        }), encoding="utf-8")
        code = launch.main([
            "--workers-file", str(workers),
            "--verify-receipt", str(receipt),
            "--state-file", str(state_path),
            "--ticklog-file", str(ticklog),
        ])
        self.assertEqual(3, code)
        data = json.loads(state_path.read_text(encoding="utf-8"))
        self.assertFalse(data["verify"])
        self.assertNotEqual("windows-verified", data["host"])
        self.assertNotEqual("v1.1-execute", data["mode"])

    def test_two_pcs_do_not_borrow_a_verify_receipt_from_another_machine(self) -> None:
        snapshot = {
            "workers": [
                {"workerId": "laptop-worker-1", "machineDisplayName": "Office"},
                {
                    "workerId": launch.ALIENWARE_WORKER_ID,
                    "machineDisplayName": "Alienware-18",
                },
            ]
        }
        receipt = {
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "laptop-host-id",
            "machineName": "GLENN-LAPTOP",
        }
        self.assertIsNone(launch.live_windows_worker(snapshot, receipt))
        state = launch.build_state(snapshot, receipt, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertFalse(state["verify"])
        self.assertFalse(state["glennVerified"])
        self.assertNotEqual("v1.1-execute", state["mode"])
        self.assertNotEqual("windows-verified", state["host"])
        self.assertIsNone(state["liveWorkerId"])
        self.assertIsNone(state["workerId"])
        self.assertTrue(state["workerOnline"])
        self.assertEqual(2, state["onlineWorkerCount"])
        self.assertIn("GLENN-LAPTOP", state["blockers"][0])
        self.assertIn("different PC", state["blockers"][0])
        self.assertEqual([], state["sends"])

        matched = {
            "workers": [
                {"workerId": "laptop-worker-1", "machineDisplayName": "GLENN-LAPTOP"},
                {
                    "workerId": launch.ALIENWARE_WORKER_ID,
                    "machineDisplayName": "Alienware-18",
                },
            ]
        }
        chosen = launch.live_windows_worker(matched, receipt)
        self.assertEqual("laptop-worker-1", chosen["workerId"])
        ready = launch.build_state(matched, receipt, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertTrue(ready["verify"])
        self.assertEqual("laptop-worker-1", ready["liveWorkerId"])
        self.assertEqual("v1.1-execute", ready["mode"])

    def test_windows_machine_name_still_uses_the_known_alienware_worker(self) -> None:
        snapshot = {
            "workers": [{
                "workerId": launch.ALIENWARE_WORKER_ID,
                "machineDisplayName": "Alienware-18",
                "displayName": "Alienware-18",
            }]
        }
        receipt = {
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
            "machineName": "DESKTOP-ALIENWARE",
        }
        chosen = launch.live_windows_worker(snapshot, receipt)
        self.assertEqual(launch.ALIENWARE_WORKER_ID, chosen["workerId"])
        state = launch.build_state(snapshot, receipt, datetime(2026, 10, 16, 16, 0, tzinfo=timezone.utc))
        self.assertTrue(state["workerOnline"])
        self.assertTrue(state["verify"])
        self.assertEqual("v1.1-execute", state["mode"])

    def test_posix_worker_does_not_inherit_a_windows_verify_receipt(self) -> None:
        receipt = {
            "glennVerified": True,
            "state": "VerifiedIdle",
            "identity": "Bordine, Glenn",
            "rooftop": "28206",
            "loginClaim": False,
            "hostId": "enrolled-host-a",
            "machineName": "DESKTOP-ALIENWARE",
        }
        moment = datetime(2026, 12, 18, 16, 0, tzinfo=timezone.utc)
        posix_rows = [
            {
                "workerId": "cloud-agent-1",
                "displayName": "cursor-cloud",
                "directory": "/agent/repos/Titan-autonomous-",
                "hostname": "cursor",
            },
            {
                "workerId": "mac-1",
                "displayName": "Glenn-MacBook",
                "directory": "/Users/glenn/Projects",
            },
            {
                "workerId": "opt-1",
                "displayName": "build-box",
                "directory": "/opt/cursor",
            },
            {
                "workerId": "mnt-1",
                "displayName": "build-box",
                "directory": "/mnt/repos/Titan",
                "hostname": "build-1",
            },
            {
                "workerId": "srv-1",
                "displayName": "lab",
                "directory": "/srv/titan",
                "hostname": "lab",
            },
            {
                "workerId": "data-1",
                "displayName": "data",
                "workspacePath": "/data/work",
                "hostname": "node",
            },
        ]
        for row in posix_rows:
            self.assertFalse(launch.is_enrolled_windows_worker(row))
            state = launch.build_state({"workers": [row]}, receipt, moment)
            self.assertFalse(state["workerOnline"])
            self.assertFalse(state["verify"])
            self.assertNotEqual("v1.1-execute", state["mode"])
            self.assertEqual([], state["sends"])

        windows = {
            "workerId": "laptop-worker-1",
            "machineDisplayName": "GLENN-LAPTOP",
            "directory": "C:/Users/Glenn/AppData/Local/TitanChief/app",
        }
        self.assertTrue(launch.is_enrolled_windows_worker(windows))
        windows_linux_folder = {
            "workerId": "laptop-worker-2",
            "machineDisplayName": "GLENN-LAPTOP",
            "directory": r"C:\Users\Glenn\linux-backup",
        }
        self.assertTrue(launch.is_enrolled_windows_worker(windows_linux_folder))
        mixed = launch.build_state(
            {"workers": [posix_rows[0], windows]},
            {
                **receipt,
                "machineName": "GLENN-LAPTOP",
            },
            moment,
        )
        self.assertEqual("laptop-worker-1", mixed["liveWorkerId"])
        self.assertTrue(mixed["verify"])
        self.assertEqual("v1.1-execute", mixed["mode"])
        self.assertEqual(1, mixed["onlineWorkerCount"])


if __name__ == "__main__":
    unittest.main()
