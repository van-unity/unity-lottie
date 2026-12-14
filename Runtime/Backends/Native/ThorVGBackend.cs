using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed unsafe class ThorVGBackend : ILottieRenderBackend
    {
        private const int DefaultEngineOption = 1;
        private const int Abgr8888Straight = 2;

        private static readonly ProfilerMarker EvaluateMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Evaluate");
        private static readonly ProfilerMarker TargetMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Target");
        private static readonly ProfilerMarker SetFrameMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.SetFrame");
        private static readonly ProfilerMarker UpdateMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Update");
        private static readonly ProfilerMarker DrawMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Draw");
        private static readonly ProfilerMarker SyncMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Sync");
        private static readonly ProfilerMarker WaitMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.Wait");
        private static readonly ProfilerMarker UploadMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.ThorVG.TextureApply");

        private readonly Dictionary<string, uint> layerIds =
            new Dictionary<string, uint>(StringComparer.Ordinal);
        private readonly Dictionary<uint, string> layerNamesById =
            new Dictionary<uint, string>();
        private readonly HashSet<uint> ambiguousLayerIds = new HashSet<uint>();

        private ILottieRenderSurface surface;
        private Texture2D texture;
        private NativeArray<int> evaluationResults;
        private JobHandle pendingEvaluation;
        private IntPtr canvas;
        private IntPtr animation;
        private IntPtr picture;
        private IntPtr textureDataPointer;
        private bool engineInitialized;
        private bool deferEvaluation;
        private bool evaluationPending;
        private bool evaluationFailed;
        private bool hasRenderedFrame;
        private int renderWidth;
        private int renderHeight;
        private float compositionToRenderScaleX;
        private float compositionToRenderScaleY;
        private float totalFrames;
        private float durationSeconds;
        private float displayedFrame = -1f;
        private float pendingFrame;
        // ThorVG deletion resets shared targets, so delete only at defaults and retain at most
        // the current slot plus one non-current slot owned for rollback or deferred cleanup.
        private uint appliedSlotId;
        private uint retainedSlotId;
        private LottieRuntimeText runtimeText;
        private LottieAsset preparedAsset;
        private bool layerIdsIndexed;

        internal Texture2D OutputTexture
        {
            get
            {
                CompletePendingEvaluation();
                return texture;
            }
        }

        internal int TextureUploadCount { get; private set; }
        internal long TextureUploadBytes { get; private set; }
        internal bool EvaluationPending => evaluationPending;
        internal bool EvaluationFailed => evaluationFailed;

        internal bool TryHitTestLayer(
            string exactLayerName,
            Vector2 compositionPoint,
            out bool hit,
            out string failure)
        {
            hit = false;
            if (string.IsNullOrEmpty(exactLayerName))
            {
                failure = "ThorVG exact layer hit testing requires a non-empty layer name.";
                return false;
            }
            if (exactLayerName.IndexOf('\0') >= 0)
            {
                failure = "ThorVG exact layer hit testing cannot query a layer name containing a null character.";
                return false;
            }
            if (float.IsNaN(compositionPoint.x) || float.IsInfinity(compositionPoint.x) ||
                float.IsNaN(compositionPoint.y) || float.IsInfinity(compositionPoint.y))
            {
                failure = "ThorVG exact layer hit testing requires finite composition coordinates.";
                return false;
            }
            if (animation == IntPtr.Zero || picture == IntPtr.Zero || canvas == IntPtr.Zero ||
                compositionToRenderScaleX <= 0f || compositionToRenderScaleY <= 0f)
            {
                failure = "ThorVG exact layer hit testing requires a prepared native animation.";
                return false;
            }

            try
            {
                CompletePendingEvaluation();
                IndexImportedLayerIds();

                if (!layerIds.TryGetValue(exactLayerName, out uint layerId))
                {
                    layerId = GenerateLayerId(exactLayerName);
                    layerIds.Add(exactLayerName, layerId);
                }
                if (layerId == 0)
                {
                    failure =
                        $"ThorVG cannot query exact layer '{exactLayerName}' because its generated " +
                        "accessor id is the reserved value 0. Rename the layer and reimport the " +
                        "animation.";
                    return false;
                }
                if (ambiguousLayerIds.Contains(layerId))
                {
                    failure =
                        $"ThorVG cannot query exact layer '{exactLayerName}' because distinct " +
                        $"imported layer names share accessor id 0x{layerId:X8}. Rename one of " +
                        "the colliding layers and reimport the animation.";
                    return false;
                }
                if (layerNamesById.TryGetValue(layerId, out string importedLayerName) &&
                    !string.Equals(importedLayerName, exactLayerName, StringComparison.Ordinal))
                {
                    failure =
                        $"ThorVG cannot query exact layer '{exactLayerName}' because its accessor " +
                        $"id 0x{layerId:X8} belongs to imported layer '{importedLayerName}'. " +
                        "Rename one of the colliding layers and reimport the animation.";
                    return false;
                }

                IntPtr paint = ThorVGNative.PictureGetPaint(picture, layerId);
                if (paint == IntPtr.Zero)
                {
                    failure = string.Empty;
                    return true;
                }

                ThorVGPoint* bounds = stackalloc ThorVGPoint[4];
                ThorVGResult boundsResult = ThorVGNative.PaintGetObb(paint, bounds);
                if (boundsResult == ThorVGResult.InsufficientCondition)
                {
                    // An empty or currently non-rendering layer has no hittable bounds.
                    failure = string.Empty;
                    return true;
                }
                if (boundsResult != ThorVGResult.Success)
                {
                    failure =
                        $"ThorVG could not query the current bounds for exact layer '{exactLayerName}' " +
                        $"({boundsResult}, {(int)boundsResult}).";
                    return false;
                }

                var renderPoint = new Vector2(
                    compositionPoint.x * compositionToRenderScaleX,
                    compositionPoint.y * compositionToRenderScaleY);
                hit = ContainsInclusive(bounds, renderPoint);
                failure = string.Empty;
                return true;
            }
            catch (EntryPointNotFoundException exception)
            {
                failure =
                    "ThorVG exact layer hit testing is unavailable because the packaged native " +
                    $"library does not expose the required accessor/paint OBB ABI ({exception.Message}). " +
                    "Rebuild the package's ThorVG plugins from the pinned source.";
            }
            catch (DllNotFoundException exception)
            {
                failure = $"ThorVG exact layer hit testing could not load the native library ({exception.Message}).";
            }
            catch (BadImageFormatException exception)
            {
                failure =
                    "ThorVG exact layer hit testing could not load the native library for this CPU/OS " +
                    $"({exception.Message}).";
            }
            catch (InvalidOperationException exception)
            {
                failure = $"ThorVG exact layer hit testing could not synchronize the current frame ({exception.Message}).";
            }

            return false;
        }

        public bool Supports(LottieAsset candidate, RenderPath path)
        {
            return path == RenderPath.Native &&
                   candidate != null &&
                   candidate.IsValid &&
                   ThorVGNative.IsSupportedPlatform;
        }

        internal bool TryPrepare(LottieRenderer renderer, LottieAsset candidate, out string failure)
        {
            if (renderer == null)
                throw new ArgumentNullException(nameof(renderer));
            return TryPrepare(renderer.PlaybackRuntime, renderer, candidate, out failure);
        }

        internal bool TryPrepare(
            LottiePlaybackRuntime playback,
            ILottiePlaybackHost host,
            LottieAsset candidate,
            out string failure)
        {
            var prepared = false;
            try
            {
                Prepare(playback, host, candidate);
                prepared = true;
                failure = string.Empty;
                return true;
            }
            catch (DllNotFoundException exception)
            {
                failure = $"the ThorVG library could not be loaded ({exception.Message})";
            }
            catch (EntryPointNotFoundException exception)
            {
                failure = $"the ThorVG library is incompatible ({exception.Message})";
            }
            catch (BadImageFormatException exception)
            {
                failure = $"the ThorVG library has the wrong CPU/OS format ({exception.Message})";
            }
            catch (InvalidOperationException exception)
            {
                failure = exception.Message;
            }
            catch (UnityException exception)
            {
                failure = $"Unity could not create the ThorVG render target ({exception.Message})";
            }
            catch (OutOfMemoryException exception)
            {
                failure = $"there was not enough memory for the ThorVG render target ({exception.Message})";
            }
            finally
            {
                if (!prepared)
                    Dispose();
            }

            return false;
        }

        public void Prepare(LottieRenderer renderer, LottieAsset candidate)
        {
            if (renderer == null)
                throw new ArgumentNullException(nameof(renderer));
            Prepare(renderer.PlaybackRuntime, renderer, candidate);
        }

        private void Prepare(
            LottiePlaybackRuntime playback,
            ILottiePlaybackHost host,
            LottieAsset candidate)
        {
            if (playback == null)
                throw new ArgumentNullException(nameof(playback));
            if (host == null)
                throw new ArgumentNullException(nameof(host));
            if (!Supports(candidate, RenderPath.Native))
                throw new InvalidOperationException("ThorVG is not available for the current platform or asset.");

            Dispose();
            preparedAsset = candidate;
            surface = host.RenderSurface;
            LottieTextPlan textPlan = candidate.GetTextPlan(playback.ActiveThemeId);
            if ((candidate.NativeFeatures & LottieFeature.Text) != LottieFeature.None &&
                (textPlan == null || textPlan.NativePreparationUnavailable))
            {
                throw new InvalidOperationException(
                    "native text preprocessing was unavailable when this asset variant was " +
                    "imported. Reimport it in an editor where the BabyCheese native text ABI " +
                    "is packaged; until then only the managed mesh-able subset can render");
            }
            // ThorVG's internal workers regressed this workload on Android. Independent
            // canvases are scheduled through Unity's existing worker pool instead.
            Require(ThorVGNative.EngineInit(0), "engine initialization");
            engineInitialized = true;

            Vector2Int requestedTextureSize = candidate.RequestedNativeTextureSize;
            renderWidth = requestedTextureSize.x;
            renderHeight = requestedTextureSize.y;
            compositionToRenderScaleX = renderWidth / (float)candidate.Width;
            compositionToRenderScaleY = renderHeight / (float)candidate.Height;
            var maximumTextureSize = Mathf.Max(1, SystemInfo.maxTextureSize);
            if (renderWidth > maximumTextureSize || renderHeight > maximumTextureSize)
            {
                throw new InvalidOperationException(
                    $"asset '{candidate.name}' requests a {renderWidth}x{renderHeight} ThorVG texture, " +
                    $"which exceeds this device's {maximumTextureSize}-pixel texture limit. " +
                    "Lower Native Render Scale in the asset importer and reimport it");
            }
            var pixelCount = (long)renderWidth * renderHeight;
            if (pixelCount > int.MaxValue)
            {
                throw new InvalidOperationException(
                    $"asset '{candidate.name}' requests a {renderWidth}x{renderHeight} ThorVG texture, " +
                    "which exceeds Unity's texture-buffer element limit. " +
                    "Lower Native Render Scale in the asset importer and reimport it");
            }

            texture = new Texture2D(renderWidth, renderHeight, TextureFormat.RGBA32, false, false)
            {
                name = $"{candidate.name} (ThorVG)",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            evaluationResults = new NativeArray<int>(
                4,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            canvas = ThorVGNative.SoftwareCanvasCreate(DefaultEngineOption);
            if (canvas == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG could not create a software canvas.");
            BindTextureTarget();

            animation = ThorVGNative.AnimationCreate();
            if (animation == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG could not create an animation controller.");

            picture = ThorVGNative.AnimationGetPicture(animation);
            if (picture == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG did not provide the animation picture.");

            byte* mimeType = stackalloc byte[]
            {
                (byte)'l', (byte)'o', (byte)'t', (byte)'t', (byte)'i', (byte)'e',
                (byte)'+', (byte)'j', (byte)'s', (byte)'o', (byte)'n', 0
            };
            ReadOnlySpan<byte> sourceJson = candidate.GetSourceJsonUtf8(playback.ActiveThemeId);
            byte[] generatedTextJson = null;
            if (textPlan != null && textPlan.HasRuntimeTemplate)
            {
                if (!LottieRuntimeText.TryCreate(
                        textPlan,
                        out runtimeText,
                        out string runtimeTextFailure))
                {
                    throw new InvalidOperationException(runtimeTextFailure);
                }
                if (!runtimeText.TryBuild(
                        sourceJson,
                        playback.BuildRuntimeTextOverrides(textPlan),
                        out generatedTextJson,
                        out runtimeTextFailure))
                {
                    throw new InvalidOperationException(runtimeTextFailure);
                }
                sourceJson = generatedTextJson;
            }
            fixed (byte* source = sourceJson)
            {
                Require(
                    ThorVGNative.PictureLoadData(
                        picture,
                        source,
                        checked((uint)sourceJson.Length),
                        mimeType,
                        null,
                        1),
                    "Lottie data load");
            }

            Require(ThorVGNative.PictureSetSize(picture, renderWidth, renderHeight), "picture sizing");
            Require(ThorVGNative.CanvasAdd(canvas, picture), "picture attachment");

            fixed (float* frameCount = &totalFrames)
                Require(ThorVGNative.AnimationGetTotalFrame(animation, frameCount), "frame-count query");
            fixed (float* duration = &durationSeconds)
                Require(ThorVGNative.AnimationGetDuration(animation, duration), "duration query");
            if (totalFrames <= 0f || durationSeconds <= 0f)
                throw new InvalidOperationException("ThorVG loaded the source but reported no animation frames.");

            surface.PrepareNative(candidate, texture);

            displayedFrame = -1f;
            hasRenderedFrame = false;
            if (!TryApplyBindings(playback, out string bindingFailure))
                throw new InvalidOperationException(bindingFailure);
            Evaluate(0f);
        }

        internal bool TryValidateRuntimeTextState(
            LottieRenderer renderer,
            out string failure)
        {
            if (renderer == null)
                throw new ArgumentNullException(nameof(renderer));
            return TryValidateRuntimeTextState(renderer.PlaybackRuntime, out failure);
        }

        internal bool TryValidateRuntimeTextState(
            LottiePlaybackRuntime playback,
            out string failure)
        {
            if (playback == null)
                throw new ArgumentNullException(nameof(playback));
            if (runtimeText == null)
            {
                failure = "The active ThorVG animation has no dynamic-text template.";
                return false;
            }
            LottieTextPlan textPlan = playback.Asset.GetTextPlan(playback.ActiveThemeId);
            return runtimeText.TryBuild(
                playback.Asset.GetSourceJsonUtf8(playback.ActiveThemeId),
                playback.BuildRuntimeTextOverrides(textPlan),
                out _,
                out failure);
        }

        internal bool TryApplyBindings(LottieRenderer renderer, out string failure)
        {
            if (renderer == null)
                throw new ArgumentNullException(nameof(renderer));
            return TryApplyBindings(renderer.PlaybackRuntime, out failure);
        }

        internal bool TryApplyBindings(LottiePlaybackRuntime playback, out string failure)
        {
            if (playback == null)
                throw new ArgumentNullException(nameof(playback));
            CompletePendingEvaluation();

            if (animation == IntPtr.Zero)
            {
                failure = "ThorVG cannot apply bindings before an animation is prepared.";
                return false;
            }

            string slotJson = playback.BuildNativeBindingSlotJson();
            if (appliedSlotId != 0 || retainedSlotId != 0)
            {
                ThorVGResult reset = ThorVGNative.AnimationApplySlot(animation, 0);
                if (reset != ThorVGResult.Success)
                {
                    failure = $"ThorVG binding reset failed with {reset} ({(int)reset}).";
                    return false;
                }
            }

            if (retainedSlotId != 0)
            {
                ThorVGResult deleted = ThorVGNative.AnimationDeleteSlot(animation, retainedSlotId);
                if (deleted != ThorVGResult.Success)
                {
                    if (appliedSlotId != 0)
                        ThorVGNative.AnimationApplySlot(animation, appliedSlotId);
                    failure = $"ThorVG binding-slot cleanup failed with {deleted} ({(int)deleted}).";
                    return false;
                }
                retainedSlotId = 0;
            }

            if (string.IsNullOrEmpty(slotJson))
            {
                if (appliedSlotId != 0)
                {
                    ThorVGResult deleted = ThorVGNative.AnimationDeleteSlot(animation, appliedSlotId);
                    if (deleted != ThorVGResult.Success)
                    {
                        ThorVGNative.AnimationApplySlot(animation, appliedSlotId);
                        failure = $"ThorVG binding-slot cleanup failed with {deleted} ({(int)deleted}).";
                        return false;
                    }
                    appliedSlotId = 0;
                }
                displayedFrame = -1f;
                failure = string.Empty;
                return true;
            }

            byte[] slotUtf8 = Encoding.UTF8.GetBytes(slotJson + "\0");
            uint generated;
            fixed (byte* slotData = slotUtf8)
                generated = ThorVGNative.AnimationGenerateSlot(animation, slotData);
            if (generated == 0)
            {
                if (appliedSlotId != 0)
                    ThorVGNative.AnimationApplySlot(animation, appliedSlotId);
                failure = "ThorVG rejected the generated typed binding slot data.";
                return false;
            }

            ThorVGResult applied = ThorVGNative.AnimationApplySlot(animation, generated);
            if (applied != ThorVGResult.Success)
            {
                ThorVGResult reset = ThorVGNative.AnimationApplySlot(animation, 0);
                if (reset == ThorVGResult.Success &&
                    ThorVGNative.AnimationDeleteSlot(animation, generated) == ThorVGResult.Success)
                {
                    retainedSlotId = 0;
                }
                else
                {
                    retainedSlotId = generated;
                }
                if (appliedSlotId != 0)
                    ThorVGNative.AnimationApplySlot(animation, appliedSlotId);
                failure = $"ThorVG binding application failed with {applied} ({(int)applied}).";
                return false;
            }

            retainedSlotId = appliedSlotId;
            appliedSlotId = generated;
            displayedFrame = -1f;
            failure = string.Empty;
            return true;
        }

        public void Evaluate(float timeSeconds)
        {
            if (animation == IntPtr.Zero || canvas == IntPtr.Zero || texture == null ||
                evaluationFailed)
            {
                return;
            }

            CompletePendingEvaluation();
            if (evaluationFailed)
                return;

            var normalized = durationSeconds > 0f ? Mathf.Clamp01(timeSeconds / durationSeconds) : 0f;
            var frame = Mathf.Min(normalized * totalFrames, Mathf.Max(0f, totalFrames - 0.001f));
            if (Mathf.Abs(frame - displayedFrame) < 0.001f)
                return;

            try
            {
                bool targetChanged;
                NativeArray<uint> targetPixels;
                using (TargetMarker.Auto())
                    targetChanged = BindTextureTarget(out targetPixels);
                byte clear = hasRenderedFrame && !targetChanged ? (byte)0 : (byte)1;

                if (deferEvaluation && evaluationResults.IsCreated)
                {
                    pendingFrame = frame;
                    pendingEvaluation = new NativeEvaluationJob
                    {
                        Animation = animation,
                        Canvas = canvas,
                        Frame = frame,
                        Clear = clear,
                        Results = evaluationResults,
                        TargetPixels = targetPixels
                    }.Schedule();
                    evaluationPending = true;
                    JobHandle.ScheduleBatchedJobs();
                    return;
                }

                using (EvaluateMarker.Auto())
                {
                    ThorVGResult frameResult;
                    using (SetFrameMarker.Auto())
                        frameResult = ThorVGNative.AnimationSetFrame(animation, frame);
                    RequireFrameSelection(frameResult);
                    using (UpdateMarker.Auto())
                        Require(ThorVGNative.CanvasUpdate(canvas), "canvas update");
                    using (DrawMarker.Auto())
                        Require(ThorVGNative.CanvasDraw(canvas, clear), "canvas draw");
                    using (SyncMarker.Auto())
                        Require(ThorVGNative.CanvasSync(canvas), "canvas synchronization");
                }
                UploadCompletedFrame(frame);
            }
            catch (Exception exception) when (
                exception is InvalidOperationException || exception is UnityException)
            {
                if (!hasRenderedFrame)
                    throw;
                ReportEvaluationFailure(exception.Message);
            }
        }

        internal void BeginDeferredEvaluation()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            deferEvaluation = true;
#endif
        }

        internal void EndDeferredEvaluation()
        {
            deferEvaluation = false;
        }

        internal void CompletePendingEvaluation()
        {
            if (!evaluationPending)
                return;

            try
            {
                using (WaitMarker.Auto())
                    pendingEvaluation.Complete();
                RequireFrameSelection((ThorVGResult)evaluationResults[0]);
                Require((ThorVGResult)evaluationResults[1], "canvas update");
                Require((ThorVGResult)evaluationResults[2], "canvas draw");
                Require((ThorVGResult)evaluationResults[3], "canvas synchronization");
                UploadCompletedFrame(pendingFrame);
            }
            catch (Exception exception) when (
                exception is InvalidOperationException || exception is UnityException)
            {
                if (!hasRenderedFrame)
                    throw;
                ReportEvaluationFailure(exception.Message);
            }
            finally
            {
                evaluationPending = false;
            }
        }

        public void Render(CommandBuffer commandBuffer)
        {
            // The attached surface submits the completed native texture.
        }

        public void Dispose()
        {
            try
            {
                if (evaluationPending)
                {
                    // Release waits for memory safety but intentionally discards this renderer's
                    // unpublished frame and result codes; cleanup must not surface a stale failure.
                    pendingEvaluation.Complete();
                    evaluationPending = false;
                }
                surface?.ClearOutput();
            }
            finally
            {
                if (canvas != IntPtr.Zero)
                {
                    ThorVGNative.CanvasSync(canvas);
                    ThorVGNative.CanvasDestroy(canvas);
                    canvas = IntPtr.Zero;
                }
                if (animation != IntPtr.Zero)
                {
                    if (appliedSlotId != 0 || retainedSlotId != 0)
                    {
                        ThorVGResult reset = ThorVGNative.AnimationApplySlot(animation, 0);
                        if (reset == ThorVGResult.Success)
                        {
                            if (retainedSlotId != 0)
                                ThorVGNative.AnimationDeleteSlot(animation, retainedSlotId);
                            if (appliedSlotId != 0)
                                ThorVGNative.AnimationDeleteSlot(animation, appliedSlotId);
                        }
                        appliedSlotId = 0;
                        retainedSlotId = 0;
                    }
                    ThorVGNative.AnimationDestroy(animation);
                    animation = IntPtr.Zero;
                }
                picture = IntPtr.Zero;
                if (engineInitialized)
                {
                    ThorVGNative.EngineTerm();
                    engineInitialized = false;
                }
                runtimeText?.Dispose();
                runtimeText = null;
                if (evaluationResults.IsCreated)
                    evaluationResults.Dispose();

                DestroyUnityObject(texture);
                texture = null;
                surface = null;
                totalFrames = 0f;
                durationSeconds = 0f;
                displayedFrame = -1f;
                textureDataPointer = IntPtr.Zero;
                deferEvaluation = false;
                evaluationPending = false;
                evaluationFailed = false;
                hasRenderedFrame = false;
                renderWidth = 0;
                renderHeight = 0;
                compositionToRenderScaleX = 0f;
                compositionToRenderScaleY = 0f;
                layerIds.Clear();
                layerNamesById.Clear();
                ambiguousLayerIds.Clear();
                preparedAsset = null;
                layerIdsIndexed = false;
                appliedSlotId = 0;
                retainedSlotId = 0;
                TextureUploadCount = 0;
                TextureUploadBytes = 0;
            }
        }

        private void IndexImportedLayerIds()
        {
            if (layerIdsIndexed)
                return;

            ReadOnlySpan<LottieLayerRouteInfo> routes = preparedAsset != null
                ? preparedAsset.LayerRoutes
                : ReadOnlySpan<LottieLayerRouteInfo>.Empty;
            for (var index = 0; index < routes.Length; index++)
            {
                string layerName = routes[index].LayerName;
                if (string.IsNullOrEmpty(layerName) || layerIds.ContainsKey(layerName))
                    continue;

                uint layerId = GenerateLayerId(layerName);
                layerIds.Add(layerName, layerId);
                if (layerNamesById.TryGetValue(layerId, out string existingName))
                {
                    if (!string.Equals(existingName, layerName, StringComparison.Ordinal))
                        ambiguousLayerIds.Add(layerId);
                }
                else
                {
                    layerNamesById.Add(layerId, layerName);
                }
            }
            layerIdsIndexed = true;
        }

        private static uint GenerateLayerId(string layerName)
        {
            byte[] layerNameUtf8 = Encoding.UTF8.GetBytes(layerName + "\0");
            fixed (byte* layerNamePointer = layerNameUtf8)
                return ThorVGNative.AccessorGenerateId(layerNamePointer);
        }

        private void UploadCompletedFrame(float frame)
        {
            using (UploadMarker.Auto())
                texture.Apply(false, false);
            TextureUploadCount++;
            TextureUploadBytes += checked((long)renderWidth * renderHeight * 4L);
            hasRenderedFrame = true;
            displayedFrame = frame;
        }

        private void ReportEvaluationFailure(string failure)
        {
            if (evaluationFailed)
                return;
            evaluationFailed = true;
            string assetName = preparedAsset != null ? preparedAsset.name : "<unknown>";
            Debug.LogError(
                $"Lottie native rendering stopped for '{assetName}' after a ThorVG frame failed. " +
                $"The last completed frame remains displayed. {failure}",
                preparedAsset);
        }

        private bool BindTextureTarget()
        {
            return BindTextureTarget(out _);
        }

        private bool BindTextureTarget(out NativeArray<uint> texturePixels)
        {
            texturePixels = texture.GetRawTextureData<uint>();
            int expectedLength = checked(renderWidth * renderHeight);
            if (texturePixels.Length != expectedLength)
            {
                throw new InvalidOperationException(
                    $"Unity exposed {texturePixels.Length} pixels for the {renderWidth}x{renderHeight} ThorVG texture; " +
                    $"expected {expectedLength}.");
            }

            var currentPointer = (IntPtr)NativeArrayUnsafeUtility.GetUnsafePtr(texturePixels);
            if (currentPointer == IntPtr.Zero)
                throw new InvalidOperationException("Unity did not expose writable storage for the ThorVG texture.");
            if (currentPointer == textureDataPointer)
                return false;

            Require(
                ThorVGNative.SoftwareCanvasSetTarget(
                    canvas,
                    (uint*)currentPointer,
                    (uint)renderWidth,
                    (uint)renderWidth,
                    (uint)renderHeight,
                    Abgr8888Straight),
                "software target setup");
            textureDataPointer = currentPointer;
            return true;
        }

        private static bool ContainsInclusive(ThorVGPoint* bounds, Vector2 point)
        {
            double axisXx = bounds[1].X - bounds[0].X;
            double axisXy = bounds[1].Y - bounds[0].Y;
            double axisYx = bounds[3].X - bounds[0].X;
            double axisYy = bounds[3].Y - bounds[0].Y;
            double determinant = axisXx * axisYy - axisXy * axisYx;
            if (determinant == 0d)
                return false;

            double relativeX = point.x - bounds[0].X;
            double relativeY = point.y - bounds[0].Y;
            double alongX = (relativeX * axisYy - relativeY * axisYx) / determinant;
            double alongY = (axisXx * relativeY - axisXy * relativeX) / determinant;
            const double normalizedEdgeTolerance = 0.000001d;
            return alongX >= -normalizedEdgeTolerance &&
                   alongX <= 1d + normalizedEdgeTolerance &&
                   alongY >= -normalizedEdgeTolerance &&
                   alongY <= 1d + normalizedEdgeTolerance;
        }

        private static void Require(ThorVGResult result, string operation)
        {
            if (result != ThorVGResult.Success)
                throw new InvalidOperationException($"ThorVG {operation} failed with {result} ({(int)result}).");
        }

        private static void RequireFrameSelection(ThorVGResult result)
        {
            if (result != ThorVGResult.Success && result != ThorVGResult.InsufficientCondition)
                Require(result, "frame selection");
        }

        private struct NativeEvaluationJob : IJob
        {
            [NativeDisableUnsafePtrRestriction]
            internal IntPtr Animation;
            [NativeDisableUnsafePtrRestriction]
            internal IntPtr Canvas;
            internal float Frame;
            internal byte Clear;
            internal NativeArray<int> Results;
            // ThorVG writes through the target pointer stored by the canvas. Carrying the view
            // makes that write ownership visible to Unity's job safety/lifetime tracking.
            [WriteOnly]
            internal NativeArray<uint> TargetPixels;

            public void Execute()
            {
                using (EvaluateMarker.Auto())
                {
                    ThorVGResult frameResult;
                    using (SetFrameMarker.Auto())
                        frameResult = ThorVGNative.AnimationSetFrame(Animation, Frame);
                    Results[0] = (int)frameResult;
                    if (frameResult != ThorVGResult.Success &&
                        frameResult != ThorVGResult.InsufficientCondition)
                    {
                        SetSkippedResults(1);
                        return;
                    }

                    ThorVGResult updateResult;
                    using (UpdateMarker.Auto())
                        updateResult = ThorVGNative.CanvasUpdate(Canvas);
                    Results[1] = (int)updateResult;
                    if (updateResult != ThorVGResult.Success)
                    {
                        SetSkippedResults(2);
                        return;
                    }

                    ThorVGResult drawResult;
                    using (DrawMarker.Auto())
                        drawResult = ThorVGNative.CanvasDraw(Canvas, Clear);
                    Results[2] = (int)drawResult;
                    if (drawResult != ThorVGResult.Success)
                    {
                        SetSkippedResults(3);
                        return;
                    }

                    ThorVGResult syncResult;
                    using (SyncMarker.Auto())
                        syncResult = ThorVGNative.CanvasSync(Canvas);
                    Results[3] = (int)syncResult;
                }
            }

            private void SetSkippedResults(int startIndex)
            {
                for (int index = startIndex; index < Results.Length; index++)
                    Results[index] = (int)ThorVGResult.Unknown;
            }
        }

        private static void DestroyUnityObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }
    }
}
