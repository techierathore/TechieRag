# REQ-RAG-058 / BRD-97: builds libtechierag_llama (.dylib / .so / .dll), TechieRag.Local's GGUF engine: llama.cpp,
# with its ggml (Metal on Apple silicon, CPU elsewhere in this build), linked statically into one library behind
# TechieRag's flat entry point (techierag_llama.cpp).
#
# The source is the pinned release archive below, fetched by URL and checked by SHA-256, so the build is the same on
# every machine and needs no copy kept anywhere. TECHIERAG_LLAMA_ARCHIVE may name a local copy of that same archive
# (a download cache); it is checked against the same SHA-256, so it can never be anything else.
cmake_minimum_required(VERSION 3.20)

# REQ-RAG-195: TECHIERAG_LLAMA_MACCATALYST=ON builds the same library for Mac Catalyst (arm64, the macabi target of the
# macOS SDK). Every compiler and the assembler get the target, since the embedded Metal shaders are assembled; MetalKit
# is taken from the SDK's iOSSupport frameworks; ggml's BLAS back end is left out (the CPU back end still uses
# Accelerate). Set before project(), so the compiler checks already run for Catalyst.
option(TECHIERAG_LLAMA_MACCATALYST "Build for Mac Catalyst (arm64)" OFF)
if(TECHIERAG_LLAMA_MACCATALYST)
    set(CMAKE_OSX_SYSROOT macosx CACHE STRING "" FORCE)
    set(CMAKE_OSX_ARCHITECTURES arm64 CACHE STRING "" FORCE)
    set(_catalyst_target "-target arm64-apple-ios15.0-macabi")
    foreach(_lang C CXX OBJC ASM)
        set(CMAKE_${_lang}_FLAGS "${CMAKE_${_lang}_FLAGS} ${_catalyst_target}" CACHE STRING "" FORCE)
    endforeach()
    set(CMAKE_SHARED_LINKER_FLAGS "${CMAKE_SHARED_LINKER_FLAGS} ${_catalyst_target}" CACHE STRING "" FORCE)
    set(GGML_BLAS OFF CACHE BOOL "" FORCE)
endif()

project(techierag_llama C CXX)

if(TECHIERAG_LLAMA_MACCATALYST)
    execute_process(COMMAND xcrun --sdk macosx --show-sdk-path OUTPUT_VARIABLE _sdk OUTPUT_STRIP_TRAILING_WHITESPACE)
    list(PREPEND CMAKE_FRAMEWORK_PATH "${_sdk}/System/iOSSupport/System/Library/Frameworks")
endif()

set(TECHIERAG_LLAMA_VERSION "v1.2.0")
set(TECHIERAG_LLAMA_SHA256 "37b7738ab4410424bc0534720c39b9cfd0157f2ee99f971b2428f512c386f895")
set(TECHIERAG_LLAMA_URL "https://github.com/ggml-org/llama.cpp/archive/refs/tags/${TECHIERAG_LLAMA_VERSION}.tar.gz")
set(TECHIERAG_LLAMA_ARCHIVE "" CACHE FILEPATH "A local copy of the pinned llama.cpp archive (optional)")

set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_COMMON OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_SERVER OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_APP OFF CACHE BOOL "" FORCE)
set(LLAMA_OPENSSL OFF CACHE BOOL "" FORCE)
set(LLAMA_CONNECT OFF CACHE BOOL "" FORCE)
# A package runs on other machines than the one that built it: no -mcpu=native.
set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
if(APPLE)
    set(GGML_METAL ON CACHE BOOL "" FORCE)
    # The Metal shaders are compiled into the library, so no .metal file travels beside it.
    set(GGML_METAL_EMBED_LIBRARY ON CACHE BOOL "" FORCE)
endif()

if(TECHIERAG_LLAMA_ARCHIVE AND EXISTS "${TECHIERAG_LLAMA_ARCHIVE}")
    set(_llama_urls "${TECHIERAG_LLAMA_ARCHIVE}")
else()
    set(_llama_urls "${TECHIERAG_LLAMA_URL}")
endif()

include(FetchContent)
FetchContent_Declare(llama
    URL ${_llama_urls}
    URL_HASH SHA256=${TECHIERAG_LLAMA_SHA256}
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)
FetchContent_MakeAvailable(llama)

add_library(techierag_llama SHARED techierag_llama.cpp)
target_link_libraries(techierag_llama PRIVATE llama)
set_target_properties(techierag_llama PROPERTIES CXX_STANDARD 17 CXX_VISIBILITY_PRESET hidden VISIBILITY_INLINES_HIDDEN ON)
if(APPLE)
    # Only TechieRag's entry points leave the library, so it never clashes with another ggml in the same app
    # (TechieRag.Media carries one for stable-diffusion.cpp).
    target_link_options(techierag_llama PRIVATE "-Wl,-exported_symbol,_trl_*")
    set_target_properties(techierag_llama PROPERTIES INSTALL_NAME_DIR "@rpath")
endif()
