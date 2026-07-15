# Changelog

All notable changes to Baby Cheese Lottie are documented here. The package is
pre-1.0; entries describe delivered behavior and do not imply universal Lottie
or After Effects parity.

## [0.2.0] - 2026-07-15

### Animator-style Lottie state machines

- Added reusable `LottieAnimatorController` assets with named Lottie states,
  a default Entry state, Any State transitions, normalized Exit Time, ordered
  transition priority, and AND-combined conditions.
- Added Float, Integer, and Bool parameters with stable name hashes, authored
  defaults, and type-safe runtime setters/getters. One-shot Trigger parameters
  expose set/reset APIs and are consumed only after a destination state
  successfully starts.
- Extended `LottieRenderer` with controller playback, direct state play,
  current-state queries/events, state Speed and Loop Mode, parameter APIs, and
  zero-allocation steady-state transition evaluation through its existing
  single-backend playback owner. Destination preparation is transactional:
  failed state entry retains triggers and restores the prior playable state,
  with bounded retries instead of per-frame backend rebuilds or log flooding.
- Added a dockable Animator-style graph editor with Entry/Any State nodes,
  native pan/zoom/selection, Lottie asset drag-and-drop, ports and transitions,
  parameter and selection sidebars, Undo/Redo, contextual state actions, and
  Play Mode active-state highlighting.
- Kept Unity-authored transitions instantaneous and added deterministic
  dotLottie v2 execution to the same controller/runtime: typed inputs and
  guards, global/local priority, ordered actions/events, finite/full-bounce
  completion, host-routed interactions, transactional destination preparation,
  and reference-pinned same-animation cubic-Bezier tweening. Cross-animation
  Tweened transitions use the pinned player's immediate behavior rather than an
  invented crossfade. Embedded selection is explicit, URL actions are typed and
  default-denied without a platform call, and automatic layer hit testing,
  configurable URL policy, and background rendering remain Task 3 boundaries.

## [0.1.0] - 2026-07-14

### Offline import optimization

- Added a default-off, entirely local Analyze/Safe/Performance workflow for
  `.json`, `.tgs`, and dotLottie v1/v2 sources. Original source files remain
  immutable and continue to import through the unchanged path when disabled.
- Added deterministic structural/work metrics, source/settings/version proof
  currency, fail-closed feature diagnostics, cancellation-safe operations,
  original restoration, and validated non-destructive optimized export.
- Added real-backend sampled/full visual verification and a comparison window
  with timeline, original/candidate/difference views, alpha checkerboard, and
  precise error statistics. Sampled results are never labelled complete.
- Bound proof currency to Native Render Scale, verified canonical `1.0` plus
  the active native raster size, and applied visual limits independently to
  every frame/backend/theme/scale capture so exact captures cannot mask a
  failure. Export rejects unverified destination scale or Unity font-map
  context before writing.
- Added exact Safe passes for deterministic compaction, proven root
  defaults/empty containers, and constant-property collapse. Added explicitly
  lossy, tolerance-bounded consistent cubic-path simplification, compatible
  linear numeric-keyframe reduction, and optional known non-timing numeric
  rounding in Performance mode.
- Reused normal importer expression/binding baking, theme/slot variants, text
  shaping, font resolution, and schema checks to verify and compare otherwise
  compaction-only candidates. Unpreparable or schema-incompatible candidates
  visibly retain Original.
- Image recompression remains unavailable and embedded image bytes are retained
  exactly. Optimization never changes authored FPS, timing, dimensions,
  logical/world size, Native Render Scale, masks, mattes, text, or effects.

### Import and baked data

- Added Unity 6 URP package/assembly structure and strict `.json`, bounded gzip
  `.tgs`, and bounded dotLottie v1/v2 import.
- Added deterministic multiple-animation import, manifest default/initial
  selection, embedded image/font/theme retention, project-local dependency
  tracking, and safe native JSON resource embedding.
- Added container traversal, decoded-size, aggregate-size, entry-count, and
  exact non-truncating compression-ratio defenses with actionable diagnostics.
- Added a strict typed Newtonsoft model covering standard layer and shape
  discriminators, polymorphic properties, masks, mattes, effects, assets,
  markers, and raw retention of unknown forward-compatible objects.
- Replaced per-frame imported meshes with a validated binary IR: quantized
  frame geometry, gradients, bounds, delta-encoded property SoA, layer timing,
  parenting/matte links, stable property ids, and optional morph IR.
- Added animation-wide and per-layer/precomposition capability records. Content
  whose animation is not continuously represented in managed IR is tagged
  `IntegerFrameBakedAnimation` and routed native with an explicit fallback
  diagnostic.
- Added serialized per-asset **Native Render Scale** import control, default
  `1.0`, with deterministic requested dimensions and unchanged logical/world
  size. Runtime never automatically downscales an asset.

### Managed mesh lane

- Added shared asset/theme geometry arenas, one shared frame mesh, shared
  gradient atlases/materials, and deterministic final-lease disposal.
- Added Burst property/transform jobs and continuous render-driven transforms,
  opacity, and single-color updates for bounded root-layer compositions.
- Added a bounded topology-stable one-root path-morph lane with runtime
  tessellation, dirty-frame reuse, fill/stroke/trim/dash, and gradient support.
- Added adaptive bezier flattening, LibTessDotNet nonzero/even-odd compound
  fills, rectangles, ellipses, polystars, paths, groups, linear/radial
  gradients, trim paths, dashes, caps, joins, transforms, easing, spatial
  tangents, and animated style evaluation to the managed baker.
- Added managed alpha shape track-matte composition used by the repository
  golden animation.
- Added lit/unlit premultiplied-alpha URP material variants, frame/gradient
  shader paths, two-sided plane normals, validated non-mutating material
  overrides, sorting, billboard mode, 4x MSAA project settings, and the URP
  Forward+ cluster-light shader variant required for correct lit output.
- Split the shader's exact managed and native `_UseTexture` branches so native
  quads do not evaluate managed gradients/sRGB conversion and managed meshes do
  not sample an unused texture.

### Native parity lane

- Added deterministic ThorVG texture-quad rendering and cleanup with a single
  precise managed-fallback warning for recoverable native failures.
- Pinned ThorVG 1.0.7, Clipper2 2.0.1, HarfBuzz 14.2.1, FreeType 2.14.3, and
  SheenBidi 3.0.0 with reproducible source verification.
- Patched ThorVG for Unicode-scalar text iteration and Clipper2-backed Lottie
  merge modes 1–5. Merge handling preserves subtract order, group transforms,
  adaptive cubics, fill rules, Trim/Repeater ordering and transforms, nested
  modifier scope, one-operand semantics, and stroke boundaries.
- Patched ThorVG rectangle position/size/radius slots to retain their geometry
  owner, support backup/reset/copy, and reject unsupported ownerless targets
  instead of crashing during slot application.
- Scheduled independent native canvases concurrently through Unity jobs while
  keeping ThorVG's measured-best internal worker count at zero, isolated each
  canvas's scratch state, restored Lottie child dirty-region tracking, limited
  straight-alpha conversion to committed damage, and removed the extra
  native-buffer-to-Unity-texture copy.
- Added byte-exact opaque/translucent linear-gradient raster paths, a larger
  bounded RLE scratch pool, a portable endpoint classifier, and a 16-pixel
  interleaved-alpha arm64 scan; all real-animation frame streams remain
  byte-identical.
- Added checked-in macOS universal dylibs, Android arm64-v8a/armeabi-v7a/x86_64
  shared libraries, WebGL archives, and iOS device/simulator XCFramework
  aggregates for renderer and text dependencies.
- Added Android stripped/unversioned/16 KiB-aligned output, isolated WebGL text
  symbols, weak replaceable allocators for static ThorVG links, and iOS
  link-without-embed postprocessing.
- Added full iOS private text-dependency isolation for FreeType, HarfBuzz,
  HarfBuzz Subset, and SheenBidi, with archive-closure and public-ABI checks;
  Unity's built-in text versions can no longer satisfy package-internal calls.
- Added Unity 6 Roslyn 4.3-compatible source generation for authored
  `[LibraryImport]` declarations and a seven-path compiler smoke suite.

### Expressions, bindings, resources, and themes

- Added editor-only Jint expression baking for time/frame/value math, seeded
  `wiggle`, `loopIn`/`loopOut`, explicit links, dependency ordering, and normal
  layer-transform references (`thisComp.layer`, `thisLayer`, `transform`, and
  `parent`). AE globals are recognized only when the identifier is not shadowed
  by a JavaScript local.
- Added precise invalid/cyclic/runtime-dependent diagnostics and typed fallback
  bindings instead of silently freezing unproven expressions.
- Added transactional numeric/vector/color/boolean property bindings for
  native slots and encoded managed properties.
- Added dotLottie theme validation and fully baked managed/native/property/text
  variants with playback-preserving `SetTheme`/`ClearTheme`.
- Added embedded/project-local image and font normalization for the native
  renderer.

### Text

- Added a native text ABI over HarfBuzz, FreeType, HarfBuzz Subset, and
  SheenBidi using source-generated interop.
- Added bidi runs and mirroring, script runs, HarfBuzz shaping, cluster-level
  glyph fallback, FreeType outlines/metrics, and strict Unicode validation.
- Added embedded → developer-mapped → bundled Noto resolution, optional
  import-only system fonts, glyph-level fallback, and static font subsetting
  with retained required name/license records.
- Added static/document-keyframed local-glyph rewriting, dynamic text bindings,
  native reload with rollback, and position/scale/rotation/opacity/fill/stroke/
  tracking animator plans.
- Added fail-closed selector validation: the exact constant, non-randomized
  Square Percentage selector with Start `0`, End `100`, and Offset `0` remains
  available for complex shaping; other selective character/word/line ranges
  require an equivalent logical cluster/unit stream, and mismatched ThorVG
  percentage denominators report a precise preparation failure.
- Added a Windows/Linux editor fallback that retains original text JSON and a
  valid explicitly incomplete plan instead of hard-failing the whole import.

### Playback and editor tooling

- Added world-space `LottieRenderer` playback, seeking, segments, named
  markers, Once/Loop/PingPong, signed speed/delta, stable marker ordering,
  reentrant callback ownership, and bounded huge-delta marker replay.
- Added Auto/Managed/Native preference, runtime route/output/vertex reporting,
  themes, bindings, dynamic text, sorting, material, lighting, and billboard
  APIs.
- Added timeline scrubbing and live edit-mode preview through the real runtime
  path, plus importer font-map assignment controls.
- Added the importable `World-Space Playback` sample.
- Added a four-animation Android benchmark overlay with 60 FPS requested only
  by the benchmark app, per-stage ThorVG timings, and requested/effective native
  texture diagnostics. The library does not set `Application.targetFrameRate`.
- The source-faithful OnePlus BE2013 scale-1 control improved measured
  presentation from 20.916 to 35.070 FPS. The sample's explicit scale `0.25`,
  4× MSAA, and disabled camera post-processing held 59.855 FPS across 750
  presentation intervals at 60 Hz, with no interval over 20 ms. Importer and
  library defaults remain scale `1.0`.

### Tests and conformance evidence

- Added math, easing, spatial bezier, tessellation, property IR, morph IR,
  container, routing, expression, text, theme, resource, inspector, and native
  integration tests.
- Added Lottie Animation Community and Airbnb lottie-android snapshot fixtures
  with exact revisions, hashes, and retained licenses.
- Added deterministic golden discovery across `Assets/TestLottie`,
  `Assets/TestLotie`, and `Assets/test-lotie`, including a visible generated
  fixture when no supported input exists.
- Added generic two-loop, visible-output, zero-steady-state-GC acceptance plus
  repository-specific golden route/visual/performance regressions.
- Added native Unicode/text and merge semantic smokes, including nested group
  modifiers, plus a rectangle geometry-slot raster/apply/reset regression.
- Added importer-default/persistence, exact requested dimensions, logical/world
  bounds, straight-RGBA transparency, moving dirty clear, scaled masks, blur,
  shadow, and theme-switch regressions without altering source frame rate.

### Verification boundary

- Final Unity `6000.3.10f1` certification passed 262/262 EditMode and 38/38
  macOS Metal PlayMode tests with zero failures, skips, or package
  compiler/shader diagnostics. This includes native and forced-managed
  two-loop visible golden output, zero steady-state GC, 25 managed instances,
  native geometry/color bindings and lifecycle, lit/Forward+/MSAA, merge
  modes, and semantic snapshots.
- All four native scripts rebuilt final artifacts from clean pins. Fresh Unity
  players built with zero BuildReport errors/warnings for macOS Mono, Android
  ARM64 IL2CPP, WebGL, and iOS DeviceSDK. macOS and WebGL runtime smokes passed;
  Android packaging/alignment and the signing-disabled iOS device link passed.
  Android arm64 exact-frame, blend, concurrency, and performance runs completed
  on a OnePlus BE2013. iOS signed-device runtime was not attempted because no
  signing identity/device was available; see `RUN_REPORT.md`.

### Known boundaries

- Managed continuous morph evaluation is deliberately bounded; other managed
  animation uses integer-frame baked sampling and prefers native for subframe
  fidelity.
- Selective character/character-excluding-spaces animators cannot yet preserve
  AE logical-character selection over ligature, decomposed, or reordered
  shaping clusters. Index-based word/line selectors remain supported when the
  authored unit order is preserved, including multi-glyph clusters and
  reordering within a unit.
- Windows/Linux native binaries are not shipped.
- iOS signed-device runtime, CoreCLR, macOS IL2CPP, Windows/Linux
  players, and a broad reference-image/device performance matrix remain
  additional release validation.
- Missing `__Internal` symbols on iOS/WebGL are player-link failures rather than
  recoverable runtime fallback cases.
