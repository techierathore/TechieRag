// REQ-RAG-058 / BRD-97: TechieRag.Local's second engine. A flat C entry point over llama.cpp (pinned in
// CMakeLists.txt), so the .NET side binds a handful of plain functions and never the library's structs, whose
// layout changes between releases. Every call that can fail returns a negative number and writes the reason into
// the caller's buffer; nothing here prints, exits or throws across the boundary.
#include "llama.h"

#include <algorithm>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <exception>
#include <cstdlib>
#include <mutex>
#include <string>
#include <vector>

#if defined(_WIN32)
#define TRL_API extern "C" __declspec(dllexport)
#else
#define TRL_API extern "C" __attribute__((visibility("default")))
#endif

namespace {


std::once_flag g_init;
std::atomic<int> g_quiet{1};

void QuietLog(ggml_log_level level, const char * text, void *) {
    if (!g_quiet.load() || level == GGML_LOG_LEVEL_ERROR) {
        std::fputs(text, stderr);
    }
}

void WriteError(char * buffer, int length, const std::string & message) {
    if (buffer == nullptr || length <= 0) {
        return;
    }
    const size_t count = std::min(static_cast<size_t>(length - 1), message.size());
    std::memcpy(buffer, message.data(), count);
    buffer[count] = '\0';
}

struct Session {
    llama_model * model = nullptr;
    llama_context * context = nullptr;
    llama_batch_ext * batch = nullptr;
    llama_sampler * sampler = nullptr;
    const llama_vocab * vocab = nullptr;
    llama_pos position = 0;
    int contextSize = 0;
    std::atomic<bool> cancel{false};
    std::atomic<bool> busy{false};
};

// Every model and session still alive. llama.cpp's Metal back end stops the process (GGML_ASSERT in
// ggml_metal_device_free) when a model is still loaded as its static device list is destroyed at exit, which is how an
// app quits that never disposed its provider, and how UIKit quits any app. FreeAllAtExit, registered with atexit after
// the first model load (so after the device list exists, and so before its destructor runs), frees what is left.
// Allocated once and never destroyed, so it outlives every static destructor.
struct Live {
    std::mutex lock;
    std::vector<Session *> sessions;
    std::vector<llama_model *> models;
};

Live & LiveSet() {
    static Live * live = new Live();
    return *live;
}

template <typename T> void Forget(std::vector<T *> & items, T * item) {
    items.erase(std::remove(items.begin(), items.end(), item), items.end());
}

void FreeSession(Session * session);

void FreeAllAtExit() {
    Live & live = LiveSet();
    std::lock_guard<std::mutex> guard(live.lock);
    std::vector<llama_model *> inUse;
    for (Session * session : live.sessions) {
        session->cancel.store(true);
        if (session->busy.load()) {
            // A generation still runs on another thread: its context and model go with the process.
            inUse.push_back(session->model);
            continue;
        }
        FreeSession(session);
    }
    live.sessions.clear();
    for (llama_model * model : live.models) {
        if (std::find(inUse.begin(), inUse.end(), model) == inUse.end()) {
            llama_model_free(model);
        }
    }
    live.models.clear();
}

struct BusyScope {
    explicit BusyScope(Session * session) : session(session) { session->busy.store(true); }
    ~BusyScope() { session->busy.store(false); }
    Session * session;
};

bool Abort(void * data) {
    return static_cast<Session *>(data)->cancel.load();
}

void FillBatch(Session * session, const llama_token * tokens, int count) {
    llama_batch_ext_clear(session->batch);
    for (int i = 0; i < count; ++i) {
        const int32_t index = llama_batch_ext_add_token(session->batch, 0, tokens[i]);
        const llama_pos pos = session->position + i;
        llama_batch_ext_set_pos(session->batch, index, &pos);
    }
    llama_batch_ext_set_output_logits(session->batch, count - 1, true);
}

}  // namespace

// The version of this entry point; the .NET side refuses a library with another number.
TRL_API int trl_abi_version(void) { return 2; }

// Initialises the engine once per process. quiet = 1 keeps llama.cpp's log to errors only.
TRL_API void trl_init(int quiet) {
    g_quiet.store(quiet);
    std::call_once(g_init, [] {
        llama_log_set(QuietLog, nullptr);
        llama_backend_init();
    });
}

// 1 when this build can offload layers to a graphics processor (Metal on Apple silicon), else 0.
TRL_API int trl_gpu_offload_supported(void) { return llama_supports_gpu_offload() ? 1 : 0; }

// The system line llama.cpp prints (back ends and processor features), for logs and the proof record.
TRL_API int trl_system_info(char * buffer, int length) {
    const char * info = llama_print_system_info();
    WriteError(buffer, length, info == nullptr ? "" : info);
    return info == nullptr ? 0 : static_cast<int>(std::strlen(info));
}

// Loads a GGUF file. gpu_layers: -1 all, 0 none. vocab_only = 1 loads the tokenizer alone (cheap).
TRL_API void * trl_model_load(const char * path, int gpu_layers, int vocab_only, char * error, int error_length) {
    try {
        llama_model_params params = llama_model_default_params();
        params.n_gpu_layers = gpu_layers;
        params.vocab_only = vocab_only != 0;
        llama_model * model = llama_model_load_from_file(path, params);
        if (model == nullptr) {
            WriteError(error, error_length, std::string("llama.cpp could not load the model file ") + path);
            return nullptr;
        }
        static std::once_flag exitHook;
        std::call_once(exitHook, [] { std::atexit(FreeAllAtExit); });
        Live & live = LiveSet();
        std::lock_guard<std::mutex> guard(live.lock);
        live.models.push_back(model);
        return model;
    } catch (const std::exception & exception) {
        WriteError(error, error_length, exception.what());
        return nullptr;
    }
}

TRL_API void trl_model_free(void * model) {
    if (model != nullptr) {
        auto * m = static_cast<llama_model *>(model);
        {
            Live & live = LiveSet();
            std::lock_guard<std::mutex> guard(live.lock);
            Forget(live.models, m);
        }
        llama_model_free(m);
    }
}

// The figures the memory check and the context check use: training context, layers, embedding width, heads.
TRL_API int trl_model_shape(void * model, int * context_train, int * layers, int * embedding, int * heads, int * kv_heads) {
    const auto * m = static_cast<const llama_model *>(model);
    *context_train = llama_model_n_ctx_train(m);
    *layers = llama_model_n_layer(m);
    *embedding = llama_model_n_embd(m);
    *heads = llama_model_n_head(m);
    *kv_heads = llama_model_n_head_kv(m);
    return 0;
}

// A metadata value of the GGUF file, for example general.name or general.license. Returns its length or -1.
TRL_API int trl_model_meta(void * model, const char * key, char * buffer, int length) {
    return llama_model_meta_val_str(static_cast<const llama_model *>(model), key, buffer, static_cast<size_t>(length));
}

// Tokenises as the model sees it. Returns the count; a negative count is the size the buffer needs.
TRL_API int trl_tokenize(void * model, const char * text, int text_length, int * tokens, int max_tokens, int add_special, int parse_special) {
    const llama_vocab * vocab = llama_model_get_vocab(static_cast<const llama_model *>(model));
    return llama_tokenize(vocab, text, text_length, reinterpret_cast<llama_token *>(tokens), max_tokens, add_special != 0, parse_special != 0);
}

// Formats a conversation with the model's own chat template (as llama.cpp recognises it) and opens the assistant's
// turn. Returns the length written or needed; -1 when the model carries no template llama.cpp can apply.
TRL_API int trl_chat_template(void * model, const char ** roles, const char ** contents, int count, char * buffer, int length) {
    const char * tmpl = llama_model_chat_template(static_cast<const llama_model *>(model), nullptr);
    if (tmpl == nullptr) {
        return -1;
    }
    std::vector<llama_chat_message> messages(static_cast<size_t>(count));
    for (int i = 0; i < count; ++i) {
        messages[static_cast<size_t>(i)] = {roles[i], contents[i]};
    }
    return llama_chat_apply_template(tmpl, messages.data(), messages.size(), true, buffer, length);
}

// Creates a generation session on a loaded model with its own context of context_size tokens.
TRL_API void * trl_session_new(void * model, int context_size, int threads, char * error, int error_length) {
    try {
        auto * session = new Session();
        session->model = static_cast<llama_model *>(model);
        session->vocab = llama_model_get_vocab(session->model);
        llama_context_params params = llama_context_default_params();
        params.n_ctx = static_cast<uint32_t>(context_size);
        params.n_batch = static_cast<uint32_t>(context_size);
        params.n_ubatch = 512;
        params.n_seq_max = 1;
        if (threads > 0) {
            params.n_threads = threads;
            params.n_threads_batch = threads;
        }
        params.abort_callback = Abort;
        params.abort_callback_data = session;
        session->context = llama_init_from_model(session->model, params);
        if (session->context == nullptr) {
            WriteError(error, error_length, "llama.cpp could not create a context of " + std::to_string(context_size) + " tokens");
            delete session;
            return nullptr;
        }
        session->contextSize = static_cast<int>(llama_n_ctx(session->context));
        session->batch = llama_batch_ext_init(session->context);
        Live & live = LiveSet();
        std::lock_guard<std::mutex> guard(live.lock);
        live.sessions.push_back(session);
        return session;
    } catch (const std::exception & exception) {
        WriteError(error, error_length, exception.what());
        return nullptr;
    }
}

namespace {
void FreeSession(Session * session) {
    if (session->sampler != nullptr) llama_sampler_free(session->sampler);
    if (session->batch != nullptr) llama_batch_ext_free(session->batch);
    if (session->context != nullptr) llama_free(session->context);
    delete session;
}
}  // namespace

TRL_API void trl_session_free(void * handle) {
    auto * session = static_cast<Session *>(handle);
    if (session == nullptr) {
        return;
    }
    {
        Live & live = LiveSet();
        std::lock_guard<std::mutex> guard(live.lock);
        Forget(live.sessions, session);
    }
    FreeSession(session);
}

// Loads a LoRA adapter (GGUF) made for this model. The adapter lives as long as the model.
TRL_API void * trl_lora_load(void * model, const char * path, char * error, int error_length) {
    llama_adapter_lora * adapter = llama_adapter_lora_init(static_cast<llama_model *>(model), path);
    if (adapter == nullptr) {
        WriteError(error, error_length, std::string("llama.cpp could not load the LoRA adapter ") + path + " on this model");
    }
    return adapter;
}

// Applies one adapter at a scale to a session, or clears adapters when adapter is null.
TRL_API int trl_lora_apply(void * handle, void * adapter, float scale) {
    auto * session = static_cast<Session *>(handle);
    if (adapter == nullptr) {
        return llama_set_adapters_lora(session->context, nullptr, 0, nullptr);
    }
    auto * one = static_cast<llama_adapter_lora *>(adapter);
    return llama_set_adapters_lora(session->context, &one, 1, &scale);
}

// Asks a running generation (prompt or token) to stop; the call in progress returns 2.
TRL_API void trl_cancel(void * handle) {
    static_cast<Session *>(handle)->cancel.store(true);
}

// Starts a generation: clears the context, builds the sampler and reads the prompt.
// top_k 0 = off; seed < 0 = random; grammar (GBNF, start rule "root"), when not null or empty, holds the answer to it
// (TechieRag.Local builds it from the typed answer's JSON schema).
// Returns 0, 1 when the prompt does not fit, 2 when cancelled, or a negative error.
TRL_API int trl_generate_begin(void * handle, const int * tokens, int count, float temperature, float top_p, int top_k,
                               long long seed, float frequency_penalty, float presence_penalty, const char * grammar, char * error, int error_length) {
    auto * session = static_cast<Session *>(handle);
    BusyScope busy(session);
    session->cancel.store(false);
    if (count <= 0) {
        WriteError(error, error_length, "the prompt is empty");
        return -1;
    }
    if (count >= session->contextSize) {
        WriteError(error, error_length, "the prompt takes " + std::to_string(count) + " tokens and the context holds " + std::to_string(session->contextSize));
        return 1;
    }
    llama_memory_clear(llama_get_memory(session->context), true);
    session->position = 0;
    if (session->sampler != nullptr) {
        llama_sampler_free(session->sampler);
    }
    session->sampler = llama_sampler_chain_init(llama_sampler_chain_default_params());
    if (grammar != nullptr && grammar[0] != '\0') {
        llama_sampler * constrained = llama_sampler_init_grammar(session->vocab, grammar, "root");
        if (constrained == nullptr) {
            WriteError(error, error_length, "llama.cpp refused the answer's grammar");
            return -2;
        }
        llama_sampler_chain_add(session->sampler, constrained);
    }
    if (frequency_penalty != 0.0f || presence_penalty != 0.0f) {
        llama_sampler_chain_add(session->sampler, llama_sampler_init_penalties(llama_vocab_n_tokens(session->vocab), 64, 1.0f, frequency_penalty, presence_penalty));
    }
    if (temperature <= 0.0f) {
        llama_sampler_chain_add(session->sampler, llama_sampler_init_greedy());
    } else {
        if (top_k > 0) llama_sampler_chain_add(session->sampler, llama_sampler_init_top_k(top_k));
        if (top_p > 0.0f && top_p < 1.0f) llama_sampler_chain_add(session->sampler, llama_sampler_init_top_p(top_p, 1));
        llama_sampler_chain_add(session->sampler, llama_sampler_init_temp(temperature));
        llama_sampler_chain_add(session->sampler, llama_sampler_init_dist(seed < 0 ? LLAMA_DEFAULT_SEED : static_cast<uint32_t>(seed)));
    }
    FillBatch(session, reinterpret_cast<const llama_token *>(tokens), count);
    const int32_t result = llama_process(session->context, LLAMA_PROCESS_TYPE_DECODE, session->batch);
    if (result != 0) {
        WriteError(error, error_length, result == 2 ? "cancelled" : "llama.cpp could not read the prompt (code " + std::to_string(result) + ")");
        return result == 2 ? 2 : (result == 1 ? 1 : -3);
    }
    session->position += count;
    return 0;
}

// Generates one token and writes its text bytes (possibly part of a UTF-8 character) into piece.
// Returns 0 with *piece_length set, 3 at the model's end token, 1 when the context is full, 2 when cancelled,
// or a negative error.
TRL_API int trl_generate_next(void * handle, char * piece, int piece_capacity, int * piece_length) {
    auto * session = static_cast<Session *>(handle);
    BusyScope busy(session);
    *piece_length = 0;
    if (session->cancel.load()) {
        return 2;
    }
    if (session->position >= session->contextSize) {
        return 1;
    }
    const llama_token token = llama_sampler_sample(session->sampler, session->context, -1);
    if (llama_vocab_is_eog(session->vocab, token)) {
        return 3;
    }
    const int written = llama_token_to_piece(session->vocab, token, piece, piece_capacity, 0, false);
    if (written < 0) {
        return -4;
    }
    *piece_length = written;
    FillBatch(session, &token, 1);
    const int32_t result = llama_process(session->context, LLAMA_PROCESS_TYPE_DECODE, session->batch);
    if (result == 2) return 2;
    if (result == 1) return 1;
    if (result != 0) return -3;
    session->position += 1;
    return 0;
}
