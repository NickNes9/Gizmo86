"""Read-only census of named collision-purpose model references in PC level ARC data.

This is an offline format survey, not a test and not a game-memory tool. It reads
levels.arc and models.arc, validates the measured EIGamePlatform group envelope,
and reports collision-named model CRCs present in its fixed-size rows. The result
does not establish that render-mesh triangles are the active Havok shapes.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path
import struct


ROW_BYTES = 0x72
GROUP_NAME = b"EIGamePlatform\0"
GROUP_END = 0x900DBEEF
MAX_GROUP_ROWS = 16_384
MAX_LEADING_BYTES = 4096
MODEL_KEY_OFFSETS = {0x37, 0x4D}
TRANSFORM_OFFSETS = {0x37: 0x04, 0x4D: 0x1A}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def read_arc(path: Path) -> list[dict]:
    data = path.read_bytes()
    if len(data) < 8:
        raise ValueError(f"{path.name}: too short to contain an ARC table")
    table_offset = struct.unpack_from("<I", data, 0)[0]
    if table_offset < 4 or table_offset > len(data) - 4:
        raise ValueError(f"{path.name}: invalid table offset 0x{table_offset:X}")
    count = struct.unpack_from("<I", data, table_offset)[0]
    if count > (len(data) - table_offset - 4) // 21:
        raise ValueError(f"{path.name}: impossible entry count {count}")

    entries = []
    position = table_offset + 4
    for index in range(count):
        if position + 21 > len(data):
            raise ValueError(f"{path.name}: truncated fixed entry {index}")
        crc, offset, size = struct.unpack_from("<III", data, position)
        name_start = position + 12
        name_end = data.find(b"\0", name_start, len(data))
        if name_end < 0 or name_end - name_start > 1024:
            raise ValueError(f"{path.name}: invalid name for entry {index}")
        try:
            name = data[name_start:name_end].decode("ascii")
        except UnicodeDecodeError as error:
            raise ValueError(f"{path.name}: non-ASCII entry name at {index}") from error
        timestamp_end = name_end + 1 + 8
        if timestamp_end > len(data) or offset > len(data) or size > len(data) - offset:
            raise ValueError(f"{path.name}: invalid payload range for {name!r}")
        entries.append({"crc": crc, "name": name, "offset": offset, "size": size,
                        "payload": data[offset:offset + size]})
        position = timestamp_end
    return entries


def finite_float(data: memoryview, offset: int) -> float:
    return struct.unpack_from("<f", data, offset)[0]


def transform_for(row: memoryview, layout: int) -> dict | None:
    transform_offset = TRANSFORM_OFFSETS.get(layout)
    if transform_offset is None or transform_offset + 40 > len(row):
        return None
    position = [finite_float(row, transform_offset + n * 4) for n in range(3)]
    scale = [finite_float(row, transform_offset + 12 + n * 4) for n in range(3)]
    rotation = [finite_float(row, transform_offset + 24 + n * 4) for n in range(4)]
    if not all(math.isfinite(value) for value in position + scale + rotation):
        return {"validMeasuredLayout": False}
    rotation_length = sum(value * value for value in rotation)
    valid = (all(abs(value) <= 100_000 for value in position) and
             all(abs(value - 1.0) <= 0.001 for value in scale) and
             math.isfinite(rotation_length) and abs(rotation_length - 1.0) <= 0.002)
    if not valid:
        return {"validMeasuredLayout": False}
    return {"validMeasuredLayout": True, "position": [round(value, 5) for value in position],
            "scale": [round(value, 5) for value in scale],
            "rotationQuaternion": [round(value, 6) for value in rotation]}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("data", type=Path, help="PC Game\\data directory (read-only)")
    parser.add_argument("--out", type=Path, required=True, help="new JSON report path")
    args = parser.parse_args()
    levels_path = args.data / "levels.arc"
    models_path = args.data / "models.arc"
    if args.out.exists():
        raise SystemExit(f"Refusing to overwrite existing output: {args.out}")

    models = read_arc(models_path)
    collision_models = {entry["crc"]: entry["name"] for entry in models
                        if "collision" in entry["name"].casefold()}
    levels = read_arc(levels_path)
    rows_by_level: dict[str, list[dict]] = {}
    valid_groups = 0
    rejected_candidates = 0
    unexpected_key_offsets: dict[str, int] = {}

    for level in levels:
        payload = level["payload"]
        cursor = 0
        placements = []
        while True:
            group_offset = payload.find(GROUP_NAME, cursor)
            if group_offset < 0:
                break
            cursor = group_offset + len(GROUP_NAME)
            header = cursor
            if header + 10 > len(payload):
                continue
            version, count, data_size = struct.unpack_from("<HII", payload, header)
            if version != 5 or count == 0 or count > MAX_GROUP_ROWS:
                continue
            rows_size = count * ROW_BYTES
            leading = data_size - rows_size
            data_start = header + 10
            data_end = data_start + data_size
            if (leading < 0 or leading > MAX_LEADING_BYTES or data_end + 4 > len(payload) or
                    struct.unpack_from("<I", payload, data_end)[0] != GROUP_END):
                rejected_candidates += 1
                continue
            valid_groups += 1
            rows_start = data_start + leading
            for row_index in range(count):
                row_offset = rows_start + row_index * ROW_BYTES
                row = payload[row_offset:row_offset + ROW_BYTES]
                for key_offset in range(ROW_BYTES - 3):
                    crc = struct.unpack_from("<I", row, key_offset)[0]
                    model_name = collision_models.get(crc)
                    if model_name is None:
                        continue
                    layout = key_offset if key_offset in MODEL_KEY_OFFSETS else None
                    if layout is None:
                        key = f"0x{key_offset:X}"
                        unexpected_key_offsets[key] = unexpected_key_offsets.get(key, 0) + 1
                    placements.append({
                        "modelCrc": f"{crc:08X}", "modelName": model_name,
                        "groupOffset": group_offset, "rowIndex": row_index,
                        "rowKeyOffset": key_offset,
                        "transform": transform_for(row, layout) if layout is not None else None,
                    })

        if placements:
            rows_by_level[level["name"]] = placements

    placement_count = sum(len(rows) for rows in rows_by_level.values())
    report = {
        "format": "gizmo86-pc-collision-purpose-model-reference-census",
        "schemaVersion": 1,
        "source": {
            "levelsArc": str(levels_path), "levelsArcSha256": sha256(levels_path),
            "levelsArcBytes": levels_path.stat().st_size,
            "modelsArc": str(models_path), "modelsArcSha256": sha256(models_path),
            "modelsArcBytes": models_path.stat().st_size,
        },
        "method": "Scanned each validated EIGamePlatform v5 group. Rows were checked at 0x72-byte spacing after bounded leading bytes and the 0x900DBEEF group terminator. Model IDs are exact stored CRCs for archive entries whose names contain 'collision'.",
        "limits": [
            "This census identifies placed collision-purpose render-model references only.",
            "It does not prove the referenced render triangles are the active Havok collision shapes.",
            "Only row key offsets 0x37 and 0x4D have measured transform layouts; other matches are reported without transforms.",
        ],
        "summary": {
            "archiveEntries": len(levels), "collisionNamedModels": len(collision_models),
            "validEIGamePlatformGroups": valid_groups, "rejectedGroupCandidates": rejected_candidates,
            "levelsWithReferences": len(rows_by_level), "placedReferences": placement_count,
            "uniqueModelsPlaced": len({row["modelCrc"] for rows in rows_by_level.values() for row in rows}),
            "unexpectedKeyOffsets": unexpected_key_offsets,
        },
        "levels": [
            {"levelName": name, "placedReferenceCount": len(rows), "placements": rows}
            for name, rows in sorted(rows_by_level.items(), key=lambda item: item[0].casefold())
        ],
    }
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report["summary"], indent=2))
    print(f"Wrote {args.out}")


if __name__ == "__main__":
    main()
