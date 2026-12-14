#include "thorvg_capi.h"

#include <cstdint>
#include <cstdio>
#include <string>
#include <vector>

namespace
{
constexpr uint32_t Width = 220;
constexpr uint32_t Height = 220;

std::string glyph(const char* character)
{
    return std::string("{\"ch\":\"") + character +
        "\",\"size\":100,\"style\":\"Regular\",\"w\":20,"
        "\"fFamily\":\"Smoke\",\"data\":{\"shapes\":[{\"ty\":\"gr\","
        "\"it\":[{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":{"
        "\"i\":[[0,0],[0,0],[0,0],[0,0]],"
        "\"o\":[[0,0],[0,0],[0,0],[0,0]],"
        "\"v\":[[0,0],[16,0],[16,-18],[0,-18]],\"c\":true}}}]}]}}";
}

std::string composition()
{
    std::string chars = glyph("A") + ',' + glyph(" ") + ',' + glyph("B") + ',' +
        glyph("C") + ',' + glyph("\\uE000") + ',' + glyph("\\uDB80\\uDC00") +
        ',' + glyph("D");
    return std::string(
        "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":220,\"h\":220,"
        "\"fonts\":{\"list\":[{\"fName\":\"Smoke\",\"fFamily\":\"Smoke\","
        "\"fStyle\":\"Regular\",\"ascent\":75,\"origin\":0}]},\"chars\":[") + chars +
        "],\"layers\":[{\"ddd\":0,\"ty\":5,\"ind\":1,\"nm\":\"Unicode smoke\","
        "\"sr\":1,\"st\":0,\"ip\":0,\"op\":2,\"ks\":{"
        "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0},"
        "\"p\":{\"a\":0,\"k\":[20,50,0]},\"a\":{\"a\":0,\"k\":[0,0,0]},"
        "\"s\":{\"a\":0,\"k\":[100,100,100]}},\"t\":{\"d\":{\"k\":[{"
        "\"t\":0,\"s\":{\"s\":100,\"f\":\"Smoke\","
        "\"t\":\"A B\\rC\\uE000\\uDB80\\uDC00 \\uD83D\\uDE00D\","
        "\"j\":0,\"tr\":0,\"lh\":36,\"ls\":0,\"fc\":[1,1,1],"
        "\"sc\":[0,0,0],\"sw\":0,\"of\":false,\"ps\":[0,0],\"sz\":[80,180]}}]},"
        "\"a\":[{\"s\":{\"r\":2,\"b\":1,\"sh\":1,\"rn\":0,"
        "\"s\":{\"a\":0,\"k\":9},\"e\":{\"a\":0,\"k\":10},"
        "\"o\":{\"a\":0,\"k\":0},\"a\":{\"a\":0,\"k\":100},"
        "\"sm\":{\"a\":0,\"k\":0}},\"a\":{\"fc\":{\"a\":0,\"k\":[1,0,0]}}}]}}]}";
}

bool require(Tvg_Result result, const char* operation)
{
    if (result == TVG_RESULT_SUCCESS) return true;
    std::fprintf(stderr, "%s failed with ThorVG result %d\n", operation, static_cast<int>(result));
    return false;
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
    std::string json = composition();
    std::vector<uint32_t> pixels(Width * Height);
    if (!require(tvg_swcanvas_set_target(
            canvas,
            pixels.data(),
            Width,
            Width,
            Height,
            TVG_COLORSPACE_ABGR8888S),
            "target") ||
        !require(tvg_picture_load_data(
            tvg_animation_get_picture(animation),
            json.c_str(),
            static_cast<uint32_t>(json.size()),
            "lottie+json",
            nullptr,
            true),
            "load")) {
        return 1;
    }
    auto picture = tvg_animation_get_picture(animation);
    if (!require(tvg_picture_set_size(picture, Width, Height), "picture size") ||
        !require(tvg_canvas_add(canvas, picture), "canvas add")) {
        return 1;
    }
    auto frameResult = tvg_animation_set_frame(animation, 0.0f);
    if (frameResult != TVG_RESULT_SUCCESS &&
        frameResult != TVG_RESULT_INSUFFICIENT_CONDITION) {
        require(frameResult, "frame");
        return 1;
    }
    if (!require(tvg_canvas_update(canvas), "update") ||
        !require(tvg_canvas_draw(canvas, true), "draw") ||
        !require(tvg_canvas_sync(canvas), "sync")) {
        return 1;
    }

    uint32_t opaquePixels = 0;
    uint32_t redPixels = 0;
    for (uint32_t pixel : pixels) {
        auto red = static_cast<uint8_t>(pixel & 0xffu);
        auto green = static_cast<uint8_t>((pixel >> 8) & 0xffu);
        auto blue = static_cast<uint8_t>((pixel >> 16) & 0xffu);
        auto alpha = static_cast<uint8_t>((pixel >> 24) & 0xffu);
        if (alpha != 0) ++opaquePixels;
        if (alpha > 32 && red > 160 && green < 80 && blue < 80) ++redPixels;
    }

    tvg_canvas_destroy(canvas);
    tvg_animation_del(animation);
    tvg_engine_term();
    if (opaquePixels == 0 || redPixels == 0) {
        std::fprintf(
            stderr,
            "Unicode selector smoke failed: opaque=%u red=%u\n",
            opaquePixels,
            redPixels);
        return 1;
    }
    std::printf(
        "ThorVG Unicode selector smoke passed: opaque=%u red=%u\n",
        opaquePixels,
        redPixels);
    return 0;
}
