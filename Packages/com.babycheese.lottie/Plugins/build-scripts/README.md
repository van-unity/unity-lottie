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
Clipper2 merge-path, and rectangle geometry-slot patches. iOS and WebGL
additionally apply weak allocator definitions for the final static link.
WebGL builds a second isolated text dependency graph with prefixed FreeType
symbols. iOS rewrites every private FreeType, HarfBuzz, HarfBuzz Subset, and
SheenBidi definition/reference into a package namespace before aggregation.
Patch signature checks, symbol-closure checks, and Clipper2 byte comparisons
are part of the scripts, not optional manual steps.

## Prerequisites

- Git, Meson, Ninja, pkg-config, and Perl `shasum` (or a compatible
  `CLIPPER2_SHASUM`).
- `patchelf` for Android SONAME/NEEDED normalization.
- Xcode command-line tools for macOS; full `xcodebuild` and `llvm-objcopy` for
  iOS. The iOS script finds `llvm-objcopy` on PATH or in Unity's installed
  Android/WebGL toolchain.
- Android and WebGL modules for the exact Unity editor version in
  `ProjectSettings/ProjectVersion.txt`.

The default Unity root is
`/Applications/Unity/Hub/Editor/<project-version>`. Override it with
`UNITY_ROOT`. Tool overrides are `GIT`, `MESON`, `NINJA`, `PKG_CONFIG`,
`XCRUN`, `XCODEBUILD`, `LIPO`, `OTOOL`, `INSTALL_NAME_TOOL`, `CODESIGN`,
`LIBTOOL`, `PLUTIL`, `PATCHELF`, and `CLIPPER2_SHASUM`.
Set `LLVM_OBJCOPY` when the iOS symbol-rewrite tool is elsewhere.

Platform overrides:

- `MACOSX_DEPLOYMENT_TARGET` (default `12.0`);
- `ANDROID_NDK_ROOT` (default Unity NDK) and `ANDROID_API` (default 23);
- `UNITY_EMSCRIPTEN_ROOT` (default Unity WebGL Emscripten) and `EM_CONFIG`;
  and
- `IOS_DEPLOYMENT_TARGET` (default `13.0`).

## Commands

Run from the repository root:

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/fetch-sources.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-macos.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-android.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-ios.sh
```

Each platform command resets only its own directory below `Plugins/build~`,
asserts every pin, builds from source, performs its platform-specific
normalization/checks/smokes, and installs artifacts under `Plugins/`. The wider
cross-platform ABI/export/importer audit described below is a separate final
verification step.

## Configuration

ThorVG enables the CPU renderer, C API, partial rendering, file input, and
Lottie/SVG/PNG/JPEG/WebP loaders. Its `extra` option is empty, so JerryScript and
OpenMP do not ship. WebGL disables native threading.

HarfBuzz is built with FreeType and subsetting. The package text ABI adds
SheenBidi and exposes exactly nine functions for font lifetime, coverage,
shaping, outline extraction, subsetting, bidi runs, script runs, and mirrors.
ThorVG exposes the 20 functions currently declared by managed code, including
Lottie slot generation/application/deletion for typed runtime bindings.

The merge patch compiles the retained Clipper2 engine into ThorVG and implements
Lottie merge modes 1–5 with ordered modifiers and bounded adaptive cubic
flattening. The Unicode patch makes ThorVG's text selector iteration
Unicode-scalar aware. The geometry patch gives rectangle position/size/radius
slots their real owner, implements reset/copy semantics, and rejects ownerless
targets. Expression execution is intentionally absent from native runtime
builds; editor Jint baking supplies ordinary keyframes/bindings.

## Outputs

| Target | Outputs |
|---|---|
| macOS | Six universal arm64/x86_64 dylibs in `Plugins/macOS/`, loader-path normalized and ad-hoc signed |
| Android | Six stripped shared libraries in each of `arm64-v8a`, `armeabi-v7a`, and `x86_64`, with unversioned dependencies and 16 KiB alignment |
| WebGL | Six wasm32 archives in `Plugins/WebGL/`; the enabled text aggregate prefixes its private FreeType symbols |
| iOS | One XCFramework containing isolated aggregate arm64 device and arm64/x86_64 simulator archives |

The six logical components are ThorVG, the Baby Cheese text ABI, FreeType,
HarfBuzz, HarfBuzz Subset, and SheenBidi. On WebGL, the enabled text aggregate
contains its dependency objects and prefixes FreeType only; HarfBuzz and
SheenBidi retain their upstream C symbol names. The four standalone dependency
archives are disabled and retained for build reproducibility. On iOS, all six
components are folded into one aggregate per architecture after all private
text-dependency symbols are namespaced. The builder verifies zero surviving
unprefixed dependency definitions/references, complete private closure, and the
unchanged 20 + 9 public ABI. It also zeroes archive table-of-contents timestamps
and canonicalizes the XCFramework plist; two clean final builds were
byte-identical.

## Script checks and final artifact audit

The macOS script creates/validates universal inputs, rewrites loader paths,
ad-hoc signs outputs, and runs:

- the ThorVG Unicode rendering smoke;
- a rectangle geometry-slot smoke proving apply/reset changes raster coverage
  without an ownerless-slot crash;
- merge modes 1–5 plus one-operand, ordering, transform, fill-rule, Trim,
  Repeater, nested-group, and stroke-boundary cases; and
- a text-selector cluster smoke proving non-bijective Latin ligature, Arabic,
  and Devanagari cluster mappings.

Android's script builds all ABIs, sets 16 KiB linker flags, normalizes
SONAME/NEEDED, and strips outputs. WebGL's script verifies FreeType isolation,
the nine text exports, and the prepared weak allocator source. iOS builds and
aggregates all architectures before `xcodebuild -create-xcframework`.

After all four scripts exited 0 on 2026-07-14, a separate read-only artifact
audit verified all 18 Android ELFs for architecture/class, ≥16 KiB LOAD
alignment, normalized dependencies, importer declarations, and 20 + 9 strong
exports; all six WebGL wasm32 archives, exports, weak allocators, FreeType
isolation, and ThorVG dependencies; every iOS architecture archive, plist,
exports, and weak-external allocators; and the macOS architectures, loader
paths, signatures, and exports.

Primary hashes from that final build/audit:

| Artifact | SHA-256 |
|---|---|
| geometry patch | `b59be6be97b8ff97f030e745e354217c0bdf82e6d23dceb02ee3e4cf0bd988d3` |
| merge patch | `cca7a16cd1cb88c89de87586a8b7374f7c27dcb7cb01b2adb288890b89a48ff1` |
| macOS ThorVG | `1a7c7e3050799724a64f27f0be64897e8403ef08c54c169ef5b47d9259fb6745` |
| Android arm64 text / ThorVG | `a51ec37a095722a40af9dd521d60891e73496c82e1b7725c701a4e187d2b6dd5` / `a85b2080fa10b98b05b2a9a2d5fec1e759c48de586759181ee77bceeae1a2695` |
| Android armv7 text / ThorVG | `60bf2b74229b84535a77c1b65d1f273fbefd8fd0bde9f37a3a5edf65d700aa51` / `06058cfad34d2fdbd13d65f54321174a56ce452639d1c70816217ca1986db464` |
| Android x86_64 text / ThorVG | `faab81967ab3065c70a87b9f9c84021a41b8052171beffa006af3131a75f0a2d` / `03b0744d859b378385f29908bb463508981420045f92d137c20f1484341a73a6` |
| WebGL text / ThorVG | `75ca4e9a06a738c16460bb54dc154bc2175e5e027c2802e402114d8ae09533c0` / `903527700e5ce95fd266bac94d252f03524f58824f67f2491cace59dcaab45a8` |
| iOS device aggregate | `4d37d345dc3de12fa475ea6c67ea5a6e4b4d6e9290974b9f1bc927d79feb9d99` |
| iOS simulator aggregate | `80c8ff4eaea5a0bf8a1d95e5fe94b5e00c290b8a8ea2fa00a6cce39a5361bb02` |

See [../../NATIVE_INTEGRATION.md](../../NATIVE_INTEGRATION.md) for importer,
ABI, lifetime, fallback, and final-link details.
