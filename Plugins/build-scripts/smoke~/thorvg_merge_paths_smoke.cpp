#include "thorvg_capi.h"

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <string>
#include <vector>

namespace
{
constexpr uint32_t Width = 96;
constexpr uint32_t Height = 64;

bool require(Tvg_Result result, const char* operation)
{
    if (result == TVG_RESULT_SUCCESS) return true;
    std::fprintf(stderr, "%s failed with ThorVG result %d\n", operation, static_cast<int>(result));
    return false;
}

std::string transform(float x, float y)
{
    return "{\"ty\":\"tr\",\"p\":{\"a\":0,\"k\":[" + std::to_string(x) + ',' +
        std::to_string(y) + "]},\"a\":{\"a\":0,\"k\":[0,0]}," +
        "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
        "\"o\":{\"a\":0,\"k\":100}}";
}

std::string layerTransform()
{
    return std::string("{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0},") +
        "\"p\":{\"a\":0,\"k\":[0,0,0]},\"a\":{\"a\":0,\"k\":[0,0,0]}," +
        "\"s\":{\"a\":0,\"k\":[100,100,100]}}";
}

std::string shapeComposition(const std::string& shapes)
{
    return "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":96,\"h\":64," +
        std::string("\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"ks\":") +
        layerTransform() + ",\"shapes\":[" + shapes + "]}]}";
}

std::string composition(int mode)
{
    const std::string first =
        "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
        std::string("\"s\":{\"a\":0,\"k\":[40,32]},\"r\":{\"a\":0,\"k\":0}}") ;
    const std::string groupedEllipse =
        "{\"ty\":\"gr\",\"it\":[{\"ty\":\"el\",\"p\":{\"a\":0,\"k\":[0,0]}," +
        std::string("\"s\":{\"a\":0,\"k\":[40,32]}},") + transform(52, 32) + "]}";
    const std::string shapes = first + ',' + groupedEllipse +
        ",{\"ty\":\"mm\",\"mm\":" + std::to_string(mode) + "}," +
        "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,1,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":4}," +
        "\"lc\":1,\"lj\":1,\"ml\":4}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
    return shapeComposition(shapes);
}

std::string singleOperandComposition(int mode)
{
    const std::string shapes =
        "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[48,32]}," +
        std::string("\"s\":{\"a\":0,\"k\":[40,32]},\"r\":{\"a\":0,\"k\":0}},") +
        "{\"ty\":\"mm\",\"mm\":" + std::to_string(mode) + "}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
    return shapeComposition(shapes);
}

std::string trimmedComposition()
{
    const std::string shapes =
        "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":{" +
        std::string("\"i\":[[0,0],[0,0]],\"o\":[[0,0],[0,0]],") +
        "\"v\":[[12,32],[84,32]],\"c\":false}}}," +
        "{\"ty\":\"tm\",\"s\":{\"a\":0,\"k\":0},\"e\":{\"a\":0,\"k\":50}," +
        "\"o\":{\"a\":0,\"k\":0},\"m\":1}," +
        "{\"ty\":\"mm\",\"mm\":1}," +
        "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,1,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":4}," +
        "\"lc\":1,\"lj\":1,\"ml\":4}";
    return shapeComposition(shapes);
}

std::string repeatedComposition()
{
    const std::string shapes =
        "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[30,32]}," +
        std::string("\"s\":{\"a\":0,\"k\":[40,28]},\"r\":{\"a\":0,\"k\":0}},") +
        "{\"ty\":\"rp\",\"c\":{\"a\":0,\"k\":2},\"o\":{\"a\":0,\"k\":0},\"m\":1," +
        "\"tr\":{\"p\":{\"a\":0,\"k\":[20,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
        "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
        "\"so\":{\"a\":0,\"k\":100},\"eo\":{\"a\":0,\"k\":100}}}," +
        "{\"ty\":\"mm\",\"mm\":2}," +
        "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,1,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":4}," +
        "\"lc\":1,\"lj\":1,\"ml\":4}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
    return shapeComposition(shapes);
}

std::string transformedRepeatedComposition()
{
    const std::string group =
        "{\"ty\":\"gr\",\"it\":[" +
        std::string("{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]},") +
        "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
        "{\"ty\":\"rp\",\"c\":{\"a\":0,\"k\":2},\"o\":{\"a\":0,\"k\":0},\"m\":1," +
        "\"tr\":{\"p\":{\"a\":0,\"k\":[20,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
        "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
        "\"so\":{\"a\":0,\"k\":100},\"eo\":{\"a\":0,\"k\":100}}}," +
        "{\"ty\":\"mm\",\"mm\":1}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
        "{\"ty\":\"tr\",\"p\":{\"a\":0,\"k\":[20,32]},\"a\":{\"a\":0,\"k\":[0,0]}," +
        "\"s\":{\"a\":0,\"k\":[150,100]},\"r\":{\"a\":0,\"k\":0}," +
        "\"o\":{\"a\":0,\"k\":100}}]}";
    return shapeComposition(group);
}

std::string nestedTrimmedComposition()
{
    const std::string group =
        "{\"ty\":\"gr\",\"it\":[" +
        std::string("{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":{") +
        "\"i\":[[0,0],[0,0]],\"o\":[[0,0],[0,0]]," +
        "\"v\":[[12,32],[84,32]],\"c\":false}}}," +
        "{\"ty\":\"tm\",\"s\":{\"a\":0,\"k\":0},\"e\":{\"a\":0,\"k\":50}," +
        "\"o\":{\"a\":0,\"k\":0},\"m\":1}," + transform(0, 0) + "]}";
    return shapeComposition(group +
        ",{\"ty\":\"mm\",\"mm\":1}," +
        "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,1,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":4}," +
        "\"lc\":1,\"lj\":1,\"ml\":4}");
}

std::string nestedRepeatedComposition()
{
    const std::string group =
        "{\"ty\":\"gr\",\"it\":[" +
        std::string("{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[20,32]},") +
        "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
        "{\"ty\":\"rp\",\"c\":{\"a\":0,\"k\":2},\"o\":{\"a\":0,\"k\":0},\"m\":1," +
        "\"tr\":{\"p\":{\"a\":0,\"k\":[24,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
        "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
        "\"so\":{\"a\":0,\"k\":100},\"eo\":{\"a\":0,\"k\":100}}}," +
        transform(0, 0) + "]}";
    return shapeComposition(group +
        ",{\"ty\":\"mm\",\"mm\":2}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":1}");
}

std::string evenOddComposition()
{
    const std::string group =
        "{\"ty\":\"gr\",\"it\":[" +
        std::string("{\"ty\":\"el\",\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[48,48]}},") +
        "{\"ty\":\"el\",\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[20,20]}}," +
        transform(48, 32) + "]}";
    const std::string shapes = group +
        ",{\"ty\":\"mm\",\"mm\":2}," +
        "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
        "\"o\":{\"a\":0,\"k\":100},\"r\":2}";
    return shapeComposition(shapes);
}

bool render(const std::string& json, std::vector<uint32_t>& pixels)
{
    auto canvas = tvg_swcanvas_create(TVG_ENGINE_OPTION_DEFAULT);
    auto animation = tvg_lottie_animation_new();
    if (!canvas || !animation) return false;
    bool ok = require(tvg_swcanvas_set_target(canvas, pixels.data(), Width, Width, Height,
                                              TVG_COLORSPACE_ABGR8888S), "target") &&
        require(tvg_picture_load_data(tvg_animation_get_picture(animation), json.c_str(),
                                      static_cast<uint32_t>(json.size()), "lottie+json", nullptr, true), "load");
    auto picture = tvg_animation_get_picture(animation);
    ok = ok && require(tvg_picture_set_size(picture, Width, Height), "picture size") &&
        require(tvg_canvas_add(canvas, picture), "canvas add");
    if (ok) {
        auto frame = tvg_animation_set_frame(animation, 0.0f);
        ok = (frame == TVG_RESULT_SUCCESS || frame == TVG_RESULT_INSUFFICIENT_CONDITION) &&
            require(tvg_canvas_update(canvas), "update") && require(tvg_canvas_draw(canvas, true), "draw") &&
            require(tvg_canvas_sync(canvas), "sync");
    }
    tvg_canvas_destroy(canvas);
    tvg_animation_del(animation);
    return ok;
}

uint8_t red(uint32_t pixel) { return static_cast<uint8_t>(pixel & 0xffu); }
uint8_t green(uint32_t pixel) { return static_cast<uint8_t>((pixel >> 8) & 0xffu); }
uint8_t alpha(uint32_t pixel) { return static_cast<uint8_t>((pixel >> 24) & 0xffu); }
uint32_t at(const std::vector<uint32_t>& pixels, uint32_t x, uint32_t y) { return pixels[y * Width + x]; }

bool visible(const std::vector<uint32_t>& pixels, uint32_t x, uint32_t y)
{
    return alpha(at(pixels, x, y)) > 200;
}
}

int main()
{
    if (!require(tvg_engine_init(0), "engine init")) return 1;
    const bool expected[5][3] = {
        {true, true, true},
        {true, true, true},
        {true, false, false},
        {false, true, false},
        {true, false, true}
    };
    std::vector<uint32_t> pixels(Width * Height);
    for (int mode = 1; mode <= 5; ++mode) {
        std::fill(pixels.begin(), pixels.end(), 0u);
        if (!render(composition(mode), pixels)) return 1;
        const bool actual[3] = {visible(pixels, 20, 32), visible(pixels, 42, 32), visible(pixels, 62, 32)};
        for (int sample = 0; sample < 3; ++sample) {
            if (actual[sample] != expected[mode - 1][sample]) {
                std::fprintf(stderr, "merge mode %d sample %d mismatch: got %d expected %d\n",
                             mode, sample, actual[sample], expected[mode - 1][sample]);
                return 1;
            }
        }
        auto seam = at(pixels, 32, 32);
        if (mode == 1 && !(green(seam) > 180 && red(seam) < 80)) {
            std::fprintf(stderr, "merge mode did not retain operand stroke seam: %#x\n", seam);
            return 1;
        }
        if (mode == 2 && !(red(seam) > 180 && green(seam) < 80)) {
            std::fprintf(stderr, "union mode retained an internal stroke seam: %#x\n", seam);
            return 1;
        }
    }

    const bool singleExpected[5] = {true, true, false, false, true};
    for (int mode = 1; mode <= 5; ++mode) {
        std::fill(pixels.begin(), pixels.end(), 0u);
        if (!render(singleOperandComposition(mode), pixels)) return 1;
        auto actual = visible(pixels, 48, 32);
        if (actual != singleExpected[mode - 1]) {
            std::fprintf(stderr, "single-operand merge mode %d mismatch: got %d expected %d\n",
                         mode, actual, singleExpected[mode - 1]);
            return 1;
        }
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(trimmedComposition(), pixels)) return 1;
    if (!visible(pixels, 24, 32) || visible(pixels, 72, 32)) {
        std::fprintf(stderr, "trim-before-merge failed: retained=%d removed=%d\n",
                     visible(pixels, 24, 32), visible(pixels, 72, 32));
        return 1;
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(repeatedComposition(), pixels)) return 1;
    auto repeatedSeam = at(pixels, 30, 32);
    if (!(red(repeatedSeam) > 180 && green(repeatedSeam) < 80)) {
        std::fprintf(stderr, "repeater-before-merge retained an internal stroke seam: %#x\n", repeatedSeam);
        return 1;
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(transformedRepeatedComposition(), pixels)) return 1;
    if (!visible(pixels, 20, 32) || !visible(pixels, 50, 32) || visible(pixels, 38, 32)) {
        std::fprintf(stderr, "transformed repeater-before-merge failed: first=%d second=%d unscaled=%d\n",
                     visible(pixels, 20, 32), visible(pixels, 50, 32), visible(pixels, 38, 32));
        std::fprintf(stderr, "visible x samples:");
        for (uint32_t x = 0; x < Width; ++x) {
            if (visible(pixels, x, 32)) std::fprintf(stderr, " %u", x);
        }
        std::fputc('\n', stderr);
        return 1;
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(nestedTrimmedComposition(), pixels)) return 1;
    if (!visible(pixels, 24, 32) || visible(pixels, 72, 32)) {
        std::fprintf(stderr, "nested trim-before-outer-merge failed: retained=%d removed=%d\n",
                     visible(pixels, 24, 32), visible(pixels, 72, 32));
        return 1;
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(nestedRepeatedComposition(), pixels)) return 1;
    if (!visible(pixels, 20, 32) || !visible(pixels, 44, 32)) {
        std::fprintf(stderr, "nested repeater-before-outer-merge failed: first=%d second=%d\n",
                     visible(pixels, 20, 32), visible(pixels, 44, 32));
        return 1;
    }

    std::fill(pixels.begin(), pixels.end(), 0u);
    if (!render(evenOddComposition(), pixels)) return 1;
    if (visible(pixels, 48, 32) || !visible(pixels, 30, 32)) {
        std::fprintf(stderr, "even-odd grouped merge semantics failed: center=%d ring=%d\n",
                     visible(pixels, 48, 32), visible(pixels, 30, 32));
        return 1;
    }

    tvg_engine_term();
    std::puts("ThorVG merge-path smoke passed: modes=1..5, single-operands, subtract-order, group-transform, adaptive-cubic, fill-rule, trim, repeater, repeater-transform, nested-group-modifiers, stroke-boundary");
    return 0;
}
