# Baby Cheese Lottie

[![CI](https://github.com/van-unity/unity-lottie/actions/workflows/ci.yml/badge.svg)](https://github.com/van-unity/unity-lottie/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE.md)
![Unity 6000.3+](https://img.shields.io/badge/unity-6000.3%2B-black.svg)

Baby Cheese Lottie is a Unity 6 package for importing Lottie animations and
playing them on world-space `MeshRenderer` objects, UGUI Canvas graphics, and
UI Toolkit visual elements in URP. It combines a managed mesh fast lane with a
native ThorVG parity lane and records the route, features, and fallback limits
on every imported `LottieAsset`.

The package is pre-1.0. It implements the workflow described below, but it does
not claim pixel identity with After Effects or universal coverage of every
vendor extension. Inspect `LottieAsset.FeatureReport` and
`ImportDiagnostic` for each production animation.

## Requirements

- Unity 6000.3 or newer. The versions this release was verified on are listed
  under [Verification status](#verification-status).
- Universal Render Pipeline 17.x.
- World-space playback requires a `MeshRenderer`; UGUI playback requires Unity
  UGUI 2.0.0 and a Canvas. UI Toolkit playback uses a `UIDocument` or an Editor
  panel. The Built-in Render Pipeline and HDRP are outside this package's scope.
- The dependencies declared by `package.json`: Burst 1.8.28, Collections
  2.6.2, Mathematics 1.3.3, Newtonsoft JSON 3.2.1, URP 17.3.0, UGUI 2.0.0,
  and Unity's built-in UIElements module 1.0.0.
- Optional: Unity Input System 1.0 or newer for automatic mouse, pen, and touch
  routing through `LottieInputSystemPointerAdapter`. The host-routed pointer API
  has no Input System dependency.

The package is designed for Mono editor use, CoreCLR-compatible runtime code,
and IL2CPP/AOT players. Runtime interop uses source-generated
`[LibraryImport]`; editor-only Jint and font-subsetting code do not enter player
assemblies.

## Installation

Install from the public repository with **Package Manager > + > Install
package from git URL**:

```text
https://github.com/van-unity/unity-lottie.git
```

Append `#<tag>` to pin a release. The repository root is the package from the
first release after `0.7.0` on. Releases up to and including `0.7.0` keep it in
a subfolder and need the path parameter:

```text
https://github.com/van-unity/unity-lottie.git?path=/Packages/com.babycheese.lottie#v0.7.0
```

Or install from the Unity Asset Store: add Baby Cheese Lottie to your account,
open **Window > Package Management > Package Manager > My Assets**, select the
package, then choose **Download** and **Install**. Unity installs it as the
UPM package `com.babycheese.lottie` under `Packages/` and resolves the
declared dependencies.

Keep the package where Unity installs it. Do not move it under `Assets/` or
copy only `Runtime/`: the shaders, platform plugins, linker data, build
hooks, and declared UPM dependencies are part of the supported installation,
and the WebGL and iOS build hooks locate the plugins by the package path.

For an offline or internally mirrored release, install the packed
`com.babycheese.lottie-0.7.0.tgz` through **Package Manager > + > Install
package from tarball**, or reference its absolute `file:` URL from the
project's `Packages/manifest.json`.

## Import and play

1. Add `com.babycheese.lottie` to a Unity 6 URP project.
2. Put a Lottie `.json`, `.tgs`, or `.lottie` file under `Assets/`.
3. Add `BabyCheese.Lottie.LottieRenderer` to a GameObject.
4. Assign the imported `LottieAsset`.
5. Enter Play Mode, or use the Inspector timeline and preview controls.

The component owns a `MeshFilter` and `MeshRenderer`. The animation is centered
on the GameObject origin at 100 Lottie pixels per Unity unit. Its package
materials use premultiplied-alpha URP shaders with unlit and lit variants.

```csharp
using BabyCheese.Lottie;
using UnityEngine;

public sealed class LottieExample : MonoBehaviour
{
    [SerializeField] private LottieRenderer animationRenderer;

    private void OnEnable()
    {
        animationRenderer.LoopMode = LottieLoopMode.Loop;
        animationRenderer.Speed = 1f;
        animationRenderer.MarkerReached += OnMarker;
        animationRenderer.Play();
    }

    private void OnDisable()
    {
        animationRenderer.MarkerReached -= OnMarker;
    }

    private static void OnMarker(LottieMarker marker)
    {
        Debug.Log($"Reached {marker.Name}");
    }
}
```

Playback methods are `Play`, `Pause`, `Stop`, `Advance`, `SeekSeconds`,
`SeekFrame`, `SeekNormalized`, `PlaySegment`, and `PlayMarker`. Loop modes are
`Once`, `Loop`, and `PingPong`. Signed speed and advances are supported.
Marker delivery is ordered and reentrancy-safe; callback-driven seek, pause,
stop, asset replacement, or renderer disable remains authoritative. One
`Advance` call caps marker replay at 1,024 traversals while still computing the
correct final clock position.

`LottieRenderer` also exposes backend preference, sorting, billboard, material,
lighting, theme, typed binding, and dynamic-text controls. Runtime bindings are
transactional: an unsupported update returns `false` and restores the prior
render state.

## UGUI playback

Add `BabyCheese.Lottie.UGUI.LottieGraphic` to a Canvas child and assign a
`LottieAsset`. It is a `MaskableGraphic`, so Canvas hierarchy and sibling order
control presentation. The Graphic's inherited `color` and parent `CanvasGroup`
alpha tint the result; standard `Mask` and soft `RectMask2D` work in Screen
Space Overlay, Screen Space Camera, and World Space Canvas modes.

```csharp
using BabyCheese.Lottie;
using BabyCheese.Lottie.UGUI;
using UnityEngine;

public sealed class LottieGraphicExample : MonoBehaviour
{
    [SerializeField] private LottieGraphic animationGraphic;

    private void OnEnable()
    {
        animationGraphic.BackendPreference = LottieBackendPreference.Auto;
        animationGraphic.PreserveAspect = true;
        animationGraphic.MarkerReached += OnMarker;
        animationGraphic.Play();
    }

    private void OnDisable() => animationGraphic.MarkerReached -= OnMarker;

    private static void OnMarker(LottieMarker marker) => Debug.Log(marker.Name);
}
```

`RectTransform` controls the render box. Preserve-aspect fitting is enabled by
default; disable `PreserveAspect` for independent X/Y stretch, or call
`SetNativeSize()` to set the rect to the asset's pixel dimensions in UI units.
`LottieGraphic` keeps the same playback, state-machine, binding, theme, and
backend/fallback semantics as `LottieRenderer`, while intentionally omitting
world-only sorting, billboard, lighting, material, and ray-projection APIs.
Native startup failure warns once and falls back to the mesh-able managed subset;
if neither route can prepare, the Graphic clears its presentation and reports an
actionable error. EventSystem pointer input is routed through the Graphic's
trusted interaction path; host-posted pointer events remain untrusted for URL
authorization. Culling does not pause playback or state-machine execution.

Import **UGUI Playback** from Package Manager for a Canvas, CanvasScaler,
EventSystem, masking, alpha, resize, managed/native-preferred, and multi-instance
example.

### UGUI performance

Keep graphics sharing the same asset/theme contiguous in the Canvas hierarchy:
managed baked frames reuse one lazy arena mesh/material set and batch when GPU
state matches. Independent timing, bindings, or morphs require per-instance
state and can introduce legitimate submissions. Native playback owns one
persistent texture per Graphic; choose the imported Native Render Scale for the
required UI size and avoid unnecessarily large textures or many independent
native animations. An internal workload measured zero warmed managed
allocation for 25 shared UGUI instances and zero warmed mask-material growth;
treat that as one tested workload, not a universal budget.

## UI Toolkit playback

Use `BabyCheese.Lottie.UIToolkit.LottieElement` in UXML, UI Builder, or C#.
It is a `VisualElement` in the `BabyCheese.Lottie.UIToolkit` assembly. Projects
using assembly definitions should reference that assembly and
`BabyCheese.Lottie.Runtime`. UI Toolkit is supplied by Unity; no additional
UI Toolkit package is required.

```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements"
         xmlns:lottie="BabyCheese.Lottie.UIToolkit">
    <lottie:LottieElement name="animation"
                         play-on-enable="true"
                         loop-mode="Loop"
                         backend-preference="Auto"
                         preserve-aspect="true"
                         style="width: 240px; height: 180px;" />
</ui:UXML>
```

Assign an imported `LottieAsset` through the **Asset** field in UI Builder, or
query the element from a `UIDocument` and assign it in code. UI Builder
serializes object references into the UXML; hand-written asset paths are not
runtime file-loading requests.

```csharp
using BabyCheese.Lottie;
using BabyCheese.Lottie.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
[DefaultExecutionOrder(100)]
public sealed class LottieDocumentExample : MonoBehaviour
{
    [SerializeField] private LottieAsset asset;
    private LottieElement animationElement;

    private void OnEnable()
    {
        animationElement = GetComponent<UIDocument>()
            .rootVisualElement.Q<LottieElement>("animation");
        animationElement.Asset = asset;
        animationElement.MarkerReached += OnMarker;
        animationElement.Play();
    }

    private void OnDisable()
    {
        if (animationElement != null)
            animationElement.MarkerReached -= OnMarker;
    }

    private static void OnMarker(LottieMarker marker) => Debug.Log(marker.Name);
}
```

`LottieElement` uses the same imported assets, playback engine, controllers,
embedded state machines, markers, themes, typed bindings, dynamic text,
backend selection, and URL authorization policy as the other hosts. Playback
methods include `Play`, `Pause`, `Stop`, `Advance`, `SeekSeconds`, `SeekFrame`,
`SeekNormalized`, `PlaySegment`, and `PlayMarker`. No world-space or UGUI
component is needed. Set `Controller` to use an existing Lottie Animator
controller; its state-machine rules remain the rules described below.

The UXML attributes are `asset`, `controller`, `play-on-enable`, `speed`,
`loop-mode`, `backend-preference`, `background-color`, `preserve-aspect`, and
`tint`. Their C# properties use PascalCase. The element carries the
`lottie-element` USS class. These properties support UI Toolkit runtime data
binding and publish property-change notifications. Add normal child elements
for overlays or controls; `Clear()` removes those children while retaining
the animation. Interactive children own their pointer input.

Set dimensions, flex layout, margins, padding,
borders, transforms, and visibility using ordinary USS. `PreserveAspect` fits
the composition inside the content rectangle; disabling it stretches X and Y
independently. `Tint` multiplies the animation's color. Parent and element
opacity, sibling ordering, `ScrollView` clipping, and `overflow: hidden`
clipping are handled by UI Toolkit. `BackgroundColor` belongs to the animation
and may be overridden by state-machine state background; USS
`background-color` styles the element's own box separately.

Managed playback submits geometry directly to UI Toolkit; native playback
submits its persistent texture. The host does not create hidden renderers,
cameras, or a RenderTexture bridge. Native availability and managed fallback
coverage are unchanged: a missing native runtime reports the existing
diagnostic and uses the mesh-able subset; native-only content cannot become
managed content merely by changing its UI host. Inspect `ActiveRenderPath`,
the asset's `FeatureReport`, and import diagnostics for each animation.

Attaching to a panel prepares the element and honors `PlayOnEnable` in Play
Mode. Detaching stops playback and releases its rendering resources;
reattaching starts a fresh playback lifecycle. Disabling an element with
`SetEnabled(false)` suspends automatic advancement and cancels its pointers;
re-enabling resumes without advancing through the disabled interval. Hiding
or clipping an attached element does not pause its clock. Use `Pause` when
hidden playback should stop. UI Builder and Editor panels display the initial
frame without starting an automatic clock; `SeekFrame` and the other explicit
playback APIs can be used for Editor previews.

UI Toolkit pointer events route through the element's interaction path and
respect its fitted content rectangle. `TryMapLocalPoint` maps element-local
coordinates to composition coordinates and reports whether the point is over
the rendered content. Host-posted state-machine pointer events remain
untrusted for URL authorization. As with the other hosts, layer interactions
use the documented layer bounds, not pixel-alpha hit testing.

Import **UI Toolkit Playback** from Package Manager, then choose **BabyCheese >
Lottie > Samples > Create UI Toolkit Playback Scene**. The sample contains
UXML/USS, managed and native-preferred elements, an independent reverse clock,
playback and seek controls, responsive layout, rounded clipping, and parent
opacity. See its [setup instructions](Samples~/UIToolkitPlayback/README.md).

### UI Toolkit performance and validation

The UI Toolkit tests cover panel lifecycle, managed and native rendering,
gradients, tint, opacity, clipping, and pointer routing in the Editor with
Metal; see [Verification status](#verification-status) for the versions.

Size native animations with the importer's Native Render Scale in mind: each
native instance needs its own output texture. Shared assets still have
independent playback and state-machine state. Resizing a UI element changes
its layout, not the imported native raster resolution.

The UGUI allocation measurements in this README apply to UGUI; they do not
establish UI Toolkit performance or device coverage. Validate the
actual panel scale, hierarchy, animation complexity, clipping, and instance
count on each shipping target. A passing Editor suite alone is not a device
performance or visual-parity certification.

## Lottie Animator controllers

Create **Assets > Create > BabyCheese > Lottie Animator Controller**, then
double-click the controller to open the dockable **Lottie Animator** window.
The workflow follows Unity's Animator conventions without relying on Unity's
internal Animator implementation:

1. Drag imported `LottieAsset` objects from the Project window onto the graph.
2. Connect a state's output port to another state's input port to create a
   transition. Connect **Any State** for a global transition.
3. Add Float, Integer, Bool, or Trigger parameters in the left rail.
4. Select a transition to configure normalized Exit Time and AND-combined
   conditions in the right Inspector.
5. Use a state's context menu or Inspector action to make it the orange default
   state, then assign the controller to a `LottieRenderer`.

The graph supports pan, zoom, marquee selection, node movement, Lottie asset
drop, edge and node deletion, Undo/Redo, and live active-state highlighting for
the selected renderer in Play Mode. The Entry and Any State nodes, default-state
color, parameter names, trigger behavior, and graph interaction deliberately
match familiar Unity terminology.

```csharp
using BabyCheese.Lottie;
using UnityEngine;

public sealed class LottieButtonAnimation : MonoBehaviour
{
    [SerializeField] private LottieRenderer animationRenderer;

    public void SetHovered(bool hovered)
    {
        animationRenderer.SetBool("Hovered", hovered);
    }

    public void Submit()
    {
        animationRenderer.SetTrigger("Submit");
    }
}
```

`LottieRenderer` provides `Play(stateName, normalizedTime)`, `HasState`,
`IsInState`, `SetFloat`, `SetInteger`, `SetBool`, `SetTrigger`, `ResetTrigger`,
typed `TryGet...` methods, hashed overloads through `StringToHash`,
`CurrentState`, `IsStateMachineRunning`, and `StateChanged`. Parameter setters
return `false` for a missing parameter, the wrong type, or a non-finite Float
value. Parameters and an explicit `Play(stateName)` request can be prepared
while the component is inactive; both survive the next enable.

Any State transitions have priority, followed by outgoing transitions in their
serialized order. Conditions on one transition are combined with AND. A Trigger
is consumed only after its transition successfully enters the destination.
State Speed multiplies the renderer's Speed during automatic Unity updates;
manual `Advance` keeps its existing explicit timeline-delta contract. Each
state owns its Loop Mode while a controller is assigned, so the renderer-level
`LoopMode` setter applies only to direct single-animation playback. `IsPlaying`
reports whether the current motion clock is advancing; `IsStateMachineRunning`
remains true after natural Once completion so eligible conditions can still
transition, and becomes false after `Pause` or `Stop`.

Unity-authored transitions remain intentionally instantaneous. Imported v2
`Tweened` transitions follow the pinned dotlottie-rs behavior: states on the
same animation interpolate that animation's frame with cubic-Bezier timing and
delay target entry actions; a transition to a different animation commits
immediately because the reference player does not crossfade two animations.
Controller graphs currently have one state-machine layer and no nested
sub-state machines.

### Embedded dotLottie v2 runtime

The importer follows the published
[dotLottie v2.0 specification](https://dotlottie.io/spec/2.0/) for embedded
machines. Transition priority, Tweened timing/input locking, non-positive speed,
and final/global routing ambiguities are covered by local golden traces pinned
to [dotlottie-rs commit `b098d84`](https://github.com/LottieFiles/dotlottie-rs/commit/b098d84dbe5e1d24114c655d17d0469afe500069),
not by a production dependency on the Rust or web player.

Embedded machines remain opt-in, so assigning a `.lottie` asset preserves
existing direct-animation playback. In the renderer Inspector, choose a named
machine (the manifest initial machine is marked) or choose **Direct Animation
(No State Machine)**. An explicitly assigned `Controller` always has priority;
its embedded selection remains only as the fallback used after that Controller
is cleared. Selection loads a machine but does not start it:

```csharp
renderer.Asset = importedDotLottie;
renderer.LoadInitialEmbeddedStateMachine(); // or LoadEmbeddedStateMachine("machine-id")
renderer.StateMachineCustomEvent += message => Debug.Log(message);
renderer.StateMachineError += message => Debug.LogError(message);
renderer.StartStateMachine();
renderer.SetNumericInput("rating", 4);
renderer.SetStringInput("label", "Exact case");
renderer.SetBooleanInput("ready", true);
renderer.FireEvent("submit");
```

`SelectEmbeddedStateMachine`/`LoadEmbeddedStateMachine` match the manifest id
exactly; `SelectInitialEmbeddedStateMachine`/`LoadInitialEmbeddedStateMachine`
select the manifest initial machine. `ClearEmbeddedStateMachine` is the direct
animation opt-out. Runtime status, active machine id/current state, typed
getters, explicit state override, and synchronous state/input/custom/error
events are available on `LottieRenderer`.

Callbacks are synchronous. Transition notification precedes source exit
actions/state-exit notification; immediate target assignment precedes
state-enter notification and entry actions. A callback that issues a newer
controller, asset, input, or state request invalidates the older in-flight
commit. Event inputs use one last-write-wins slot and are retained when target
preparation fails.

### Pointer input and exact layer regions

For automatic world-space input, install Unity's Input System package and add
`LottieInputSystemPointerAdapter` to the same GameObject as `LottieRenderer`.
Add a 3D Collider and assign it to **Hit Collider**, or leave the field empty to
use a Collider on the same GameObject. A centered `BoxCollider` is the simplest
setup: keep its local X/Y size synchronized to `Asset.Width / 100` by
`Asset.Height / 100` and give Z a small positive thickness. Assign **Event
Camera** when input should not use `Camera.main`.

Every enabled adapter observes the global Input System pointer actions and tests
only its assigned Collider. Keep automatic-input Colliders non-overlapping and
unoccluded for a given screen ray. Applications that need centralized sorting,
occlusion, UI priority, or multiple overlapping Lottie targets should perform
their own pick and use the host-routed APIs below.

The adapter routes Input System mouse, pen, and each touch independently. The
Collider decides whether the pointer is over the renderer; the renderer's plane
projection produces top-left-origin composition coordinates, where `(0, 0)` is
the animation's top-left and `(Width, Height)` is its bottom-right. Rotation,
non-uniform scale, and negative/mirrored axes are supported. Presses capture the
pointer until Up or Cancel, and one Click is synthesized only when the release
returns over the same renderer. A layer-scoped Click tests that layer's current
OBB after PointerUp and enter/exit actions finish; layer membership at Down does
not replace the reference runtime's Click-time hit test.

Custom input systems can keep the same renderer-owned capture semantics:

```csharp
Ray ray = eventCamera.ScreenPointToRay(screenPosition);
if (renderer.TryProjectPointerRay(ray, out Vector2 compositionPoint))
{
    bool isOver = targetCollider.Raycast(ray, out _, float.PositiveInfinity);
    renderer.PostStateMachinePointer(pointerId, phase, compositionPoint, isOver);
}
```

`phase` is `Move`, `Down`, `Up`, or `Cancel`; keep `pointerId` stable through a
gesture and supply `isOver` from the host's current target test. A host that
already owns capture and exact layer selection can instead post one semantic
event with `PostStateMachineEvent(type, compositionPoint, "Exact Layer Name")`;
do not post both APIs for the same gesture. Public host-routed calls are
intentionally not trusted OS interaction provenance for URL authorization. The
Input System adapter is the built-in trusted boundary.

Layer names match exactly and case-sensitively. "Exact" identifies the authored
layer and tests its current oriented bounding box (OBB); it is not per-pixel
alpha or path-fill testing. On the managed lane, automatic layer input requires
a root-composition layer with owned baked or runtime-morph geometry and an
invertible evaluated transform. Nested-composition, matte-composited,
native-only, or unowned managed layers fail preparation with a visible
`StateMachineError`. The native lane uses the current ThorVG paint OBB at the
asset's Native Render Scale. Missing/empty/zero-area paints do not hit. If OBBs
overlap, scoped Down/Up/Click actions run for every hit interaction in declaration
order. PointerEnter/PointerExit follow the pinned runtime's ordered single-current-
layer scan, so listener order determines the active layer and later exit target.

### Open URL security

The defaults match the official
[dotLottie web state-machine policy](https://github.com/LottieFiles/dotlottie-web/wiki/State-Machines#statemachineconfig-options):
trusted user interaction is required and the empty allowlist blocks every URL.
Import, state entry/exit, completion, and programmatic/host-routed events cannot
open a URL under those defaults. The package never calls
`Application.OpenURL`; an allowed action emits `OpenUrlRequested`, and the host
owns the final platform operation and interpretation of `_blank`, `_self`,
`_parent`, `_top`, or `_unfencedTop`.

```csharp
private void OnEnable()
{
    renderer.OpenUrlRequested += OnOpenUrlRequested;
    renderer.OpenUrlBlocked += OnOpenUrlBlocked;

    if (!renderer.ConfigureOpenUrlPolicy(
            true,
            new[] { "https://example.com/help/*" },
            out string failure))
    {
        Debug.LogError(failure);
    }
}

private void OnDisable()
{
    renderer.OpenUrlRequested -= OnOpenUrlRequested;
    renderer.OpenUrlBlocked -= OnOpenUrlBlocked;
}

private static void OnOpenUrlRequested(LottieOpenUrlRequest request)
{
    // This is the app-owned platform boundary. Add any confirmation UX here.
    Application.OpenURL(request.Url);
}

private static void OnOpenUrlBlocked(LottieOpenUrlRequest request)
{
    Debug.LogWarning(request.Diagnostic);
}
```

Configuration is transactional: one invalid pattern leaves the last valid
policy active. Only absolute `http`/`https` URLs are eligible. Credentials,
whitespace/control characters, encoded controls, backslashes, malformed hosts,
and dangerous schemes are rejected even by the full `*` pattern. Exact hosts
do not match misleading suffixes; `https://*.example.com/*` is constrained to
that DNS boundary, and resource wildcards are deterministic and case-sensitive.
With **Require Interaction** enabled, only the built-in adapter's current
PointerDown/Click pipeline can authorize a request. `OpenUrlBlocked` and
`StateMachineError` expose denied requests and their diagnostics.

### State backgrounds

A PlaybackState `backgroundColor` is decoded as u32 RGBA in most-significant to
least-significant byte order: `0x11223344` becomes
`Color32(0x11, 0x22, 0x33, 0x44)`. The renderer draws it on an unlit
full-composition quad one sorting order behind the animation on both managed and
native paths. `BackgroundColor` is the component fallback used whenever the
active state omits `backgroundColor`; `EffectiveBackgroundColor`,
`HasStateBackgroundColor`, and `StateBackgroundColor` expose the resolved state.

An immediate target applies its color on entry. A Tweened target keeps the
source/component background until the tween completes. Stopping or replacing a
state machine, switching assets/controllers, or disabling the component
restores/releases state ownership. Alpha zero disables the background visual.

## Import pipeline

### Containers and resources

- Lottie-looking `.json` files are selected only after the complete UTF-8 root
  parses and contains a non-empty string `v`, finite numeric `fr`, `ip`, `op`,
  `w`, and `h` values, and an array `layers`. Unrelated, wrong-type, malformed,
  truncated, and invalid-UTF-8 JSON remains an ordinary `TextAsset`; an existing
  Lottie importer override is released when the content no longer qualifies.
  Startup discovery revisits existing `TextAsset` files on
  `EditorApplication.update`, processing at most 16 assets per tick and yielding
  after its 5 ms time slice once it has made progress. It resumes until the final
  batch before marking the session scan complete.
- `.tgs` requires gzip magic and bounded streaming decompression.
- dotLottie v1 and v2 support multiple animations, manifest default/initial
  selection, embedded images, embedded fonts, themes, and strict v2 embedded
  state-machine import. Every declared machine is preserved as a stable,
  read-only `LottieAnimatorController` subasset; the importer Inspector and
  Lottie Animator can inspect it and **Extract Editable Copy…** creates an
  independent standalone asset.
- Embedded v2 state machines are runnable through the deterministic typed
  evaluator and renderer-owned playback integration described above. Importing
  never executes them, and direct asset assignment never starts one implicitly.
- Project-local image/font references and dotLottie resources are validated,
  dependency-tracked, and embedded into the native render JSON. Once a
  project-local path is safely normalized, its dependency is registered before
  lookup or file I/O, so creating that exact missing asset automatically
  reimports its dependent Lottie source while unrelated files do not. Existing
  project resources resolve through their Unity GUID and canonical asset path;
  requested path casing must match that canonical path ordinally on every host.
  Unsafe paths, missing declared resources, casing mismatches, duplicate
  identifiers, and malformed manifests fail with a precise JSON/resource
  location.
- Container limits are 64 MiB per decoded entry, 2,048 ZIP entries, 256 MiB
  aggregate decoded ZIP data, and a 512:1 compression-ratio ceiling.
- Managed mesh baking is bounded to 10,000 baked source frames and 1,000,000
  alpha-matte triangle comparisons per animation. Content over either bound
  fails import with an explicit diagnostic rather than degrading, because the
  baked mesh IR requires at least one complete frame and the runtime managed
  path has no partial-IR mode. Shorten or split the animation, or reduce matte
  complexity, to import such content.

The importer parses a typed Newtonsoft model for compositions, all standard
layer discriminators, transforms, masks, mattes, effects, text, assets,
markers, and standard shape-item discriminators. Unknown forward-compatible
objects retain their raw JSON and conservatively route native.

### Offline import optimization

Optimization is disabled by default. Select a Lottie source and use the
**Optimization** section in its importer to analyze it without changing the
import, apply the recommended **Safe** mode, or open **Advanced Optimization**
for visually bounded **Performance** mode. Processing is local to the Unity
Editor: it does not upload, download, scrape, or require an account or network
service. The source file remains the source of truth and normal optimization
never rewrites it.

Safe mode compacts JSON deterministically. Its current semantic passes remove
only root `ddd: 0`, empty root `assets`/`chars`/`markers`, and an empty
`fonts.list`. It also collapses an animated property only when every recognized
keyframe has exactly the same value, interpolation, easing, and hold meaning.
It does not currently prune unreachable resources, deduplicate resources,
remove invisible layers, or rewrite developer-facing names. A pass is skipped
when expressions, slots, themes, bindings, dynamic text, unknown/vendor data,
spatial interpolation, animated topology, or another reference could make it
observable.

Performance mode is an explicit opt-in. It can simplify compatible cubic paths
using one topology across every animated snapshot, remove compatible linear
numeric keyframes within the temporal reconstruction tolerance, and—when
enabled—round known non-timing numeric values. Holds, easing, spatial tangents,
timing properties, incompatible path snapshots, and unknown property members
are retained. The candidate is accepted only after the real rendering path
stays within both selected visual-error limits. Image recompression is
unavailable because metadata-preserving deterministic resource verification is
not implemented; embedded image bytes remain byte-for-byte unchanged.

Neither mode changes logical dimensions, world size, source frame rate, frame
range, duration, marker timing, render scale, or application frame rate.
Render scale remains a separate, explicit importer control. A smaller JSON or
container is useful for storage and parsing, but does not by itself establish
that rasterization is faster; the report lists path vertices, segments, and
keyframes removed so runtime-work claims can be evaluated separately.

Quick verification is sampled and is labelled as such. It includes first/last
frames, markers, keyframe/hold/topology boundaries, and deterministic
distributed samples. Full verification evaluates every integer source frame.
Both modes verify the default theme and every imported theme through Native,
plus Managed when the animation is eligible. Native verification always covers
canonical scale `1.0` and also the importer's active Native Render Scale when it
differs; Managed remains at logical dimensions. Comparison uses straight RGBA,
including RGB below fully transparent pixels. The report records the backends
actually tested, maximum 8-bit per-channel error, aggregate pixel/error totals,
the maximum changed-pixel percentage and mean error of any individual capture,
and the worst frame. Every frame/backend/theme/scale capture must remain inside
both configured limits, so exact captures cannot dilute a failing one. Safe mode
locks both acceptance limits to zero. If the needed native renderer is
unavailable in the current Editor, the inspector reports that boundary rather
than claiming parity. A stale source, resolved resource, font map, Native Render
Scale, optimizer version, or setting invalidates the proof and imports Original
until the candidate is verified again.

Expressions, generated runtime bindings, themes, and static/dynamic text do not
earn broader optimization passes. For visual verification and Compare, the
importer prepares original and candidate through the same expression baking,
theme/slot baking, text shaping, font resolution, and binding routing used by a
normal import. Their prepared binding/property/text/font schema must remain
compatible. This permits a compaction-only candidate to be checked without a
parallel rendering pipeline; preparation or schema failure rejects the
candidate visibly and retains Original.

**Compare** opens the dedicated real-backend view with timeline scrubbing,
original/optimized and difference views, a checkerboard for alpha, theme and
animation selectors when present, and the verification scope. **Use Original**
restores the default import path without deleting the analysis. **Export
Optimized Copy** is optional: runtime use does not require it. Export preserves
the source container kind, multi-animation selection, dotLottie manifest and
unchanged resource/license entries, validates the result before committing it,
and asks separately before replacing an existing file. TGS and dotLottie
wrappers are re-encoded deterministically only during an explicit changed-copy
export; normal optimization never rewrites the source container. A new copy uses
the canonical `1.0` importer context. Because Unity font maps live in importer
metadata rather than the Lottie container, exporting a source with an assigned
font map requires an existing destination with the same font-map dependency;
an existing destination must also use canonical `1.0` or the source's verified
Native Render Scale. Other destination contexts are rejected before writing.
Long analysis, optimization, and verification work reports progress and can be
cancelled; cancel or failure leaves the importer, source, and last valid import
unchanged.

The package's MIT license applies to package code, not animations you import.
Optimize or export only content you own or are licensed to modify. An optimized
copy is derived from the input and remains subject to the input's license,
including any notice, attribution, share-alike, or redistribution terms.
Optimization runs locally and grants no additional rights. For input governed
by the [Lottie Simple License](https://lottiefiles.com/page/license), review its
current derivative-distribution terms before sharing an optimized copy. Asset
Store publishers remain responsible for rights, notices, samples, and complete
documentation under Unity's current
[Submission Guidelines](https://assetstore.unity.com/publishing/submission-guidelines)
and [Provider Agreement](https://unity.com/legal/provider). The report says
"License not evaluated" because the package cannot determine provenance or
interpret a source license for you.

Current limits are conservative by design: state-machine behavior is not
optimized; unknown/vendor extensions prevent semantic and lossy passes;
topology-changing animated paths are retained; reachability pruning, resource
deduplication, invisible-layer removal, and image recompression are not
implemented; text, masks, mattes, images, and effects are never removed for
speed; new optimized-copy export cannot synthesize Unity project font-map
metadata; and editor verification is evidence for the tested backend/platform,
not a claim of universal After Effects or device identity.

### Routing and baked IR

Capability analysis records both an animation-wide preferred route and a route
for every source layer/precomposition layer. Runtime selection is currently one
backend per animation so compositing order remains exact.

The managed asset contains:

- a validated binary frame IR with quantized vertices, colors, indices,
  gradients, bounds, and no imported per-frame `Mesh` sub-assets;
- a blittable property SoA with delta-encoded times/values, easing handles,
  hold flags, spatial tangents, layer timing, parenting, matte links, and
  stable property ids;
- shared `NativeArray`-backed geometry/property arenas, one shared frame mesh,
  and a shared gradient atlas per asset/theme; and
- an optional bounded topology-stable morph IR evaluated and tessellated at
  runtime.

Burst jobs evaluate property streams and layer transforms. The managed renderer
continuously drives eligible root-layer transforms, opacity, and single-color
styles for compositions of at most 16 root layers. A bounded one-root,
one-path lane continuously evaluates morphing paths, fills/strokes, dashes,
trim, and linear/radial gradients. Other animation still has a deterministic
integer-frame baked fallback; such content is tagged
`IntegerFrameBakedAnimation` and prefers the native lane so subframe limits are
never silent.

The managed baker supports shape layers, groups, bezier paths, ellipses,
rectangles, polystars, nonzero/even-odd compound fills, solid and linear/radial
gradient fills/strokes, trim paths, dashed strokes, caps, joins, transforms,
parenting, easing, spatial tangents, and the golden animation's alpha shape
track matte. Static/fallback tessellation uses LibTessDotNet and adaptive curve
flattening.

Masks, general mattes, merge paths, non-normal blends, effects, text, images,
repeaters, precompositions, solids, time remapping, 3D, and other constructs
outside the managed compositing model prefer the native lane. If native loading
or preparation fails on a dynamically loaded target, the renderer logs one
actionable warning and displays only the baked mesh-able subset.

## Native parity lane

ThorVG 1.0.7 rasterizes the prepared animation directly into a persistent
Unity RGBA32 texture shown on a world-space quad. Independent canvases are
evaluated concurrently by Unity jobs while ThorVG's internal worker count stays
at zero, the measured best setting for the four-animation Android workload.
Tracked ThorVG changes isolate each canvas's scratch state and preserve Lottie
child damage so moving content redraws and straight-alpha conversion stay
within dirty regions. Unity's `Texture2D.Apply` still uploads each complete
native surface; dirty tracking reduces CPU raster/conversion work, not the
upload extent. The other checked-in patches provide Lottie merge modes
1–5, Unicode-scalar text iteration, and safe rectangle position/size/radius
slots.

Each imported asset has a **Native Render Scale** setting from `0.01` through
`1.0`, defaulting to `1.0`. It explicitly selects the ThorVG render-target
resolution at import time; for example, a 500 × 300 animation at `0.5` requests
a 250 × 150 texture while its logical dimensions and world-space quad remain
500 × 300. The runtime never chooses a lower scale automatically. An oversized
request fails native preparation with an instruction to lower the importer
setting instead of silently changing fidelity.

Playback passes continuous frame positions to the selected backend. The
library neither quantizes source FPS nor writes `Application.targetFrameRate`;
applications remain responsible for their own presentation target.

Native Render Scale is the application-owned quality/performance control; the
importer and package default is `1.0`. In one internal benchmark on a OnePlus
BE2013/N100, four animations at scale `0.25` held 59.855 FPS across 750
presentation intervals at 60 Hz, where the scale-1 control reached 35.070 FPS.
Measure your own content on your shipping devices.

Native artifacts use a package-isolated **2/2/2/2/3/1** layout:

- two macOS 11.0-or-newer arm64/x86_64 universal dylibs;
- two Windows x86_64 DLLs that need only the Windows 10 Universal C Runtime;
- two Linux x86_64 shared objects that need glibc 2.17 or newer;
- two Android shared libraries in each of arm64-v8a, armeabi-v7a, and x86_64;
- three WebGL/Emscripten archives, with one of the two Text variants selected
  by the Wasm 2023 player setting so each player links two archives; and
- one iOS XCFramework with arm64 device and arm64/x86_64 simulator slices.

The ThorVG artifact exposes 25 namespaced `bc_lottie_tvg_*` functions: 23
managed imports plus two integration-only raw-load/asset-resolver calls used by
native smokes. The text artifact exposes nine `bc_text_*` functions and folds in
HarfBuzz, FreeType, HarfBuzz Subset, and SheenBidi. Dynamic export allowlists,
WebGL internalization, and iOS symbol localization keep generic dependency and
allocator symbols private, so another Unity plugin can carry its own versions
without interposition.

Release builds pin their source revisions and assert the recorded Git, Meson,
Ninja, pkg-config, patchelf, Xcode/SDK, Apple clang, Android NDK/clang,
llvm-mingw, Zig, and Emscripten/LLVM versions. Xcode's bundled `nmedit` owns iOS Mach-O symbol
isolation. This is a source-pinned, toolchain-asserted repeatability contract,
not a cross-host byte-reproducibility promise. See
[NATIVE_INTEGRATION.md](NATIVE_INTEGRATION.md) for exact versions, artifact
names, link behavior, `audit-native.sh`, collision testing, and the recorded
artifact hashes.

## Expressions and bindings

Jint runs only in the editor. The importer densely samples expressions that it
can prove import-time deterministic, then converts the output to ordinary
property streams. Supported helpers include `time`, `frame`, `value`, seeded
`wiggle`, `loopIn`/`loopOut` (`cycle`, `pingpong`, `offset`, `continue`),
explicit `link(...)`, and normal layer-transform references through
`thisComp.layer(...)`, `thisLayer`, `transform`, and `parent`.

Runtime-dependent, invalid, cyclic, or unprovable expressions are never frozen
silently. They retain deterministic fallback values and emit typed bindings or
precise diagnostics. Numeric/vector/color/bool bindings can update native
ThorVG slots; encoded managed properties can be overridden directly. Text
bindings use `TrySetText` and re-shape/reload only when their value changes. No
JavaScript engine ships in players.

## Text and fonts

On supported import hosts, the text pipeline:

- resolves embedded fonts, then developer mappings, then bundled Noto Sans,
  Arabic, Devanagari, CJK, and emoji fallbacks;
- uses SheenBidi for bidi runs/mirroring, HarfBuzz for script shaping, and
  FreeType for coverage, outlines, and metrics;
- performs cluster-level glyph fallback and refuses tofu when no font covers a
  required scalar;
- subsets static fonts at import while preserving required licensing/name
  records; and
- rewrites static and dynamic text into ThorVG local glyphs, including document
  keyframes and supported position/scale/rotation/opacity/fill/stroke/tracking
  animators.

System fonts are opt-in, machine-local import inputs only and use absolute
filesystem paths. An editor-only bounded poller checks one persistent font-map
asset per one-second interval outside play mode, stats the configured font
files, and re-fingerprints a font's bytes only when its length or last-write
time changed; a replacement that preserves both is picked up once either moves.
On a fingerprint change the poller updates a map-scoped Unity custom dependency
and dependent Lottie assets reimport automatically. Every mapped font
(asset-backed or system) is capped at 256 MiB per file; a larger font is
rejected with a per-font import diagnostic and that text falls back to bundled
Noto. Mapped font files must start with an sfnt-family signature — TrueType
(`0x00010000` or `true`), CFF-in-OpenType (`OTTO`), or a TrueType Collection
(`ttcf`). Bare CFF and PostScript Type 1 files are deliberately rejected at
the signature check; wrap such fonts in an OpenType container to map them. Dynamic text uses developer-declared layer keys and retains broad
fallback fonts needed for later strings.

Selective ranges are accepted only when the rewritten glyph stream preserves
the authored character/word/line selector units. The exact constant,
non-randomized Square Percentage selector with Start `0`, End `100`, and Offset
`0` remains valid for ligatures, RTL, and complex scripts without semantic
validation. Other selective character ranges with non-bijective/reordered
clusters, word/line ranges whose logical unit order changes, cross-line
character-count differences, or a ThorVG percentage denominator that differs
from the authored unit count fail preparation with an actionable diagnostic
instead of silently selecting the wrong glyphs. Index-based word/line streams
remain supported when their authored unit order is preserved, including
multi-glyph clusters and reordering within a unit.

Native text is prepared at import, so it needs the text ABI in the importing
editor. macOS, Windows x64, and Linux x64 editors carry it. An editor without
it, such as the Windows on Arm editor, retains the original text JSON and a
deliberately incomplete text plan, allowing the asset and its mesh-able subset
to import with a precise warning. Reimport in an editor carrying the text ABI
to prepare native text.

## Themes, images, and materials

dotLottie theme rules are validated and baked into full managed/native/text
variants. `SetTheme` switches variants while preserving playback. Theme
switches, backend changes, and text reloads dispose and reacquire shared/native
state deterministically.

The package shader is `BabyCheese/Lottie/Unlit`; its lit keyword variant is
provided through `LottieLit`. The shader compiles URP's Forward+ cluster-light
variant so main-light attenuation remains valid in the clustered loop.
Compatible material overrides are cloned so the user asset is never mutated.
An incompatible material logs once and falls back to the package material.

Vector-edge antialiasing uses the URP target's MSAA resolve. This repository's
mobile and PC URP assets and quality tiers use 4x MSAA. A consuming project
must enable equivalent MSAA on every URP asset used by Lottie cameras.

## Editor tooling

The `LottieRenderer` Inspector shows import metadata, feature/diagnostic text,
runtime route, playback controls, and a scrubbable edit-mode timeline using the
real runtime backend. The importer Inspector exposes **Native Render Scale**,
missing font slots, and a font-map assignment
workflow without materializing the imported animation's large baked buffers.

The **Lottie Animator** window provides the reusable state graph, parameter
rail, transition/state Inspector, controller validation, Project-window asset
drop, native GraphView navigation, and Undo/Redo. Imported dotLottie graphs show
their package path, machine id/name, manifest-initial badge, read-only
provenance, and runnable diagnostic beside **Extract Editable Copy…**. They can
be selected, panned, zoomed, framed, and inspected, but reimport-owned data
cannot be mutated.

An extracted copy is a standalone asset. Its state playback options,
entry/exit actions, ordered interactions, typed operands, input defaults,
guards, transition type/duration/easing, and transition priority are serialized
Undo/Redo-aware fields. Exact v2 state/input identities and transition endpoints
remain fixed, so generic graph creation/deletion cannot invalidate references.
Global/Any, Playback, Final, Immediate, and Tweened semantics have textual
labels in addition to color. In Play Mode, the window follows the selected
matching renderer and marks current state, active transition, tween target, and
live input values without writing runtime state back to the asset.

The renderer Inspector exposes explicit-controller precedence, every embedded
machine plus the **Direct Animation** opt-out, runtime inputs/events, active
tween/errors, component/state background ownership, and transactional URL
policy. The importer Inspector lists every embedded machine, marks the manifest
initial machine, reports validation/runnable state, and provides Open/Extract
actions.

The `World-Space Playback` sample can be imported through Package Manager.

## Known boundaries

- The bounded runtime morph lane is intentionally narrower than the complete
  managed baked subset. Content outside it remains correct at integer source
  frames and is visibly tagged/routed native for subframe fidelity.
- Native parity is bounded by ThorVG plus the tracked merge/text integration;
  unsupported After Effects/vendor extensions still route with diagnostics.
- Selective character/character-excluding-spaces animators cannot yet preserve
  AE logical-character semantics across many-to-one, one-to-many, or reordered
  shaping clusters. Index-based word/line selectors remain supported when the
  authored unit order is preserved, including multi-glyph clusters and
  reordering within a unit.
- Windows and Linux native libraries are x86_64 only. Windows on Arm editors
  and players and 32-bit Windows players use the managed fallback, which cannot
  render text-only or other native-only content.
- Automatic layer interactions use current per-layer OBBs, not pixel-alpha or
  path-fill containment. Managed OBB ownership is limited to eligible root
  layers; nested, matte/native-only, and unowned layers are rejected rather than
  treated as global. Native OBB queries require the packaged ThorVG accessor
  symbols and a prepared paint; accessor-id collisions and the reserved zero id
  are rejected rather than risking a different layer's paint.
- `LottieInputSystemPointerAdapter` is compiled only when Unity's Input System
  package is present and requires an application-sized 3D Collider. It does not
  arbitrate overlapping/occluded world-space automatic-input
  Colliders, or resize the Collider when the asset changes.
- iOS and WebGL use `__Internal`; a missing/stripped archive or entry point is a
  player link failure and cannot be recovered by managed runtime fallback.
- Fresh Android High runtime/API evidence remains unavailable while the audit
  device is securely locked. A signed iOS-device run, Windows/Linux players,
  CoreCLR players, macOS IL2CPP, live macOS UI Profiler/Frame Debugger
  inspection, and a broad reference-image/device performance matrix remain
  additional release-validation work.

### First JSON import warning in Unity 6000.6

On Unity `6000.6.4f1`, first importing a new Lottie JSON file can log that its
`.meta` contains an unknown object at version 1 below the supported minimum 2.
The warning originates inside Unity's `AssetDatabase.SetImporterOverride` when
switching from the default text importer. The animation still imports as a valid
`LottieAsset`. The selector then saves Unity's importer settings so subsequent
imports do not repeat the warning; it does not suppress the first warning.

For an existing JSON asset with the old importer metadata, the following
Editor-only operation was verified to preserve the imported asset and prevent
the warning on its next import. Replace the example path with the affected asset:

```csharp
var importer = UnityEditor.AssetImporter.GetAtPath("Assets/Animation.json");
UnityEditor.EditorUtility.SetDirty(importer);
UnityEditor.AssetDatabase.WriteImportSettingsIfDirty(importer.assetPath);
```

## Verification status

Package `0.7.0` was verified in the Editor on macOS (Metal) with Unity
`6000.3.10f1` and `6000.5.7f1`. Both ran 441 EditMode tests (433 passed, 8
ignored) and 138 PlayMode tests (124 passed, 14 ignored) with no failures;
the ignored cases are allocation assertions that the editor runtime cannot
measure. Those suites include the world-space, UGUI, and UI Toolkit hosts.

On Unity `6000.3.10f1`, WebGL IL2CPP and Android ARM64 IL2CPP player builds
with High managed stripping completed. Those are build checks: this release
was not executed in a browser or on a device.

Not verified for this release: installation by git URL, Unity `6000.4` and
`6000.6`, iOS and macOS
player builds, the WebGL **WebAssembly 2023** player setting, and Windows or
Linux editors. Device, browser, and performance measurements quoted elsewhere
in this document come from earlier package revisions.

The Windows x64 and Linux x64 native libraries were added after `0.7.0`. They
are cross-built on macOS and checked by `audit-native.sh` (machine type,
exports, dependencies, glibc ceiling, and import settings), but have not yet
been loaded in a Windows or Linux editor or player.

The native artifact identities are recorded in
[NATIVE_INTEGRATION.md](NATIVE_INTEGRATION.md), and the delivered changes in
[CHANGELOG.md](CHANGELOG.md).

## Contributing

Bug reports, fixes, and features are welcome. Start with
[CONTRIBUTING.md](.github/CONTRIBUTING.md); it explains how to load the package
into a Unity project, run the tests, and what a pull request needs. Please
follow the [Code of Conduct](.github/CODE_OF_CONDUCT.md), report
vulnerabilities privately as described in [SECURITY.md](.github/SECURITY.md),
and see [SUPPORT.md](.github/SUPPORT.md) for questions.

AI coding agents are welcome too. [AGENTS.md](AGENTS.md) is the contract they
work under and [PROJECT_GUIDANCE.md](PROJECT_GUIDANCE.md) holds the
project-specific map, commands, and rules.

## License and provenance

- [NATIVE_INTEGRATION.md](NATIVE_INTEGRATION.md) documents native integration.
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) records exact third-party
  revisions and license bodies.
- [LICENSE.md](LICENSE.md) contains the package license (MIT). The MIT
  License covers this software, not the animations you import with it.
- The source, issue tracker, and contribution guide are at
  <https://github.com/van-unity/unity-lottie>.
