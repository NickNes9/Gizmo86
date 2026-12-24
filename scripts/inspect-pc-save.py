"""Inspect copied Pitfall PC save files. Reads input only and emits JSON to stdout."""

import argparse
import hashlib
import json
import math
import struct
import sys
import zlib
from pathlib import Path


FILE_SIZE = 0x60400
VERSION = 0x3B764EF9
END_MARKER = 0x900DBEEF
RECORD_HEADER = bytes.fromhex("000001000000")
TYPED_WIDTHS = {ord(tag): width for tag, width in (("i", 1), ("f", 1), ("r", 1), ("v", 3), ("m", 16))}
SAVE_VALUE_TYPES = {
    0xD6AD6E9D: "int32",
    0x3C988052: "float32",
}


class Cursor:
    def __init__(self, data):
        self.data = data
        self.offset = 0

    def take(self, size):
        start = self.offset
        if size > len(self.data) - start:
            raise ValueError(f"unexpected end at payload +0x{start:X}")
        self.offset += size
        return self.data[start:self.offset]

    def word(self):
        return struct.unpack("<I", self.take(4))[0]

    def count(self, minimum_record_size):
        count = self.word()
        if count > (len(self.data) - self.offset) // minimum_record_size:
            raise ValueError(f"record count {count} exceeds remaining payload at +0x{self.offset - 4:X}")
        return count

    def typed_record(self, expected_tag=None):
        start = self.offset
        key = self.word()
        tag = self.take(1)[0]
        header = self.take(6)
        if tag not in TYPED_WIDTHS or header != RECORD_HEADER or (expected_tag is not None and tag != expected_tag):
            raise ValueError(f"unsupported typed record at payload +0x{start:X} (tag 0x{tag:02X})")
        return {"offset": start, "key": key, "tag": chr(tag),
                "words": [self.word() for _ in range(TYPED_WIDTHS[tag])]}


def require_sorted(rows):
    if any(first["key"] >= second["key"] for first, second in zip(rows, rows[1:])):
        raise ValueError("expected strictly increasing keys")


def decode_save_value(type_word, raw_word):
    """Interpret a known native value while retaining its exact 32-bit encoding."""
    kind = SAVE_VALUE_TYPES.get(type_word)
    if kind == "int32":
        value = struct.unpack("<i", struct.pack("<I", raw_word))[0]
        return {"kind": kind, "value": value}
    if kind == "float32":
        value = struct.unpack("<f", struct.pack("<I", raw_word))[0]
        return {"kind": kind, "value": value if math.isfinite(value) else None}
    return {"kind": "unknown", "value": None}


def parse_payload(data):
    cursor = Cursor(data)
    table = []
    for _ in range(cursor.count(12)):
        offset = cursor.offset
        key = cursor.word()
        type_word = cursor.word()
        raw_value = cursor.word()
        table.append({"offset": offset, "key": key, "typeWord": type_word,
                      "words": [raw_value], "decodedValue": decode_save_value(type_word, raw_value)})
    require_sorted(table)
    if cursor.take(1) != b"\x0b":
        raise ValueError("expected 0x0B before the keyed typed table")
    typed = []
    for _ in range(cursor.count(19)):
        typed.append(cursor.typed_record())
        if cursor.word() != END_MARKER:
            raise ValueError("missing keyed typed record terminator")
    require_sorted(typed)

    arrays = {}
    for tag in "irvm":
        arrays[tag] = [cursor.typed_record(ord(tag)) for _ in range(cursor.count(11 + 4 * TYPED_WIDTHS[ord(tag)]))]
    if cursor.word() != END_MARKER:
        raise ValueError("missing typed array terminator")
    return {"fixedTable": table, "typedTable": typed, "typedArrays": arrays,
            "parsedByteCount": cursor.offset, "nonzeroTailBytes": sum(byte != 0 for byte in data[cursor.offset:])}


def inspect(path):
    with Path(path).open("rb") as file:
        data = file.read(FILE_SIZE + 1)
    if len(data) != FILE_SIZE:
        raise ValueError("expected a 0x60400-byte PC save")
    stored, version = struct.unpack_from("<II", data)
    if version != VERSION:
        raise ValueError(f"unsupported save version hash 0x{version:08X}")
    if zlib.crc32(bytes(4) + data[4:]) != stored:
        raise ValueError("PC save CRC32 mismatch")

    slots = []
    for index in range(4):
        base = 0x400 + index * 0x18000
        header = struct.unpack_from("<8I", data, base)
        flag = data[base + 0x20]
        slot = {"slot": index + 1, "playTimeHms": header[:3] if flag == 0 else None,
                "headerWords0cTo1c": header[3:], "occupancyByte": flag}
        if flag == 0:
            try:
                slot["payload"] = parse_payload(data[base + 0x400:base + 0x18000])
            except ValueError as error:
                slot["payloadError"] = str(error)
        elif flag != 1:
            slot["payloadError"] = "unknown occupancy byte"
        slots.append(slot)
    return {"sha256": hashlib.sha256(data).hexdigest(), "versionHash": version,
            "crc32": stored, "slots": slots}


def changes(before, after):
    def keyed(rows):
        return {row["key"]: {k: v for k, v in row.items() if k not in ("offset", "key")} for row in rows}

    result = []
    for old_slot, new_slot in zip(before["slots"], after["slots"]):
        if "payload" not in old_slot or "payload" not in new_slot:
            continue
        slot = {"slot": new_slot["slot"]}
        for name in ("fixedTable", "typedTable"):
            old = keyed(old_slot["payload"][name])
            new = keyed(new_slot["payload"][name])
            slot[name] = [{"key": key, "before": old.get(key), "after": new.get(key)}
                          for key in sorted(old.keys() | new.keys()) if old.get(key) != new.get(key)]
        result.append(slot)
    return result


def parse_u32(value, label):
    try:
        parsed = int(value, 0)
    except ValueError as error:
        raise ValueError(f"{label} must be an integer such as 0x70EBFCA3") from error
    if not 0 <= parsed <= 0xFFFFFFFF:
        raise ValueError(f"{label} must fit in an unsigned 32-bit word")
    return parsed


def instance_variable_key(level_crc, instance_id, variable_name):
    """Compute the native per-level/per-instance save-variable key from known IDs."""
    try:
        name_bytes = variable_name.upper().encode("ascii")
    except UnicodeEncodeError as error:
        raise ValueError("variable name must contain ASCII characters") from error
    name_crc = zlib.crc32(name_bytes)
    return name_crc, zlib.crc32(struct.pack("<III", level_crc, instance_id, name_crc))


def lookup_instance_variable(report, level_crc, instance_id, variable_name):
    name_crc, key = instance_variable_key(level_crc, instance_id, variable_name)
    slots = []
    for slot in report["slots"]:
        item = {"slot": slot["slot"]}
        if slot.get("payloadError"):
            item.update(status="unreadable", reason=slot["payloadError"])
        elif "payload" not in slot:
            item["status"] = "empty"
        else:
            matches = []
            for table_name in ("fixedTable", "typedTable"):
                for row in slot["payload"][table_name]:
                    if row["key"] == key:
                        matches.append({
                            "table": table_name,
                            "key": f"0x{key:08X}",
                            "typeWord": f"0x{row['typeWord']:08X}" if "typeWord" in row else None,
                            "tag": row.get("tag"),
                            "words": row["words"],
                            "decodedValue": row.get("decodedValue"),
                        })
            item["status"] = "found" if matches else "not found"
            item["matches"] = matches
        slots.append(item)
    return {
        "saveSha256": report["sha256"],
        "levelCrc": f"0x{level_crc:08X}",
        "instanceId": f"0x{instance_id:08X}",
        "variableName": variable_name.upper(),
        "variableNameCrc32": f"0x{name_crc:08X}",
        "candidateKey": f"0x{key:08X}",
        "slots": slots,
    }


def pickup_candidates(baseline, control, pickup, slot_number):
    reports = (baseline, control, pickup)
    selected = [report["slots"][slot_number - 1] for report in reports]
    if any("payload" not in slot for slot in selected):
        raise ValueError(f"slot {slot_number} must have a decoded payload in all three saves")
    if control["sha256"] == pickup["sha256"]:
        raise ValueError("control and pickup are byte-identical; check that Pitfall wrote the pickup save")

    for index in range(4):
        if index != slot_number - 1 and any(
            report["slots"][index] != baseline["slots"][index] for report in reports[1:]
        ):
            raise ValueError(f"slot {index + 1} changed outside the selected slot")

    drift = next(row for row in changes(baseline, control) if row["slot"] == slot_number)
    observed = next(row for row in changes(control, pickup) if row["slot"] == slot_number)
    comparisons = {}
    for table in ("fixedTable", "typedTable"):
        control_keys = {row["key"] for row in drift[table]}
        comparisons[table] = {
            "changedInControl": drift[table],
            "changedOnlyAfterPickup": [row for row in observed[table] if row["key"] not in control_keys],
            "changedInBothSteps": [row for row in observed[table] if row["key"] in control_keys],
        }
    arrays = [slot["payload"]["typedArrays"] for slot in selected]
    array_changes = {}
    for tag in arrays[0]:
        # Record offsets shift whenever a preceding table grows.
        values = [[row["words"] for row in section[tag]] for section in arrays]
        array_changes[tag] = {
            "counts": [len(items) for items in values],
            "changedInControl": values[0] != values[1],
            "changedAfterPickup": values[1] != values[2],
        }
    return {
        "slot": slot_number,
        "captures": dict(zip(("baseline", "control", "pickup"), [
            {"sha256": report["sha256"], "playTimeHms": slot["playTimeHms"],
             "headerWords0cTo1c": slot["headerWords0cTo1c"]}
            for report, slot in zip(reports, selected)
        ])),
        "keyedTables": comparisons,
        "typedArrays": array_changes,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("save", help="copied PC save.dat")
    parser.add_argument("--compare", metavar="AFTER", help="compare keyed tables with a second copy")
    parser.add_argument("--pickup", nargs=2, metavar=("CONTROL", "AFTER"),
                        help="compare baseline, no-change control and one-pickup save")
    parser.add_argument("--slot", type=int, choices=range(1, 5), help="slot used in the pickup capture")
    parser.add_argument("--lookup-instance-variable", nargs=3, metavar=("LEVEL_CRC", "INSTANCE_ID", "NAME"),
                        help="read-only lookup of a computed native level/instance variable key in each slot")
    args = parser.parse_args()
    if args.lookup_instance_variable and (args.compare or args.pickup or args.slot is not None):
        parser.error("--lookup-instance-variable cannot be combined with --compare, --pickup, or --slot")
    if (args.pickup and (args.compare or args.slot is None)) or (args.slot is not None and not args.pickup):
        parser.error("--pickup requires --slot and cannot be combined with --compare")
    try:
        before = inspect(args.save)
        if args.lookup_instance_variable:
            level_crc = parse_u32(args.lookup_instance_variable[0], "level CRC")
            instance_id = parse_u32(args.lookup_instance_variable[1], "instance ID")
            lookup = lookup_instance_variable(before, level_crc, instance_id, args.lookup_instance_variable[2])
            print(json.dumps(lookup, indent=2))
            return int(any(slot.get("status") == "unreadable" for slot in lookup["slots"]))
        if args.pickup:
            control, pickup = map(inspect, args.pickup)
            print(json.dumps(pickup_candidates(before, control, pickup, args.slot), indent=2))
            return 0
        if args.compare:
            after = inspect(args.compare)
            print(json.dumps({"before": before, "after": after, "keyedChanges": changes(before, after)}, indent=2))
        else:
            print(json.dumps(before, indent=2))
    except (OSError, ValueError) as error:
        parser.exit(1, f"{error}\n")
    reports = (before, after) if args.compare else (before,)
    return int(any("payloadError" in slot for report in reports for slot in report["slots"]))


if __name__ == "__main__":
    sys.exit(main())
