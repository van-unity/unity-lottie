#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <cstdlib>

#if defined(BABYCHEESE_BUILD_COLLISION_PLUGIN)

namespace
{
    constexpr int CollisionEngineResult = 107;
    int collisionProbeCount = 0;
    int collisionBuffer = 0;
}

extern "C" __attribute__((visibility("default"))) int tvg_engine_init(uint32_t)
{
    collisionProbeCount++;
    return CollisionEngineResult;
}

extern "C" __attribute__((visibility("default"))) int FT_Init_FreeType(void **library)
{
    collisionProbeCount++;
    if (library != nullptr)
        *library = &collisionBuffer;
    return 0;
}

extern "C" __attribute__((visibility("default"))) void *hb_buffer_create()
{
    collisionProbeCount++;
    return &collisionBuffer;
}

extern "C" __attribute__((visibility("default"))) void *SBAlgorithmCreate(const void *)
{
    collisionProbeCount++;
    return &collisionBuffer;
}

extern "C" __attribute__((visibility("default"))) int bc_collision_probe()
{
    collisionProbeCount++;
    return collisionProbeCount;
}

__attribute__((visibility("default"))) void *operator new(std::size_t size)
{
    if (void *allocation = std::malloc(size))
        return allocation;
    std::abort();
}

__attribute__((visibility("default"))) void operator delete(void *allocation) noexcept
{
    std::free(allocation);
}

__attribute__((visibility("default"))) void *operator new[](std::size_t size)
{
    if (void *allocation = std::malloc(size))
        return allocation;
    std::abort();
}

__attribute__((visibility("default"))) void operator delete[](void *allocation) noexcept
{
    std::free(allocation);
}

#else

#include <dlfcn.h>

namespace
{
    constexpr int CollisionEngineResult = 107;

    struct BidiRun
    {
        uint32_t offset;
        uint32_t length;
        uint8_t level;
        uint8_t reserved[3];
    };

    using CollisionEngineInit = int (*)(uint32_t);
    using CollisionFreeTypeInit = int (*)(void **);
    using CollisionCreate = void *(*)();
    using CollisionSheenCreate = void *(*)(const void *);
    using CollisionProbe = int (*)();
    using CollisionAllocate = void *(*)(std::size_t);
    using CollisionDeallocate = void (*)(void *);
    using ThorVGEngineInit = int (*)(uint32_t);
    using ThorVGEngineTerm = int (*)();
    using TextBidiRuns = int (*)(
        const uint16_t *,
        uint32_t,
        uint32_t,
        BidiRun *,
        uint32_t,
        uint32_t *);

    [[noreturn]] void fail(const char *message)
    {
        const char *loaderError = dlerror();
        if (loaderError != nullptr)
            std::fprintf(stderr, "Native collision smoke failed: %s: %s\n", message, loaderError);
        else
            std::fprintf(stderr, "Native collision smoke failed: %s\n", message);
        std::exit(1);
    }

    void *loadLibrary(const char *path, int flags)
    {
        dlerror();
        void *handle = dlopen(path, flags);
        if (handle == nullptr)
            fail(path);
        return handle;
    }

    template <typename Function>
    Function loadFunction(void *handle, const char *name)
    {
        dlerror();
        void *symbol = dlsym(handle, name);
        if (symbol == nullptr)
            fail(name);
        return reinterpret_cast<Function>(symbol);
    }

}

int main(int argumentCount, char **arguments)
{
    if (argumentCount != 4)
    {
        std::fprintf(
            stderr,
            "usage: %s <collision.dylib> <babycheese-thorvg.dylib> <babycheese-text.dylib>\n",
            arguments[0]);
        return 64;
    }

    void *collision = loadLibrary(arguments[1], RTLD_NOW | RTLD_GLOBAL);
    CollisionEngineInit collisionEngineInit =
        loadFunction<CollisionEngineInit>(collision, "tvg_engine_init");
    CollisionFreeTypeInit collisionFreeTypeInit =
        loadFunction<CollisionFreeTypeInit>(collision, "FT_Init_FreeType");
    CollisionCreate collisionHarfBuzzCreate =
        loadFunction<CollisionCreate>(collision, "hb_buffer_create");
    CollisionSheenCreate collisionSheenCreate =
        loadFunction<CollisionSheenCreate>(collision, "SBAlgorithmCreate");
    CollisionProbe collisionProbe =
        loadFunction<CollisionProbe>(collision, "bc_collision_probe");
    CollisionAllocate collisionAllocate =
        loadFunction<CollisionAllocate>(collision, "_Znwm");
    CollisionDeallocate collisionDeallocate =
        loadFunction<CollisionDeallocate>(collision, "_ZdlPv");

    void *collisionFreeType = nullptr;
    void *collisionAllocation = collisionAllocate(32);
    if (collisionEngineInit(0) != CollisionEngineResult ||
        collisionFreeTypeInit(&collisionFreeType) != 0 ||
        collisionFreeType == nullptr ||
        collisionHarfBuzzCreate() == nullptr ||
        collisionSheenCreate(nullptr) == nullptr ||
        collisionAllocation == nullptr)
    {
        fail("the synthetic collision plugin did not execute its generic ABI");
    }
    collisionDeallocate(collisionAllocation);
    if (collisionProbe() < 5)
        fail("the synthetic collision plugin did not exercise every generic symbol family");

    void *thorvg = loadLibrary(arguments[2], RTLD_NOW | RTLD_LOCAL);
    void *text = loadLibrary(arguments[3], RTLD_NOW | RTLD_LOCAL);
    ThorVGEngineInit engineInit =
        loadFunction<ThorVGEngineInit>(thorvg, "bc_lottie_tvg_engine_init");
    ThorVGEngineTerm engineTerm =
        loadFunction<ThorVGEngineTerm>(thorvg, "bc_lottie_tvg_engine_term");
    TextBidiRuns bidiRuns =
        loadFunction<TextBidiRuns>(text, "bc_text_bidi_runs");

    if (engineInit(0) != 0)
        fail("the namespaced ThorVG engine failed to initialize");

    const uint16_t sample[] = {'A'};
    BidiRun runs[4] = {};
    uint32_t runCount = 0;
    int bidiResult = bidiRuns(sample, 1, 0, runs, 4, &runCount);
    if (bidiResult != 0 || runCount != 1 || runs[0].length != 1)
        fail("the namespaced text ABI failed while generic collision symbols were global");

    if (engineTerm() != 0)
        fail("the namespaced ThorVG engine failed to terminate");

    CollisionEngineInit defaultEngineInit =
        loadFunction<CollisionEngineInit>(RTLD_DEFAULT, "tvg_engine_init");
    if (defaultEngineInit(0) != CollisionEngineResult)
        fail("the package interposed the collision plugin's generic ThorVG symbol");

    dlclose(text);
    dlclose(thorvg);
    dlclose(collision);
    std::printf("Native collision smoke passed: generic and namespaced plugins executed independently.\n");
    return 0;
}

#endif
