# UGUI Architecture Decision

- Status: accepted for Tasks 2–9
- Date: 2026-07-16
- Evidence: [`UGUI_TASK1_EVIDENCE.md`](UGUI_TASK1_EVIDENCE.md)
- Scope: public contract and rendering strategy; Task 1 adds no production UGUI renderer

## Decision

Add one public `BabyCheese.Lottie.UGUI.LottieGraphic : MaskableGraphic` in a separate
`BabyCheese.Lottie.UGUI` runtime assembly. `LottieRenderer` and `LottieGraphic` use one internal,
surface-independent mutable playback owner. They do not wrap one another and do not create a
hidden second player.

For managed Canvas rendering, use a hybrid source-frame strategy:

1. Baked/static output uses lazily created, asset/theme-owned, readable UInt16 meshes for the
   displayed source frame. Instances share a cached frame mesh, gradient atlas, and compatible UI
   material. A cache hit performs no vertex/index upload; a frame change assigns the cached mesh.
2. Render-driven layers, runtime morphs, and instance-specific bound geometry use one reusable,
   instance-owned current-frame mesh with capacity bounded by imported maxima. Raw buffer updates
   are followed by exactly one `CanvasRenderer.SetMesh` because Unity 6000.3 does not observe the
   in-place change otherwise.
3. Any source frame above 65,535 vertices is deterministically partitioned on triangle boundaries
   into ordered UInt16 chunks. The public component remains one `LottieGraphic`; internal chunk
   render nodes have no playback state and inherit the same transform, tint, clipping, stencil,
   texture, and lifecycle. A malformed triangle index or a chunk that cannot be partitioned fails
   preparation with an actionable error rather than truncating geometry.

This is one managed strategy: shared cached frames are the default, and the bounded dynamic mesh
is the necessary instance-state lane. It keeps the fast/common path shared without lying about
render-driven or morph ownership.

## Measured comparison

The synthetic Editor/Metal probe used 60 frames × 1,024 vertices × 1,536 indices, 25 instances,
and 1,500 warmed instance updates. Geometry models use the production 36-byte vertex stride.

| Approach | 1,500 updates | Warm GC | Modeled geometry | Upload per displayed frame | Material/batch consequence | Decision |
|---|---:|---:|---:|---:|---|---|
| Readable aggregate animation + per-instance frame material | 406 µs | 0 B | 2,396,160 B shared | 0 after creation | 25 materials; measured 31 batches/SetPasses versus 7 shared | Reject |
| Lazy shared source-frame cache | 59 µs | 0 B | 39,936 B per cached frame; 2,396,160 B only if all 60 are visited, shared per asset/theme | 39,936 B once on cache miss; 0 on hit | One shared material/atlas; 7 measured baseline batches/SetPasses | Select for baked/static |
| Reusable current-frame dynamic mesh | 2,286 µs | 0 B | 998,400 B for 25 current frames | 998,400 B for 25 changed instances | One shared material; one `SetMesh` per changed instance | Select only when instance state requires it |

Unity runtime-object sizes were 989,152 B aggregate, 1,017,072 B for 60 cached Mesh objects, and
425,152 B for 25 dynamic Mesh objects. Object overhead makes a fully populated cache slightly
larger than the single aggregate, so the cache must remain lazy and releasable with the owning
asset/theme arena. It is still preferable because it avoids per-instance materials and makes the
common frame/cache-hit path eight times faster in this probe. See the evidence file for raw lines,
commands, limitations, batch counts, SetPasses, and dirty counts.

## Rejected alternatives

- The readable aggregate duplicates the complete baked animation in Canvas-readable memory and
  requires per-instance material state because `CanvasRenderer` has no `MaterialPropertyBlock`.
  Persistent clones split batches (24 extra batches/SetPasses for 25 probe instances). Per-frame
  clones are worse and forbidden.
- A dynamic mesh for every instance needlessly uploads 25 copies of identical baked output. Keep
  it only for actual per-instance render-driven/morph state.
- Per-frame `VertexHelper`/managed-list construction cannot satisfy the zero-allocation contract
  and duplicates packing work already represented in imported IR.
- The world shared aggregate is non-readable after `UploadMeshData(true)`, uses UInt32 indices,
  and depends on material-property frame selection. All three properties violate the measured
  Canvas contract, so it cannot be passed through.
- A mesh per UI instance containing all baked frames is rejected on memory even if frame time is
  acceptable.
- Global mutable buffers violate instance ownership and reentrancy.
- `RawImage`, camera, `RenderTexture`, readback, and second-texture paths add a render pass/copy,
  weaken masking and batch behavior, and are unnecessary for both managed meshes and ThorVG's
  persistent texture.

## Ownership

In prose, the ownership diagram is:

`LottieRenderer` or `LottieGraphic` owns exactly one shared playback owner. The playback owner owns
time, segment and loop state, markers, Animator/dotLottie state machines, input values, bindings,
text overrides, pointer capture/trust state, backend selection, and backend lifetime. It emits an
evaluated presentation to exactly one attached surface. The world surface owns MeshRenderer/
MaterialPropertyBlock/background presentation. The UGUI surface owns CanvasRenderer mesh chunks,
mask/stencil/clip material state, tint, RectTransform scaling, and Canvas dirties. Asset/theme
geometry arenas own immutable/lazy shared frame meshes and gradient resources. A UGUI instance
owns only its bounded dynamic mesh/chunks when evaluated output differs per instance. ThorVG owns
one persistent raster texture per player; the UGUI surface references that texture directly.

No surface owns playback time and no cached mesh owns mutable player state.

## Lifecycle

In prose, the lifecycle diagram is:

`Awake/OnEnable` attach the surface, restore serialized selection, acquire the owner, prepare one
backend, acquire shared cache/material resources, then publish the current presentation.
`Update/Advance` changes owner state and evaluates the backend even while Canvas-culling suppresses
presentation. A changed managed source frame selects/creates cached chunks; changed per-instance
geometry updates dynamic chunks; unchanged output performs no mesh/material/layout dirty. Native
evaluation writes ThorVG's existing texture and the surface retains the same texture reference.
`OnDisable/OnDestroy` cancel pointer capture, end state-machine lifecycle exactly once, synchronize
native work, detach the surface, release instance dynamic resources, return shared arena leases,
and destroy no resource still leased by another instance.

## Public component and API contract

`LottieGraphic` is public, sealed, `[ExecuteAlways]`, `[DisallowMultipleComponent]`, derives from
`MaskableGraphic`, and lives in `BabyCheese.Lottie.UGUI`. It relies on the inherited
`RectTransform`/`CanvasRenderer`; no `MeshFilter`, `MeshRenderer`, camera, or hidden
`LottieRenderer` is added.

Serialized/public component properties:

- `Asset`, `Controller`, `PlayOnEnable`, `Speed`, `LoopMode`, `BackendPreference`,
  `BackgroundColor`, `PreserveAspect` (default `true`), `ActiveThemeId`, `AvailableThemes`, and
  `AvailableBindings` have the same meaning as `LottieRenderer`.
- Inherited `Graphic.color` is the multiplicative tint, including alpha. Inherited `material` is
  an optional UGUI-compatible override and is validated; incompatible materials warn once and use
  the package material. `CanvasGroup` inherited alpha multiplies the final result.
- `RectTransform.rect` is the render box. With `PreserveAspect=true`, composition size is uniformly
  scaled to fit and centered; with `false`, X and Y stretch independently. There is no crop/fill
  or general fit-mode API.
- `SetNativeSize()` sets the RectTransform size to `Asset.Width × Asset.Height` UI units and is a
  no-op when no valid asset is assigned.
- `ActiveRenderPath`, `OutputTexture`, and `VertexCount` remain read-only diagnostics. For chunked
  managed output, `VertexCount` is the sum across active chunks.
- World-only `Billboard`, `LightingMode`, `SortingLayerName`, `SortingOrder`,
  `TryProjectPointerRay`, and world material semantics are intentionally absent. Canvas hierarchy,
  render mode, and sibling order own those concerns. UGUI rendering is always unlit.

The following state/playback API is parity surface, with the same return, validation,
reentrancy, and transactional behavior as `LottieRenderer`:

- state: `CurrentState`, `CurrentStateName`, `CurrentStateId`, `AnimatorParameters`, `IsPlaying`,
  `IsStateMachineRunning`, `StateMachineStatus`, `ActiveStateMachineId`,
  `SelectedEmbeddedStateMachineId`, `HasStateBackgroundColor`, `StateBackgroundColor`,
  `EffectiveBackgroundColor`, `LastStateMachineError`, `TimeSeconds`, and `NormalizedTime`;
- playback: `Play()`, `Pause()`, `Stop()`, `Advance(float)`, `SeekSeconds(float)`,
  `SeekFrame(float)`, `SeekNormalized(float)`, `PlaySegment(float,float)`,
  `PlayMarker(string)`, the two `Play` overloads, `HasState`, `IsInState`, and `StringToHash`;
- Animator inputs: `SetFloat`/`TryGetFloat`, `SetInteger`/`TryGetInteger`,
  `SetBool`/`TryGetBool`, `SetTrigger`, and `ResetTrigger`, including string/hash overloads;
- dotLottie state machines: `SelectEmbeddedStateMachine`, `LoadEmbeddedStateMachine`,
  `SelectInitialEmbeddedStateMachine`, `LoadInitialEmbeddedStateMachine`,
  `ClearEmbeddedStateMachine`, `StartStateMachine`, `StopStateMachine`, `OverrideState`,
  `OverrideCurrentState`, numeric/string/boolean input setters/getters, `FireEvent`,
  `PostStateMachineEvent`, `PostStateMachinePointer`, and `ConfigureOpenUrlPolicy`;
- customization: `SetTheme`, `ClearTheme`, all current `TrySetBinding` overloads,
  `TrySetText`, `ResetBinding`, `ResetBindings`, and `TryGetEvaluatedProperty`.

Events are exactly `MarkerReached`, `StateChanged`, `StateMachineStarted`, `StateMachineStopped`,
`StateMachineStateEntered`, `StateMachineStateExited`, `StateMachineTransitioned`,
`StateMachineInputChanged`, `StateMachineEventFired`, `StateMachineCustomEvent`,
`OpenUrlRequested`, `OpenUrlBlocked`, and `StateMachineError`.

EventSystem integration implements pointer move/down/up/click/enter/exit/cancel behavior against
the same owner capture and trusted-user-interaction rules. Public host-routed
`PostStateMachinePointer` remains composition-coordinate input; automatic EventSystem projection
is internal and uses the event camera/RectTransform. Culling never pauses owner advancement,
markers, state transitions, property queries, or callbacks.

## Visual contract

- One dedicated premultiplied-alpha UGUI shader/material path supports Graphic tint,
  CanvasGroup alpha, state background, Unity stencil properties, `Mask`, `RectMask2D` clip rect and
  softness, and UI alpha clipping.
- State background is part of ordered Canvas geometry, behind animation content, and receives the
  same tint, inherited alpha, mask, clip, RectTransform scaling, and Canvas sorting.
- Screen Space Overlay, Screen Space Camera, and World Space Canvas use the same geometry and
  material contract. No mode-specific clock or backend exists.
- Managed gradient atlas/state, render-driven layers, and runtime morphs remain independent per
  player where state differs. Immutable frame/cache data is shared only by asset/theme identity.

## Backend selection and failure behavior

Backend preference and fallback match `LottieRenderer`: Managed requests managed IR; Native/Auto
tries ThorVG when the asset route requires it; a native startup failure warns once and falls back
to the mesh-able managed subset. If neither path can prepare, the Graphic clears presentation,
keeps its owner in the existing stopped/unprepared state, logs an actionable error, and exposes no
stale texture/vertices. Exceptions are reserved for programmer/corrupt invariant failures.

Invalid/null assets render nothing. Failed state, binding, text, theme, pointer, and backend
operations preserve the existing boolean/diagnostic/event behavior and roll back transactional
state. A missing UGUI shader/material is an error and renders nothing; an incompatible override
warns once and falls back. Chunk partition failure and non-finite geometry fail preparation rather
than truncating. Disabling/destroying during native work synchronizes before releasing its texture.

The package directly depends on `com.unity.ugui` `2.0.0`. Supported Unity is `6000.3+`; the project
is verified on `6000.3.10f1`. No Unity `6000.0` support is claimed because this exact dependency set
was not run there.

## Budgets enforced by Tasks 7 and 9

- Warm steady-state managed allocation: 0 B/frame for one and 25 instances, including playback,
  pointer routing, masking, bindings, cached-frame selection, dynamic morph upload, and native
  texture publication.
- Paused/static/cached-hit presentation: 0 vertex uploads, `SetMesh` calls, material changes,
  layout dirties, and rebuild requests after warm-up.
- Changed baked source frame: at most one lazy upload per unique asset/theme/frame/chunk, then one
  `SetMesh` per changed visible instance/chunk; no per-instance baked-frame copy.
- Changed dynamic frame: upload no more than active bounded vertex/index ranges; never the capacity
  tail. One `SetMesh` per changed chunk. Twenty-five 1,024-vertex synthetic instances modeled
  998,400 B maximum upload; real budgets scale by imported active counts and are reported.
- Materials: no per-frame material creation and no per-instance material solely for playback
  state. Compatible contiguous unmasked instances add one Canvas batch/SetPass group per shared
  material/texture; masking may add only Unity-required stencil/clip splits. Task 1 measured a
  24-batch/SetPass penalty for 25 unique materials, which is forbidden.
- Main-thread UGUI presentation overhead at 25 instances: p95 ≤ 0.50 ms for cached baked-frame
  selection and ≤ 1.00 ms for bounded dynamic upload on the release hardware/content matrix,
  excluding backend evaluation. Any miss requires content/count attribution, not a raised budget.
- Memory: cached meshes are asset/theme shared and lazy; total cached decoded bytes must be
  reported and remain bounded by visited frames. Each dynamic instance is bounded by maximum
  active frame/chunk capacity. No full readable animation copy per instance, second native
  texture, camera target, or readback buffer is allowed.
- Native: one persistent Texture2D per player, one upload for each completed changed frame, no
  additional texture copy, and no mesh/material/layout dirty while the texture/frame is unchanged.
- Playback/interaction semantics continue while culled. Presentation suppression may reduce work
  only when it does not change marker, transition, callback, binding, or property-query meaning.
- Visual gates retain existing managed/native parity envelopes and add exact Canvas tint,
  CanvasGroup alpha, state background, hard/soft RectMask2D, stencil Mask, and all render modes.

## Rewrite Permission Gate request and recorded approval

Required request:

- What must be extracted: mutable playback time/segments/loops, markers, Animator and dotLottie
  state machines, binding/text values, pointer capture/trust, backend selection/lifecycle, and
  their reentrant callbacks from the 4,498-line `LottieRenderer` path into one internal
  surface-independent owner while preserving `LottieRenderer` API and serialization.
- Standard otherwise violated: two real presentation surfaces would make `LottieRenderer` either
  own state for another component or force duplicated clocks/rules, violating one-owner,
  architecture-preservation, and no-parallel-architecture requirements.
- Why shared owner beats a wrapper: it keeps one clock, one transactional/reentrant state machine,
  one binding/text/pointer authority, and one backend lifecycle while each surface owns only its
  rendering framework. A local wrapper would forward a huge shallow API or hide a world renderer
  with incompatible Canvas resources.
- Smallest safe alternative if denied: a limited native-only `RawImage`-style adapter around a
  hidden `LottieRenderer`; it would explicitly omit managed Canvas parity, proper shared ownership,
  and the production acceptance target, so Tasks 2–9 could not proceed as written.

Exact approval already supplied with the Task 1 delegation:

> “The user has already explicitly granted the Rewrite Permission Gate approval required between
> Tasks 1 and 2.”

Task 1 records that approval only. It performs none of the extraction and does not start Task 2.
