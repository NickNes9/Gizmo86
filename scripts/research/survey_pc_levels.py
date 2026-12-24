"""Survey PC Pitfall default arrivals using Gizmo86's existing Map request."""

import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import re
import struct
import time
import uuid


ROOT = Path(__file__).resolve().parents[2]
ATLAS = ROOT / "docs/data/pc-entrance-exit-atlas.json"
RELEASE = ROOT / "artifacts/releases/Gizmo86-v1.0.2-rc.16-win-x64/Desktop"
EXE = "PITFALL The Lost Expedition.exe"
SUPPORTED = {
    "1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f",
    "0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7",
}
FILETIME_EPOCH = 116444736000000000
PLAYER_TYPES = {0x87D300, 0x891358, 0x8916D8, 0x891A78}


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def game_pid(game):
    try:
        with (game / "gizmo86-d3d9.log").open("rb") as log:
            header = log.read(256)
        found = re.search(rb"^pid=(\d+) tick=\d+ configured=1", header, re.MULTILINE)
        return int(found[1]) if found else None
    except OSError:
        return None


class GameReader:
    def __init__(self, pid, executable):
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
        kernel.OpenProcess.restype = wintypes.HANDLE
        kernel.ReadProcessMemory.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p,
                                             ctypes.c_size_t, ctypes.POINTER(ctypes.c_size_t)]
        kernel.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
        kernel.CloseHandle.argtypes = [wintypes.HANDLE]
        kernel.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD,
                                                     wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)]
        self.kernel = kernel
        self.handle = kernel.OpenProcess(0x410, False, pid)
        if not self.handle:
            raise ctypes.WinError(ctypes.get_last_error())
        image = ctypes.create_unicode_buffer(32768)
        size = wintypes.DWORD(len(image))
        if (not kernel.QueryFullProcessImageNameW(self.handle, 0, image, ctypes.byref(size)) or
                os.path.normcase(image.value) != os.path.normcase(str(executable))):
            self.close()
            raise OSError("The process in the helper log is no longer the selected Pitfall executable.")
        times = [wintypes.FILETIME() for _ in range(4)]
        if not kernel.GetProcessTimes(self.handle, *(ctypes.byref(value) for value in times)):
            kernel.CloseHandle(self.handle)
            raise ctypes.WinError(ctypes.get_last_error())
        self.creation = (times[0].dwHighDateTime << 32) | times[0].dwLowDateTime

    def close(self):
        self.kernel.CloseHandle(self.handle)

    def read(self, address, layout):
        size = struct.calcsize(layout)
        data = ctypes.create_string_buffer(size)
        received = ctypes.c_size_t()
        if not self.kernel.ReadProcessMemory(self.handle, address, data, size, ctypes.byref(received)) or received.value != size:
            return None
        return struct.unpack(layout, data.raw)

    def state(self):
        if self.read(0x91062C, "<II") != (0x2C, 0x2C):
            return None
        if self.read(0x917084, "<B") != (0,) or self.read(0x9170C8, "<B") != (0,):
            return None
        actor_slot = self.read(0x917034, "<I")
        if not actor_slot or not actor_slot[0]:
            return None
        actor = actor_slot[0]
        actor_header = self.read(actor, "<IIII")
        if not actor_header or actor_header[0] not in PLAYER_TYPES or not actor_header[3]:
            return None
        world = self.read(actor_header[3], "<IIII")
        position = self.read(actor + 0x320, "<ffff")
        owner = self.read(0x917088, "<I")
        if (not world or world[0] != 0x8A5D08 or not world[3] or owner != (world[3],) or
                not position or not all(math.isfinite(value) for value in position) or
                self.read(0x917034, "<I") != actor_slot or self.read(0x91062C, "<II") != (0x2C, 0x2C)):
            return None
        return world[3], position[:3]


def stable_state(reader, deadline, destination=None, allow_zero=False, allow_redirect=False):
    first_seen = None
    level = None
    while time.monotonic() < deadline:
        sample = reader.state()
        now = time.monotonic()
        if sample and (destination is None or sample[0] == destination or allow_redirect) and (allow_zero or any(sample[1])):
            if level != sample[0] or first_seen is None:
                level, first_seen = sample[0], now
            elif now - first_seen >= 1.5:
                return sample
        else:
            first_seen = level = None
        time.sleep(0.1)
    return None


def write_report(path, rows):
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + "." + uuid.uuid4().hex + ".tmp")
    try:
        temporary.write_text(json.dumps(rows, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def make_report():
    data = json.loads(ATLAS.read_text(encoding="utf-8"))
    names = {row["id"]: row["name"] for row in data["levels"]}
    return {
        "format": "gizmo86-pc-default-arrival-survey",
        "build": RELEASE.parent.name,
        "createdUtc": utc_now(),
        "levels": [
            {"id": row["id"], "name": row["name"], "crc": row["archiveCrc"],
             "default": row["defaultLoad"],
             "incomingLeads": sorted({names[edge["from"]] for edge in data["routes"] if edge["to"] == row["id"]}),
             "outgoingLeads": sorted({names[edge["to"]] for edge in data["routes"] if edge["from"] == row["id"]}),
             "mapLinks": sorted({edge["label"] for edge in row["unorientedLinks"] if edge["label"]}),
             "otherEntranceCandidates": [
                 {"from": names[edge["from"]], "name": edge["label"], "selector": edge["selectorCandidate"]}
                 for edge in data["specialEntranceCandidates"] if edge["to"] == row["id"]
             ], "status": "pending"}
            for row in data["levels"]
        ],
    }


def write_summary(path, report):
    def cell(text):
        return str(text).replace("|", "\\|").replace("\r", " ").replace("\n", " ")

    lines = [
        "# PC default arrival survey", "",
        "This records forced default arrivals. Incoming and outgoing names come from the PC entrance atlas. "
        "They are route leads unless separately confirmed in gameplay.", "",
        "| Level | Default selector | Result | Incoming leads | Outgoing leads |",
        "| --- | --- | --- | --- | --- |",
    ]
    for row in sorted(report["levels"], key=lambda item: item["name"].casefold()):
        position = row.get("arrivalXYZ")
        outcome = row["status"]
        if position and any(position):
            outcome += " at " + ", ".join(f"{value:.2f}" for value in position)
        elif outcome == "arrived":
            outcome = "Level ID observed, spawn XYZ unresolved"
        elif outcome == "continued":
            outcome = f"Continued to {row['continuedTo']}"
        lines.append("| " + " | ".join(map(cell, (
            f"{row['name']} ({row['id']})", row["default"]["selector"], outcome,
            ", ".join(row["incomingLeads"]) or "â€”", ", ".join(row["outgoingLeads"]) or "â€”",
        ))) + " |")
    traces = report.get("gameTransitions", [])
    if traces:
        lines.extend(["", "## Game-triggered transitions", "",
                      "| From | To | Selector |", "| --- | --- | --- |"])
        names = {row["crc"]: row["name"] for row in report["levels"]}
        for edge in traces:
            source, target = edge["from"], edge["to"]
            selector = edge["selector"] or "Unknown"
            lines.append("| " + " | ".join(map(cell, (names.get(source, source), names.get(target, target), selector))) + " |")
    path.with_suffix(".md").write_text("\n".join(lines) + "\n", encoding="utf-8")


def capture_game_transitions(path, report):
    try:
        rows = path.read_text(encoding="utf-8", errors="replace").splitlines()
    except OSError:
        return
    load = re.compile(r"^PC level load enqueue: .*?caller=([0-9A-F]{8}) .*?source=([0-9A-F]{8}) "
                      r"destination=([0-9A-F]{8}) .*?selector=(?:unavailable/)?([0-9A-F]{8})")
    consumed = re.compile(r"^PC level arrival candidate: .*?source=([0-9A-F]{8}) "
                          r"destination=([0-9A-F]{8}) selector=([0-9A-F]{8}|unavailable)$")
    pending = None
    traces = report.setdefault("gameTransitions", [])
    for line in rows:
        if match := load.match(line):
            pending = (match[2], match[3], match[4] if "selector=unavailable/" not in line else None)
        elif line.startswith("PC manual level request queued:"):
            pending = None
        elif match := consumed.match(line):
            observed = (match[1], match[2], match[3] if match[3] != "unavailable" else None)
            if pending == observed:
                source, target, selector = observed
                edge = {"from": f"0x{source}", "to": f"0x{target}", "selector": f"0x{selector}" if selector else None}
                if edge not in traces:
                    traces.append(edge)
            pending = None


def run(args):
    report = json.loads(args.report.read_text(encoding="utf-8")) if args.report.exists() else make_report()
    retry = set(args.retry)
    unknown = retry - {row["id"] for row in report["levels"]}
    if unknown:
        raise SystemExit(f"Unknown level ID: {', '.join(sorted(unknown))}")
    write_report(args.report, report)
    if args.plan_only:
        print(f"Prepared {len(report['levels'])} locations in {args.report}", flush=True)
        return

    game = args.game.resolve()
    if hashlib.sha256((game / EXE).read_bytes()).hexdigest() not in SUPPORTED:
        raise SystemExit("The executable does not match the supported PC build.")
    expected = (RELEASE / "gizmo86-d3d9-shim.dll").read_bytes()
    print("Waiting for gameplay with the current survey helper...", flush=True)
    deadline = time.monotonic() + args.wait
    reader = None
    try:
        while time.monotonic() < deadline:
            installed = game / "d3d9.dll"
            if installed.exists() and installed.read_bytes() == expected and (pid := game_pid(game)):
                try:
                    reader = GameReader(pid, game / EXE)
                except OSError:
                    reader = None
                if reader is not None:
                    state = stable_state(reader, min(deadline, time.monotonic() + 3), allow_zero=True)
                    if state:
                        break
                    reader.close()
                    reader = None
            time.sleep(1)
        if reader is None:
            raise SystemExit("No active gameplay with the current helper was detected. The survey plan is saved.")

        # A prior pass can time out during an intro and still reach gameplay.
        # Reconcile only if the current helper log records that exact request.
        active_crc, active_xyz = state
        log = (game / "gizmo86-d3d9.log").read_text(encoding="utf-8", errors="replace")
        for row in report["levels"]:
            if row["status"] not in ("requested", "unconfirmed") or int(row["crc"], 16) != active_crc:
                continue
            source = row.get("fromCrc")
            if not source:
                continue
            evidence = (f"source={source[2:]} destination={row['crc'][2:]} "
                        f"selector={row['default']['selector'][2:]}")
            if f"PC manual level request queued: {evidence}" in log:
                row.update(status="arrived", arrivalXYZ=active_xyz if any(active_xyz) else None, arrivedUtc=utc_now(),
                           note="Playable world observed after resuming the survey.")
                write_report(args.report, report)
                print(f"Recovered late arrival in {row['name']}", flush=True)

        # Put identified default selectors first, then try isolated/developer maps.
        initial = state[0]
        def priority(row):
            marker = row["name"].lower()
            if row["default"]["basis"] != "community-previous-area":
                return 2
            if (re.fullmatch(r"o\d+", row["id"]) is not None or
                    any(term in marker for term in ("(spirit)", "cutscene", "credits", "minigame"))):
                return 1
            return 0
        order = sorted(report["levels"], key=lambda row: (
            priority(row), int(row["crc"], 16) == initial))
        for row in order:
            if row["status"] != "pending" and not (row["id"] in retry and row["status"] == "unconfirmed"):
                continue
            destination = int(row["crc"], 16)
            selector = int(row["default"]["selector"], 16)
            source, position = state
            if source == destination:
                row["startingPosition"] = position
                write_report(args.report, report)
                continue
            request = game / f"gizmo86-live-level-{pid}.request"
            temporary = game / f"{request.name}.{uuid.uuid4().hex}.tmp"
            expiry = FILETIME_EPOCH + (time.time_ns() // 100) + 60_000_000
            print(f"Trying {row['name']} ({row['id']}) via 0x{selector:08X}", flush=True)
            published = False
            try:
                with temporary.open("xb") as output:
                    output.write(struct.pack("<QQIIII", reader.creation, expiry, source, destination, selector, 2))
                os.rename(temporary, request)
                published = True
                if row["status"] == "unconfirmed":
                    fields = ("status", "fromCrc", "requestedUtc", "lastLevelCrc", "note")
                    row.setdefault("previousAttempts", []).append({key: row[key] for key in fields if key in row})
                    row.pop("lastLevelCrc", None)
                row.update(status="requested", fromCrc=f"0x{source:08X}", requestedUtc=utc_now())
                write_report(args.report, report)
                arrival = stable_state(reader, time.monotonic() + args.timeout, destination,
                                       allow_zero=selector == 0 or re.fullmatch(r"o\d+", row["id"]) is not None)
                if arrival is None and reader.read(0x917088, "<I") == (destination,):
                    print(f"{row['name']} is loading or in an intro. Waiting for gameplay...", flush=True)
                    arrival = stable_state(reader, time.monotonic() + args.intro_grace, destination,
                                           allow_zero=True, allow_redirect=True)
            finally:
                temporary.unlink(missing_ok=True)
                if published:
                    request.unlink(missing_ok=True)

            if arrival is None:
                state = stable_state(reader, time.monotonic() + 3, allow_zero=True)
                if state and state[0] == destination:
                    row.update(status="arrived", arrivalXYZ=state[1] if any(state[1]) else None,
                               arrivedUtc=utc_now(), note="Level became active after the position wait.")
                else:
                    row.update(status="unconfirmed", lastLevelCrc=f"0x{state[0]:08X}" if state else None)
            elif arrival[0] == destination:
                state = arrival
                row.update(status="arrived", arrivalXYZ=arrival[1] if any(arrival[1]) else None, arrivedUtc=utc_now())
            else:
                state = arrival
                target_crc = f"0x{state[0]:08X}"
                label = next((entry["name"] for entry in report["levels"] if entry["crc"] == target_crc), target_crc)
                row.update(status="continued", continuedTo=label, lastLevelCrc=target_crc)
            capture_game_transitions(game / "gizmo86-d3d9.log", report)
            write_report(args.report, report)
            if state is None:
                print(f"Stopped at {row['name']}. No stable world is available for the next request.", flush=True)
                return
            time.sleep(0.5)
            if (latest := reader.state()) and latest[0] == state[0]:
                state = latest
        pending = [row["id"] for row in report["levels"] if row["status"] == "pending"]
        print(f"Survey pass saved in {args.report}. Pending: {', '.join(pending) or 'none'}.", flush=True)
    finally:
        if reader is not None:
            reader.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--report", type=Path, default=ROOT / "artifacts/research/pc-default-arrival-survey.json")
    parser.add_argument("--wait", type=float, default=120)
    parser.add_argument("--timeout", type=float, default=15)
    parser.add_argument("--intro-grace", type=float, default=60)
    parser.add_argument("--retry", action="append", default=[], metavar="LEVEL_ID")
    parser.add_argument("--plan-only", action="store_true")
    options = parser.parse_args()
    try:
        run(options)
    finally:
        if options.report.exists():
            report = json.loads(options.report.read_text(encoding="utf-8"))
            if not options.plan_only:
                capture_game_transitions(options.game / "gizmo86-d3d9.log", report)
                write_report(options.report, report)
            write_summary(options.report, report)
