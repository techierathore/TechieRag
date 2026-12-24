/* TechieRag's flat entry point over the carried h3 engine (antirez/h3.c, MIT).
 * One call: load the model folder, generate, write the MP4, free everything.
 * Progress goes to a callback; a nonzero return from it cancels the run. */
#include "h3.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef int (*trh3_progress)(const char *phase, int completed, int total);

static int trh3_progress_bridge(const char *phase, int completed, int total, void *opaque) {
    trh3_progress progress = (trh3_progress)opaque;
    return progress ? progress(phase, completed, total) : 0;
}

int trh3_generate(const char *model_dir, const char *prompt, int width, int height,
                  int frames, int steps, unsigned long long seed, const char *output_path,
                  const char *const *images, int image_count,
                  const char *const *audios, int audio_count,
                  int low_memory, trh3_progress progress,
                  char *error, int error_size) {
    if (error && error_size > 0) error[0] = '\0';
    if (image_count < 0 || audio_count < 0 || image_count + audio_count > 16) {
        if (error) snprintf(error, (size_t)error_size, "too many references");
        return 2;
    }
    h3_ctx *ctx = h3_load_dir(model_dir);
    if (!ctx) {
        if (error) snprintf(error, (size_t)error_size, "%s", h3_last_error(NULL));
        return 1;
    }
    h3_reference references[16];
    int count = 0;
    for (int i = 0; i < image_count; i++) {
        memset(&references[count], 0, sizeof(references[count]));
        references[count].kind = H3_REFERENCE_IMAGE;
        references[count].path = images[i];
        count++;
    }
    for (int i = 0; i < audio_count; i++) {
        memset(&references[count], 0, sizeof(references[count]));
        references[count].kind = H3_REFERENCE_AUDIO;
        references[count].path = audios[i];
        count++;
    }
    h3_params params = H3_PARAMS_DEFAULT;
    params.width = width;
    params.height = height;
    params.frames = frames;
    params.steps = steps;
    params.seed = seed;
    params.output_path = output_path;
    params.references = count ? references : NULL;
    params.reference_count = (size_t)count;
    params.ssd_streaming = low_memory ? 1 : 0;
    params.on_progress = trh3_progress_bridge;
    params.callback_opaque = (void *)progress;
    h3_result *result = h3_generate(ctx, prompt, &params);
    int code = 0;
    if (!result) {
        if (error) snprintf(error, (size_t)error_size, "%s", h3_last_error(ctx));
        code = 3;
    } else {
        h3_result_free(result);
    }
    h3_free(ctx);
    return code;
}

/* Checks a model folder the way h3_load_dir does: the layout, the safetensors headers and the Metal
 * device. No weight is mapped, so it costs almost no memory. Returns 0 when the folder is usable. */
int trh3_check(const char *model_dir, char *error, int error_size) {
    if (error && error_size > 0) error[0] = '\0';
    h3_ctx *ctx = h3_load_dir(model_dir);
    if (!ctx) {
        if (error) snprintf(error, (size_t)error_size, "%s", h3_last_error(NULL));
        return 1;
    }
    const h3_model_info *model = h3_model(ctx);
    int code = model && model->ref2va_transformer.files ? 0 : 4;
    if (code && error) snprintf(error, (size_t)error_size, "the Ref2VA transformer is not installed");
    h3_free(ctx);
    return code;
}
