// Ground truth for the FBX ASCII question: load a file with the same parser Blender's
// new importer uses, including the threaded path Blender takes. ufbx only enables
// threading when the caller supplies a thread pool, so the pool here is mandatory:
// without it the parser silently takes the lenient single-threaded route.
#include <stdio.h>
#include "ufbx.h"

#define MAX_TASKS 4096

typedef struct {
    void *tasks[MAX_TASKS];
} Pool;

// Tasks are run when the parser asks for them. That is a valid pool: ufbx always waits
// before reading results, and it exercises exactly the same parser code.
static bool pool_init(void *user, ufbx_thread_pool_context ctx, const ufbx_thread_pool_info *info)
{
    (void)user; (void)ctx; (void)info;
    return true;
}

static void pool_run(void *user, ufbx_thread_pool_context ctx, uint32_t group, uint32_t start_index, uint32_t count)
{
    (void)user; (void)group;
    for (uint32_t i = 0; i < count; i++)
        ufbx_thread_pool_run_task(ctx, start_index + i);
}

static void pool_wait(void *user, ufbx_thread_pool_context ctx, uint32_t group, uint32_t max_index)
{
    (void)user; (void)group; (void)max_index; (void)ctx;
}

static void pool_free(void *user, ufbx_thread_pool_context ctx)
{
    (void)user; (void)ctx;
}

int main(int argc, char **argv)
{
    if (argc < 2) { printf("usage: probe file.fbx\n"); return 2; }

    static Pool pool;
    ufbx_load_opts opts = { 0 };
    opts.thread_opts.num_tasks = 512;
    opts.thread_opts.pool.init_fn = pool_init;
    opts.thread_opts.pool.run_fn = pool_run;
    opts.thread_opts.pool.wait_fn = pool_wait;
    opts.thread_opts.pool.free_fn = pool_free;
    opts.thread_opts.pool.user = &pool;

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
