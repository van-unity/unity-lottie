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
