# Builds libtechierag_h3.dylib from the carried h3 sources (macOS, Apple Silicon).
# Called by TechieRag.Media.csproj during dotnet build; OUT names the output folder.
CC := clang
OUT ?= build
CFLAGS := -std=c11 -O3 -fPIC -D_DARWIN_C_SOURCE -Wno-everything
OBJCFLAGS := $(CFLAGS) -fobjc-arc
FRAMEWORKS := -framework Foundation -framework Metal \
	-framework MetalPerformanceShaders -framework MetalPerformanceShadersGraph \
	-framework Accelerate
SRC_C := h3.c h3_host.c h3_safetensors.c h3_weights.c h3_text_encoder.c \
	h3_dit_schedule.c h3_dit.c h3_video_vae.c h3_video_encoder.c h3_audio_vae.c \
	h3_ffmpeg.c h3_terminal.c h3_vision_encoder.c h3_multimodal.c techierag_h3.c
SRC_M := h3_metal.m h3_gpu.m h3_tokenizer.m
OBJ := $(addprefix $(OUT)/obj/,$(SRC_C:.c=.o) $(SRC_M:.m=.o))

all: $(OUT)/libtechierag_h3.dylib $(OUT)/h3_shaders.metal

$(OUT)/libtechierag_h3.dylib: $(OBJ)
	$(CC) -dynamiclib -o $@ $^ $(FRAMEWORKS) -licucore -lm -install_name @rpath/libtechierag_h3.dylib

$(OUT)/h3_shaders.metal: h3_shaders.metal
	cp $< $@

$(OUT)/obj/%.o: %.c | $(OUT)/obj
	$(CC) $(CFLAGS) -I. -c $< -o $@

$(OUT)/obj/%.o: %.m | $(OUT)/obj
	$(CC) $(OBJCFLAGS) -I. -c $< -o $@

$(OUT)/obj:
	mkdir -p $@

.PHONY: all
