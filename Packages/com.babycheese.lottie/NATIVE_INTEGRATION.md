# Native integration

Baby Cheese Lottie uses ThorVG as its parity-oriented renderer and a separate
text ABI built from HarfBuzz, FreeType, HarfBuzz Subset, and SheenBidi. A
native-routed asset supplies import-prepared UTF-8 Lottie JSON to ThorVG, which
rasterizes requested frames into a persistent RGBA32 buffer displayed on a
world-space quad.

On macOS and Android, integration is dynamically loaded. A missing library,
wrong architecture, missing entry point, or rejected animation disposes partial
state, reports one reason, and falls back to baked managed geometry. iOS and
WebGL use `__Internal`; missing/stripped static symbols fail the player link and
cannot be recovered at runtime.

## Pinned sources

| Component | Version/tag | Commit | License |
|---|---|---|---|
| ThorVG | `v1.0.7` | `1eef89b3ae16e7a00ccc7d8fadb493cc27f56d26` | MIT plus retained loader notices |
| Clipper2 | `Clipper2_2.0.1` | `21ebba05db8894f0c7217ad35ea518080f324946` | Boost-1.0 |
| HarfBuzz | `14.2.1` | `56feae4035bdd48f62ba2b8d8c16232d4d89b3a4` | MIT-style |
| FreeType | `VER-2-14-3` / 2.14.3 | `0a0221a1347e2f1e07c395263540026e9a0aa7c7` | FreeType Project License |
| SheenBidi | `v3.0.0` | `cfe430e7375a7845b679adae9d51dac6deaa8858` | Apache-2.0 |

The Git pins live in `Plugins/build-scripts/build-common.sh`. Clipper2's exact
ten-file retained source set and hashes live under
`Plugins/build-scripts/clipper2~`. `fetch-sources.sh` resolves annotated tags,
rejects a different commit, and never discards a dirty checkout. Every platform
build reasserts its source commits; ThorVG builds also reassert retained Clipper2 hashes.

Fetched sources stay in Unity-ignored `Plugins/sources~`; intermediates stay in
`Plugins/build~`. Full notices and copied license bodies are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Tracked source preparation

ThorVG is built from a disposable archive of the exact pin with these tracked
patches:

- `thorvg-lottie-unicode-text.patch` makes Lottie text traversal count and
  advance validated Unicode scalars rather than UTF-8 bytes;
- `thorvg-lottie-merge-paths.patch` adds Lottie `mm` ownership/parsing and
  Clipper2 Boolean modes 1–5, with ordered subtract semantics, fill rules,
  transforms, adaptive cubic flattening, one-operand behavior, Trim/Repeater
  modifiers, transformed repeaters, and nested modifier scope;
- `thorvg-lottie-geometry-slots.patch` retains the owner for rectangle
  position/size/radius slots, implements backup/reset/copy semantics, and
  rejects ownerless slot registration instead of dereferencing a null target;
- `thorvg-lottie-dirty-regions.patch` keeps the clipped Lottie root eligible
  for child damage tracking and limits straight-alpha conversion to committed
  dirty rectangles after the first full draw;
- `thorvg-concurrent-canvases.patch` gives each software renderer its own
  scratch pool and makes mutable image texture-mapping coefficients
  thread-local so independent canvases can be evaluated concurrently;
- `thorvg-exact-neon-blend.patch` replaces approximate arm64 blend arithmetic
  with byte-exact straight-alpha conversion;
- `thorvg-raster-hotpaths.patch` expands the renderer's bounded RLE scratch
  pool, classifies 16 interleaved alpha pixels per arm64 scan, and specializes
  exact opaque/translucent linear-gradient spans;
- `thorvg-static-weak-allocators.patch` makes four global C++ allocation
  operators weak in static-link intermediates; and
- `thorvg-package-abi.patch` maps all 25 packaged ThorVG entry points to the
  `bc_lottie_tvg_*` namespace: 23 managed imports plus two integration-only
  raw-load/asset-resolver calls used by native smokes.

The package exposes only those 25 ThorVG symbols and the nine `bc_text_*` text
symbols. macOS and Android use explicit dynamic-library export allowlists;
WebGL internalizes all other linked bitcode; and iOS localizes every non-ABI
definition in the combined archive. The final artifacts therefore do not expose
generic ThorVG, FreeType, HarfBuzz, SheenBidi, or global allocator definitions
that could interpose with another Unity plugin. Archive table-of-contents
timestamps and XCFramework library ordering are normalized to reduce incidental
variation, but the release contract does not promise cross-host byte identity.

The preparation functions apply with `git apply --check`, assert signature
lines from each patch, and compare installed Clipper2 files byte-for-byte.
Static-only allocator changes never touch dynamic macOS/Android builds. The
clean pinned source trees remain unchanged.

ThorVG uses the CPU engine, C API, partial rendering, file input, and Lottie,
SVG, PNG, JPEG, and WebP loaders. Its `extra` array is empty: JerryScript and
OpenMP do not ship. Expressions are baked by the editor instead. ThorVG's
internal worker count is zero on every platform: a measured Android sweep found
every nonzero setting slower for this workload. On threaded Unity players,
independent canvases instead run concurrently as Unity jobs; WebGL evaluates
synchronously. ThorVG uses LTO on Android, macOS, and WebGL. iOS deliberately
disables ThorVG LTO because its private-symbol isolation step must rewrite
the ordinary Mach-O aggregate with Xcode `nmedit`. Android arm64 alone enables
ThorVG SIMD; the other Android ABIs and Apple/WebGL targets use the portable
exact path.

## Rebuild

Run from the repository root:

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/fetch-sources.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-macos.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-android.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-ios.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/audit-native.sh
```

Prerequisites are Git, Meson, Ninja, pkg-config, and Perl `shasum` (or a
compatible `CLIPPER2_SHASUM`). Android SONAME verification uses patchelf.
macOS/iOS use Xcode command-line tools, and iOS XCFramework creation requires
full Xcode for `xcodebuild` and the bundled Mach-O `nmedit` tool. Install
Android and WebGL Build Support for the project's exact Unity version.

The recorded release toolchain is:

| Scope | Exact version |
|---|---|
| Source/build tools | Git `2.52.0`; Meson `1.11.2`; Ninja `1.13.2`; pkg-config `0.29.2` |
| Android | NDK `27.2.12479018` (r27c); clang `18.0.3`; patchelf `0.19.1` |
| Apple | Xcode `26.4` (build `17E192`); macOS and iOS SDK `26.4`; Apple clang `21.0.0` |
| WebGL | Emscripten `3.1.39-git`; LLVM `17.0.0git` |

The scripts assert the applicable numeric versions before building. Together
with immutable source pins and checked preparation patches, this provides
source-pinned, toolchain-asserted repeatability. It is not a claim of
byte-for-byte reproducibility across different hosts.

By default, scripts read `ProjectSettings/ProjectVersion.txt` and resolve
`/Applications/Unity/Hub/Editor/<version>`. Set `UNITY_ROOT` when Unity lives
elsewhere. Other executable and SDK overrides are documented in
`Plugins/build-scripts/README.md`.

WebGL also ships a Text variant compiled with Wasm 2023 exception handling.
FreeType uses `setjmp` while loading font character maps; its bitcode must be
compiled with `-fwasm-exceptions -sSUPPORT_LONGJMP=wasm` when Unity links with
that exception model. `Editor/LottieWebGLPluginBuild.cs` selects exactly one
Text archive from the current `PlayerSettings.WebGL.wasm2023` setting. It uses
the build-inclusion API available in Unity 6000.3; native Define Constraints
are only supported in newer editors. The original Text and ThorVG archives
remain unchanged.

Build this additional archive with the official standalone Emscripten 3.1.39
SDK, whose LLVM 17 output remains readable by the declared minimum editor:

```sh
EMSDK_UPSTREAM_ROOT=/path/to/emsdk/upstream EM_CONFIG=/path/to/emsdk/.emscripten \
  ./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh --text-wasm2023
```

This mode rebuilds only the three pinned Text dependencies and the package Text
ABI. It retains LLVM 17's compiler-generated internalization output with the
same nine public symbols. It does not replace either original archive. The
standalone arm64 SDK archive used for this variant has SHA-256
`c5e474ca661348d0339c785e25ad81845d49dab19d5e3e84eef2393e623e0bac`;
the exact download and configuration are recorded in the build-scripts README.

Defaults:

- `MACOSX_DEPLOYMENT_TARGET=11.0`;
- `ANDROID_API=23` with Unity's bundled NDK;
- Unity's bundled WebGL Emscripten and `.emscripten` configuration; and
- `IOS_DEPLOYMENT_TARGET=13.0` for devices and
  `IOS_SIMULATOR_DEPLOYMENT_TARGET=14.0`.

Each script resets only its own checked build directory, configures every
dependency from source, performs its platform-specific normalization and
smokes, and installs its outputs. Run `audit-native.sh` separately on macOS after
all four builds to enforce the cross-platform ABI, importer, and isolation
contract.

## Artifacts and Unity import settings

All plugin importers disable `Any Platform` and enable only the intended
target. Dynamic libraries are not preloaded.

| Target | Checked-in output | Import/link contract |
|---|---|---|
| macOS | `libbabycheese-lottie-thorvg.dylib`, `libbabycheese-lottie-text.dylib` | Editor OS X + OS X universal player; arm64/x86_64; macOS 11.0 minimum; package `@rpath` install IDs; ad-hoc signed |
| Android | `libbabycheese-lottie-thorvg.so`, `libbabycheese-lottie-text.so` in each of `arm64-v8a`, `armeabi-v7a`, and `x86_64` | Android-only matching CPU; stripped; package SONAMEs; every LOAD segment at least 16 KiB aligned; `Is16KbAligned: true` |
| WebGL | `libbabycheese-lottie-thorvg.a`, `libbabycheese-lottie-text.a`, `libbabycheese-lottie-text-wasm2023.a` | wasm32; one Text variant selected by the Wasm 2023 player setting; only the applicable package ABI globally visible |
| iOS | `BabyCheeseLottieNative.xcframework` | One combined aggregate per slice; iOS 13 arm64 device and iOS Simulator 14 arm64/x86_64; every non-ABI definition localized; linked into UnityFramework and never embedded |

This is the package-isolated **2/2/3/1** layout: two macOS artifacts, two per
Android ABI, three WebGL artifacts (two linked per player), and one iOS XCFramework. FreeType, HarfBuzz,
HarfBuzz Subset, and SheenBidi are private inputs folded into the text artifact,
not standalone Unity plugins. The iOS aggregate folds ThorVG and text together
and exposes the combined 34-entry ABI.

The iOS XCFramework contains arm64 device and arm64/x86_64 simulator slices.
The importer sets `AddToEmbeddedBinaries: false`.
`Editor/LottieIOSPostprocess.cs` removes the static archive reference from the
Unity main application target while preserving its UnityFramework target link.
Static archives are not dynamic frameworks and must not be copied into the app
bundle.

## Interop ABI

All authored declarations use `[LibraryImport]`; no hand-authored runtime
declaration uses `[DllImport]`. On Unity profiles without the BCL generator, the
package compatibility generator emits the blittable `DllImport` implementation
behind those declarations. The runtime carries no marshalled callbacks or
instance delegates. macOS/Android library names are `babycheese-lottie-thorvg` and
`babycheese-lottie-text`; iOS and WebGL player declarations use `__Internal`.
Editor code never selects `__Internal`.

The managed code currently consumes 23 strong, namespaced
`bc_lottie_tvg_*` C exports:

- engine init/term;
- software canvas create/target/add/update/draw/sync/destroy;
- animation create/frame/picture/frame-count/duration/destroy;
- picture data load/size;
- ThorVG Lottie slot generate/apply/delete for runtime bindings; and
- accessor-id generation, paint lookup, and oriented-bounds lookup for native
  interactions.

The ThorVG artifact also exposes
`bc_lottie_tvg_picture_load_raw` and
`bc_lottie_tvg_picture_set_asset_resolver`. These two integration-only calls
support the concurrent asset-resolver native smoke and are not managed imports.

The text aggregate exposes nine strong `bc_text_*` functions:

- font create/destroy/coverage/shape/outline/subset; and
- bidi runs, script runs, and bidi mirrors.

The text ABI copies font data into owned native state. HarfBuzz shapes UTF-16
runs; FreeType supplies glyph coverage/outlines/metrics; SheenBidi supplies
bidi ordering/mirroring; HarfBuzz Subset creates import-time static subsets.
Calls on a font are serialized because one FreeType face is not thread-safe.
Every handle and native/Unity allocation has deterministic disposal.

The package's Unity 6 compatibility generator supplies `LibraryImportAttribute`
and blittable implementations only when the target profile lacks the BCL
shape. Rebuild and run its seven compiler smokes with:

```sh
./Packages/com.babycheese.lottie/Tools~/LibraryImportGenerator/build.sh
```

The generator deliberately targets Unity Roslyn 4.3.x and requires local .NET
Standard 2.0 and Roslyn reference assemblies. It never restores network
packages during its build. See `Tools~/LibraryImportGenerator/README.md`.

## Raster target and lifetime

The software target uses ThorVG's ABGR8888 straight-alpha enum; on little-endian
targets its bytes match Unity RGBA32. The target is Unity's own readable
`Texture2D` storage, reacquired before each draw, so the previous separate
native-buffer-to-texture copy is gone. Normal playback schedules one native job
per updated canvas during that renderer's `Update`; each renderer completes its
own job and calls `Texture2D.Apply` in its `LateUpdate`. Explicit seeks,
output-texture reads, binding changes,
retargeting, and disposal first complete any pending job so callers never
observe or mutate in-flight native state.

The requested target is `floor(logical size × Native Render Scale)` on each
axis, with a one-pixel minimum. Scale is serialized by the importer, defaults
to `1.0`, and never changes automatically at runtime. Requests above the
device texture limit or Unity buffer element limit fail native preparation
with an actionable diagnostic. The logical quad remains based on the authored
composition size, independent of target resolution.

The shader converts the straight-alpha texture to premultiplied output and uses
`Blend One OneMinusSrcAlpha`. After the initial clear, ThorVG clears, rasterizes,
and unpremultiplies only committed damage; Unity's public `Texture2D.Apply`
still uploads the complete texture. `ThorVGBackend.Dispose` releases slot state,
canvas, animation, engine, texture, and quad.
`LottieNativeLifecycle` releases active renderer state before editor assembly
reload and quit.

## Candidate artifact audit

After all four builds, run:

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/audit-native.sh
```

This macOS-hosted gate checks the exact 2/2/3/1 layout and Unity metadata,
Android ELF class/machine, package SONAMEs, dependencies and 16 KiB alignment,
macOS architectures, `@rpath` IDs, macOS 11.0 minimum and signatures, WebGL
wasm32 archives, and iOS XCFramework slices, iOS 13 device/iOS Simulator 14
minimums, and import settings. Every platform must match the exact 25
`bc_lottie_tvg_*` plus nine `bc_text_*` allowlists, with no generic ThorVG,
FreeType, HarfBuzz, SheenBidi, or global allocator definitions.

The same gate compiles a synthetic macOS plugin that exports generic ThorVG,
FreeType, HarfBuzz, SheenBidi, and global allocation symbols. It loads that
plugin globally beside the two package dylibs, executes both the generic and
namespaced APIs, and fails if either implementation interposes on the other.

Platform builds retain focused native smokes for Unicode selectors, rectangle
geometry slots, merge modes/modifier boundaries, shaped-text clusters, exact
raster paths, and concurrent canvases. The concurrency smoke also exercises
independent image asset resolvers through the two integration-only ThorVG
exports.

## Phase 7 certification hashes

Two clean rebuilds on 2026-07-23 with the recorded toolchain produced identical
SHA-256 values for all 13 files that define the 2/2/2/1 native artifact. Both
rebuilds independently passed `audit-native.sh` and its collision smoke. The
sorted 13-line manifest has SHA-256
`5d7834b13c3726e89f19b1d4f1b8c2adce06efda27fc4724f16e6b5cc604786b`.

| Package-relative file | SHA-256 |
|---|---|
| `Plugins/Android/arm64-v8a/libbabycheese-lottie-text.so` | `1b959f20594c6efa801d534b21a8bd6f83112874c147b2a6fd9b53a4a0493d5e` |
| `Plugins/Android/arm64-v8a/libbabycheese-lottie-thorvg.so` | `68fc3e8f4285277c54f526ff56c7e680ed5f7fdfc688f44491a2d5c22dec36b5` |
| `Plugins/Android/armeabi-v7a/libbabycheese-lottie-text.so` | `90a90f4673dc6a93160ed2488fd0905b7e1e7ba03b070078152ee9ea978c334d` |
| `Plugins/Android/armeabi-v7a/libbabycheese-lottie-thorvg.so` | `4d65ca94d5d9f994fd52bf27130305436b3fd0f2826fba6061cb84a13ea5c96c` |
| `Plugins/Android/x86_64/libbabycheese-lottie-text.so` | `99599777397a02868a5f68bdda6c9d74853ba409a998536fed652bfba02b679b` |
| `Plugins/Android/x86_64/libbabycheese-lottie-thorvg.so` | `f66f41ef56b7f5cdb71ddbdb371efc0bd98fed19afc689bb4227f108ef937d0c` |
| `Plugins/macOS/libbabycheese-lottie-text.dylib` | `89bb160051f051924c0257a3709062b2a0bb390f5b878e31ecb72c619cabcc94` |
| `Plugins/macOS/libbabycheese-lottie-thorvg.dylib` | `b71404ebbab775d0545fdcf36ad29853b4e5f92b79d919b53e1e804b1c60bad4` |
| `Plugins/WebGL/libbabycheese-lottie-text.a` | `b7891fcba94540a0219e468951521ff81c00bc4e9ef3aef0ece89773c3eef418` |
| `Plugins/WebGL/libbabycheese-lottie-thorvg.a` | `7f8c412cb9cf3f5f95bb615b7e17b53e8b28159e06bfc5d83185bddfe842312c` |
| `Plugins/iOS/BabyCheeseLottieNative.xcframework/Info.plist` | `a857b3b382ad6a402fdb7892be8ba2b2a6a2716708e80c9f2608c63d4859972d` |
| `Plugins/iOS/BabyCheeseLottieNative.xcframework/ios-arm64/libbabycheese_lottie_native.a` | `a7614886b6b55abbc69a09105c3cd2a1a4dff1b95bd065aaac92d78387bcfcea` |
| `Plugins/iOS/BabyCheeseLottieNative.xcframework/ios-arm64_x86_64-simulator/libbabycheese_lottie_native.a` | `a5c287c8eea58f2d0466ed06d09496a72aaf1de3fb1df049e1d0d41f4b8b7105` |

The exact packed-tarball hash belongs in the repository certification ledger,
outside this package, so it does not create a self-referential package hash.

### Wasm 2023 Text addition

On 2026-10-11, the additional `Plugins/WebGL/libbabycheese-lottie-text-wasm2023.a`
was rebuilt from the same Text source pins using standalone Emscripten 3.1.39
and LLVM 17. Its SHA-256 is
`a81a51ab89602acb4ed2b4859e91de56cb38c846717e0a18edc6a361a1e40a9f`.
The original two WebGL hashes above are unchanged. The new archive passed a
Unity 6000.6.4f1 SDK link retaining all nine Text entry points and the existing
native Latin/Arabic/Devanagari cluster smoke under that SDK's Node runtime.
These checks do not constitute a Unity 6000.3 editor or player execution.

## Runtime diagnostics

Native preparation maps expected failures to actionable messages:

- `DllNotFoundException`: plugin or one of its dependencies is absent;
- `EntryPointNotFoundException`: binary and managed ABI differ;
- `BadImageFormatException`: CPU/OS format is wrong; and
- `InvalidOperationException`: lifecycle, source, render target, text plan, or
  material preparation was rejected.

When debugging:

1. inspect `FeatureReport`, `ImportDiagnostic`, and `PreferredRenderPath`;
2. verify platform/CPU importer settings and all dynamic dependencies;
3. rebuild the exact target from clean pins;
4. for iOS/WebGL, inspect each input archive for all 25 + 9 strong exports and
   the final dead-stripped player for every ABI entry referenced by that player;
5. for text, confirm the asset was imported on a host carrying the text ABI;
   and
6. treat a fail-closed feature diagnostic as a capability boundary, not a
   loader error.

No Windows or Linux native binaries are currently shipped. Those platforms
import and play the managed mesh-able subset with explicit diagnostics. A
text-only or otherwise native-only asset can therefore be blank on that
fallback, but it is never reported as parity output.

## Unity/player verification boundary

The table above fixes the native identity used by the current Unity
`6000.3.10f1` certification run. Its final local outcome and exact tarball hash
belong in the repository audit-remediation ledger. Earlier results in the
source repository's run report remain historical evidence for the behavior they
tested and for hardware checks that are not locally repeatable.
