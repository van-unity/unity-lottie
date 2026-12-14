#include "thorvg_capi.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <set>
#include <thread>
#include <vector>

namespace
{
constexpr uint32_t Width = 96;
constexpr uint32_t Height = 96;
constexpr int CanvasCount = 4;
constexpr int FrameCount = 60;
constexpr int IterationCount = 360;
constexpr std::array<uint32_t, 16> ImagePixels = {
    0xff0000ffu, 0xff00ff00u, 0xffff0000u, 0xff00ffffu,
    0xffffff00u, 0xffff00ffu, 0xffffffffu, 0xff000000u,
    0xffff0000u, 0xff00ffffu, 0xff0000ffu, 0xff00ff00u,
    0xffffffffu, 0xff000000u, 0xffffff00u, 0xffff00ffu
};
constexpr char Composition[] =
    "{\"v\":\"5.12.1\",\"fr\":60,\"ip\":0,\"op\":60,\"w\":96,\"h\":96,"
    "\"assets\":[{\"id\":\"image_0\",\"w\":4,\"h\":4,\"u\":\"\","
    "\"p\":\"checker.raw\",\"e\":0}],\"layers\":["
    "{\"ddd\":0,\"ind\":1,\"ty\":2,\"refId\":\"image_0\",\"sr\":1,\"ks\":{"
    "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[7],"
    "\"e\":[353]},{\"t\":60,\"s\":[353]}]},\"p\":{\"a\":1,\"k\":[{\"t\":0,"
    "\"s\":[24,24,0],\"e\":[34,28,0]},{\"t\":60,\"s\":[34,28,0]}]},"
    "\"a\":{\"a\":0,\"k\":[2,2,0]},\"s\":{\"a\":0,\"k\":[900,700,100]}},"
    "\"ip\":0,\"op\":60,\"st\":0,\"bm\":0},"
    "{\"ddd\":0,\"ind\":2,\"ty\":4,\"sr\":1,\"ks\":{\"o\":{\"a\":0,\"k\":100},"
    "\"r\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[0],\"e\":[270]},{\"t\":60,"
    "\"s\":[270]}]},\"p\":{\"a\":0,\"k\":[69,68,0]},\"a\":{\"a\":0,"
    "\"k\":[0,0,0]},\"s\":{\"a\":0,\"k\":[100,100,100]}},\"shapes\":["
    "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":1,\"k\":[{"
    "\"t\":0,\"s\":[18,24],\"e\":[42,30]},{\"t\":30,\"s\":[42,30],"
    "\"e\":[18,24]},{\"t\":60,\"s\":[18,24]}]},\"r\":{\"a\":0,\"k\":4}},"
    "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0.35,0.05,1]},\"o\":{\"a\":0,"
    "\"k\":100},\"r\":1}],\"ip\":0,\"op\":60,\"st\":0,\"bm\":0}]}";

std::atomic<int> resolverCalls{0};

bool resolveAsset(Tvg_Paint paint, const char* source, void*)
{
    if (!source || !std::strstr(source, "checker.raw")) return false;
    resolverCalls.fetch_add(1, std::memory_order_relaxed);
    return tvg_picture_load_raw(
        paint,
        ImagePixels.data(),
        4,
        4,
        TVG_COLORSPACE_ABGR8888S,
        true) == TVG_RESULT_SUCCESS;
}

struct RenderContext
{
    Tvg_Canvas canvas = nullptr;
    Tvg_Animation animation = nullptr;
    std::vector<uint32_t> pixels = std::vector<uint32_t>(Width * Height);

    RenderContext() = default;
    RenderContext(const RenderContext&) = delete;
    RenderContext& operator=(const RenderContext&) = delete;

    ~RenderContext()
    {
        if (canvas) tvg_canvas_destroy(canvas);
        if (animation) tvg_animation_del(animation);
    }
};

bool prepare(RenderContext& context)
{
    context.canvas = tvg_swcanvas_create(TVG_ENGINE_OPTION_DEFAULT);
    context.animation = tvg_lottie_animation_new();
    if (!context.canvas || !context.animation) return false;

    Tvg_Paint picture = tvg_animation_get_picture(context.animation);
    return picture &&
           tvg_swcanvas_set_target(
               context.canvas,
               context.pixels.data(),
               Width,
               Width,
               Height,
               TVG_COLORSPACE_ABGR8888S) == TVG_RESULT_SUCCESS &&
           tvg_picture_set_asset_resolver(picture, resolveAsset, nullptr) == TVG_RESULT_SUCCESS &&
           tvg_picture_load_data(
               picture,
               Composition,
               static_cast<uint32_t>(std::strlen(Composition)),
               "lottie+json",
               nullptr,
               true) == TVG_RESULT_SUCCESS &&
           tvg_picture_set_size(picture, Width, Height) == TVG_RESULT_SUCCESS &&
           tvg_canvas_add(context.canvas, picture) == TVG_RESULT_SUCCESS;
}

bool render(RenderContext& context, int frame)
{
    Tvg_Result frameResult = tvg_animation_set_frame(
        context.animation,
        static_cast<float>(frame));
    if (frameResult != TVG_RESULT_SUCCESS &&
        frameResult != TVG_RESULT_INSUFFICIENT_CONDITION) {
        return false;
    }
    return tvg_canvas_update(context.canvas) == TVG_RESULT_SUCCESS &&
           tvg_canvas_draw(context.canvas, true) == TVG_RESULT_SUCCESS &&
           tvg_canvas_sync(context.canvas) == TVG_RESULT_SUCCESS;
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

uint32_t bluePixels(const std::vector<uint32_t>& pixels)
{
    uint32_t count = 0;
    for (uint32_t pixel : pixels) {
        auto red = static_cast<uint8_t>(pixel & 0xffu);
        auto green = static_cast<uint8_t>((pixel >> 8) & 0xffu);
        auto blue = static_cast<uint8_t>((pixel >> 16) & 0xffu);
        auto alpha = static_cast<uint8_t>((pixel >> 24) & 0xffu);
        if (alpha > 96 && blue > 144 && red < 112 && green < 112) ++count;
    }
    return count;
}

bool runSmoke()
{
    RenderContext goldenContext;
    std::array<RenderContext, CanvasCount> contexts;
    std::array<uint64_t, FrameCount> golden{};
    if (!prepare(goldenContext)) {
        std::fputs("ThorVG concurrent-canvas golden setup failed\n", stderr);
        return false;
    }

    std::set<uint64_t> distinctFrames;
    uint32_t imageCoverage = 0;
    for (int frame = 0; frame < FrameCount; ++frame) {
        if (!render(goldenContext, frame)) {
            std::fprintf(stderr, "ThorVG concurrent-canvas golden frame %d failed\n", frame);
            return false;
        }
        golden[frame] = pixelHash(goldenContext.pixels);
        distinctFrames.insert(golden[frame]);
        imageCoverage += bluePixels(goldenContext.pixels);
    }
    if (distinctFrames.size() < 30 || imageCoverage == 0) {
        std::fprintf(
            stderr,
            "ThorVG concurrent-canvas fixture was ineffective: frames=%zu image=%u\n",
            distinctFrames.size(),
            imageCoverage);
        return false;
    }

    for (auto& context : contexts) {
        if (!prepare(context)) {
            std::fputs("ThorVG concurrent-canvas worker setup failed\n", stderr);
            return false;
        }
    }
    std::atomic<int> ready{0};
    std::atomic<bool> start{false};
    std::atomic<int> failedCanvas{-1};
    std::atomic<int> failedIteration{-1};
    std::atomic<int> failedFrame{-1};
    std::atomic<uint64_t> expectedHash{0};
    std::atomic<uint64_t> actualHash{0};
    std::array<std::thread, CanvasCount> workers;
    for (int index = 0; index < CanvasCount; ++index) {
        workers[index] = std::thread([&, index] {
            ready.fetch_add(1, std::memory_order_release);
            while (!start.load(std::memory_order_acquire)) std::this_thread::yield();

            for (int iteration = 0; iteration < IterationCount; ++iteration) {
                if (failedCanvas.load(std::memory_order_relaxed) >= 0) return;
                int frame = (iteration * 17 + index * 11) % FrameCount;
                bool rendered = render(contexts[index], frame);
                uint64_t actual = rendered ? pixelHash(contexts[index].pixels) : 0;
                if (rendered && actual == golden[frame]) continue;

                int noFailure = -1;
                if (failedCanvas.compare_exchange_strong(noFailure, index)) {
                    failedIteration.store(iteration, std::memory_order_relaxed);
                    failedFrame.store(frame, std::memory_order_relaxed);
                    expectedHash.store(golden[frame], std::memory_order_relaxed);
                    actualHash.store(actual, std::memory_order_relaxed);
                }
                return;
            }
        });
    }

    while (ready.load(std::memory_order_acquire) != CanvasCount) std::this_thread::yield();
    start.store(true, std::memory_order_release);
    for (auto& worker : workers) worker.join();

    if (resolverCalls.load(std::memory_order_relaxed) < CanvasCount + 1) {
        std::fputs("ThorVG concurrent-canvas image resolver was not exercised\n", stderr);
        return false;
    }
    if (failedCanvas.load() >= 0) {
        std::fprintf(
            stderr,
            "ThorVG concurrent-canvas mismatch: canvas=%d iteration=%d frame=%d expected=%016llx actual=%016llx\n",
            failedCanvas.load(),
            failedIteration.load(),
            failedFrame.load(),
            static_cast<unsigned long long>(expectedHash.load()),
            static_cast<unsigned long long>(actualHash.load()));
        return false;
    }

    std::printf(
        "ThorVG concurrent-canvas smoke passed: canvases=%d iterations=%d frames=%zu image=%u\n",
        CanvasCount,
        IterationCount,
        distinctFrames.size(),
        imageCoverage);
    return true;
}
}

int main()
{
    if (tvg_engine_init(0) != TVG_RESULT_SUCCESS) {
        std::fputs("ThorVG concurrent-canvas engine initialization failed\n", stderr);
        return 1;
    }
    bool passed = runSmoke();
    if (tvg_engine_term() != TVG_RESULT_SUCCESS) {
        std::fputs("ThorVG concurrent-canvas engine termination failed\n", stderr);
        return 1;
    }
    return passed ? 0 : 1;
}
