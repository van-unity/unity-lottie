#include "thorvg_capi.h"

#include <cstdint>
#include <cstdio>
#include <cstring>
#include <vector>

namespace
{
constexpr uint32_t Width = 32;
constexpr uint32_t Height = 32;
constexpr char SlotId[] = "dynamic_size";
constexpr char Composition[] =
    "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":32,\"h\":32,"
    "\"slots\":{\"dynamic_size\":{\"p\":{\"a\":0,\"k\":[12,12]}}},"
    "\"layers\":[{\"ddd\":0,\"ind\":1,\"ty\":4,\"ip\":0,\"op\":2,\"st\":0,"
    "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0},"
    "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]},"
    "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[{\"ty\":\"rc\","
    "\"p\":{\"a\":0,\"k\":[16,16]},\"s\":{\"a\":0,\"k\":[12,12],"
    "\"sid\":\"dynamic_size\"},\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\","
    "\"c\":{\"a\":0,\"k\":[1,0,0,1]},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
constexpr char EnlargedSlot[] =
    "{\"dynamic_size\":{\"p\":{\"a\":0,\"k\":[28,28]}}}";

bool require(Tvg_Result result, const char* operation)
{
    if (result == TVG_RESULT_SUCCESS) return true;
    std::fprintf(stderr, "%s failed with ThorVG result %d\n", operation, static_cast<int>(result));
    return false;
}

bool render(Tvg_Canvas canvas, Tvg_Animation animation)
{
    auto frameResult = tvg_animation_set_frame(animation, 0.0f);
    if (frameResult != TVG_RESULT_SUCCESS &&
        frameResult != TVG_RESULT_INSUFFICIENT_CONDITION) {
        return require(frameResult, "frame");
    }
    return require(tvg_canvas_update(canvas), "update") &&
           require(tvg_canvas_draw(canvas, true), "draw") &&
           require(tvg_canvas_sync(canvas), "sync");
}

uint32_t opaquePixels(const std::vector<uint32_t>& pixels)
{
    uint32_t count = 0;
    for (uint32_t pixel : pixels) {
        if ((pixel >> 24) != 0) ++count;
    }
    return count;
}

uint64_t pixelHash(const std::vector<uint32_t>& pixels)
{
    uint64_t hash = 1469598103934665603ull;
    for (uint32_t pixel : pixels) {
        hash ^= pixel;
        hash *= 1099511628211ull;
    }
    return hash;
}
}

int main()
{
    if (!require(tvg_engine_init(0), "engine init")) return 1;
    auto canvas = tvg_swcanvas_create(TVG_ENGINE_OPTION_DEFAULT);
    auto animation = tvg_lottie_animation_new();
    if (!canvas || !animation) {
        std::fputs("ThorVG allocation failed\n", stderr);
        return 1;
    }

    std::vector<uint32_t> pixels(Width * Height);
    auto picture = tvg_animation_get_picture(animation);
    if (!require(tvg_swcanvas_set_target(
            canvas,
            pixels.data(),
            Width,
            Width,
            Height,
            TVG_COLORSPACE_ABGR8888S),
            "target") ||
        !require(tvg_picture_load_data(
            picture,
            Composition,
            static_cast<uint32_t>(std::strlen(Composition)),
            "lottie+json",
            nullptr,
            true),
            "load") ||
        !require(tvg_picture_set_size(picture, Width, Height), "picture size") ||
        !require(tvg_canvas_add(canvas, picture), "canvas add") ||
        !render(canvas, animation)) {
        return 1;
    }

    uint32_t baselineOpaque = opaquePixels(pixels);
    uint64_t baselineHash = pixelHash(pixels);
    uint32_t slot = tvg_lottie_animation_gen_slot(animation, EnlargedSlot);
    if (slot == 0 || !require(tvg_lottie_animation_apply_slot(animation, slot), "slot apply") ||
        !render(canvas, animation)) {
        return 1;
    }

    uint32_t enlargedOpaque = opaquePixels(pixels);
    uint64_t enlargedHash = pixelHash(pixels);
    require(tvg_lottie_animation_apply_slot(animation, 0), "slot reset");
    require(tvg_lottie_animation_del_slot(animation, slot), "slot delete");
    tvg_canvas_destroy(canvas);
    tvg_animation_del(animation);
    tvg_engine_term();

    if (baselineOpaque == 0 || enlargedOpaque <= baselineOpaque || enlargedHash == baselineHash) {
        std::fprintf(
            stderr,
            "ThorVG geometry-slot smoke failed: baseline=%u enlarged=%u\n",
            baselineOpaque,
            enlargedOpaque);
        return 1;
    }
    std::printf(
        "ThorVG geometry-slot smoke passed: baseline=%u enlarged=%u slot=%s\n",
        baselineOpaque,
        enlargedOpaque,
        SlotId);
    return 0;
}
