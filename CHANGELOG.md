# Changelog

## [Unreleased]

### Added

- Windows x64 and Linux x64 native libraries
  (`Plugins/Windows/x86_64/babycheese-lottie-{thorvg,text}.dll` and
  `Plugins/Linux/x86_64/libbabycheese-lottie-{thorvg,text}.so`), imported for
  the editor and standalone player of that OS. Windows and Linux editors and
  players now use the native ThorVG lane (masks, mattes, precomps, text,
  images, effects) and prepare native text at import, as macOS does. The DLLs
  need only the Windows 10 Universal C Runtime; the shared objects need glibc
  2.17 or newer. Windows on Arm and 32-bit Windows still report native as
  unavailable and use the managed fallback.
- `build-windows.sh` (llvm-mingw 20261202, UCRT) and `build-linux.sh`
  (Zig 0.17.1) cross-build those libraries from macOS or Linux with the same
  pinned sources and patches, and `audit-native.sh` checks their machine type,
  exports, dependencies, glibc ceiling, and import settings.

### Changed

- The repository root is now the package. Install by git URL without a path
  parameter: `https://github.com/van-unity/unity-lottie.git#<tag>`. Releases
  up to `0.7.0` still need `?path=/Packages/com.babycheese.lottie`. The
  development Unity project is no longer in the repository; contributors load
  the package into their own project through a `file:` dependency. Asset GUIDs
  are unchanged.
- The native build scripts no longer read the Unity version from a project's
  `ProjectVersion.txt`; they pin the editor version that builds the shipped
  binaries (`6000.3.10f1`). `UNITY_ROOT` still overrides its location.

### Known behavior

- The new libraries were cross-built and audited on macOS only. They have not
  yet been loaded in a Windows or Linux editor or player, and their native
  smokes have not been run on those systems.

## [0.7.0] - 2026-11-10

### Added

- UI Toolkit `LottieElement`, with UXML/UI Builder attributes, direct managed
  mesh and native-texture presentation, shared playback/controller APIs,
  layout and aspect fitting, tint, hierarchy opacity and clipping, panel
  lifecycle management, and UI Toolkit pointer routing.
- Importable **UI Toolkit Playback** sample with UXML/USS, three independent
  elements, playback and seek controls, resize, aspect fitting, and opacity.

### Fixed

- The package compiles on Unity 6000.3 again: the UI Toolkit surface passed
  `TextureOptions.SkipDynamicAtlas`, which is public only from Unity 6000.5.
  Earlier supported editors use the three-argument `DrawMesh`.
- Windows and Linux editors with Android, iOS, or WebGL as the active build
  target no longer report the native libraries as available. Text Lotties
  import there with the documented "native text unavailable" warning instead
  of failing, and playback falls back without probing a missing library.
- dotLottie `Bounce` and `ReverseBounce` states keep their reversed direction
  when a marker or interaction callback changes playback during the return
  leg; playback could previously be pinned at the turnaround.
- A throwing `MarkerReached`/state callback or a failed prepare inside a
  `LottieElement` is logged against the asset instead of escaping into the UI
  Toolkit panel, where it stopped every later scheduled item on that panel.
- UI Toolkit gradients test Unity's `_UIE_FORCE_GAMMA` keyword, so gradients
  in forced-gamma panels of linear-colour-space projects are no longer
  linearized twice.
- Expression baking treats Jint's evaluation timeout as an evaluation failure
  (runtime binding) instead of letting it abort the import, and BigInt and
  regular-expression literals are outside the baked subset. The per-sample
  wall-clock backstop is 2 s instead of 100 ms, which a cold or busy editor
  could exceed for a valid expression and so import the same asset
  differently between runs.
- A JSON value of the wrong kind, or a source file that cannot be read, now
  imports as a diagnosed invalid Lottie instead of throwing out of the
  importer.
- The automatic Lottie JSON importer selection only inspects files under
  `Assets/`, matching its startup scan; it no longer tries to rewrite import
  settings of JSON inside packages.
- **Create Font Map And Assign** saves only the new font map instead of every
  unsaved asset in the project.
- Reimporting an asset shared by several renderers no longer makes the later
  ones throw "released by the wrong asset" when they release their old
  geometry lease.
- Setting `BackgroundColor` on a disabled renderer, graphic, or element no
  longer shows the background; it is presented on the next enable.
- Optimization verification and comparison preparation now drain one expression
  sample budget per prepared side (source, candidate) across the whole
  container in import order — matching what importing that container actually
  bakes — instead of granting every animation a fresh budget, which could show
  a verified render with more baked expression coverage than the imported
  asset.

### Known behavior

- The managed mesh bake bounds (10,000 baked source frames and 1,000,000
  alpha-matte triangle comparisons per animation) fail the import with an
  explicit diagnostic instead of degrading to native-only rendering: the baked
  mesh IR requires at least one complete frame and the runtime managed path
  has no partial-IR mode. The bounds and workarounds are documented in the
  README.
- Mapped font files must carry an sfnt-family signature (TrueType,
  CFF-in-OpenType `OTTO`, or `ttcf` collection); bare CFF and PostScript
  Type 1 files are deliberately rejected, now documented in the README.

### Changed

- The project is developed in the open at
  <https://github.com/van-unity/unity-lottie>. The manifest's documentation,
  changelog, license, and repository links point there, and the README
  documents installation by git URL.
- The internal run, QA, and task-evidence reports are no longer part of the
  repository.

- The package manifest no longer carries repository URLs, and the internal
  QA and run reports are kept in the source repository instead of the
  distributed package.
- The vendored LibTessDotNet types are `internal`, so the runtime assembly no
  longer exports a `LibTessDotNet` namespace that could collide with another
  copy in the project.
- The standalone performance player measures managed allocation with the
  profiler counter `GC Allocated In Frame` — `GC.GetAllocatedBytesForCurrentThread`
  is non-functional (always 0) on editor Mono, macOS standalone Mono, and
  Android IL2CPP — keeps the deliberate-allocation startup probe that
  hard-fails the run when the counter cannot measure, waits out the
  development player's ~30-second ambient allocation ramp, and gates each
  scenario on per-frame allocation bursts rather than an absolute-zero sum,
  so rare system-activity spikes cannot flake the gate while real per-frame
  allocation still fails it. A passing Android IL2CPP device run
  re-established the zero-allocation evidence with zero burst frames in all
  28 workload scenarios (recorded in the source repository's run reports).
- Raised the per-file mapped-font cap from 64 MiB to 256 MiB so real CJK
  `.ttc` collections (110–190 MB) import instead of silently falling back to
  bundled Noto; the oversize diagnostic now states the actual cap, and the cap
  is documented in the README.
- System-font polling now stats each opted-in font once per second and streams
  and hashes it only when the file length or last-write time changed, serving a
  cached hash otherwise; a byte change that preserves both length and timestamp
  is detected only once either moves (supersedes 0.6.0's timestamp-independent
  content polling). Polling pauses during play mode, and a domain reload no
  longer forces an asset database refresh per tracked map — a refresh is
  scheduled only when a font map's registered dependency hash actually changes,
  or on its first registration in an editor session.

## [0.6.0] - 2026-07-25

### Fixed

- Expression sampling budgets now charge only expressions that actually sample,
  and an over-budget expression degrades to a runtime binding with a
  `SampleBudgetExhausted` diagnostic instead of failing the whole import.
- Expressions with top-level `let`/`const`/`class` declarations sample on an
  isolated engine per frame, so they bake instead of degrading to runtime
  bindings after the first sample.
- Duplicate image references resolve to one shared base64 payload, so reference
  count can no longer multiply live import memory past the aggregate resource
  budget. Resource encoding now reports an "Encoding image resource" progress
  stage per unique payload.
- Canvas presentation acquires the new frame's cached meshes before releasing
  the displayed frame, so a graphic pinned on a least-recently-used frame can
  no longer keep rendering stale geometry after seeking while other instances
  churn the shared cache, and a failed acquire leaves the previous frame
  displayed and reference-counted.
- A canvas frame-mesh cache slot that fails to rebuild is left empty and
  consistent instead of retaining a stale frame mapping that could later unmap
  a live frame or orphan meshes.
- Zero-GC test assertions no longer pass vacuously on runtimes where
  `GC.GetAllocatedBytesForCurrentThread` is non-functional (the Unity 6000.3
  editor Mono runtime on macOS reports 0 unconditionally). Every zero-allocation
  assertion now self-checks the accounting with a deliberate 1 MB probe and
  reports Ignored when it is dead, a new EditMode positive-control test reports
  Ignored with an explicit unproven-accounting message in such environments
  (failing only when the guard and a direct measurement disagree), and the
  standalone performance player fails its run instead of reporting a
  meaningless `gc=0`.

### Known behavior

- When the per-container expression sampling budget exhausts mid-import, later
  animations or theme variants demote their remaining expressions to runtime
  bindings while earlier ones baked; themes of one animation can therefore
  differ in baked coverage. The demotion is reported per expression as a
  `SampleBudgetExhausted` diagnostic.

### Added

- Added `audit-native.sh` with exact artifact/ABI/importer/isolation checks and a
  synthetic collision smoke for generic ThorVG, text-dependency, and allocator
  symbols.

### Changed

- Isolated native plugins into the 2/2/2/1 layout: two Baby Cheese artifacts for
  macOS, each Android ABI, and WebGL, plus one combined iOS XCFramework.
- Namespaced the native ABI as 25 `bc_lottie_tvg_*` exports (23 managed and two
  integration-only) plus nine `bc_text_*` exports, with all other native symbols
  hidden, internalized, or localized.
- Lowered the macOS native minimum to 11.0 and made release rebuilds
  source-pinned and exact-toolchain-asserted without claiming cross-host byte
  reproducibility.
- Verified two clean same-toolchain native rebuilds as byte-identical across
  the 13-file 2/2/2/1 manifest, with the complete isolation/collision audit
  passing after each rebuild.
- Bumped the scripted importer to version 17. Project-local image/font
  dependencies are now registered before lookup or file I/O, allowing creation
  of an exact missing resource to reimport only its dependents. Existing
  resources resolve through Unity GUIDs and require ordinal agreement with
  their canonical asset-path casing.
- Made `.json` importer selection parse and type-check the complete UTF-8 root;
  unrelated, wrong-type, malformed, truncated, and invalid-UTF-8 files are not
  claimed. Existing-JSON startup discovery now resumes in bounded batches of at
  most 16 assets per editor update and yields after a 5 ms time slice once it
  has made progress, marking completion only after the final batch.
- Added map-scoped Unity custom dependencies for opted-in external system
  fonts. Bounded content polling detects byte changes independently of file
  length or timestamp and automatically reimports dependent Lottie assets.

## [0.5.0] - 2026-07-22

### Fixed

- Applied `LottieGraphic.color` and Selectable renderer tint to managed and native
  Canvas chunks, including alpha.
- Packed the managed Canvas gradient selector into supported `TEXCOORD3` data so
  hard stops and runtime gradients reach the UI shader.
- Stabilized dotLottie animation sub-asset identities across manifest reordering
  and bumped the scripted importer to version 16.
- Included opted-in system-font bytes in importer and optimization dependency
  hashes, and limited existing-JSON discovery to once per editor session.
- Made backend cleanup exception-safe and retained the last completed native
  frame after a one-time ThorVG evaluation failure.
- Bounded untrusted import work across source reads, geometry, mattes,
  expressions, fonts, and images, with behavior-level rejection tests.
- Preserved managed-gradient RGB tint and required Canvas shader channels after
  runtime Canvas reparenting.
- Made morph staging lazy, removed dead allocations, skipped the unused Canvas
  aggregate, and bounded/reused completed per-frame Canvas meshes.
- Made the published archive complete and package tests independent of host
  project fixtures and render-pipeline settings.

### Changed

- Restricted published package contents to the supported runtime, editor,
  platform plugin, sample, and test surface.
- Removed the unused legacy keyframe/transform job pipeline and dead math helpers.
- Corrected UGUI and Newtonsoft assembly references and added package metadata URLs.

## [0.4.0] - 2026-07-16

### Added

- Added `BabyCheese.Lottie.UGUI.LottieGraphic` Canvas playback with managed and
  native paths, `Mask`/`RectMask2D`, Graphic/CanvasGroup alpha, preserve-aspect
  scaling, EventSystem routing, and the existing playback/state-machine API.
- Added the importable **UGUI Playback** sample and rooted the real
  `LottieGraphic` public API in Android ARM64 and WebGL IL2CPP High-stripping
  player smokes.

### Changed

- Declared direct UGUI 2.0.0 package support and raised the documented minimum
  Unity version to 6000.3 (verified with 6000.3.10f1).
- Added AOT linker preservation for the public UGUI component and documented its
  Canvas, fallback, masking, EventSystem, and scaling behavior.

This pre-1.0 release records build and test evidence but does not claim
production readiness; independent Task 9 QA remains required.

All notable changes to Baby Cheese Lottie are documented here. The package is
pre-1.0; entries describe delivered behavior and do not imply universal Lottie
or After Effects parity.

## [0.3.0] - 2026-07-15

### dotLottie v2 interaction and rendering integration

- Added the optional `LottieInputSystemPointerAdapter` for Input System mouse,
  pen, and multitouch input through an application-owned world-space Collider.
  Screen rays are projected into top-left-origin composition coordinates under
  rotation, non-uniform scale, and mirrored transforms; the renderer owns
  enter/move/exit, press capture/cancel, release, and single-click synthesis.
  Input-action cancellation clears pressed and hover state before any stale
  release can route. Device-plus-touch-control identity and adapter-owned
  renderer pointer ids keep simultaneous mouse, pen, and touch gestures
  independent even when their raw integer ids would collide.
  The existing host-routed pointer/event APIs remain available to custom input
  systems and are deliberately not treated as trusted OS gestures.
- Added exact, case-sensitive layer routing against the current layer oriented
  bounding box. The managed lane uses owned root-layer baked/runtime-morph
  geometry and evaluated transforms; nested, matte-composited, native-only, or
  unowned managed layers fail visibly instead of becoming global interactions.
  The native lane queries the current ThorVG paint OBB through the packaged
  accessor ABI and honors Native Render Scale. Empty or zero-area OBBs do not
  hit, and unavailable ABI/geometry makes the machine non-runnable with an
  actionable diagnostic. Distinct names that collide in ThorVG's 32-bit
  accessor id, plus the reserved id zero, fail closed instead of querying the
  wrong paint.
- Implemented `OpenUrl` security with the official safe defaults: trusted user
  interaction required and an empty allowlist that blocks every URL. Added
  transactional exact/wildcard allowlist configuration, strict absolute
  `http`/`https` validation, trusted Click/PointerDown provenance, typed allowed
  and blocked callbacks, and reentrant configuration ownership. The package
  never calls `Application.OpenURL`; HTML targets remain request data for the
  host to interpret.
- Rendered state `backgroundColor` as u32 RGBA on a full-composition unlit quad
  behind both managed and native output. The target color begins only when a
  tween completes; states without a color restore the component Background,
  and stop/controller swap/asset swap/disable restore or release the visual.
  Fully transparent backgrounds remain disabled.
- Kept behavior traces for state-machine ambiguities pinned to
  [dotlottie-rs commit `b098d84`](https://github.com/LottieFiles/dotlottie-rs/commit/b098d84dbe5e1d24114c655d17d0469afe500069)
  while treating the published [dotLottie v2.0 specification](https://dotlottie.io/spec/2.0/)
  as the format contract.

### Animator and Inspector experience

- Expanded the imported-machine banner with package provenance, machine
  id/name, manifest-initial status, read-only ownership, runnable diagnostics,
  and a prominent **Extract Editable Copy…** action. Importer-owned graphs remain
  immutable across reimport while retaining graph navigation and inspection.
- Made extracted dotLottie controllers genuinely editable through serialized,
  Undo/Redo-aware playback fields, ordered entry/exit actions, interactions,
  typed operands, input defaults, guards, transition kind/duration/easing, and
  transition priority. State/input identities and transition endpoints remain
  protected from generic graph mutation so exact v2 references cannot be
  corrupted.
- Added textual Global/Any, Playback, Final, Immediate, and Tweened distinctions
  rather than relying only on color. Live debug follows the selected matching
  `LottieRenderer`, marks current state, active transition, and tween target,
  and displays runtime input values without mutating imported data.
- Expanded the renderer Inspector with explicit-controller precedence, embedded
  machine selection and **Direct Animation** opt-out, Play Mode inputs/events,
  current errors/tween status, component/state background ownership, and the URL
  policy editor. The importer Inspector continues to list every machine with
  its initial/runnable state and Open/Extract actions.

### Platform boundary

- Preserved the new serialized URL-policy type for high-stripping players and
  kept Input System integration in an optional version-gated assembly; the core
  runtime still has no `UnityEditor` or Newtonsoft JSON reference.
- Checked-in native artifacts expose the ThorVG accessor/paint OBB symbols on
  the shipped macOS, Android, WebGL, and iOS architectures. This release does
  not infer Android-device or WebGL-browser execution of the new interaction
  path from symbol presence or build success. Windows/Linux still have no packaged native lane, and
  managed exact-layer support retains the geometry limits described above.
- The full manual UX matrix and same-JSON official-player
  scenario comparison were not completed in this implementation run, so this
  entry does not claim final Task 3 release certification.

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
  signing identity/device was available.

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
