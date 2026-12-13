#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieVisualParityTests
    {
        private const string RenderDrivenPath = "Assets/__BabyCheeseRenderDrivenVisual.json";
        private const string LinearGradientPath = "Assets/__BabyCheeseLinearGradientVisual.json";
        private const string RadialGradientPath = "Assets/__BabyCheeseRadialGradientVisual.json";
        private const string DefaultScaleGoldenPath =
            "Assets/__BabyCheeseDefaultScaleGolden.lottie";
        private const string AirbnbFixtureRoot =
            "Packages/com.babycheese.lottie/Tests/Fixtures/AirbnbSnapshots";
        private const int TestLayer = 30;

        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
            AssetDatabase.DeleteAsset(DefaultScaleGoldenPath);
        }

        [UnityTest]
        public IEnumerator GoldenManagedFramesMatchThorVGReferenceEnvelope()
        {
            string goldenPath = GoldenTestAsset.FindOrCreatePath();
            if (!GoldenTestAsset.IsRepositoryFixture(goldenPath))
            {
                Assert.Ignore(
                    $"Repository regression requires '{GoldenTestAsset.RepositoryFixturePath}', " +
                    $"but deterministic discovery selected '{goldenPath}'.");
            }
            AssetDatabase.DeleteAsset(DefaultScaleGoldenPath);
            File.Copy(goldenPath, DefaultScaleGoldenPath, true);
            AssetDatabase.ImportAsset(
                DefaultScaleGoldenPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(DefaultScaleGoldenPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.NativeRenderScale, Is.EqualTo(1f));

            var renderObject = new GameObject("Lottie Visual Parity Subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.BackendPreference = LottieBackendPreference.Managed;

            var cameraObject = new GameObject("Lottie Visual Parity Camera");
            cameraObject.layer = TestLayer;
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TestLayer;
            camera.orthographic = true;
            camera.orthographicSize = asset.Height / 200f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.enabled = false;

            var target = new RenderTexture(
                asset.Width,
                asset.Height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = "Lottie Visual Parity Target",
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            camera.targetTexture = target;
            renderObject.SetActive(true);
            yield return null;

            try
            {
                float[] normalizedTimes = { 0f, 0.33333334f, 0.6666667f };
                for (var index = 0; index < normalizedTimes.Length; index++)
                {
                    float time = normalizedTimes[index] * asset.DurationSeconds;

                    renderer.BackendPreference = LottieBackendPreference.Managed;
                    renderer.SeekSeconds(time);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
                    Color32[] managed = Capture(camera, target);

                    renderer.BackendPreference = LottieBackendPreference.Native;
                    renderer.SeekSeconds(time);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                    Assert.That(renderer.OutputTexture, Is.Not.Null);
                    Color32[] reference = Capture(camera, target);

                    VisualMetrics metrics = Compare(managed, reference);
                    Debug.Log(
                        $"Lottie visual parity frame {normalizedTimes[index]:0.###}: " +
                        $"alpha IoU {metrics.AlphaIntersectionOverUnion:0.0000}, " +
                        $"alpha MAE {metrics.AlphaMeanAbsoluteError:0.0000}, " +
                        $"premultiplied RGB MAE {metrics.PremultipliedRgbMeanAbsoluteError:0.0000}.");
                    Assert.That(
                        metrics.ReferenceVisiblePixels,
                        Is.GreaterThan(0),
                        "ThorVG reference frame was blank.");
                    Assert.That(
                        metrics.ManagedVisiblePixels,
                        Is.GreaterThan(0),
                        "Managed reference frame was blank.");
                    Assert.That(
                        metrics.AlphaIntersectionOverUnion,
                        Is.GreaterThan(0.9f),
                        "Managed and ThorVG silhouettes diverged beyond the accepted rasterization envelope.");
                    Assert.That(
                        metrics.AlphaMeanAbsoluteError,
                        Is.LessThan(0.02f),
                        "Managed and ThorVG alpha coverage diverged beyond the accepted rasterization envelope.");
                    Assert.That(
                        metrics.PremultipliedRgbMeanAbsoluteError,
                        Is.LessThan(0.05f),
                        "Managed and ThorVG color output diverged beyond the accepted rasterization envelope.");
                }
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
                AssetDatabase.DeleteAsset(DefaultScaleGoldenPath);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator ManagedLpirDrivesSubframeTransformOpacityAndBoundColorPixelsWithZeroGc()
        {
            File.WriteAllBytes(RenderDrivenPath, Encoding.UTF8.GetBytes(RenderDrivenJson()));
            AssetDatabase.ImportAsset(
                RenderDrivenPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(RenderDrivenPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));

            var renderObject = new GameObject("Lottie Render-driven Visual Subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;

            var cameraObject = new GameObject("Lottie Render-driven Visual Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TestLayer;
            camera.orthographic = true;
            camera.orthographicSize = asset.Height / 200f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.enabled = false;

            var target = new RenderTexture(
                64,
                64,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = "Lottie Render-driven Visual Target",
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            camera.targetTexture = target;
            renderObject.SetActive(true);
            yield return null;

            try
            {
                renderer.SeekFrame(10f);
                Color32[] baseline = Capture(camera, target);
                PixelSummary baselineSummary = Summarize(baseline, target.width);
                Assert.That(baselineSummary.VisiblePixels, Is.GreaterThan(0));
                Assert.That(baselineSummary.Strongest.r, Is.GreaterThan(240));
                Assert.That(baselineSummary.Strongest.b, Is.LessThan(10));

                renderer.SeekFrame(10.5f);
                Assert.That(renderer.TrySetBinding(asset.Bindings[0].Id, Color.blue), Is.True);
                Color32[] driven = Capture(camera, target);
                PixelSummary drivenSummary = Summarize(driven, target.width);
                Assert.That(drivenSummary.VisiblePixels, Is.GreaterThan(0));
                Assert.That(
                    drivenSummary.CenterX,
                    Is.GreaterThan(baselineSummary.CenterX + 7f),
                    "The exact subframe LPIR position did not move rendered pixels.");
                Assert.That(drivenSummary.Strongest.r, Is.LessThan(10));
                Assert.That(drivenSummary.Strongest.b, Is.InRange(180, 200));
                Assert.That(
                    drivenSummary.Strongest.a,
                    Is.InRange(185, 195),
                    "The exact subframe LPIR opacity did not fade rendered pixels.");

                renderer.SeekFrame(10.25f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 64; iteration++)
                    renderer.SeekFrame(10f + (iteration & 1) * 0.75f);
                LottieGcAccounting.AssertZeroAllocations(
                    GC.GetAllocatedBytesForCurrentThread() - before,
                    "The graphics-enabled LPIR-driven steady-state path allocated managed memory.");
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
                AssetDatabase.DeleteAsset(RenderDrivenPath);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator ManagedGradientFragmentsMatchCpuAndNativeForHardLinearAndFocalRadialCases()
        {
            string[] paths = { LinearGradientPath, RadialGradientPath };
            for (var testIndex = 0; testIndex < paths.Length; testIndex++)
            {
                string path = paths[testIndex];
                File.WriteAllBytes(
                    path,
                    Encoding.UTF8.GetBytes(GradientJson(testIndex == 1)));
                AssetDatabase.ImportAsset(
                    path,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

                var renderObject = new GameObject("Lottie Gradient Visual Subject");
                renderObject.SetActive(false);
                renderObject.layer = TestLayer;
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.Asset = asset;
                renderer.BackendPreference = LottieBackendPreference.Managed;

                var cameraObject = new GameObject("Lottie Gradient Visual Camera");
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << TestLayer;
                camera.orthographic = true;
                camera.orthographicSize = 0.32f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 20f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.enabled = false;

                var target = new RenderTexture(
                    64,
                    64,
                    24,
                    RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Linear)
                {
                    name = "Lottie Gradient Visual Target",
                    antiAliasing = 1,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                target.Create();
                camera.targetTexture = target;
                renderObject.SetActive(true);
                yield return null;

                try
                {
                    renderer.BackendPreference = LottieBackendPreference.Managed;
                    renderer.SeekFrame(0f);
                    Color32[] managed = Capture(camera, target);
                    Assert.That(
                        renderer.MeshRenderer.sharedMaterial.GetTexture("_LottieGradientAtlas"),
                        Is.Not.Null);

                    renderer.BackendPreference = LottieBackendPreference.Native;
                    renderer.SeekFrame(0f);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                    Color32[] native = Capture(camera, target);

                    // The front solid bar proves that non-primary managed vertex colors and
                    // sRGB native texture samples follow the same active-project color space.
                    Color32 solidExpected = PremultipliedPixel(
                        new Color32(128, 96, 64, 255),
                        1f);
                    AssertPixelNear(managed[57 * 64 + 15], solidExpected, 3, "managed solid midtone");
                    AssertPixelNear(native[57 * 64 + 15], solidExpected, 5, "native solid midtone");

                    if (testIndex == 0)
                    {
                        AssertLinearGradientPixels(managed, native);
                    }
                    else
                    {
                        AssertRadialGradientPixels(managed, native);
                    }
                }
                finally
                {
                    camera.targetTexture = null;
                    target.Release();
                    Object.Destroy(target);
                    Object.Destroy(cameraObject);
                    Object.Destroy(renderObject);
                    AssetDatabase.DeleteAsset(path);
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator OfficialParitySnapshotsMatchPinnedThorVGSemanticEnvelopes()
        {
            // Text.json is byte-pinned and routed in EditMode; its native rendering is exercised by
            // the importer/text tests because a valid runtime asset must carry the baked text plan.
            var fixtures = new (string Name, LottieFeature Feature)[]
            {
                ("Masks.json", LottieFeature.Masks),
                ("TrackMattes.json", LottieFeature.TrackMattes),
                ("LayerBlend_1.json", LottieFeature.BlendModes),
                ("LayerBlend_2.json", LottieFeature.BlendModes),
                ("Repeater.json", LottieFeature.Repeaters),
                ("StaticShadow.json", LottieFeature.Effects),
                ("FillBlur.json", LottieFeature.Effects)
            };

            byte[] validationBakedIr = CreateEmptyValidationBakedIr();
            ulong multiplyBlendHash = 0;

            for (var fixtureIndex = 0; fixtureIndex < fixtures.Length; fixtureIndex++)
            {
                (string fixtureName, LottieFeature feature) = fixtures[fixtureIndex];
                byte[] source = File.ReadAllBytes(Path.Combine(AirbnbFixtureRoot, fixtureName));
                SnapshotMetadata metadata = JsonUtility.FromJson<SnapshotMetadata>(
                    Encoding.UTF8.GetString(source));
                Assert.That(metadata, Is.Not.Null, fixtureName);
                Assert.That(metadata.w, Is.GreaterThan(0), fixtureName);
                Assert.That(metadata.h, Is.GreaterThan(0), fixtureName);
                Assert.That(metadata.fr, Is.GreaterThan(0f), fixtureName);
                Assert.That(metadata.op, Is.GreaterThan(metadata.ip), fixtureName);

                var asset = ScriptableObject.CreateInstance<LottieAsset>();
                asset.name = fixtureName;
                asset.SetImportedData(
                    fixtureName,
                    fixtureName,
                    metadata.v,
                    metadata.w,
                    metadata.h,
                    metadata.fr,
                    metadata.ip,
                    metadata.op,
                    RenderPath.Native,
                    feature,
                    "official Airbnb snapshot",
                    string.Empty,
                    validationBakedIr,
                    source,
                    Array.Empty<LottieMarker>());
                Assert.That(asset.IsValid, Is.True, fixtureName);

                var renderObject = new GameObject($"Native snapshot {fixtureName}");
                renderObject.SetActive(false);
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                renderObject.SetActive(true);
                yield return null;

                try
                {
                    renderer.SeekFrame(metadata.ip);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native), fixtureName);
                    var texture = renderer.OutputTexture as Texture2D;
                    Assert.That(texture, Is.Not.Null, fixtureName);
                    Assert.That(texture.width, Is.EqualTo(metadata.w), fixtureName);
                    Assert.That(texture.height, Is.EqualTo(metadata.h), fixtureName);

                    SnapshotSemantics initial = SummarizeSnapshot(
                        texture.GetRawTextureData<Color32>());
                    float middleFrame = Mathf.Lerp(metadata.ip, metadata.op, 0.5f);
                    renderer.SeekFrame(middleFrame);
                    SnapshotSemantics middle = SummarizeSnapshot(
                        texture.GetRawTextureData<Color32>());
                    AssertSnapshotSemantics(
                        fixtureName,
                        texture.width * texture.height,
                        initial,
                        middle);
                    if (fixtureName == "LayerBlend_1.json")
                    {
                        multiplyBlendHash = initial.QuantizedHash;
                    }
                    else if (fixtureName == "LayerBlend_2.json")
                    {
                        Assert.That(
                            initial.QuantizedHash,
                            Is.Not.EqualTo(multiplyBlendHash),
                            "Multiply and screen blend fixtures produced the same semantic pixels.");
                    }

                    Debug.Log(
                        $"Lottie official native fixture {fixtureName}: " +
                        $"coverage {initial.VisibleFraction(texture.width * texture.height):0.0000} -> " +
                        $"{middle.VisibleFraction(texture.width * texture.height):0.0000}, " +
                        $"partial alpha {initial.PartialAlphaPixels} -> {middle.PartialAlphaPixels}, " +
                        $"semantic hash {initial.QuantizedHash:x16} -> {middle.QuantizedHash:x16}.");
                }
                finally
                {
                    Object.Destroy(renderObject);
                    Object.Destroy(asset);
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ScaledNativeMasksAndEffectsRetainCoverageAndPartialAlphaSemantics()
        {
            var fixtures = new (string Name, LottieFeature Feature)[]
            {
                ("Masks.json", LottieFeature.Masks),
                ("StaticShadow.json", LottieFeature.Effects),
                ("FillBlur.json", LottieFeature.Effects)
            };
            byte[] validationBakedIr = CreateEmptyValidationBakedIr();

            for (var fixtureIndex = 0; fixtureIndex < fixtures.Length; fixtureIndex++)
            {
                (string fixtureName, LottieFeature feature) = fixtures[fixtureIndex];
                byte[] source = File.ReadAllBytes(Path.Combine(AirbnbFixtureRoot, fixtureName));
                SnapshotMetadata metadata = JsonUtility.FromJson<SnapshotMetadata>(
                    Encoding.UTF8.GetString(source));
                Assert.That(metadata, Is.Not.Null, fixtureName);

                var asset = ScriptableObject.CreateInstance<LottieAsset>();
                asset.name = $"{fixtureName} half scale";
                asset.SetImportedData(
                    fixtureName,
                    fixtureName,
                    metadata.v,
                    metadata.w,
                    metadata.h,
                    metadata.fr,
                    metadata.ip,
                    metadata.op,
                    RenderPath.Native,
                    feature,
                    "official Airbnb half-scale snapshot",
                    string.Empty,
                    validationBakedIr,
                    source,
                    Array.Empty<LottieMarker>(),
                    Array.Empty<LottieLayerRouteInfo>(),
                    string.Empty,
                    Array.Empty<LottieTheme>(),
                    Array.Empty<LottieBinding>(),
                    Array.Empty<byte>(),
                    LottieTextPlan.Empty(),
                    0.5f);
                Assert.That(asset.IsValid, Is.True, fixtureName);
                Assert.That(asset.NativeRenderScale, Is.EqualTo(0.5f), fixtureName);
                Assert.That(
                    asset.RequestedNativeTextureSize,
                    Is.EqualTo(new Vector2Int(
                        Mathf.Max(1, Mathf.FloorToInt(metadata.w * 0.5f)),
                        Mathf.Max(1, Mathf.FloorToInt(metadata.h * 0.5f)))),
                    fixtureName);

                var renderObject = new GameObject($"Scaled native snapshot {fixtureName}");
                renderObject.SetActive(false);
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                renderObject.SetActive(true);
                yield return null;

                try
                {
                    renderer.SeekFrame(metadata.ip);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native), fixtureName);
                    var texture = renderer.OutputTexture as Texture2D;
                    Assert.That(texture, Is.Not.Null, fixtureName);
                    Assert.That(
                        new Vector2Int(texture.width, texture.height),
                        Is.EqualTo(asset.RequestedNativeTextureSize),
                        fixtureName);

                    SnapshotSemantics initial = SummarizeSnapshot(
                        texture.GetRawTextureData<Color32>());
                    renderer.SeekFrame(Mathf.Lerp(metadata.ip, metadata.op, 0.5f));
                    SnapshotSemantics middle = SummarizeSnapshot(
                        texture.GetRawTextureData<Color32>());
                    int pixelCount = texture.width * texture.height;
                    AssertSnapshotSemantics(fixtureName, pixelCount, initial, middle);
                    Assert.That(
                        initial.PartialAlphaPixels + middle.PartialAlphaPixels,
                        Is.GreaterThan(0),
                        $"{fixtureName} lost all fractional coverage at half render scale.");

                    Debug.Log(
                        $"Lottie scaled native fixture {fixtureName}: " +
                        $"{metadata.w}x{metadata.h} -> {texture.width}x{texture.height}, " +
                        $"coverage {initial.VisibleFraction(pixelCount):0.0000} -> " +
                        $"{middle.VisibleFraction(pixelCount):0.0000}, " +
                        $"partial alpha {initial.PartialAlphaPixels} -> {middle.PartialAlphaPixels}.");
                }
                finally
                {
                    Object.Destroy(renderObject);
                    Object.Destroy(asset);
                }
                yield return null;
            }
        }

        private static byte[] CreateEmptyValidationBakedIr()
        {
            int frameTableEnd = LottieBakedIr.HeaderSize + LottieBakedIr.FrameRecordStride;
            var bytes = new byte[frameTableEnd];
            WriteUInt32(bytes, 0, LottieBakedIr.Magic);
            WriteUInt32(bytes, 4, LottieBakedIr.CurrentVersion);
            WriteUInt32(bytes, 8, LottieBakedIr.HeaderSize);
            WriteUInt32(bytes, 12, 1);
            WriteUInt32(bytes, 24, LottieBakedIr.HeaderSize);
            WriteUInt32(bytes, 28, frameTableEnd);
            WriteUInt32(bytes, 32, frameTableEnd);
            WriteUInt32(bytes, 52, LottieBakedIr.PackedVertexStride);
            WriteUInt32(bytes, 56, LottieBakedIr.FrameRecordStride);
            WriteUInt32(bytes, 60, frameTableEnd);
            WriteUInt32(bytes, 64, frameTableEnd);
            WriteUInt32(bytes, 76, frameTableEnd);
            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out _, out string error),
                Is.True,
                error);
            return bytes;
        }

        private static SnapshotSemantics SummarizeSnapshot(NativeArray<Color32> pixels)
        {
            long visible = 0;
            long partialAlpha = 0;
            long warm = 0;
            long cool = 0;
            ulong hash = 1469598103934665603ul;
            for (var pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
            {
                Color32 pixel = pixels[pixelIndex];
                uint quantized = (uint)(pixel.r >> 3) |
                                 (uint)(pixel.g >> 3) << 5 |
                                 (uint)(pixel.b >> 3) << 10 |
                                 (uint)(pixel.a >> 3) << 15;
                hash ^= quantized;
                hash *= 1099511628211ul;
                if (pixel.a < 8)
                    continue;

                visible++;
                if (pixel.a < 248)
                    partialAlpha++;
                if (pixel.r > pixel.b + 32)
                    warm++;
                if (pixel.b > pixel.r + 32 ||
                    (pixel.g > pixel.r + 32 && pixel.b > pixel.r + 32))
                {
                    cool++;
                }
            }
            return new SnapshotSemantics(visible, partialAlpha, warm, cool, hash);
        }

        private static void AssertSnapshotSemantics(
            string fixtureName,
            int pixelCount,
            SnapshotSemantics initial,
            SnapshotSemantics middle)
        {
            float firstCoverage = initial.VisibleFraction(pixelCount);
            float middleCoverage = middle.VisibleFraction(pixelCount);
            // These normalized envelopes were derived from the pinned ThorVG 1.0.7 host build at
            // frames 0 and 50%; they intentionally allow edge-rasterization differences by size/CPU.
            switch (fixtureName)
            {
                case "Masks.json":
                    Assert.That(firstCoverage, Is.InRange(0.12f, 0.25f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.12f, 0.25f), fixtureName);
                    Assert.That(initial.WarmPixels, Is.GreaterThan(pixelCount / 10), fixtureName);
                    Assert.That(middle.QuantizedHash, Is.Not.EqualTo(initial.QuantizedHash), fixtureName);
                    break;
                case "TrackMattes.json":
                    Assert.That(firstCoverage, Is.InRange(0.98f, 1f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.98f, 1f), fixtureName);
                    Assert.That(initial.CoolPixels, Is.GreaterThan(pixelCount / 100), fixtureName);
                    Assert.That(middle.QuantizedHash, Is.Not.EqualTo(initial.QuantizedHash), fixtureName);
                    break;
                case "LayerBlend_1.json":
                case "LayerBlend_2.json":
                    Assert.That(firstCoverage, Is.InRange(0.54f, 0.68f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.54f, 0.68f), fixtureName);
                    Assert.That(initial.WarmPixels, Is.GreaterThan(pixelCount / 100), fixtureName);
                    Assert.That(initial.CoolPixels, Is.GreaterThan(pixelCount / 100), fixtureName);
                    break;
                case "Repeater.json":
                    Assert.That(firstCoverage, Is.InRange(0.13f, 0.25f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.20f, 0.33f), fixtureName);
                    Assert.That(initial.WarmPixels, Is.GreaterThan(pixelCount / 100), fixtureName);
                    Assert.That(middle.QuantizedHash, Is.Not.EqualTo(initial.QuantizedHash), fixtureName);
                    break;
                case "StaticShadow.json":
                    Assert.That(firstCoverage, Is.InRange(0.34f, 0.48f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.34f, 0.48f), fixtureName);
                    Assert.That(initial.PartialAlphaPixels, Is.GreaterThan(pixelCount / 100), fixtureName);
                    Assert.That(initial.WarmPixels, Is.GreaterThan(pixelCount / 20), fixtureName);
                    break;
                case "FillBlur.json":
                    Assert.That(firstCoverage, Is.InRange(0.40f, 0.58f), fixtureName);
                    Assert.That(middleCoverage, Is.InRange(0.84f, 1f), fixtureName);
                    Assert.That(middle.PartialAlphaPixels, Is.GreaterThan(pixelCount / 10), fixtureName);
                    Assert.That(initial.WarmPixels, Is.GreaterThan(pixelCount / 10), fixtureName);
                    Assert.That(middle.QuantizedHash, Is.Not.EqualTo(initial.QuantizedHash), fixtureName);
                    break;
                default:
                    Assert.Fail($"No native semantic envelope is pinned for '{fixtureName}'.");
                    break;
            }
        }

        private static void WriteUInt32(byte[] bytes, int offset, int value)
        {
            WriteUInt32(bytes, offset, unchecked((uint)value));
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }

        private static Color32[] Capture(Camera camera, RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            var capture = new Texture2D(
                target.width,
                target.height,
                TextureFormat.RGBA32,
                false,
                true);
            try
            {
                camera.Render();
                RenderTexture.active = target;
                capture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0, false);
                capture.Apply(false, false);
                NativeArray<Color32> pixels = capture.GetRawTextureData<Color32>();
                var copy = new Color32[pixels.Length];
                pixels.CopyTo(copy);
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(capture);
            }
        }

        private static VisualMetrics Compare(Color32[] managed, Color32[] reference)
        {
            Assert.That(managed.Length, Is.EqualTo(reference.Length));
            long intersection = 0;
            long union = 0;
            long managedVisible = 0;
            long referenceVisible = 0;
            double alphaError = 0d;
            double premultipliedColorError = 0d;
            for (var index = 0; index < managed.Length; index++)
            {
                Color32 left = managed[index];
                Color32 right = reference[index];
                bool leftVisible = left.a >= 8;
                bool rightVisible = right.a >= 8;
                if (leftVisible)
                    managedVisible++;
                if (rightVisible)
                    referenceVisible++;
                if (leftVisible && rightVisible)
                    intersection++;
                if (leftVisible || rightVisible)
                    union++;

                alphaError += System.Math.Abs(left.a - right.a) / 255d;
                premultipliedColorError += PremultipliedError(left.r, left.a, right.r, right.a);
                premultipliedColorError += PremultipliedError(left.g, left.a, right.g, right.a);
                premultipliedColorError += PremultipliedError(left.b, left.a, right.b, right.a);
            }

            double count = managed.Length;
            return new VisualMetrics(
                managedVisible,
                referenceVisible,
                union > 0 ? (float)(intersection / (double)union) : 1f,
                (float)(alphaError / count),
                (float)(premultipliedColorError / (count * 3d)));
        }

        private static PixelSummary Summarize(Color32[] pixels, int width)
        {
            long visiblePixels = 0;
            double weightedX = 0d;
            double alphaWeight = 0d;
            var strongest = default(Color32);
            for (var index = 0; index < pixels.Length; index++)
            {
                Color32 pixel = pixels[index];
                if (pixel.a >= 8)
                    visiblePixels++;
                weightedX += index % width * pixel.a;
                alphaWeight += pixel.a;
                if (pixel.a > strongest.a)
                    strongest = pixel;
            }
            return new PixelSummary(
                visiblePixels,
                alphaWeight > 0d ? (float)(weightedX / alphaWeight) : 0f,
                strongest);
        }

        private static string RenderDrivenJson()
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[0,0],\"e\":[10,0]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[10,0],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[100],\"e\":[50]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[50],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}}," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]," +
                "\"x\":\"data.color\"},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }

        private static string GradientJson(bool radial)
        {
            string gradient = radial
                ? "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":2," +
                  "\"s\":{\"a\":0,\"k\":[20,24]},\"e\":{\"a\":0,\"k\":[44,40]}," +
                  "\"h\":{\"a\":0,\"k\":99},\"a\":{\"a\":0,\"k\":30}," +
                  "\"g\":{\"p\":3,\"k\":{\"a\":0,\"k\":[" +
                  "0,0.15686275,0.3137255,0.47058824," +
                  "0.45,0.47058824,0.62745098,0.3137255," +
                  "1,0.8627451,0.47058824,0.23529412]}}}"
                : "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                  "\"s\":{\"a\":0,\"k\":[8.5,32]},\"e\":{\"a\":0,\"k\":[56.5,32]}," +
                  "\"g\":{\"p\":4,\"k\":{\"a\":0,\"k\":[" +
                  "0,0.1254902,0.2509804,0.3764706," +
                  "0.5,0.5019608,0.3764706,0.2509804," +
                  "0.5,0.8784314,0.627451,0.3764706," +
                  "1,0.7529412,0.5019608,0.2509804," +
                  "0,0.25,0.5,1,1,0.5]}}}";
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":64," +
                "\"layers\":[" +
                "{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"ks\":" + StaticKs() + "," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,6]}," +
                "\"s\":{\"a\":0,\"k\":[20,8]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0.5019608,0.3764706,0.2509804,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}," +
                "{\"ty\":4,\"ind\":2,\"ip\":0,\"op\":2,\"ks\":" + StaticKs() + "," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[60,60]},\"r\":{\"a\":0,\"k\":0}}," +
                gradient + "]}]}";
        }

        private static string StaticKs()
        {
            return "{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                   "\"o\":{\"a\":0,\"k\":100}}";
        }

        private static void AssertLinearGradientPixels(Color32[] managed, Color32[] native)
        {
            int[] xPixels = { 20, 31, 32, 48 };
            for (var index = 0; index < xPixels.Length; index++)
            {
                int x = xPixels[index];
                float progress = Mathf.Clamp01((x + 0.5f - 8.5f) / 48f);
                Color32 expected = LinearExpected(progress);
                int pixel = 31 * 64 + x;
                AssertPixelNear(managed[pixel], expected, 4, $"managed linear x={x}");
                AssertPixelNear(native[pixel], expected, 7, $"native linear x={x}");
                AssertPixelNear(managed[pixel], native[pixel], 7, $"managed/native linear x={x}");
            }
            Assert.That(
                managed[31 * 64 + 32].r - managed[31 * 64 + 31].r,
                Is.GreaterThan(35),
                "The exact duplicate-offset tie did not select ThorVG's rightmost stop.");
        }

        private static Color32 LinearExpected(float progress)
        {
            Color32 first = new Color32(32, 64, 96, 255);
            Color32 left = new Color32(128, 96, 64, 255);
            Color32 right = new Color32(224, 160, 96, 255);
            Color32 final = new Color32(192, 128, 64, 255);
            Color32 color;
            if (progress < 0.5f)
                color = LerpColor32(first, left, progress * 2f);
            else
                color = LerpColor32(right, final, (progress - 0.5f) * 2f);
            float opacity = progress <= 0.5f
                ? Mathf.Lerp(0.25f, 1f, progress * 2f)
                : Mathf.Lerp(1f, 0.5f, (progress - 0.5f) * 2f);
            return PremultipliedPixel(color, opacity);
        }

        private static void AssertRadialGradientPixels(Color32[] managed, Color32[] native)
        {
            int[] pixels = { 39 * 64 + 35, 23 * 64 + 44, 31 * 64 + 20 };
            for (var index = 0; index < pixels.Length; index++)
            {
                int pixel = pixels[index];
                int x = pixel % 64;
                int y = pixel / 64;
                Vector2 lottiePoint = new Vector2(x + 0.5f, 63.5f - y);
                Color32 expected = RadialExpected(lottiePoint);
                AssertPixelNear(managed[pixel], expected, 5, $"managed radial {lottiePoint}");
                AssertPixelNear(native[pixel], expected, 9, $"native radial {lottiePoint}");
                AssertPixelNear(managed[pixel], native[pixel], 9, $"managed/native radial {lottiePoint}");
            }
        }

        private static Color32 RadialExpected(Vector2 point)
        {
            Vector2 start = new Vector2(20f, 24f);
            Vector2 direction = new Vector2(24f, 16f);
            float radius = 24f + 0.375f * 16f;
            float angle = Mathf.Atan2(direction.y, direction.x) + 30f * Mathf.Deg2Rad;
            // Radius is 24 + 0.375 * 16 = 30. ThorVG keeps h=99 because the
            // absolute remaining radius is 0.3, above its 0.02 correction gap.
            Vector2 focal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.99f;
            Vector2 coordinate = (point - start) / radius;
            Vector2 ray = coordinate - focal;
            float quadraticA = Vector2.Dot(ray, ray);
            float progress = 0f;
            if (quadraticA > 0.0000001f)
            {
                float quadraticB = 2f * Vector2.Dot(focal, ray);
                float quadraticC = Vector2.Dot(focal, focal) - 1f;
                float discriminant = quadraticB * quadraticB - 4f * quadraticA * quadraticC;
                float intersection =
                    (-quadraticB + Mathf.Sqrt(Mathf.Max(0f, discriminant))) /
                    (2f * quadraticA);
                if (intersection > 0.0000001f)
                    progress = Mathf.Clamp01(1f / intersection);
            }

            Color32 first = new Color32(40, 80, 120, 255);
            Color32 middle = new Color32(120, 160, 80, 255);
            Color32 final = new Color32(220, 120, 60, 255);
            Color32 color = progress <= 0.45f
                ? LerpColor32(first, middle, progress / 0.45f)
                : LerpColor32(middle, final, (progress - 0.45f) / 0.55f);
            return PremultipliedPixel(color, 1f);
        }

        private static Color32 LerpColor32(Color32 first, Color32 second, float progress)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(first.r, second.r, progress)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(first.g, second.g, progress)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(first.b, second.b, progress)),
                byte.MaxValue);
        }

        private static Color32 PremultipliedPixel(Color32 srgb, float opacity)
        {
            float alpha = Mathf.Clamp01(opacity);
            Color color = srgb;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                color = color.linear;
            return new Color32(
                (byte)Mathf.RoundToInt(color.r * alpha * 255f),
                (byte)Mathf.RoundToInt(color.g * alpha * 255f),
                (byte)Mathf.RoundToInt(color.b * alpha * 255f),
                (byte)Mathf.RoundToInt(alpha * 255f));
        }

        private static void AssertPixelNear(
            Color32 actual,
            Color32 expected,
            int tolerance,
            string label)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(tolerance), label + " red");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(tolerance), label + " green");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(tolerance), label + " blue");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(tolerance), label + " alpha");
        }

        private static double PremultipliedError(byte left, byte leftAlpha, byte right, byte rightAlpha)
        {
            double leftPremultiplied = left * leftAlpha / 65025d;
            double rightPremultiplied = right * rightAlpha / 65025d;
            return System.Math.Abs(leftPremultiplied - rightPremultiplied);
        }

        [Serializable]
        private sealed class SnapshotMetadata
        {
            public string v = string.Empty;
            public int w = 0;
            public int h = 0;
            public float fr = 0f;
            public float ip = 0f;
            public float op = 0f;
        }

        private readonly struct SnapshotSemantics
        {
            internal readonly long VisiblePixels;
            internal readonly long PartialAlphaPixels;
            internal readonly long WarmPixels;
            internal readonly long CoolPixels;
            internal readonly ulong QuantizedHash;

            internal SnapshotSemantics(
                long visiblePixels,
                long partialAlphaPixels,
                long warmPixels,
                long coolPixels,
                ulong quantizedHash)
            {
                VisiblePixels = visiblePixels;
                PartialAlphaPixels = partialAlphaPixels;
                WarmPixels = warmPixels;
                CoolPixels = coolPixels;
                QuantizedHash = quantizedHash;
            }

            internal float VisibleFraction(int pixelCount)
            {
                return pixelCount > 0 ? VisiblePixels / (float)pixelCount : 0f;
            }
        }

        private readonly struct VisualMetrics
        {
            internal readonly long ManagedVisiblePixels;
            internal readonly long ReferenceVisiblePixels;
            internal readonly float AlphaIntersectionOverUnion;
            internal readonly float AlphaMeanAbsoluteError;
            internal readonly float PremultipliedRgbMeanAbsoluteError;

            internal VisualMetrics(
                long managedVisiblePixels,
                long referenceVisiblePixels,
                float alphaIntersectionOverUnion,
                float alphaMeanAbsoluteError,
                float premultipliedRgbMeanAbsoluteError)
            {
                ManagedVisiblePixels = managedVisiblePixels;
                ReferenceVisiblePixels = referenceVisiblePixels;
                AlphaIntersectionOverUnion = alphaIntersectionOverUnion;
                AlphaMeanAbsoluteError = alphaMeanAbsoluteError;
                PremultipliedRgbMeanAbsoluteError = premultipliedRgbMeanAbsoluteError;
            }
        }

        private readonly struct PixelSummary
        {
            internal readonly long VisiblePixels;
            internal readonly float CenterX;
            internal readonly Color32 Strongest;

            internal PixelSummary(long visiblePixels, float centerX, Color32 strongest)
            {
                VisiblePixels = visiblePixels;
                CenterX = centerX;
                Strongest = strongest;
            }
        }
    }
}
#endif
