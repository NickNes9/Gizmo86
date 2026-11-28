"""Cross-reference PC level links, script calls, and serialized resource IDs."""

import argparse
from collections import Counter, defaultdict
import hashlib
import json
import mmap
from pathlib import Path
import re
import struct


ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "docs" / "data"
LOOKUP = ROOT / "artifacts/research/game-asset-lookup-20261119/asset-function-lookup.json"
CALL = re.compile(
    r"^\d+\s+@(0x[0-9A-F]+)\s+call "
    r"(LoadLevel|StartLevel|MoveHarryToStartInstance|MoveHarryToLastStartInstance|GetMarkerPos)\("
)
STACK = re.compile(r"^  \[(\d+)\] ESDResource\s+(0x[0-9A-F]{8})$")
INPUT = re.compile(r"static inputs: arg1 \(resource\) = (0x[0-9A-F]{8})")
OBSERVED = (
    ("a04", "a50", "RC9 natural transition"),
    ("a50", "a04", "RC9 natural transition"),
    ("a04", "a202", "RC9 natural transition and RC12 manual request"),
)
OBSERVED_PAIRS = {(source, destination) for source, destination, _ in OBSERVED}
SPECIAL_ARRIVALS = (
    ("a55", "b03", "Ice wall", "a55-exit_b03", "0x83A6748F"),
    ("b03", "a55", "Cave", "b03-exit a05", "0x402D3708"),
    ("a55", "b03", "Cave variant", "a55_a57bexit", "0x1AAF2535"),
)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def arc_entries(blob):
    table, = struct.unpack_from("<I", blob)
    count, = struct.unpack_from("<I", blob, table)
    cursor = table + 4
    entries = {}
    for _ in range(count):
        crc, offset, size = struct.unpack_from("<III", blob, cursor)
        end = blob.find(b"\0", cursor + 12)
        if end < 0:
            raise ValueError("Unterminated ARC entry name")
        name = blob[cursor + 12:end].decode("ascii")
        if not 4 <= offset <= offset + size <= table or name.lower() in entries:
            raise ValueError(f"Invalid PC ARC entry {name!r}")
        entries[name.lower()] = (crc, offset, size)
        cursor = end + 9
    return entries


def crc_text(value):
    return f"0x{value:08X}"


def occurrences(blob, crc):
    needle = struct.pack("<I", int(crc, 16))
    offset = blob.find(needle)
    while offset >= 0:
        yield offset
        offset = blob.find(needle, offset + 1)


def read_scripts(lookup):
    for script in lookup["scripts"]:
        lines = script["disassembly"].splitlines()
        instructions = [line for line in lines if re.match(r"^\d+\s+@0x", line)]
        stack = {int(match[1]): match[2] for line in lines if (match := STACK.match(line))}
        stack_count = next((int(match[1]) for line in lines
                            if (match := re.match(r"Initial stack \((\d+)\):", line))), 0)
        calls = []
        for line in instructions:
            match = CALL.match(line)
            if match:
                operand = INPUT.search(line)
                calls.append({"offset": match[1], "function": match[2], "operand": operand[1] if operand else None})
        if not calls:
            continue
        selector = None
        # Recognize one specific entry sequence. The two copies select the
        # initial top resource and the global respectively before assignment.
        if len(instructions) >= 4 and "072D6283 000174C4" in instructions[0] and all(
            "copy stack[2]" in line for line in instructions[1:3]
        ) and "call =(resource, resource)" in instructions[3]:
            selector = stack.get(stack_count - 1)
        yield script, stack, calls, selector


def audit(game_data):
    world_path = DATA / "pc-randomizer-world-model.json"
    world = read_json(world_path)
    lookup = read_json(LOOKUP)
    level_path = game_data / "levels.arc"
    blob = level_path.read_bytes()
    entries = arc_entries(blob)
    script_sha = hashlib.sha256((game_data / "scripts.arc").read_bytes()).hexdigest()
    if script_sha != next(entry["sha256"] for entry in lookup["archives"] if entry["name"] == "scripts.arc"):
        raise ValueError("The installed scripts.arc differs from the indexed archive")
    quick_data = (game_data / "quickdat.arc").read_bytes()
    _, map_offset, map_size = arc_entries(quick_data)["bookmapconnections"]
    map_payload = quick_data[map_offset:map_offset + map_size]
    with (game_data / "datasets.arc").open("rb") as stream:
        with mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as datasets:
            dataset_entries = arc_entries(datasets)
    levels = {}
    for entry in sorted(world["levels"], key=lambda row: row["archiveOrder"]):
        key = entry["levelId"].lower()
        crc, offset, size = entries[key]
        if (offset, size) != (entry["archiveOffset"], entry["archiveSizeBytes"]):
            raise ValueError(f"Archive identity mismatch for {key}")
        default = entry["communityDefaultEntrance"]
        levels[key] = {
            "id": key, "name": entry["pcDisplayName"] or entry["communitySourceName"] or key,
            "archiveCrc": crc_text(crc), "classification": entry["inventoryClassification"],
            "communityDefaultEntrance": default,
            "defaultLoad": {
                "selector": default["currentLevelCrc"] if default else "0x00000000",
                "basis": "community-previous-area" if default else "engine-fallback-candidate",
                "levelScriptStartMarkers": [],
            },
            "datasetArchiveCrc": crc_text(dataset_entries[key][0]) if key in dataset_entries else None,
            "arrivalCalls": [], "outgoingCalls": [], "unorientedLinks": [],
        }
    if set(entries) != set(levels):
        raise ValueError("Level inventory does not cover the archive")
    by_crc = {level["archiveCrc"]: key for key, level in levels.items()}
    payloads = {key: blob[offset:offset + size] for key, (_, offset, size) in entries.items()}
    all_routes = {}

    def route(source, destination):
        key = (source, destination)
        if key not in all_routes:
            all_routes[key] = {"from": source, "to": destination, "evidence": []}
        return all_routes[key]

    for assertion in world["routeAssertions"]:
        source, destination = assertion["fromLevelId"], assertion["toLevelId"]
        if assertion["sourceCollection"] == "installed-pc-map-pairs":
            raw = assertion["sourceRecord"]
            offset = int(raw["record_byte_offset"])
            label = raw["raw_label"].encode("ascii") + b"\0"
            if map_payload[offset:offset + len(label)] != label:
                raise ValueError(f"PC map label mismatch for {assertion['recordId']}")
        if assertion["directionality"] == "directed" and source in levels and destination in levels:
            route(source, destination)["evidence"].append({
                "kind": assertion["sourceCollection"], "record": assertion["recordId"],
                "requirements": assertion["sourceRequirements"],
            })
        else:
            for key, side in ((source, "to"), (destination, "from")):
                if key in levels:
                    levels[key]["unorientedLinks"].append({
                        "otherLevel": assertion[side + "LevelId"], "label": assertion[side + "EndpointName"],
                        "direction": assertion["directionality"], "record": assertion["recordId"],
                        "kind": assertion["sourceCollection"],
                    })
    for source, destination, evidence in OBSERVED:
        route(source, destination)["evidence"].append({
            "kind": "pc-observed", "observation": evidence, "selector": levels[source]["archiveCrc"], "option": 1,
        })

    order = sorted(levels, key=len, reverse=True)
    scripts = []
    for script, stack, calls, selector in read_scripts(lookup):
        if all(call["function"] == "GetMarkerPos" for call in calls):
            continue
        name = script["name"].lower()
        key_by_name = next((key for key in order if name == key or
                            name.startswith((key + "-", key + "_", key + " "))), None)
        script_crc = crc_text(script["storedCrc"])
        references = {key: offsets for key, payload in payloads.items()
                      if (offsets := list(occurrences(payload, script_crc)))}
        # A bare binary match is evidence to inspect, not a decoded trigger.
        source = key_by_name or (next(iter(references)) if len(references) == 1 else None)
        source_basis = ("level-name-and-raw-reference" if key_by_name in references
                        else "script-name" if key_by_name
                        else "unique-raw-reference" if source else "unknown")
        literals = sorted({key for value in stack.values() if (key := by_crc.get(value)) and key != source})
        record = {
            "script": script["name"], "crc": script_crc, "sourceCandidate": source, "sourceBasis": source_basis,
            "levelPayloadReferences": references, "catalogLevelLiterals": literals, "entrySelectorPattern": selector,
            "calls": calls,
        }
        scripts.append(record)
        for call in calls:
            target = by_crc.get(call["operand"])
            if call["function"] in ("LoadLevel", "StartLevel"):
                observed = [key for key in literals if (source, key) in OBSERVED_PAIRS]
                # The earlier VM walker sometimes reports an outbound walk marker
                # as a load operand. Keep literals and oriented alternatives for review.
                call["catalogOperand"] = target
                call["corroboratedLiteralCandidates"] = [
                    key for key in literals if (source, key) in all_routes
                ]
                if source:
                    levels[source]["outgoingCalls"].append({"script": script_crc, "offset": call["offset"]})
                if source and target and source != target:
                    route(source, target)["evidence"].append({
                        "kind": "pc-script-operand", "script": script_crc, "offset": call["offset"],
                        "sourceBasis": source_basis, "selectorCandidate": selector,
                    })
                elif source and not target and len(literals) == 1 and observed == literals:
                    route(source, literals[0])["evidence"].append({
                        "kind": "pc-script-literal-corroborated-by-observed-edge",
                        "script": script_crc, "offset": call["offset"], "selectorCandidate": selector,
                    })
            elif source and call["function"] != "GetMarkerPos":
                call["markerInSourcePayload"] = list(occurrences(payloads[source], call["operand"])) if call["operand"] else []
                levels[source]["arrivalCalls"].append({"script": script_crc, "offset": call["offset"]})
                if name == source and call["markerInSourcePayload"] and call["function"] == "MoveHarryToStartInstance":
                    markers = levels[source]["defaultLoad"]["levelScriptStartMarkers"]
                    if call["operand"] not in markers:
                        markers.append(call["operand"])

    by_script = {row["script"].lower(): row for row in scripts}
    special = []
    for source, destination, label, script_name, selector in SPECIAL_ARRIVALS:
        script = by_script[script_name.lower()]
        special.append({
            "from": source, "to": destination, "label": label, "script": script["crc"],
            "scriptName": script_name, "selectorCandidate": selector,
            "sourcePayloadOffsets": list(occurrences(payloads[source], selector)),
            "destinationPayloadOffsets": list(occurrences(payloads[destination], selector)),
            "provenance": "docs/PC-SWITCH-LEVEL.md, PC scripts and archived community transition research",
        })
    return {
        "format": "gizmo86-pc-entrance-exit-atlas", "schemaVersion": 1,
        "levelsArcSha256": hashlib.sha256(blob).hexdigest(),
        "scriptsArcSha256": script_sha,
        "quickdatArcSha256": hashlib.sha256(quick_data).hexdigest(),
        "lookupSha256": hashlib.sha256(LOOKUP.read_bytes()).hexdigest(),
        "worldSha256": hashlib.sha256(world_path.read_bytes()).hexdigest(),
        "levels": list(levels.values()), "routes": list(all_routes.values()),
        "specialEntranceCandidates": special, "scripts": scripts,
    }


def write_report(atlas):
    levels = {row["id"]: row for row in atlas["levels"]}
    inbound, outbound = defaultdict(list), defaultdict(list)
    for route in atlas["routes"]:
        label = ("live" if any(e["kind"] == "pc-observed" for e in route["evidence"])
                 else "script" if any(e["kind"] == "pc-script-operand" for e in route["evidence"])
                 else "lead")
        source, destination = route["from"], route["to"]
        inbound[destination].append(f"{levels[source]['name']} ({label})")
        outbound[source].append(f"{levels[destination]['name']} ({label})")
    counts = Counter(call["function"] for script in atlas["scripts"] for call in script["calls"])
    load_matches = sum(bool(call.get("catalogOperand")) for script in atlas["scripts"]
                       for call in script["calls"] if call["function"] == "LoadLevel")
    default_count = sum(row["defaultLoad"]["basis"] == "community-previous-area" for row in levels.values())
    isolated = [key for key, row in levels.items()
                if not inbound[key] and not outbound[key] and not row["unorientedLinks"]]
    lines = [
        "# PC level entrances and exits", "",
        f"Audited all {len(levels)} entries in the installed PC `levels.arc`, including developer maps, cutscenes and isolated areas.",
        f"The script sweep records {counts['LoadLevel']} LoadLevel calls, {counts['StartLevel']} StartLevel calls and "
        f"{counts['MoveHarryToStartInstance'] + counts['MoveHarryToLastStartInstance']} calls that move Harry to a start instance.",
        f"There are {len(atlas['routes'])} directed pairs across the evidence sources and {len(isolated)} levels with no linked neighbor in those sources.",
        f"{load_matches} LoadLevel operands match the level catalog. The other {counts['LoadLevel'] - load_matches} remain in the atlas for review.",
        f"The picker has a default load entry for each level. {default_count} use a community previous-area selector "
        f"and the other {len(levels) - default_count} use a zero selector as the engine startup candidate.",
        "",
        "**Live** means a PC doorway was observed. **Script** means the PC disassembly supplies a catalog-matched load operand. "
        "**Lead** means the direction comes from community or player records. Map lines with unknown direction are shown separately. "
        "The start-call column counts calls in scripts associated with that level. A start call can be a spawn or repositioning within a level.",
        "",
        "The [machine-readable atlas](data/pc-entrance-exit-atlas.json) retains individual script call offsets, "
        "known marker operands, raw resource-reference offsets, selector-pattern candidates, community default entrance records, and source evidence.",
        "A raw CRC match does not identify the serialized field, and the VM stack walker can confuse an exit walk target with the destination. "
        "Dynamic operands, unparsed trigger volumes, and special arrivals without matching evidence remain unknown. "
        "The datasets.arc table was cross-checked for matching resource entries. Its payloads were excluded from trigger analysis.",
        "",
        "Sources include the installed PC `levels.arc` and `scripts.arc`, PC book-map data, user-reported connections, "
        "the RC9 doorway trace and RC12 manual switch report, and the preserved [DaveUltra PC randomizer source](https://github.com/DaveUltra/ptle), "
        "which credits Avasam and creepy koala for the original randomizer. Script table provenance is in [the script format notes](formats/scripts.md).",
        "",
        "| PC level | Default selector | Entrance from | Exit to | Other map links | Start calls |",
        "| --- | --- | --- | --- | --- | ---: |",
    ]
    def join(values):
        return ", ".join(sorted(set(values), key=str.casefold)).replace("|", "\\|") or "—"
    for key, row in sorted(levels.items(), key=lambda item: (item[1]["name"].casefold(), item[0])):
        links = [link["label"] for link in row["unorientedLinks"] if link["label"]]
        default = row["communityDefaultEntrance"]
        selector = row["defaultLoad"]["selector"]
        default_text = f"{default['pcDisplayName']} `{selector}`" if default and default.get("pcDisplayName") else f"`{selector}`"
        lines.append(f"| {row['name']} `{key}` | {default_text} | {join(inbound[key])} | {join(outbound[key])} | "
                     f"{join(links)} | {len(row['arrivalCalls'])} |")
    lines.extend(["", "## Special entrance candidates", "",
                  "| From | Destination | Entrance | Arrival selector |",
                  "| --- | --- | --- | --- |"])
    for row in atlas["specialEntranceCandidates"]:
        lines.append(f"| {levels[row['from']]['name']} | {levels[row['to']]['name']} | "
                     f"{row['label']} | `{row['selectorCandidate']}` |")
    lines.extend(["", "These three candidates still need live confirmation. "
                  "See [the script evidence](PC-SWITCH-LEVEL.md#arrival-candidates-with-pc-script-evidence).",
                  "", "## Levels without a linked neighbor", "",
                  ", ".join(f"`{key}`" for key in sorted(isolated)) + ".", ""])
    for script in atlas["scripts"]:
        if script["sourceCandidate"] not in isolated:
            continue
        for call in script["calls"]:
            if call["function"] != "MoveHarryToStartInstance":
                continue
            detail = f"marker `{call['operand']}`" if call["operand"] else "unresolved marker operand"
            if call.get("markerInSourcePayload"):
                detail += ", also found in the level payload"
            lines.append(f"- `{script['sourceCandidate']}` has a start call in `{script['script']}` "
                         f"at `{call['offset']}` with {detail}.")
    (ROOT / "docs/PC-ENTRANCE-EXIT-ATLAS.md").write_text("\n".join(lines), encoding="utf-8")


def write_picker_routes(atlas):
    """Keep native validation and the desktop picker on the same route table."""
    levels = {row["id"]: row for row in atlas["levels"]}
    community = {(route["from"], route["to"]) for route in atlas["routes"]
                 if any(e["kind"] == "archived-community-transition-candidates" for e in route["evidence"])}
    rows = {}
    for source, destination, _ in OBSERVED:
        rows[source, destination, levels[source]["archiveCrc"]] = (0, "")
    special = {(row["from"], row["to"], row["selectorCandidate"]): row["label"]
               for row in atlas["specialEntranceCandidates"]}
    for script in atlas["scripts"]:
        selector = script["entrySelectorPattern"]
        source = script["sourceCandidate"]
        if not selector or script["sourceBasis"] != "level-name-and-raw-reference":
            continue
        loads = [call for call in script["calls"] if call["function"] == "LoadLevel"]
        if len(loads) != 1:
            continue
        call = loads[0]
        destination = call.get("catalogOperand")
        if source == destination or (source, destination) not in community or script["catalogLevelLiterals"] != [destination]:
            continue
        if any(marker["function"] == "GetMarkerPos" and marker["operand"] == call["operand"]
               for marker in script["calls"]):
            continue
        key = (source, destination, selector)
        rows.setdefault(key, (1, special.get(key, "")))
    lines = ["/* Generated by export_pc_entrance_exit_atlas.py. */"]
    for (source, destination, selector), (experimental, label) in rows.items():
        lines.append(f'LEVEL_ROUTE({levels[source]["archiveCrc"]}, {levels[destination]["archiveCrc"]}, '
                     f'{selector}, {experimental}, "{label}")')
    # A zero source denotes a default that can be requested from any active
    # level. Zero selector requests the level's own initialization path when
    # there is no recorded previous-area selector.
    for key, level in levels.items():
        selector = level["defaultLoad"]["selector"]
        lines.append(f'LEVEL_ROUTE(0x00000000, {level["archiveCrc"]}, {selector}, 1, "{key}")')
    (ROOT / "native/d3d9proxy/pc_manual_level_routes.inc").write_text("\n".join(lines) + "\n", encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_data", type=Path, help="PC installation's Game/data directory")
    atlas = audit(parser.parse_args().game_data)
    (DATA / "pc-entrance-exit-atlas.json").write_text(json.dumps(atlas, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    write_report(atlas)
    write_picker_routes(atlas)
