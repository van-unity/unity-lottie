# Native dependency builds

These scripts fetch and verify immutable upstream commits, then build the native
libraries used by Baby Cheese Lottie. They never write dependency sources or
intermediates outside `Plugins/sources~` and `Plugins/build~`; both directories
are ignored by the repository.

## Pinned sources

| Project | Upstream tag | Verified commit |
|---|---|---|
| ThorVG | `v1.0.7` | `1eef89b3ae16e7a00ccc7d8fadb493cc27f56d26` |
| HarfBuzz | `14.2.1` | `56feae4035bdd48f62ba2b8d8c16232d4d89b3a4` |
| FreeType | `VER-2-14-3` | `0a0221a1347e2f1e07c395263540026e9a0aa7c7` |

These mappings were verified against the primary repository APIs on 2026-07-13.
`fetch-sources.sh` fetches each tag from its primary repository, resolves
annotated tags to commits, and refuses a tag whose commit differs from the pin.
Existing source trees must be clean; the script never discards local changes.

`build-ios.sh` and `build-webgl.sh` create a fresh ThorVG copy under
`Plugins/build~` and apply `thorvg-static-weak-allocators.patch` there. The
tracked patch makes ThorVG's four global scalar/array allocation operators weak
and replaceable for Unity's final static link. The preparation step verifies
all four annotations and leaves the pinned source checkout untouched. macOS and
Android dynamic-library builds do not apply this patch.

## Prerequisites

- Git, Meson, Ninja, and pkg-config on the host.
- `patchelf` for Android ELF SONAME/NEEDED normalization.
- Xcode command-line tools for macOS and iOS.
- The Android and WebGL modules for the project's exact Unity editor version.

The scripts use `ProjectSettings/ProjectVersion.txt` to locate a Unity Hub editor
under `/Applications/Unity/Hub/Editor/<version>`. Set `UNITY_ROOT` when the
editor is installed elsewhere. Executable paths can be overridden with
`GIT`, `MESON`, `NINJA`, `PKG_CONFIG`, `XCRUN`, `XCODEBUILD`, `LIPO`, `OTOOL`,
`INSTALL_NAME_TOOL`, `CODESIGN`, `LIBTOOL`, and `PATCHELF`.

## Commands

```sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/fetch-sources.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-macos.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-android.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-webgl.sh
./Packages/com.babycheese.lottie/Plugins/build-scripts/build-ios.sh
```

Useful platform overrides:

- `MACOSX_DEPLOYMENT_TARGET` defaults to `12.0`.
- `ANDROID_NDK_ROOT` defaults to Unity's bundled NDK; `ANDROID_API` defaults to
  API 23.
- `UNITY_EMSCRIPTEN_ROOT` defaults to Unity's bundled WebGL Emscripten root.
  `EM_CONFIG` can override its `.emscripten` configuration.
- `IOS_DEPLOYMENT_TARGET` defaults to `13.0`.

## Outputs

| Target | Outputs |
|---|---|
| macOS | Universal arm64/x86_64 dylibs in `Plugins/macOS/` |
| Android | Shared libraries with Unity-compatible unversioned SONAMEs in `Plugins/Android/<abi>/` for `arm64-v8a`, `armeabi-v7a`, and `x86_64` |
| WebGL | Emscripten static archives in `Plugins/WebGL/` |
| iOS | One aggregate device arm64 plus universal simulator XCFramework in `Plugins/iOS/` |

The build includes `libharfbuzz-subset` in addition to the main HarfBuzz
library. ThorVG is configured with its CPU renderer, C API, and Lottie/SVG/PNG/
JPG/WebP loaders. Its `extra` array is empty so JerryScript expressions and
OpenMP are not shipped. Runtime expressions are therefore unsupported until
the editor expression-baking pipeline is implemented. WebGL
disables ThorVG and HarfBuzz multithreading; all other targets enable ThorVG's
task scheduler.

Unity automatically links only WebGL `libthorvg.a`. The FreeType, HarfBuzz, and
HarfBuzz Subset WebGL archives remain shipped for provenance and future text
integration, but their PluginImporters are disabled because Unity 6 already
exports overlapping text symbols. The iOS aggregate XCFramework is linked and
not embedded; the package post-build hook preserves the UnityFramework link and
removes any application Embed Frameworks entry.

Checked-in static artifact hashes from the verified 2026-07-13 build are:

| Artifact | SHA-256 |
|---|---|
| `Plugins/WebGL/libthorvg.a` | `a9620d64f3210c0ac3707d9848cccfa56c66b1709b66e625b00454961c955768` |
| iOS device `libbabycheese_lottie_native.a` | `ad0b1be8b27a2fc71198504d154ac33a9162e53f94f86f384057265d669b4855` |
| iOS simulator `libbabycheese_lottie_native.a` | `90fa37c1ffa2d1f36234f61135c32946f9644672d27cd33e90cece555fdf0a34` |

The verified players used Unity `6000.3.10f1`: macOS Mono built with zero errors
and warnings; the Android ARM64 IL2CPP BuildReport recorded zero errors and
warnings while its raw compiler log contained one Unity clang option-order
warning; WebGL built with zero errors and two Unity URP template macro warnings;
and iOS DeviceSDK generation had zero errors and warnings. The Android package
contained all four native libraries and passed `zipalign -P 16`. The
signing-disabled Xcode link succeeded with all 17 used ThorVG C ABI symbols and
no duplicate allocator errors; its generated/toolchain output contained 129
warning lines. Android and iOS were not run on devices; these build results are
integration evidence, not full Lottie-conformance evidence.
