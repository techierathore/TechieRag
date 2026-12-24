#import <Foundation/Foundation.h>
#import <Metal/Metal.h>

#include "h3_metal.h"

#include <stdio.h>
#include <string.h>

static void h3_copy_string(char *destination, size_t size, NSString *value) {
    if (!destination || !size) return;
    const char *source = value ? value.UTF8String : "unknown";
    snprintf(destination, size, "%s", source ? source : "unknown");
}

int h3_metal_probe(h3_device_info *info, char *error, size_t error_size) {
    if (!info) return 0;
    memset(info, 0, sizeof(*info));
    @autoreleasepool {
        id<MTLDevice> device = MTLCreateSystemDefaultDevice();
        if (!device) {
            if (error && error_size) snprintf(error, error_size, "no Metal device available");
            return 0;
        }
        h3_copy_string(info->name, sizeof(info->name), device.name);
        if (@available(macOS 14.0, *)) {
            h3_copy_string(info->architecture, sizeof(info->architecture),
                           device.architecture.name);
        } else {
            h3_copy_string(info->architecture, sizeof(info->architecture), @"unknown");
        }
        info->physical_memory = NSProcessInfo.processInfo.physicalMemory;
        info->recommended_working_set = device.recommendedMaxWorkingSetSize;
        info->max_buffer_length = device.maxBufferLength;
        info->unified_memory = device.hasUnifiedMemory ? 1 : 0;
        for (int family = 10; family >= 1; family--) {
            MTLGPUFamily candidate = (MTLGPUFamily)(1000 + family);
            if ([device supportsFamily:candidate]) {
                info->apple_gpu_family = family;
                break;
            }
        }
        if (@available(macOS 26.0, *)) {
            // 5002 is MTLGPUFamilyMetal4. Written as a number so this file also builds with an Apple SDK older
            // than macOS 26, which does not know the name (GitHub's macos-15 machines, 24 Dec 2026).
            info->metal4 = [device supportsFamily:(MTLGPUFamily)5002] ? 1 : 0;
        }
    }
    return 1;
}
