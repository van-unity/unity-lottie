# Native integration

Baby Cheese Lottie uses ThorVG as an optional parity-oriented renderer. A
native-routed asset supplies its original UTF-8 Lottie JSON to ThorVG, which
rasterizes each requested frame into a persistent RGBA32 buffer. Unity uploads
that buffer to a `Texture2D` displayed on a world-space quad.

On dynamically loaded targets, native integration is optional at runtime. If a
library is missing, built for the wrong architecture, lacks an entry point, or
cannot load the animation, the renderer disposes the partial native state,
reports the reason once, and uses the asset's baked managed meshes.

iOS and WebGL are different because their declarations use `__Internal`. A
missing or stripped static archive/symbol is a player-link failure, so no
managed runtime fallback can run. The supplied archives must be verified in an
actual player build for those targets.

## Pinned sources

| Component | Version/tag | Commit |
|---|---|---|
| ThorVG | `v1.0.7` | `1eef89b3ae16e7a00ccc7d8fadb493cc27f56d26` |
| HarfBuzz | `14.2.1` | `56feae4035bdd48f62ba2b8d8c16232d4d89b3a4` |
| FreeType | `VER-2-14-3` / 2.14.3 | `0a0221a1347e2f1e07c395263540026e9a0aa7c7` |

The pins live in `Plugins/build-scripts/build-common.sh`. `fetch-sources.sh`
fetches each primary upstream tag, resolves annotated tags to commits, rejects a
mismatch, and refuses to replace local source changes. Sources are placed in
Unity-ignored `Plugins/sources~`; intermediates go to `Plugins/build~`.

This run used Meson 1.11.2, Ninja 1.13.2, and patchelf 0.19.1. Rebuild scripts
also use the compiler, SDK, NDK, and Emscripten toolchains belonging to the
selected Unity/Xcode installation.

ThorVG is configured with its CPU engine, C API, partial rendering, file input,
and Lottie/SVG/PNG/JPEG/WebP loaders. `extra` is empty, so the bundled
JerryScript expression engine and OpenMP integration are not compiled. WebGL
also disables ThorVG and HarfBuzz threading.

HarfBuzz is built with FreeType and subsetting enabled. FreeType, HarfBuzz, and
`harfbuzz-subset` are packaged beside ThorVG, but the current C# runtime calls
only ThorVG. ThorVG is not linked to HarfBuzz or FreeType, and the package does
not yet shape or render Lottie text through those libraries.

Licenses and source-file provenance are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Rebuild

Run from the repository root:

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/fetch-sources.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-macos.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-android.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-ios.sh
```

Prerequisites are Git, Meson, Ninja, and pkg-config. Android normalization also
requires patchelf. macOS/iOS require Xcode command-line tools; iOS requires full
`xcodebuild`. Install Android and WebGL Build Support for the project's exact
Unity editor version.

By default the scripts read `ProjectSettings/ProjectVersion.txt` and look under
`/Applications/Unity/Hub/Editor/<version>`. Set `UNITY_ROOT` to the Unity version
directory when it is installed elsewhere. Other supported overrides are listed
in `Plugins/build-scripts/README.md`.

Platform defaults:

- `MACOSX_DEPLOYMENT_TARGET=12.0`;
- `ANDROID_API=23`, using Unity's bundled NDK unless `ANDROID_NDK_ROOT` is set;
- Unity's bundled WebGL Emscripten, overridable with `UNITY_EMSCRIPTEN_ROOT` and
  `EM_CONFIG`; and
- `IOS_DEPLOYMENT_TARGET=13.0`.

Each platform build starts from a fresh subdirectory under `Plugins/build~` and
asserts that every fetched source is at its exact pinned commit.

The iOS and WebGL scripts prepare a separate ThorVG source copy from the pinned
checkout and apply the tracked
`Plugins/build-scripts/thorvg-static-weak-allocators.patch`. The patch marks
ThorVG's scalar/array global `new` and `delete` definitions as weak so the final
Unity static link may select the platform allocator without duplicate operator
definitions. Preparation verifies that all four weak annotations are present.
The clean pinned source under `Plugins/sources~` is never patched. Dynamic
macOS and Android builds do not use this static-link patch.

## Artifacts and Unity import settings

All plugin importers disable `Any Platform` and enable only their intended
target. None of the dynamic libraries is marked preloaded.

| Target | Artifacts | Import settings |
|---|---|---|
| macOS editor/player | `Plugins/macOS/libthorvg.dylib`, `libfreetype.dylib`, `libharfbuzz.dylib`, `libharfbuzz-subset.dylib` | Editor OS X + OS X Universal, Any CPU; arm64/x86_64 universal; ad-hoc signed |
| Android | the same four library stems as `.so` under each of `Plugins/Android/arm64-v8a`, `armeabi-v7a`, and `x86_64` | Android only; matching ARM64, ARMv7, or x86_64 CPU; `Is16KbAligned: true` |
| WebGL | `Plugins/WebGL/libthorvg.a` | WebGL only; linked Emscripten wasm32 static archive |
| WebGL text dependencies | `Plugins/WebGL/libfreetype.a`, `libharfbuzz.a`, `libharfbuzz-subset.a` | Shipped for reproducible provenance; automatic linking disabled because Unity 6 already exports those symbols from its text module |
| iOS | `Plugins/iOS/BabyCheeseLottieNative.xcframework` | iOS only; linked, not embedded; aggregate static archive |

The iOS XCFramework contains arm64 device and arm64/x86_64 simulator slices.
Its aggregate archive contains ThorVG, HarfBuzz, HarfBuzz Subset, and FreeType,
so Unity links one framework rather than resolving four static archives.
Unity's importer marks this static XCFramework as linked but not embedded. The
post-build hook in `Editor/LottieIOSPostprocess.cs` also removes the framework
reference from the application target's Embed Frameworks phase while retaining
the UnityFramework link. This prevents Xcode from trying to copy a static
archive into the app bundle.

The current WebGL ThorVG build has no HarfBuzz or FreeType references. Linking
the standalone dependency archives as well would duplicate Unity 6's built-in
text symbols, so their WebGL importers remain disabled until package-owned text
interop is implemented with isolated symbol names.

Android binaries are stripped, use unversioned SONAMEs/NEEDED entries, and are
linked with a 16 KiB maximum/common page size. The corresponding importer metas
declare 16 KiB alignment.

Checked-in static artifact SHA-256 values for this run are:

| Artifact | SHA-256 |
|---|---|
| WebGL `libthorvg.a` | `a9620d64f3210c0ac3707d9848cccfa56c66b1709b66e625b00454961c955768` |
| iOS device aggregate archive | `ad0b1be8b27a2fc71198504d154ac33a9162e53f94f86f384057265d669b4855` |
| iOS simulator aggregate archive | `90fa37c1ffa2d1f36234f61135c32946f9644672d27cd33e90cece555fdf0a34` |

No Windows or Linux native binaries are currently shipped. On those editor or
player platforms, native-routed assets take the managed fallback and log why.

## Interop and static linking

All authored ThorVG declarations use source-generated `[LibraryImport]`. The
dynamic library name is `thorvg` on macOS and Android. iOS and WebGL player
builds use `__Internal`, because their static archives are linked into the
player. Editor code never uses `__Internal`.

The public ThorVG C ABI is called directly; there is no custom C/C++ shim. The
current integration uses:

- `tvg_engine_init` / `tvg_engine_term`;
- software canvas creation, target assignment, update, draw, sync, and destroy;
- animation create, frame, duration, frame-count, picture, and destroy calls;
  and
- in-memory `lottie+json` picture loading and picture sizing.

ThorVG is initialized with zero worker threads. In ThorVG 1.0.7, nonzero worker
threads can defer parsing; synchronous preparation needs the complete parse so
that failure and metadata queries are deterministic.

The software target uses ThorVG's ABGR8888 straight-alpha enum, whose little-
endian byte order matches Unity RGBA32 upload. The quad UVs are vertically
flipped to account for the buffer orientation. The native target is capped by
the device texture limit and a 4,194,304-pixel safety budget; oversized
compositions are downscaled with a warning.

A native-path material must expose `_MainTex` and `_UseTexture`, sample the
straight-alpha sRGB texture, multiply linear RGB by alpha in the fragment
shader, and use `Blend One OneMinusSrcAlpha`. A material that only declares the
properties but uses straight-alpha blending will composite incorrectly.

`ThorVGBackend.Dispose` releases the canvas, animation, persistent
`NativeArray`, engine, quad, and texture. `LottieNativeLifecycle` also releases
active renderer resources before assembly reload and editor quit.

## Unity 6 LibraryImport compatibility generator

Unity 6000.3's standard runtime reference profile does not expose the BCL
`LibraryImportAttribute` or its generator. The package therefore ships
`Runtime/Analyzers/BabyCheese.Lottie.LibraryImportGenerator.dll`, labeled only
as a `RoslynAnalyzer`. It supplies the compatibility attribute and generates
the blittable interop implementation at compile time. When a future target
already exposes the real BCL attribute, the compatibility generator emits
nothing.

Rebuild and run its compiler smoke tests with:

```sh
./Packages/com.babycheese.lottie/Tools~/LibraryImportGenerator/build.sh
```

Important caveats:

- the build deliberately accepts Unity Roslyn 4.3.x only;
- it requires a complete local .NET Standard 2.0 reference contract and local
  Roslyn 4.3.1 netstandard reference assemblies;
- it does not restore packages or download those references; set
  `NETSTANDARD20_REF`, `CODE_ANALYSIS_NETSTANDARD_REF`,
  `CODE_ANALYSIS_CSHARP_NETSTANDARD_REF`, or `NUGET_PACKAGES` when automatic
  local-cache discovery cannot find them; and
- the smoke suite validates supported blittable declarations, pointer/unsafe
  output, rejected non-blittable signatures, metadata layout rejection,
  downstream consumers, and coexistence with a real or inaccessible BCL-shaped
  attribute. It does not call a native library.

The analyzer is copied into the runtime package only after every smoke test
passes. See `Tools~/LibraryImportGenerator/README.md` for the exact reference
contract and diagnostic coverage.

## Runtime fallback diagnostics

Native preparation converts expected loader failures into actionable reasons:

- `DllNotFoundException`: the plugin could not be loaded;
- `EntryPointNotFoundException`: the binary and C ABI are incompatible;
- `BadImageFormatException`: the CPU or OS format is wrong; and
- `InvalidOperationException`: ThorVG rejected a lifecycle, source, target, or
  material operation.

The renderer logs one warning and then uses baked frames. If no mesh-able baked
frame exists, it logs an error instead of presenting an empty native route as a
working render.

When debugging a native load:

1. inspect the imported asset's `FeatureReport`, `ImportDiagnostic`, and
   `PreferredRenderPath`;
2. confirm that the platform/CPU-specific plugin importer is enabled and `Any
   Platform` is disabled;
3. rebuild from clean pinned sources with the script for that exact target;
4. on iOS/WebGL, confirm the static archive is included in the player link; and
5. treat text, images, expressions, and merge paths as known fidelity limits,
   not loader failures.

## Verified platform integration

The checked-in integration was exercised with Unity `6000.3.10f1`:

- macOS Mono player build: zero errors and warnings; runtime selected `Native`,
  produced a 546 x 510 texture, and advanced for two loops;
- Android ARM64 IL2CPP player build: Unity BuildReport reported zero errors and
  warnings; the raw log contained one Unity clang `-x c++` option-order warning.
  The APK contained ThorVG, FreeType, HarfBuzz, and HarfBuzz Subset and passed
  `zipalign -c -P 16 -v 4`; no Android device runtime was run;
- WebGL player build: zero errors and two Unity URP template macro-redefinition
  warnings; browser runtime selected `Native`, produced a 546 x 510 texture,
  advanced for two loops, and emitted no console errors; and
- iOS DeviceSDK generation: zero errors and warnings, one Frameworks reference,
  and no Embed Frameworks reference. A signing-disabled Xcode device build
  succeeded, linked all 17 used ThorVG C ABI symbols into UnityFramework, and
  reported no duplicate allocator errors. The Xcode log contained 129 warning
  lines, including Burst platform-load-command, libtool no-symbol, and
  Unity-generated deprecation/unused-code warnings. No signed-device runtime
  was run.

The 69/69 EditMode and 21/21 PlayMode suites passed without failures or skips,
including the two-loop steady-state zero-managed-allocation checks. These
results verify loading and linking for the tested configurations; they do not
establish full Lottie visual conformance, Android/iOS device behavior, or the
unshipped Windows/Linux native integrations. See
[RUN_REPORT.md](RUN_REPORT.md) for the complete evidence and remaining goal
gaps.
