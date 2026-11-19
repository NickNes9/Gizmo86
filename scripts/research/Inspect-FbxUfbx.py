"""Inspect FBX transforms/skins with ufbx, including ASCII FBX that Blender rejects."""

import hashlib
import json
import math
import os
import sys

import ufbx


def vec3(value):
    return [round(float(value.x), 7), round(float(value.y), 7), round(float(value.z), 7)]


def dot(a, b):
    return sum(float(x) * float(y) for x, y in zip(a, b))


def length(v):
    return math.sqrt(dot(v, v))


def normalized(v):
    magnitude = length(v)
    return [float(x) / magnitude for x in v] if magnitude > 1e-9 else None


def matrix_columns(matrix):
    return [matrix.c0, matrix.c1, matrix.c2, matrix.c3]


def inspect(path):
    path = os.path.abspath(path)
    if not os.path.isfile(path):
        raise FileNotFoundError(path)

    digest = hashlib.sha256()
    with open(path, "rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(chunk)

    # This Windows binding's Scene context-manager teardown can fault after a successful
    # parse. Keep ownership in this one-shot process and let process exit reclaim it.
    scene = ufbx.load_file(path)
    node_by_name = {node.name: node for node in scene.nodes}
    bone_nodes = [node for node in node_by_name.values() if node.bone is not None]
    bone_rows = []
    for node in bone_nodes:
        matrix = node.node_to_world
        axis = normalized(vec3(matrix.c1))
        position = vec3(matrix.c3)
        candidates = []
        child_names = []
        for child_ref in node.children:
            child = node_by_name.get(child_ref.name)
            if child is None or child.bone is None:
                continue
            child_names.append(child.name)
            child_position = vec3(child.node_to_world.c3)
            direction = normalized([child_position[i] - position[i] for i in range(3)])
            if direction is not None and axis is not None:
                candidates.append((dot(axis, direction), child.name))
        best = max(candidates, default=(None, None), key=lambda item: item[0] if item[0] is not None else -2)
        parent_name = node.parent.name if node.parent else None
        parent = node_by_name.get(parent_name) if parent_name else None
        bone_rows.append({
            "name": node.name,
            "parent": parent_name if parent is not None and parent.bone is not None else None,
            "children": child_names,
            "worldPosition": position,
            "worldLocalY": vec3(matrix.c1),
            "worldMatrix": [vec3(column) for column in matrix_columns(matrix)],
            "bestChild": best[1],
            "localYChildDot": None if best[0] is None else round(float(best[0]), 7),
            "localYChildAngleDegrees": None if best[0] is None else round(math.degrees(math.acos(max(-1.0, min(1.0, best[0])))), 4),
        })

    axes = scene.settings.axes
    child_axis_rows = [row for row in bone_rows if row["localYChildDot"] is not None]
    aligned = sum(row["localYChildDot"] >= 0.99 for row in child_axis_rows)
    positions = [row["worldPosition"] for row in bone_rows]
    bone_position_bounds = {}
    for axis_index, axis_name in enumerate(("X", "Y", "Z")):
        values = [position[axis_index] for position in positions]
        minimum = min(values) if values else None
        maximum = max(values) if values else None
        bone_position_bounds[axis_name] = {
            "minimum": minimum,
            "maximum": maximum,
            "span": None if minimum is None else round(maximum - minimum, 7),
        }
    pelvis = next((row for row in sorted(bone_rows, key=lambda item: len(item["name"]))
                   if row["name"].casefold().endswith("pelvis")), None)
    head = next((row for row in sorted(bone_rows, key=lambda item: len(item["name"]))
                 if row["name"].casefold().endswith("head")), None)
    pelvis_to_head = None
    if pelvis is not None and head is not None:
        delta = [head["worldPosition"][i] - pelvis["worldPosition"][i] for i in range(3)]
        body_axis = max(range(3), key=lambda index: abs(delta[index]))
        pelvis_to_head = {
            "pelvisBone": pelvis["name"],
            "headBone": head["name"],
            "pelvisPosition": pelvis["worldPosition"],
            "headPosition": head["worldPosition"],
            "delta": [round(value, 7) for value in delta],
            "dominantAxis": ("X", "Y", "Z")[body_axis],
        }
    return {
        "tool": "ufbx",
        "fbxPath": path,
        "fbxSizeBytes": os.path.getsize(path),
        "fbxSha256": digest.hexdigest().upper(),
        "fbxVersion": scene.metadata.version,
        "isAscii": scene.metadata.ascii,
        "declaredAxes": {"right": axes.right.name, "up": axes.up.name, "front": axes.front.name},
        "bonePositionBounds": bone_position_bounds,
        "pelvisToHead": pelvis_to_head,
        "nodeCount": len(scene.nodes),
        "boneCount": len(bone_nodes),
        "meshCount": len(scene.meshes),
        "skinDeformerCount": len(scene.skin_deformers),
        "skinClusterCount": len(scene.skin_clusters),
        "animationStackCount": len(scene.anim_stacks),
        "animationLayerCount": len(scene.anim_layers),
        "animationCurveCount": len(scene.anim_curves),
        "bonesWithChildJoints": len(child_axis_rows),
        "boneLocalYAlignedToChildDot099": aligned,
        "bones": bone_rows,
    }


def main():
    if len(sys.argv) != 3:
        raise SystemExit("Usage: python Inspect-FbxUfbx.py <input.fbx> <output.json>")
    report = inspect(sys.argv[1])
    output_path = os.path.abspath(sys.argv[2])
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    temporary_path = output_path + ".tmp"
    with open(temporary_path, "w", encoding="utf-8", newline="\n") as output:
        json.dump(report, output, indent=2)
        output.write("\n")
    os.replace(temporary_path, output_path)
    print(json.dumps({
        "fbx": report["fbxPath"],
        "version": report["fbxVersion"],
        "axes": report["declaredAxes"],
        "pelvisToHeadAxis": None if report["pelvisToHead"] is None else report["pelvisToHead"]["dominantAxis"],
        "bones": report["boneCount"],
        "meshes": report["meshCount"],
        "skins": report["skinDeformerCount"],
        "clusters": report["skinClusterCount"],
        "animationStacks": report["animationStackCount"],
        "animationLayers": report["animationLayerCount"],
        "animationCurves": report["animationCurveCount"],
        "childAxesAligned": f"{report['boneLocalYAlignedToChildDot099']}/{report['bonesWithChildJoints']}",
        "output": output_path,
    }, indent=2))


if __name__ == "__main__":
    main()
