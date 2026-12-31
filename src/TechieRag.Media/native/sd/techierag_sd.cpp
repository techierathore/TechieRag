// TechieRag's flat entry point over the carried stable-diffusion.cpp (leejet, MIT).
// One call: load the model file, make one picture from a prompt, write it as PNG.
// Progress goes to a callback; a nonzero return from it cancels the run.
#include "ggml.h"
#include "stable-diffusion.h"

#include <cstdint>
#include <cstdio>

#define STB_IMAGE_WRITE_STATIC
#define STB_IMAGE_WRITE_IMPLEMENTATION
#include "stb_image_write.h"

typedef int (*trsd_progress)(const char* phase, int completed, int total);

// What the progress callback needs: the host's callback and the context to stop.
struct trsd_run {
    trsd_progress callback;
    sd_ctx_t* context;
};

// TechieRag (REQ-RAG-191): a nonzero answer from the host stops the run. stable-diffusion.cpp has its own stop
// hook, sd_cancel_generation (thread-safe, checked at the engine's next step), so no source patch is needed.
static void trsd_progress_bridge(const sd_generation_progress_t* progress, void* data) {
    auto run = reinterpret_cast<trsd_run*>(data);
    if (run && run->callback && progress) {
        if (run->callback(progress->stage ? progress->stage : "", static_cast<int>(progress->completed), static_cast<int>(progress->total)) != 0) {
            sd_cancel_generation(run->context, SD_CANCEL_ALL);
        }
    }
}

// A library must not write to its host's console: the engine's and ggml's own logs are dropped.
static void trsd_quiet_sd(enum sd_log_level_t, const char*, void*) {}
static void trsd_quiet_ggml(enum ggml_log_level, const char*, void*) {}

static int trsd_fail(char* error, int error_size, const char* what, int code) {
    if (error && error_size > 0) {
        const char* detail = sd_get_last_error();
        std::snprintf(error, static_cast<size_t>(error_size), "%s: %s", what, detail ? detail : "unknown error");
    }
    return code;
}

extern "C" __attribute__((visibility("default"))) int trsd_txt2img(
    const char* model_path, const char* prompt, int width, int height, int steps, float cfg_scale,
    long long seed, const char* output_png, trsd_progress progress, char* error, int error_size) {
    if (error && error_size > 0) error[0] = '\0';
    ggml_log_set(trsd_quiet_ggml, nullptr);
    sd_set_log_callback(trsd_quiet_sd, nullptr, false);
    sd_ctx_opt_t* context_options = sd_ctx_opt_create();
    if (!context_options || sd_opt_set_string((sd_opt_t*)context_options, "model_path", model_path) != SD_STATUS_OK) {
        if (context_options) sd_opt_free((sd_opt_t*)context_options);
        return trsd_fail(error, error_size, "model options", 1);
    }
    sd_ctx_t* context = nullptr;
    sd_status_t status = sd_ctx_create(context_options, &context);
    sd_opt_free((sd_opt_t*)context_options);
    if (status != SD_STATUS_OK || !context) return trsd_fail(error, error_size, "load model", 2);
    trsd_run run{progress, context};
    sd_ctx_set_progress_callback(context, trsd_progress_bridge, &run, nullptr);

    int code = 0;
    sd_img_gen_opt_t* image_options = sd_img_gen_opt_create();
    sd_opt_t* options = (sd_opt_t*)image_options;
    if (!image_options ||
        sd_opt_set_string(options, "prompt", prompt) != SD_STATUS_OK ||
        sd_opt_set_int(options, "width", width) != SD_STATUS_OK ||
        sd_opt_set_int(options, "height", height) != SD_STATUS_OK ||
        sd_opt_set_int(options, "seed", seed) != SD_STATUS_OK ||
        sd_opt_set_int(options, "sample.steps", steps) != SD_STATUS_OK ||
        sd_opt_set_float(options, "sample.guidance.txt_cfg", cfg_scale) != SD_STATUS_OK) {
        code = trsd_fail(error, error_size, "picture options", 3);
    }
    sd_result_t* result = nullptr;
    if (!code && sd_generate_image(context, image_options, &result) != SD_STATUS_OK) {
        code = trsd_fail(error, error_size, "generate", 4);
    }
    if (!code) {
        const sd_tensor_t* image = sd_result_get_image_count(result) ? sd_result_get_image(result, 0) : nullptr;
        if (!image || sd_tensor_type(image) != SD_TENSOR_U8 || sd_tensor_rank(image) < 3) {
            code = trsd_fail(error, error_size, "no picture in the result", 5);
        } else {
            const int channels = static_cast<int>(sd_tensor_dim(image, 0));
            const int image_width = static_cast<int>(sd_tensor_dim(image, 1));
            const int image_height = static_cast<int>(sd_tensor_dim(image, 2));
            if (!stbi_write_png(output_png, image_width, image_height, channels, sd_tensor_data(image), image_width * channels)) {
                if (error && error_size > 0) std::snprintf(error, static_cast<size_t>(error_size), "cannot write %s", output_png);
                code = 6;
            }
        }
    }
    if (result) sd_result_free(result);
    if (image_options) sd_opt_free(options);
    sd_ctx_free(context);
    return code;
}
