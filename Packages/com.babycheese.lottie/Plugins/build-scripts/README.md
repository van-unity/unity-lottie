# Native dependency builds

These scripts fetch immutable upstream revisions, prepare tracked integration
patches in disposable build copies, and build every native library shipped by
Baby Cheese Lottie. Dependency sources and intermediates remain under
Unity-ignored `Plugins/sources~` and `Plugins/build~`.

## Exact sources

| Project | Upstream tag | Verified commit |
|---|---|---|
| ThorVG | `v1.0.7` | `1eef89b3ae16e7a00ccc7d8fadb493cc27f56d26` |
| Clipper2 | `Clipper2_2.0.1` | `21ebba05db8894f0c7217ad35ea518080f324946` |
| HarfBuzz | `14.2.1` | `56feae4035bdd48f62ba2b8d8c16232d4d89b3a4` |
| FreeType | `VER-2-14-3` | `0a0221a1347e2f1e07c395263540026e9a0aa7c7` |
| SheenBidi | `v3.0.0` | `cfe430e7375a7845b679adae9d51dac6deaa8858` |

`fetch-sources.sh` resolves annotated tags to commits and refuses drift or
dirty existing worktrees. Clipper2's required ten-file source subset is tracked
beside the scripts with `SHA256SUMS`; every build revalidates it.

All ThorVG targets use clean archived source plus the tracked Unicode-text,
Clipper2 merge-path, rectangle geometry-slot, Lottie dirty-region,
concurrent-canvas, exact-NEON-blend, raster-hotpath, and package-ABI patches.
The package-ABI patch maps 25 ThorVG entry points to `bc_lottie_tvg_*`: 23 are
managed imports, while raw picture loading and asset-resolver assignment are
integration-only calls used by native smokes. The separate text ABI exposes nine
`bc_text_*` entry points.

macOS and Android link only those explicit package ABI allowlists into two
Baby Cheese-named dynamic libraries. WebGL internalizes every symbol except the
two allowlists before creating its archives, including the alternative Wasm
2023 Text archive. iOS localizes every non-ABI
symbol before creating its aggregate archive. Static ThorVG preparation still
uses weak allocator definitions as an intermediate link input, but no generic
allocator, ThorVG, FreeType, HarfBuzz, or SheenBidi definition remains public in
the packaged artifacts. Patch signature checks, symbol-closure checks, and
Clipper2 byte comparisons are part of the scripts, not optional manual steps.

## Prerequisites

- Git, Meson, Ninja, pkg-config, and Perl `shasum` (or a compatible
  `CLIPPER2_SHASUM`).
- `patchelf` for Android SONAME verification.
- Xcode command-line tools for macOS; full Xcode for iOS `xcodebuild` and the
  bundled Mach-O `nmedit` symbol-isolation tool.
- Android and WebGL modules for the exact Unity editor version in
  `ProjectSettings/ProjectVersion.txt`.
- For Windows, an extracted llvm-mingw `20261202` **UCRT** release for the
  build host, named by `LLVM_MINGW_ROOT`. The macOS archive is
  [llvm-mingw-20261202-ucrt-macos-universal.tar.xz](https://github.com/mstorsjo/llvm-mingw/releases/download/20261202/llvm-mingw-20261202-ucrt-macos-universal.tar.xz),
  SHA-256 `cbf33e0d169989c45f250c01e22f6db85471def1c53474a9b408419de2f2e4fa`;
  Linux hosts use the matching `ucrt-ubuntu-22.04-x86_64` archive.
- For Linux, Zig `0.17.1` on `PATH` or named by `ZIG`, plus `patchelf`. The
  arm64 macOS archive is
  [zig-aarch64-macos-0.17.1.tar.xz](https://ziglang.org/download/0.17.1/zig-aarch64-macos-0.17.1.tar.xz),
  SHA-256 `75f1bc7a1e9852f17ec9a0c1895f767c4ec56d46bc8a834920eece1d0359dd8d`.
  Zig supplies the glibc 2.17 link stubs and the libc++ that is linked
  statically into each shared object.

Release builds use this recorded toolchain:

| Scope | Exact version |
|---|---|
| Source/build tools | Git `2.52.0`; Meson `1.11.2`; Ninja `1.13.2`; pkg-config `0.29.2` |
| Android | NDK `27.2.12479018` (r27c); clang `18.0.3`; patchelf `0.19.1` |
| Apple | Xcode `26.4` (build `17E192`); macOS and iOS SDK `26.4`; Apple clang `21.0.0` |
| WebGL | Emscripten `3.1.39-git`; LLVM `17.0.0git` |
| Windows | llvm-mingw `20261202` UCRT; clang `23.1.7` |
| Linux | Zig `0.17.1` targeting `x86_64-linux-gnu.2.17`; patchelf `0.19.1` |

The scripts assert the applicable numeric versions before building. This is a
source-pinned, toolchain-asserted repeatability contract: it fixes source,
configuration, and toolchain identity, but does not claim byte-for-byte
reproducibility across different hosts.

The default Unity root is
`/Applications/Unity/Hub/Editor/<project-version>`. Override it with
`UNITY_ROOT`. Tool overrides are `GIT`, `MESON`, `NINJA`, `PKG_CONFIG`,
`XCRUN`, `XCODEBUILD`, `LIPO`, `OTOOL`, `INSTALL_NAME_TOOL`, `CODESIGN`,
`LIBTOOL`, `PLUTIL`, `PATCHELF`, `ZIG`, and `CLIPPER2_SHASUM`. The audit's
`WINDOWS_READOBJ` defaults to the Unity NDK's `llvm-readobj`.

Platform overrides:

- `MACOSX_DEPLOYMENT_TARGET` (release value `11.0`);
- `ANDROID_NDK_ROOT` (default Unity NDK) and `ANDROID_API` (default 23);
- `UNITY_EMSCRIPTEN_ROOT` (default Unity WebGL Emscripten) and `EM_CONFIG`;
  and
- `IOS_DEPLOYMENT_TARGET` (release device value `13.0`) and
  `IOS_SIMULATOR_DEPLOYMENT_TARGET` (release simulator value `14.0`).

## Commands

Run from the repository root:

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/fetch-sources.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-macos.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-android.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-ios.sh
LLVM_MINGW_ROOT=/path/to/llvm-mingw ./Packages/com.babycheese.lottie/Plugins/build-scripts/build-windows.sh
ZIG=/path/to/zig ./Packages/com.babycheese.lottie/Plugins/build-scripts/build-linux.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/audit-native.sh
```

Each platform command resets only its own directory below `Plugins/build~`,
asserts every pin, builds from source, performs its platform-specific
normalization/checks/smokes, and installs artifacts under `Plugins/`.
`audit-native.sh` is the separate, macOS-hosted cross-platform
ABI/export/importer/isolation gate and must run after all six builds. The
Windows and Linux scripts cross-build from macOS or Linux hosts.

### WebGL Wasm 2023 Text variant

The ordinary WebGL command preserves the separate Wasm 2023 Text archive.
Build that additional archive with:

```sh
EMSDK_UPSTREAM_ROOT=/path/to/emsdk/upstream EM_CONFIG=/path/to/emsdk/.emscripten \
  ./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh --text-wasm2023
```

Use the official standalone Emscripten 3.1.39 SDK with LLVM 17, not a newer
editor's LLVM: newer bitcode can be unreadable by the minimum Unity 6000.3
toolchain. The arm64 SDK used for this build is
[wasm-binaries-arm64.tbz2](https://storage.googleapis.com/webassembly/emscripten-releases-builds/mac/1b56b171b627af0841cf8d4d8c0160c6cb6d855f/wasm-binaries-arm64.tbz2),
resolved by the official emsdk 3.1.39 manifest. Its SHA-256 is
`c5e474ca661348d0339c785e25ad81845d49dab19d5e3e84eef2393e623e0bac`.
For a manually extracted SDK, `EMSDK_UPSTREAM_ROOT` is its `install` directory;
the `EM_CONFIG` Python file must set `LLVM_ROOT` to `install/bin`,
`BINARYEN_ROOT` to `install`, and `NODE_JS` to a working Node executable.
Set `EMSDK_PYTHON` when the desired Python executable is not on `PATH`.

This mode uses the existing source and build-tool pins, builds only FreeType,
HarfBuzz, SheenBidi, and the package Text ABI, and adds these compile flags to
all their C/C++ inputs: `-fwasm-exceptions -sSUPPORT_LONGJMP=wasm -msimd128
-msse4.2 -mbulk-memory -mnontrapping-fptoint`. The standalone SDK omits
`llvm-link` and `opt`, so `wasm-ld --save-temps --lto-O0` performs the same
package export internalization and supplies its pre-optimization bitcode.
Only the existing nine Text symbols remain public in the resulting single
`internal.bc` archive. No IR is edited or re-encoded with a newer LLVM.

Unity selects this variant when `PlayerSettings.WebGL.wasm2023` is enabled,
and the original Text archive otherwise. The selector registers both on editor
load and synchronously before WebGL builds, and reads the current setting for
each inclusion query. The original Text and ThorVG archive bytes are preserved.

## Configuration

ThorVG enables the CPU renderer, C API, partial rendering, file input, and
Lottie/SVG/PNG/JPEG/WebP loaders. Its `extra` option is empty, so JerryScript and
OpenMP do not ship. WebGL disables native threading. ThorVG LTO is enabled on
Android, macOS, Windows, Linux, and WebGL; iOS disables it so Xcode `nmedit` can isolate the
ordinary Mach-O aggregate before archiving. ThorVG SIMD is enabled only for
Android arm64, with portable exact paths on the other targets.

HarfBuzz is built with FreeType and subsetting. The package text ABI adds
SheenBidi and exposes exactly nine functions for font lifetime, coverage,
shaping, outline extraction, subsetting, bidi runs, script runs, and mirrors.
ThorVG exposes exactly 25 namespaced functions. Managed code declares 23,
including Lottie slot generation/application/deletion and the accessor-id,
paint lookup, and oriented-bounds functions used by runtime interactions. The
two additional integration-only exports are `bc_lottie_tvg_picture_load_raw`
and `bc_lottie_tvg_picture_set_asset_resolver`.

The merge patch compiles the retained Clipper2 engine into ThorVG and implements
Lottie merge modes 1–5 with ordered modifiers and bounded adaptive cubic
flattening. The Unicode patch makes ThorVG's text selector iteration
Unicode-scalar aware. The geometry patch gives rectangle position/size/radius
slots their real owner, implements reset/copy semantics, and rejects ownerless
targets. The dirty-region patch retains child damage below the clipped Lottie
root and restricts straight-alpha conversion to committed damage after the
first full draw. The exact blend and raster patches skip unchanged
transparent/opaque pixels, use a 16-pixel interleaved-alpha scan on arm64 and a
portable four-pixel scan elsewhere, specialize exact linear-gradient spans,
and enlarge the bounded RLE scratch pool.
The concurrent-canvas patch gives every software renderer its
own scratch lanes and makes image texture-mapping coefficients thread-local, so
separate canvases can be driven concurrently by an external scheduler.
Expression execution is intentionally absent from native runtime builds; editor
Jint baking supplies ordinary keyframes/bindings.

## Outputs

| Target | Outputs |
|---|---|
| macOS | `libbabycheese-lottie-thorvg.dylib` and `libbabycheese-lottie-text.dylib`, universal arm64/x86_64, macOS 11.0 minimum, `@rpath` install IDs, ad-hoc signed |
| Windows | `babycheese-lottie-thorvg.dll` and `babycheese-lottie-text.dll` in `Windows/x86_64`, stripped, exports limited by a module-definition file, libc++/libunwind static, importing only `KERNEL32.dll` and the Universal C Runtime |
| Linux | `libbabycheese-lottie-thorvg.so` and `libbabycheese-lottie-text.so` in `Linux/x86_64`, stripped with package SONAMEs, libc++/libunwind static, glibc symbol versions no newer than 2.17 |
| Android | `libbabycheese-lottie-thorvg.so` and `libbabycheese-lottie-text.so` in each of `arm64-v8a`, `armeabi-v7a`, and `x86_64`, stripped with package SONAMEs and 16 KiB alignment |
| WebGL | `libbabycheese-lottie-thorvg.a`, `libbabycheese-lottie-text.a`, and `libbabycheese-lottie-text-wasm2023.a`; wasm32, with one Text variant linked per player and only the explicit package ABI globally visible |
| iOS | One `BabyCheeseLottieNative.xcframework` containing an isolated iOS 13 arm64 device archive and iOS Simulator 14 arm64/x86_64 aggregate archive |

The resulting package-isolated layout is **2/2/2/2/3/1**: two artifacts each
for macOS, Windows x86_64, and Linux x86_64, two per Android ABI, three for WebGL, and one XCFramework for iOS. FreeType,
HarfBuzz, HarfBuzz Subset, and SheenBidi are folded into the text artifact rather
than shipped as standalone package plugins. The iOS aggregate contains both
ThorVG and text, exposes the combined 25 + 9 ABI, and localizes every other
definition. Deterministic archive operations reduce incidental variation, but
the release contract remains source-pinned and toolchain-asserted rather than a
cross-host byte-reproducibility guarantee.

## Script checks and final artifact audit

The macOS script creates/validates universal outputs with package `@rpath`
install IDs, ad-hoc signs them, and runs:

- the ThorVG Unicode rendering smoke;
- a rectangle geometry-slot smoke proving apply/reset changes raster coverage
  without an ownerless-slot crash;
- a four-canvas concurrency smoke comparing 1,440 vector-and-image renders with
  sequential golden hashes while ThorVG's internal worker count is zero;
- merge modes 1–5 plus one-operand, ordering, transform, fill-rule, Trim,
  Repeater, nested-group, and stroke-boundary cases; and
- a text-selector cluster smoke proving non-bijective Latin ligature, Arabic,
  and Devanagari cluster mappings.

Android's script builds all ABIs, applies 16 KiB linker alignment, assigns
package SONAMEs, hides every symbol outside the component ABI, and strips the
outputs. The Windows script links each DLL with a module-definition export
list and MinGW auto-export disabled; the pinned Clipper2 header is compiled
with `-include iterator` because llvm-mingw's libc++ no longer includes
`<iterator>` transitively. The Linux script links with a version script and
checks the SONAMEs. Both link the native smokes against the new libraries; only
a matching host can run them, so the Linux script runs them on Linux x86_64 and
the Windows script leaves them, with the DLLs and fonts, in
`Plugins/build~/windows/smoke` for a Windows x64 machine.
WebGL internalizes its linked bitcode against the two exact allowlists.
iOS combines all inputs per architecture, then localizes every symbol outside
the combined 34-entry package ABI before `xcodebuild -create-xcframework`.

`audit-native.sh` independently enforces the 2/2/2/2/3/1 artifact counts, stable
Unity metadata identities, target/importer settings, architectures, dependency
names, Windows ASLR/DEP flags and UCRT-only imports, the Linux `GLIBC_2.17`
ceiling, macOS 11.0 and iOS device 13/simulator 14 minimums, Android 16 KiB
alignment, and exact 25 + 9 ABI allowlists. It rejects generic ThorVG, FreeType,
HarfBuzz, SheenBidi, and global allocator definitions. Its macOS collision smoke
loads a synthetic plugin that owns those generic symbol families alongside the
two Baby Cheese dylibs, then executes both generic and namespaced APIs to prove
they remain independent.

## Phase 7 certification hashes

Two clean 2026-07-23 rebuilds with the recorded toolchain produced an identical
13-file native manifest, SHA-256
`5d7834b13c3726e89f19b1d4f1b8c2adce06efda27fc4724f16e6b5cc604786b`.
Both rebuilds passed `audit-native.sh` and the synthetic collision smoke. The
canonical per-file SHA-256 table is in
[../../NATIVE_INTEGRATION.md](../../NATIVE_INTEGRATION.md#phase-7-certification-hashes).

See [../../NATIVE_INTEGRATION.md](../../NATIVE_INTEGRATION.md) for importer,
ABI, lifetime, fallback, and final-link details.
