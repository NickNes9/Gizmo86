"""Turn the completed PC survey into Map evidence without inferring travel from forced jumps."""

import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
ATLAS = ROOT / "docs/data/pc-entrance-exit-atlas.json"
SURVEY = ROOT / "artifacts/research/pc-default-arrival-survey.json"
OUTPUT = ROOT / "docs/data/pc-survey-map.json"
CRASHES = {"0-jason", "0-quentin"}  # Nov 19 local process-exit observations


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    atlas, survey = read(ATLAS), read(SURVEY)
    levels = {level["id"]: level for level in atlas["levels"]}
    by_crc = {level["archiveCrc"]: level for level in levels.values()}
    routes = {(route["from"], route["to"]): route["evidence"] for route in atlas["routes"]}
    if {row["id"] for row in survey["levels"]} != set(levels):
        raise ValueError("The survey does not cover the atlas level inventory.")
    result = {"format": "gizmo86-pc-survey-map", "schemaVersion": 1, "levels": [], "observedExits": []}
    for row in survey["levels"]:
        level_id = row["id"]
        if levels[level_id]["archiveCrc"] != row["crc"]:
            raise ValueError(f"Survey CRC mismatch for {level_id}.")
        selector = row["default"]["selector"]
        origin = by_crc.get(selector)
        status = row["status"]
        if level_id in CRASHES and status == "unconfirmed":
            status = "crash-observed"
        evidence = routes.get((origin["id"], level_id), []) if origin else []
        matched = any(item["kind"] == "pc-observed" and item.get("selector") == selector for item in evidence)
        confidence = ("natural-load-observed" if matched else "mapped-origin" if evidence
                      else "selector-only" if origin else None)
        xyz = row.get("arrivalXYZ")
        result["levels"].append({
            "id": level_id, "status": status, "selector": selector,
            "xyz": xyz if xyz and any(xyz) else None,
            "origin": origin["id"] if origin else None, "originName": origin["name"] if origin else None,
            "originEvidence": confidence,
            "continuedTo": row.get("continuedTo"),
        })
    for observed in survey.get("gameTransitions", []):
        source, target = by_crc.get(observed["from"]), by_crc.get(observed["to"])
        if source and target:
            result["observedExits"].append({
                "from": source["id"], "to": target["id"], "selector": observed.get("selector"),
                "kind": "game-triggered",
            })
    for (source, target), evidence in routes.items():
        for observed in (item for item in evidence if item["kind"] == "pc-observed"):
            result["observedExits"].append({
                "from": source, "to": target, "selector": observed.get("selector"), "kind": "natural-doorway",
            })
    OUTPUT.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
