"""Import one FBX in headless Blender and record the imported rig/skin structure."""

import hashlib
import json
import os
import sys

import bpy
from mathutils import Vector


def vector_json(value):
    return [round(float(component), 6) for component in value]


def matrix_json(matrix):
    return [[round(float(component), 6) for component in row] for row in matrix]


def get_arguments():
    if "--" not in sys.argv:
        raise SystemExit("Usage: blender --background --factory-startup --python Inspect-FbxBlenderImport.py -- <input.fbx> <output.json>")
    values = sys.argv[sys.argv.index("--") + 1:]
    if len(values) != 2:
        raise SystemExit("Usage: blender --background --factory-startup --python Inspect-FbxBlenderImport.py -- <input.fbx> <output.json>")
    return os.path.abspath(values[0]), os.path.abspath(values[1])


def inspect(fbx_path):
    if not os.path.isfile(fbx_path):
        raise FileNotFoundError(fbx_path)

    with open(fbx_path, "rb") as source:
        header = source.read(27)
    if header.startswith(b"; FBX"):
        raise ValueError(
            "This is ASCII FBX. Blender's current importer rejects ASCII FBX; "
            "use Inspect-FbxUfbx.py for structural transforms and skin data."
        )

    bpy.ops.import_scene.fbx(filepath=fbx_path, use_anim=True)
    armatures = [obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE"]
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]

    armature_rows = []
    for armature in armatures:
        bone_rows = []
        nonzero_child_axes = 0
        aligned_child_axes = 0
        for bone in armature.data.bones:
            head = armature.matrix_world @ bone.head_local
            tail = armature.matrix_world @ bone.tail_local
            rest_matrix = armature.matrix_world @ bone.matrix_local
            axis = tail - head
            basis = rest_matrix.to_3x3()
            basis.normalize()
            candidate_dots = []
            if axis.length > 1e-6:
                for child in bone.children:
                    child_head = armature.matrix_world @ child.head_local
                    child_vector = child_head - head
                    if child_vector.length > 1e-6:
                        candidate_dots.append((axis.normalized().dot(child_vector.normalized()), child.name))
            best_dot, best_child = max(candidate_dots, default=(None, None), key=lambda item: item[0] if item[0] is not None else -2.0)
            if best_dot is not None:
                nonzero_child_axes += 1
                if best_dot >= 0.99:
                    aligned_child_axes += 1
            bone_rows.append({
                "name": bone.name,
                "parent": bone.parent.name if bone.parent else None,
                "children": [child.name for child in bone.children],
                "headWorld": vector_json(head),
                "tailWorld": vector_json(tail),
                "length": round(float(axis.length), 6),
                "restMatrixWorld": matrix_json(rest_matrix),
                "localAxesWorld": {
                    "x": vector_json(basis.col[0]),
                    "y": vector_json(basis.col[1]),
                    "z": vector_json(basis.col[2]),
                },
                "tailDirectionWorld": vector_json(axis.normalized()) if axis.length > 1e-6 else None,
                "bestAlignedChild": best_child,
                "bestChildAxisDot": None if best_dot is None else round(float(best_dot), 6),
            })
        armature_rows.append({
            "name": armature.name,
            "worldMatrix": matrix_json(armature.matrix_world),
            "boneCount": len(armature.data.bones),
            "nonzeroChildAxes": nonzero_child_axes,
            "childAxesAlignedAtDot099": aligned_child_axes,
            "bones": bone_rows,
        })

    mesh_rows = []
    world_min = [float("inf")] * 3
    world_max = [float("-inf")] * 3
    for obj in meshes:
        armature_modifiers = [modifier for modifier in obj.modifiers if modifier.type == "ARMATURE"]
        vertex_groups = {group.name for group in obj.vertex_groups}
        used_groups = set()
        weighted_vertices = 0
        for vertex in obj.data.vertices:
            assigned = [obj.vertex_groups[item.group].name for item in vertex.groups if item.weight > 0]
            if assigned:
                weighted_vertices += 1
                used_groups.update(assigned)
        transformed_corners = []
        for corner in obj.bound_box:
            world_point = obj.matrix_world @ Vector(corner)
            transformed_corners.append(world_point)
            for axis in range(3):
                world_min[axis] = min(world_min[axis], float(world_point[axis]))
                world_max[axis] = max(world_max[axis], float(world_point[axis]))
        mesh_min = [min(float(point[axis]) for point in transformed_corners) for axis in range(3)]
        mesh_max = [max(float(point[axis]) for point in transformed_corners) for axis in range(3)]
        mesh_rows.append({
            "name": obj.name,
            "vertexCount": len(obj.data.vertices),
            "polygonCount": len(obj.data.polygons),
            "vertexGroupCount": len(vertex_groups),
            "weightedVertexCount": weighted_vertices,
            "armatureModifiers": [modifier.object.name if modifier.object else None for modifier in armature_modifiers],
            "usedGroupsMissingFromArmature": sorted(used_groups - {bone.name for arm in armatures for bone in arm.data.bones}),
            "worldBounds": {
                "min": [round(value, 6) for value in mesh_min],
                "max": [round(value, 6) for value in mesh_max],
            },
        })

    actions = []
    for action in bpy.data.actions:
        actions.append({
            "name": action.name,
            "frameStart": round(float(action.frame_range[0]), 3),
            "frameEnd": round(float(action.frame_range[1]), 3),
            "curveCount": len(action.fcurves) if hasattr(action, "fcurves") else None,
        })

    return {
        "blenderVersion": bpy.app.version_string,
        "fbxPath": fbx_path,
        "fbxSizeBytes": os.path.getsize(fbx_path),
        "fbxSha256": hashlib.sha256(open(fbx_path, "rb").read()).hexdigest().upper(),
        "sceneUpAxis": "Z",
        "armatureCount": len(armatures),
        "meshObjectCount": len(meshes),
        "meshVertexCount": sum(len(obj.data.vertices) for obj in meshes),
        "meshPolygonCount": sum(len(obj.data.polygons) for obj in meshes),
        "worldBounds": None if not meshes else {
            "min": [round(value, 6) for value in world_min],
            "max": [round(value, 6) for value in world_max],
        },
        "armatures": armature_rows,
        "meshes": mesh_rows,
        "actions": actions,
    }


def main():
    fbx_path, output_path = get_arguments()
    report = inspect(fbx_path)
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    temporary_path = output_path + ".tmp"
    with open(temporary_path, "w", encoding="utf-8", newline="\n") as output:
        json.dump(report, output, indent=2)
        output.write("\n")
    os.replace(temporary_path, output_path)
    print(json.dumps({
        "blenderVersion": report["blenderVersion"],
        "armatures": report["armatureCount"],
        "meshes": report["meshObjectCount"],
        "vertices": report["meshVertexCount"],
        "polygons": report["meshPolygonCount"],
        "output": output_path,
    }, indent=2))


if __name__ == "__main__":
    main()
