using System;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed unsafe class ThorVGBackend : ILottieRenderBackend
    {
        private const float PixelsPerUnit = 100f;
        private const int DefaultEngineOption = 1;
        private const int Abgr8888Straight = 2;
        private const int MaxRenderPixels = 4 * 1024 * 1024;

        private static readonly int MainTextureId = Shader.PropertyToID("_MainTex");
        private static readonly int UseTextureId = Shader.PropertyToID("_UseTexture");

        private readonly MaterialPropertyBlock materialProperties = new MaterialPropertyBlock();

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private NativeArray<uint> pixels;
        private Texture2D texture;
        private Mesh quad;
        private IntPtr canvas;
        private IntPtr animation;
        private bool engineInitialized;
        private float totalFrames;
        private float durationSeconds;
        private float displayedFrame = -1f;
        // ThorVG deletion resets shared targets, so delete only at defaults and retain at most
        // the current slot plus one non-current slot owned for rollback or deferred cleanup.
        private uint appliedSlotId;
        private uint retainedSlotId;
        private LottieRuntimeText runtimeText;

        internal Texture2D OutputTexture => texture;

        public bool Supports(LottieAsset candidate, RenderPath path)
        {
            return path == RenderPath.Native &&
                   candidate != null &&
                   candidate.IsValid &&
                   ThorVGNative.IsSupportedPlatform;
        }

        internal bool TryPrepare(LottieRenderer renderer, LottieAsset candidate, out string failure)
        {
            var prepared = false;
            try
            {
                Prepare(renderer, candidate);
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
            finally
            {
                if (!prepared)
                    Dispose();
            }

            return false;
        }

        public void Prepare(LottieRenderer renderer, LottieAsset candidate)
        {
            if (!Supports(candidate, RenderPath.Native))
                throw new InvalidOperationException("ThorVG is not available for the current platform or asset.");

            Dispose();
            LottieTextPlan textPlan = candidate.GetTextPlan(renderer.ActiveThemeId);
            if ((candidate.NativeFeatures & LottieFeature.Text) != LottieFeature.None &&
                (textPlan == null || textPlan.NativePreparationUnavailable))
            {
                throw new InvalidOperationException(
                    "native text preprocessing was unavailable when this asset variant was " +
                    "imported. Reimport it in an editor where the BabyCheese native text ABI " +
                    "is packaged; until then only the managed mesh-able subset can render");
            }
            meshFilter = renderer.MeshFilter;
            meshRenderer = renderer.MeshRenderer;
            var renderMaterial = meshRenderer.sharedMaterial;
            if (renderMaterial == null ||
                !renderMaterial.HasProperty(MainTextureId) ||
                !renderMaterial.HasProperty(UseTextureId))
            {
                throw new InvalidOperationException(
                    "the assigned material does not expose the _MainTex and _UseTexture properties required by the native texture path");
            }

            const uint workerThreads = 0;
            Require(ThorVGNative.EngineInit(workerThreads), "engine initialization");
            engineInitialized = true;

            var maximumTextureSize = Mathf.Max(1, SystemInfo.maxTextureSize);
            var pixelBudgetScale = Mathf.Sqrt(MaxRenderPixels / (float)((double)candidate.Width * candidate.Height));
            var renderScale = Mathf.Min(
                1f,
                maximumTextureSize / (float)candidate.Width,
                maximumTextureSize / (float)candidate.Height,
                pixelBudgetScale);
            var renderWidth = Mathf.Max(1, Mathf.FloorToInt(candidate.Width * renderScale));
            var renderHeight = Mathf.Max(1, Mathf.FloorToInt(candidate.Height * renderScale));
            var pixelCount = (long)renderWidth * renderHeight;
            if (pixelCount > int.MaxValue)
                throw new InvalidOperationException("ThorVG render target dimensions exceed Unity's native-array limit.");
            if (renderWidth != candidate.Width || renderHeight != candidate.Height)
            {
                Debug.LogWarning(
                    $"Lottie asset '{candidate.name}' native render target was downscaled from " +
                    $"{candidate.Width}x{candidate.Height} to {renderWidth}x{renderHeight} " +
                    $"to stay within the {MaxRenderPixels:N0}-pixel safety budget and this device's texture limit.",
                    renderer);
            }

            pixels = new NativeArray<uint>((int)pixelCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            canvas = ThorVGNative.SoftwareCanvasCreate(DefaultEngineOption);
            if (canvas == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG could not create a software canvas.");

            Require(
                ThorVGNative.SoftwareCanvasSetTarget(
                    canvas,
                    (uint*)NativeArrayUnsafeUtility.GetUnsafePtr(pixels),
                    (uint)renderWidth,
                    (uint)renderWidth,
                    (uint)renderHeight,
                    Abgr8888Straight),
                "software target setup");

            animation = ThorVGNative.AnimationCreate();
            if (animation == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG could not create an animation controller.");

            var picture = ThorVGNative.AnimationGetPicture(animation);
            if (picture == IntPtr.Zero)
                throw new InvalidOperationException("ThorVG did not provide the animation picture.");

            byte* mimeType = stackalloc byte[]
            {
                (byte)'l', (byte)'o', (byte)'t', (byte)'t', (byte)'i', (byte)'e',
                (byte)'+', (byte)'j', (byte)'s', (byte)'o', (byte)'n', 0
            };
            ReadOnlySpan<byte> sourceJson = candidate.GetSourceJsonUtf8(renderer.ActiveThemeId);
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
                        renderer.BuildRuntimeTextOverrides(textPlan),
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

            texture = new Texture2D(renderWidth, renderHeight, TextureFormat.RGBA32, false, false)
            {
                name = $"{candidate.name} (ThorVG)",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            quad = CreateQuad(candidate);
            meshFilter.sharedMesh = quad;

            meshRenderer.GetPropertyBlock(materialProperties);
            materialProperties.SetTexture(MainTextureId, texture);
            materialProperties.SetFloat(UseTextureId, 1f);
            meshRenderer.SetPropertyBlock(materialProperties);

            displayedFrame = -1f;
            if (!TryApplyBindings(renderer, out string bindingFailure))
                throw new InvalidOperationException(bindingFailure);
            Evaluate(0f);
        }

        internal bool TryValidateRuntimeTextState(
            LottieRenderer renderer,
            out string failure)
        {
            if (runtimeText == null)
            {
                failure = "The active ThorVG animation has no dynamic-text template.";
                return false;
            }
            LottieTextPlan textPlan = renderer.Asset.GetTextPlan(renderer.ActiveThemeId);
            return runtimeText.TryBuild(
                renderer.Asset.GetSourceJsonUtf8(renderer.ActiveThemeId),
                renderer.BuildRuntimeTextOverrides(textPlan),
                out _,
                out failure);
        }

        internal bool TryApplyBindings(LottieRenderer renderer, out string failure)
        {
            if (animation == IntPtr.Zero)
            {
                failure = "ThorVG cannot apply bindings before an animation is prepared.";
                return false;
            }

            string slotJson = renderer.BuildNativeBindingSlotJson();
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
            if (animation == IntPtr.Zero || canvas == IntPtr.Zero || !pixels.IsCreated || texture == null)
                return;

            var normalized = durationSeconds > 0f ? Mathf.Clamp01(timeSeconds / durationSeconds) : 0f;
            var frame = Mathf.Min(normalized * totalFrames, Mathf.Max(0f, totalFrames - 0.001f));
            if (Mathf.Abs(frame - displayedFrame) < 0.001f)
                return;

            var frameResult = ThorVGNative.AnimationSetFrame(animation, frame);
            if (frameResult != ThorVGResult.Success && frameResult != ThorVGResult.InsufficientCondition)
                Require(frameResult, "frame selection");
            Require(ThorVGNative.CanvasUpdate(canvas), "canvas update");
            Require(ThorVGNative.CanvasDraw(canvas, 1), "canvas draw");
            Require(ThorVGNative.CanvasSync(canvas), "canvas synchronization");

            texture.LoadRawTextureData(pixels);
            texture.Apply(false, false);
            displayedFrame = frame;
        }

        public void Render(CommandBuffer commandBuffer)
        {
            // MeshRenderer submits the textured quad through URP.
        }

        public void Dispose()
        {
            if (meshRenderer != null)
            {
                meshRenderer.GetPropertyBlock(materialProperties);
                materialProperties.SetTexture(MainTextureId, Texture2D.whiteTexture);
                materialProperties.SetFloat(UseTextureId, 0f);
                meshRenderer.SetPropertyBlock(materialProperties);
            }
            if (meshFilter != null && meshFilter.sharedMesh == quad)
                meshFilter.sharedMesh = null;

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
            if (pixels.IsCreated)
                pixels.Dispose();
            if (engineInitialized)
            {
                ThorVGNative.EngineTerm();
                engineInitialized = false;
            }
            runtimeText?.Dispose();
            runtimeText = null;

            DestroyUnityObject(quad);
            DestroyUnityObject(texture);
            quad = null;
            texture = null;
            meshFilter = null;
            meshRenderer = null;
            totalFrames = 0f;
            durationSeconds = 0f;
            displayedFrame = -1f;
            appliedSlotId = 0;
            retainedSlotId = 0;
        }

        private static Mesh CreateQuad(LottieAsset asset)
        {
            var halfWidth = asset.Width / (PixelsPerUnit * 2f);
            var halfHeight = asset.Height / (PixelsPerUnit * 2f);
            var mesh = new Mesh
            {
                name = $"{asset.name} (ThorVG Quad)",
                hideFlags = HideFlags.DontSave,
                vertices = new[]
                {
                    new Vector3(-halfWidth, -halfHeight),
                    new Vector3(halfWidth, -halfHeight),
                    new Vector3(halfWidth, halfHeight),
                    new Vector3(-halfWidth, halfHeight)
                },
                uv = new[]
                {
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 0f),
                    new Vector2(0f, 0f)
                },
                colors32 = new[]
                {
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Require(ThorVGResult result, string operation)
        {
            if (result != ThorVGResult.Success)
                throw new InvalidOperationException($"ThorVG {operation} failed with {result} ({(int)result}).");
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
