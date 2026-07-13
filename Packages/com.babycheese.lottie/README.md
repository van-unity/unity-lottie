# Baby Cheese Lottie

Baby Cheese Lottie is a Unity 6 package for importing Lottie animations and
playing them on world-space `MeshRenderer` objects in URP. It uses two render
paths:

- a universal managed path that displays meshes baked at import time; and
- a ThorVG path that renders the original Lottie JSON into a texture on a
  world-space quad.

The package is pre-1.0. It plays the repository's golden animation, but it does
not yet provide the full Lottie, expression, text, image, font, or dotLottie
theme parity described by the project goal. Read [Current capability](#current-capability)
and [Known limitations](#known-limitations) before choosing it for production.

## Requirements

- Unity 6000.0 or newer. Development and current verification use Unity
  `6000.3.10f1`.
- Universal Render Pipeline only.
- A world-space `MeshRenderer`; UGUI, UI Toolkit, the Built-in Render Pipeline,
  and HDRP are not supported.
- The package dependencies declared in `package.json`: Burst 1.8.28,
  Collections 2.6.2, Mathematics 1.3.3, Newtonsoft JSON 3.2.1, and URP 17.3.0.

## Import and play

1. Add this package to a Unity 6 URP project, or use the embedded package
   already present under `Packages/com.babycheese.lottie` in this repository.
2. Put a Lottie `.json`, `.tgs`, or `.lottie` file under `Assets/`.
3. Add `BabyCheese.Lottie.LottieRenderer` to a GameObject.
4. Assign the imported `LottieAsset` in the component Inspector.
5. Enter Play Mode, or use the Inspector's edit-mode Play, Pause, Stop, Seconds,
   and Frame controls.

The component requires and configures a `MeshFilter` and `MeshRenderer`. Its
default material uses the package's premultiplied-alpha URP shader. The
animation's center is the GameObject origin, with 100 Lottie pixels per Unity
unit.

Lottie-looking `.json` files are selected by strict UTF-8 and schema inspection
for `v`, `fr`, `ip`, `op`, and `layers`. JSON that does not pass that selection,
including malformed or schema-incomplete input, remains an ordinary `TextAsset`
rather than producing a Lottie import error. `.tgs` input must be gzip data.
dotLottie v1 and v2 containers may contain multiple animations; every declared
animation is imported as a sub-asset and the manifest's default animation is
the main asset.

The `World-Space Playback` sample can be imported from Package Manager. Open
`WorldSpacePlayback.unity` and enter Play Mode to exercise the real
`LottieRenderer` path with the included `.tgs` animation.

## Playback API

The primary API is `BabyCheese.Lottie.LottieRenderer`:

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
`Once`, `Loop`, and `PingPong`. `Asset`, `Speed`, `LoopMode`, and `Billboard`
are writable properties. `TimeSeconds`, `NormalizedTime`, `IsPlaying`,
`ActiveRenderPath`, `OutputTexture`, and `VertexCount` expose runtime state.
Point/zero-duration marker segments seek to the marker and remain stopped.
Signed advances and negative speed are supported in all three loop modes,
including arbitrarily large loop and ping-pong traversals. Marker callbacks are
ordered by timeline position with stable import order at equal times. A marker
callback may seek, pause, stop, replace the asset, or disable the renderer; that
new state is not overwritten when the outer `Advance` returns. Recursive
`Advance` calls from a marker callback are ignored.
To prevent an event storm or non-progressing loop on enormous manual deltas,
one `Advance` call replays at most 1,024 timeline traversals; it still computes
the final time and logs once if later marker callbacks were dropped.

`LottieAsset` exposes imported dimensions, version, frame range, frame rate,
duration, animation id/name, markers, preferred render path, detected native
features, a human-readable feature report, and import diagnostics.

Material override, sorting layer/order, billboard, speed, loop mode, and
play-on-enable are available in the Inspector. A material override used with
the native path must expose `_MainTex` and `_UseTexture`. ThorVG supplies a
straight-alpha sRGB texture, so the fragment shader must multiply linear RGB by
alpha and use premultiplied blending (`Blend One OneMinusSrcAlpha`). Merely
declaring the two properties is not enough to guarantee correct compositing.

## Current capability

### Containers and metadata

- strict UTF-8 and required-field validation after Lottie JSON schema selection;
- gzip `.tgs` decoding;
- safe ZIP-path validation and multi-animation import for dotLottie v1/v2;
- frame rate, in/out frames, dimensions, source version, animation ids, names,
  and markers; and
- actionable `.tgs`/`.lottie` invalid-container and managed-fallback import
  diagnostics.

The dotLottie reader currently imports animation JSON only. Embedded images,
fonts, themes, and state machines are not retained.

### Managed mesh path

The importer bakes one shared Unity mesh per source frame. The managed baker
currently handles shape layers containing groups, bezier paths, ellipses,
rectangles, polystars, solid fills, and solid strokes. It evaluates shape and
layer transforms, parenting, stretch/start time, opacity, color, path morphs,
hold keyframes, cubic easing, and spatial position tangents. Butt, round, and
square caps plus miter joins are emitted; round/bevel joins route native.
Layers and sibling shape groups are emitted back-to-front so the first Lottie
sibling remains visually front-most.

This is a baked-frame implementation, not the planned compact blittable SoA,
Burst job evaluator, or runtime tessellator. It intentionally remains the
no-native fallback, but it is only visually complete for its stated subset.

### ThorVG path

Capability analysis conservatively marks masks, track mattes, merge paths,
non-normal blend modes, effects, text, images, expressions, gradients, trim
paths, repeaters, dashed strokes, round/bevel joins, precompositions, solid
layers, time remapping, 3D layers, auto-orient, motion blur, layer styles,
even-odd fills, polystar roundness, animated miter limits, unsafe paint order,
fractional or malformed polystar point counts, topology-changing paths, complex
paint scopes, malformed payloads, invalid stroke styles, and unsupported or
unknown layer/shape types as native features. Hidden render-only content does
not force a native route, while hidden layers that act as parents still have
their transform payloads analyzed.
A native-routed asset uses ThorVG 1.0.7 when a compatible plugin loads. The
renderer owns the native engine, animation, canvas, persistent pixel buffer,
texture, and world-space quad and releases them deterministically, including
before editor assembly reload.

If the plugin is unavailable or fails to prepare, the renderer logs one warning
that names the reason and renders the baked mesh-able subset. It does not crash
or silently represent that fallback as full parity.

That runtime fallback applies once a player has linked successfully. iOS and
WebGL use `__Internal`; a missing or stripped static archive/symbol fails the
player link and cannot be caught by managed code. Player-build verification is
therefore required for those targets.

Prebuilt native artifacts are present for macOS universal, Android arm64-v8a /
armeabi-v7a / x86_64, WebGL, and iOS device/simulator. See
[NATIVE_INTEGRATION.md](NATIVE_INTEGRATION.md) for placement, import settings,
rebuild commands, and the interop generator.

## Known limitations

- Full Lottie parity is not implemented or claimed.
- Managed gradients, trim paths, repeaters, dashed strokes, multi-contour fill
  rules, robust polygon tessellation, precompositions, solid/image/text layers,
  masks, mattes, blend modes, effects, and other unsupported shape operators do
  not render correctly on the managed path.
- ThorVG 1.0.7 itself skips merge paths and runtime expressions in this build.
- The package has no expression-baking pipeline or runtime bindings yet.
- HarfBuzz and FreeType binaries are shipped, but no managed interop, font
  resolver, shaping, RTL/complex-script, glyph rendering, Noto fallback,
  subsetting, or dynamic-text API is connected.
- External and dotLottie-embedded image/font resources are not resolved for
  ThorVG, so image and text parity is not guaranteed.
- dotLottie themes and runtime property/color overrides are not implemented.
- The baked asset stores managed arrays of per-frame `Mesh` objects and source
  JSON, not the compact quantized SoA IR requested by the goal.
- The current renderer is unlit, uses a CPU-rasterized texture for ThorVG, and
  does not provide gradient LUTs, analytic edge AA, a lit variant, or a proven
  GPU-instanced multi-instance path.
- No native binaries are present for Windows or Linux. Those platforms use the
  managed fallback.

For native-routed content, inspect `LottieAsset.FeatureReport` and
`ImportDiagnostic`; do not treat the route alone as proof that every detected
feature has parity.

## Verification status

The current tree was verified with Unity `6000.3.10f1`: 69/69 EditMode tests
and 21/21 PlayMode tests passed with no failures or skips, the sample advanced
for 60 frames, and all seven LibraryImport generator smoke paths passed with
the checked-in analyzer SHA-256 unchanged. The PlayMode suite includes native
and managed output, two-loop zero-managed-allocation playback, 25 managed
instances, signed clock boundaries, marker traversal/reentrancy, lifecycle, and
render-order coverage.

Player verification covered a warning-free macOS Mono build and two-loop native
runtime smoke, an Android ARM64 IL2CPP build plus 16 KiB ZIP alignment audit, a
WebGL build plus two-loop in-browser native smoke, and iOS DeviceSDK generation
plus a signing-disabled Xcode link. Android and iOS were not run on physical
devices. The two WebGL build warnings came from Unity's URP template macro
redefinitions; the browser smoke had no console errors. See
[RUN_REPORT.md](RUN_REPORT.md) for the exact matrix and limitations.

These results verify the implemented subset and platform integration. They do
not establish full Lottie/dotLottie conformance or complete the broader project
goal; the omissions below remain release constraints.

## Native builds, licenses, and development

- [NATIVE_INTEGRATION.md](NATIVE_INTEGRATION.md) documents native artifacts and
  reproducible builds.
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) contains the notices copied
  from the pinned native source trees.
- [CHANGELOG.md](CHANGELOG.md) records package changes and known omissions.
- [LICENSE.md](LICENSE.md) contains the Baby Cheese Lottie package license.
