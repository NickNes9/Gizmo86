// Ground truth for the FBX ASCII question: load a file with the same parser Blender's
// new importer uses and print the exact error.
#include <stdio.h>
#include "ufbx.h"

int main(int argc, char **argv)
{
    if (argc < 2) { printf("usage: probe file.fbx\n"); return 2; }
    ufbx_load_opts opts = { 0 };
    ufbx_error error;
    ufbx_scene *scene = ufbx_load_file(argv[1], &opts, &error);
    if (!scene) {
        printf("FAIL type=%d\n  %s\n",
            (int)error.type,
            error.description.data ? error.description.data : "(no description)");
        return 1;
    }
    printf("OK meshes=%zu materials=%zu textures=%zu\n",
        scene->meshes.count, scene->materials.count, scene->textures.count);
    for (size_t i = 0; i < scene->meshes.count && i < 3; i++) {
        ufbx_mesh *m = scene->meshes.data[i];
        printf("  mesh %zu: verts=%zu indices=%zu faces=%zu uv_sets=%zu\n",
            i, m->num_vertices, m->num_indices, m->num_faces, m->uv_sets.count);
    }
    ufbx_free_scene(scene);
    return 0;
}
