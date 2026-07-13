# Changelog

All notable changes to Baby Cheese Lottie are documented here. The package is
pre-1.0; entries describe delivered behavior and do not imply full Lottie
parity.

## [0.1.0] - 2026-07-13

### Added

- Unity 6 URP package structure and assembly definitions.
- Strict `.json`, gzip `.tgs`, and dotLottie v1/v2 animation-container import.
- Multiple dotLottie animation sub-assets and manifest-default selection.
- Imported animation metadata, markers, feature reports, and diagnostics.
- Conservative capability detection and native routing for masks, track
  mattes, merge paths, non-normal blend modes, effects, text, images,
  expressions, repeaters, precompositions, solid layers, time remapping, 3D
  layers, unsupported complex paint scopes, auto-orient, motion blur, layer
  styles, malformed polystar points, unsupported paint ordering,
  topology-changing paths, malformed shape payloads, invalid stroke styles,
  and unsupported or unknown layer/shape types. Hidden render-only content is
  ignored without losing analysis of hidden parent transforms.
- Import-time baked managed meshes for the supported shape subset, with
  back-to-front layer and sibling-group emission that preserves Lottie's
  front-most-first stacking order.
- Pinned LibTessDotNet 1.1.15 fill tessellation with nonzero/even-odd compound
  contours, linear/radial vertex gradients, trim paths, dashed strokes,
  butt/round/square caps, miter/round/bevel joins, animated miter limits, and
  rounded fractional polystars in the managed lane.
- Managed alpha shape track-matte baking, including the golden animation's
  matte pair, plus an explicit Auto/Managed/Native backend preference for
  deterministic fallback testing and developer control.
- World-space `LottieRenderer` playback, seeking, segments, markers, once/loop/
  ping-pong modes, sorting, material override, and billboard support. Playback
  accepts signed deltas and speed, preserves traversal direction across large
  loop/ping-pong advances, and keeps marker callbacks safe when they seek,
  pause, stop, replace assets, disable the renderer, or attempt recursive
  advancement.
- Edit-mode inspector metadata, timeline scrubbing, and runtime-path preview.
- ThorVG texture-quad backend with deterministic native/Unity resource cleanup
  and managed fallback on expected native loader/preparation failures.
- Reproducible pinned ThorVG 1.0.7, HarfBuzz 14.2.1, and FreeType 2.14.3 builds.
- macOS universal dylibs, Android arm64-v8a/armeabi-v7a/x86_64 shared libraries,
  WebGL static archives, and an iOS device/simulator XCFramework.
- Static-link preparation for iOS and WebGL that applies a tracked ThorVG patch
  making its four global allocation operators weak and replaceable, without
  modifying the pinned source checkout.
- Per-platform Unity plugin importer metadata, including Android 16 KiB ELF
  alignment declarations, WebGL exclusion of currently unused HarfBuzz/
  FreeType archives, and iOS link-without-embed postprocessing for the static
  XCFramework.
- Unity 6 Roslyn 4.3 compatibility source generator for authored
  `[LibraryImport]` declarations, with deterministic compiler smoke tests.
- EditMode math/container/capability/import tests and PlayMode playback, marker,
  render-output, multi-instance, and steady-state allocation tests.
- Importable `World-Space Playback` sample scene and `.tgs` animation.
- Package, native integration, build, license, and verified run documentation.

### Verified

- Unity `6000.3.10f1`: 69/69 EditMode and 21/21 PlayMode tests passed with no
  failures or skips; the sample completed 60 frames.
- The LibraryImport generator passed all seven compiler smoke paths and the
  checked-in analyzer SHA-256 matched
  `bac445b088511ec3bd53f76e85b05d5801fa41daf08af075920144018356fa5c`.
- A macOS Mono player built without errors or warnings and rendered the native
  546 x 510 golden animation for two loops.
- An Android ARM64 IL2CPP player completed with a Unity BuildReport of zero
  errors and warnings, packaged all four native libraries, and passed
  `zipalign -P 16`. Its raw compiler log contained one Unity clang option-order
  warning; it was not run on a device.
- A WebGL player built with no errors and two Unity URP template macro warnings,
  then rendered the native 546 x 510 animation for two loops in a browser with
  no console errors.
- An iOS DeviceSDK project generated without errors or warnings. Its static
  XCFramework appeared once in Frameworks and not in Embed Frameworks; a
  signing-disabled Xcode device build succeeded with all 17 ThorVG C ABI
  symbols and no duplicate allocator errors. The Xcode log contained 129
  warning lines from generated/toolchain output; it was not run on a signed
  device.

### Known limitations

- The managed path is baked per frame and supports only simple shape-layer
  geometry, solid fills/strokes, transforms, and related keyframes; it is not
  the planned Burst/Jobs/SoA runtime implementation.
- Repeaters, precompositions, unsupported paint stacking scopes, and several
  parity-lane Lottie constructs are not implemented by the managed baker.
- ThorVG 1.0.7 does not guarantee the requested merge-path, text, image,
  expression, and effect parity in this integration.
- Expression baking/bindings, HarfBuzz/FreeType text integration, font
  resolution/subsetting/fallback, dotLottie images/themes, dynamic text, and
  runtime property overrides are not implemented.
- Windows and Linux native binaries and conformance-suite results are not
  present in this release candidate.
- Android and iOS device runtime smoke, macOS IL2CPP, CoreCLR player coverage,
  and Windows/Linux player coverage have not been recorded.
- Missing `__Internal` symbols on iOS/WebGL are player-link failures rather than
  recoverable runtime fallback cases.

Full project-goal parity is not complete; the verified matrix establishes the
implemented subset and integration boundaries only.
