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
build reasserts source commits and retained Clipper2 hashes.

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
  operators weak for iOS/WebGL final links; and
- `freetype-webgl-symbol-prefix.patch`, plus a generated exact symbol map,
  isolates the WebGL text aggregate from Unity's own FreeType symbols.

The iOS builder additionally derives an exact symbol map from its pinned
FreeType, HarfBuzz, HarfBuzz Subset, and SheenBidi archives. It rewrites every
private definition and reference before aggregation, verifies closure and the
unchanged 20 + 9 package ABI, and fails if any unprefixed dependency symbol
survives. Archive table-of-contents timestamps and XCFramework library ordering
are normalized for reproducible output. This prevents
Unity's built-in HarfBuzz/FreeType from being mixed with opaque objects created
by the package's newer pinned versions.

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
ordinary Mach-O archive members with `llvm-objcopy`. Android arm64 alone enables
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
```

Prerequisites are Git, Meson, Ninja, pkg-config, and Perl `shasum` (or a
compatible `CLIPPER2_SHASUM`). Android normalization uses patchelf. macOS/iOS
use Xcode command-line tools, and iOS XCFramework creation requires full
`xcodebuild` plus `llvm-objcopy`; the script resolves the latter from PATH,
`LLVM_OBJCOPY`, or the installed Unity Android/WebGL toolchain. Install Android
and WebGL Build Support for the project's exact Unity version.

By default, scripts read `ProjectSettings/ProjectVersion.txt` and resolve
`/Applications/Unity/Hub/Editor/<version>`. Set `UNITY_ROOT` when Unity lives
elsewhere. Other executable and SDK overrides are documented in
`Plugins/build-scripts/README.md`.

Defaults:

- `MACOSX_DEPLOYMENT_TARGET=12.0`;
- `ANDROID_API=23` with Unity's bundled NDK;
- Unity's bundled WebGL Emscripten and `.emscripten` configuration; and
- `IOS_DEPLOYMENT_TARGET=13.0`.

Each script resets only its own checked build directory, configures every
dependency from source, performs its platform-specific normalization and
smokes, and installs its outputs. The broader ABI/export/importer audit reported
below was run separately after all scripts completed.

## Artifacts and Unity import settings

All plugin importers disable `Any Platform` and enable only the intended
target. Dynamic libraries are not preloaded.

| Target | Checked-in output | Import/link contract |
|---|---|---|
| macOS | `libthorvg.dylib`, `libbabycheese-lottie-text.dylib`, `libfreetype.dylib`, `libharfbuzz.dylib`, `libharfbuzz-subset.dylib`, `libsheenbidi.dylib` | Editor OS X + OS X universal player; arm64/x86_64; `@loader_path` dependencies; ad-hoc signed |
| Android | The same six logical libraries as `.so` in `arm64-v8a`, `armeabi-v7a`, and `x86_64` | Android-only matching CPU; stripped; normalized SONAME/NEEDED; every LOAD segment at least 16 KiB aligned; `Is16KbAligned: true` |
| WebGL | Six wasm32 `.a` archives | ThorVG and text aggregates enabled; four standalone dependency archives disabled; the enabled text aggregate prefixes its private FreeType symbols |
| iOS | `BabyCheeseLottieNative.xcframework` | One aggregate per device/simulator slice containing all six components; all private text dependencies namespaced; linked into UnityFramework and never embedded |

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
instance delegates. macOS/Android library names are `thorvg` and
`babycheese-lottie-text`; iOS and WebGL player declarations use `__Internal`.
Editor code never selects `__Internal`.

The managed code currently consumes 20 strong ThorVG C exports:

- engine init/term;
- software canvas create/target/add/update/draw/sync/destroy;
- animation create/frame/picture/frame-count/duration/destroy;
- picture data load/size; and
- ThorVG Lottie slot generate/apply/delete for runtime bindings.

The text aggregate exposes nine strong functions:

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

## Final artifact audit and hashes

The final 2026-07-14 build completed all four official scripts. Audits found:

- 18 Android ELFs with the expected class/machine, normalized SONAME/NEEDED,
  minimum `p_align` of `0x4000`, correct metas, and 20 ThorVG + 9 text exports
  in every ABI;
- six non-empty WebGL wasm32 archives, strong 20 + 9 APIs, weak replaceable
  allocators, isolated FreeType symbols, and no ThorVG text dependency;
- valid iOS plist/slices, non-empty device/simulator architecture archives,
  strong 20 + 9 APIs in device arm64/simulator arm64/simulator x86_64,
  namespaced private text symbols, zero unprefixed private dependency
  definitions/references, and only weak-external allocator definitions; and
- universal arm64/x86_64 macOS libraries with valid loader paths, signatures,
  and Unicode/geometry/merge/text-selector smokes.

| Artifact | SHA-256 |
|---|---|
| geometry-slot patch | `b59be6be97b8ff97f030e745e354217c0bdf82e6d23dceb02ee3e4cf0bd988d3` |
| merge-path patch | `cca7a16cd1cb88c89de87586a8b7374f7c27dcb7cb01b2adb288890b89a48ff1` |
| dirty-region patch | `12ed95802d6a2ecb803d02d304a32fab3c069ca886797068a2e6e161fb0a5838` |
| concurrent-canvas patch | `ea4ea79afb580683e367917e2847f021e22e634a7c4ff8cc9161feaee09d78e3` |
| exact-NEON-blend patch | `137520bd6411817cd765d150e5124304b79b72c9c23596ba46775b52a845300c` |
| raster-hotpaths patch | `b8326f54b2c5e36fbec92cd8a7942023e3cc66cd8b635981164e8065a47128f1` |
| macOS `libthorvg.dylib` | `74dd5d184569600519fad77dacee1f12649cfe9adf390eedf3ea5fb397f351aa` |
| Android arm64 text / ThorVG | `a51ec37a095722a40af9dd521d60891e73496c82e1b7725c701a4e187d2b6dd5` / `df090ac6c324d64a536b5c46183293cda01ea38156fe380773946275dbd87d0c` |
| Android armv7 text / ThorVG | `60bf2b74229b84535a77c1b65d1f273fbefd8fd0bde9f37a3a5edf65d700aa51` / `ca0692890e83b0322d1dd391942ba1a67ba73edb35129e12b9074e6b7449de19` |
| Android x86_64 text / ThorVG | `faab81967ab3065c70a87b9f9c84021a41b8052171beffa006af3131a75f0a2d` / `c96dab8db90c92bf4325510dc245ded8f9e49a8d069aaeb561cf4d6aa90828c7` |
| WebGL text / ThorVG | `75ca4e9a06a738c16460bb54dc154bc2175e5e027c2802e402114d8ae09533c0` / `1925886852348d36099cd4eaa77a37a1535d031afa7e3afb80321b8d09e532a7` |
| iOS device aggregate | `b83e3681d65bcc751c04b67cc1bf7f526e26cddecedaa563d9216fb31f793daa` |
| iOS simulator aggregate | `b073b9fc4c4854f87737b62403e2e92f449ad713b948848bb05e45c969535769` |
| iOS `Info.plist` | `a857b3b382ad6a402fdb7892be8ba2b2a6a2716708e80c9f2608c63d4859972d` |

Native smokes report:

- `ThorVG Unicode selector smoke passed: opaque=2016 red=288`;
- rectangle geometry-slot apply/reset changed opaque coverage from 144 to 784
  pixels without crashing, while unsupported ownerless slots are ignored;
- merge modes 1–5 plus one-operand, subtract-order, group-transform,
  adaptive-cubic, fill-rule, Trim, Repeater, Repeater-transform,
  nested-group-modifier, and stroke-boundary cases; and
- non-bijective glyph clusters for Latin `office`, Arabic, and Devanagari,
  which supply permanent native evidence for the separately tested managed
  fail-closed selector contract.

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
4. for iOS/WebGL, inspect each input archive for all 20 + 9 strong exports and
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

The final Unity `6000.3.10f1` matrix passed 262/262 EditMode and 38/38 macOS
Metal PlayMode tests. Fresh players built with zero BuildReport errors/warnings
for macOS Mono, Android ARM64 IL2CPP, WebGL, and iOS DeviceSDK. macOS GUI/Metal
and WebGL browser runtime smokes reached two native loops with visible golden
output and dynamic mixed-script text. Android packaging passed exact-library
identity and 16 KiB zip alignment. A OnePlus BE2013 passed the exact Fire, Joy,
Money, and Juggling frame streams, all 65,536 arm64 blend color/alpha pairs,
and four concurrent canvases across 360 iterations. The iOS export linked the
exact final isolated archive with signing disabled, no
duplicate/package warnings, and no static archive embedded; no signing
identity/device was available. See [RUN_REPORT.md](RUN_REPORT.md) for the exact
results and non-blocking hardware boundaries.
