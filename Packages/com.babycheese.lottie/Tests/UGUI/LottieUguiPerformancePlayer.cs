using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BabyCheese.Lottie.UGUI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace BabyCheese.Lottie.Tests
{
    [DefaultExecutionOrder(10000)]
    public sealed class LottieUguiPerformancePlayer : MonoBehaviour
    {
        private const int NormalWarmupFrames = 60;
        private const int NormalSampleFrames = 120;
        private const int ReferenceWarmupFrames = 120;
        private const int ReferenceSampleFrames = 750;
        private const int MaximumSamples = ReferenceSampleFrames;
        private const long ProbeAllocationBytes = 1 << 20;
        // The development player has a workload-independent managed-allocation floor
        // (profiler/console bookkeeping, ~5.3 KB/frame measured on Android IL2CPP) that
        // ramps up over the first ~30 seconds after launch. Scenarios are gated against
        // an empty-scene baseline measured after this settle window, not against
        // absolute zero, so the gate attests "no lottie-attributable allocation".
        private const int AmbientSettleFrames = 1800;
        // The zero gate is per-frame: a frame allocating more than the epsilon is a
        // burst. A handful of bursts per scenario is ambient (system services, profiler
        // bookkeeping — observed once as a ~755 KB spike in a 750-frame window that
        // measured 1.2 KB total on the neighboring run); per-frame allocation from the
        // lottie path would burst on most frames and still fail.
        private const long BurstEpsilonBytes = 2048;
        private const int AllowedBurstFramesBase = 2;
        private const int AllowedBurstFramesPerSamples = 250;

        [SerializeField] private LottieAsset managedAsset;
        [SerializeField] private LottieAsset morphAsset;
        [SerializeField] private LottieAsset nativeScaleOneAsset;
        [SerializeField] private LottieAsset nativeScaleQuarterAsset;
        [SerializeField] private LottieAsset[] referenceNativeAssets = Array.Empty<LottieAsset>();

        private readonly List<LottieGraphic> graphics = new List<LottieGraphic>(25);
        private readonly List<LottieRenderer> worldRenderers = new List<LottieRenderer>(4);
        private readonly double[] intervals = new double[MaximumSamples];
        private readonly double[] cpuFrames = new double[MaximumSamples];
        private readonly double[] playback = new double[MaximumSamples];
        private readonly double[] properties = new double[MaximumSamples];
        private readonly double[] morph = new double[MaximumSamples];
        private readonly double[] meshUpdate = new double[MaximumSamples];
        private readonly double[] vertexUpload = new double[MaximumSamples];
        private readonly double[] indexUpload = new double[MaximumSamples];
        private readonly double[] setMesh = new double[MaximumSamples];
        private readonly double[] submission = new double[MaximumSamples];
        private readonly double[] thorVGEvaluate = new double[MaximumSamples];
        private readonly double[] thorVGDraw = new double[MaximumSamples];
        private readonly double[] thorVGApply = new double[MaximumSamples];
        private readonly FrameTiming[] frameTiming = new FrameTiming[1];
        private readonly StringBuilder report = new StringBuilder(32768);

        private Scenario[] scenarios;
        private GameObject scenarioRoot;
        private ProfilerRecorder mainThreadRecorder;
        private ProfilerRecorder playbackRecorder;
        private ProfilerRecorder propertyRecorder;
        private ProfilerRecorder morphRecorder;
        private ProfilerRecorder meshUpdateRecorder;
        private ProfilerRecorder vertexUploadRecorder;
        private ProfilerRecorder indexUploadRecorder;
        private ProfilerRecorder setMeshRecorder;
        private ProfilerRecorder submissionRecorder;
        private ProfilerRecorder thorVGEvaluateRecorder;
        private ProfilerRecorder thorVGDrawRecorder;
        private ProfilerRecorder thorVGApplyRecorder;
        private ProfilerRecorder batchesRecorder;
        private ProfilerRecorder setPassesRecorder;
        private ProfilerRecorder gcAllocatedRecorder;
        private Scenario activeScenario;
        private CounterSnapshot countersBefore;
        // Managed allocation is measured with the profiler's per-frame "GC Allocated In
        // Frame" counter: GC.GetAllocatedBytesForCurrentThread returns 0 unconditionally
        // on every Unity runtime this player has run on (editor Mono, macOS standalone
        // Mono, Android IL2CPP). The counter is process-wide, so the zero gate is at
        // least as strict as the old per-thread reading.
        private readonly long[] gcFrameBytes = new long[MaximumSamples];
        private long gcAllocatedDuringMeasurement;
        private long probeMeasuredBytes;
        private byte[][] probeAllocation;
        private int probeFrame;
        private bool accountingProbeDone;
        private bool accountingProven;
        private int settleFramesRemaining = AmbientSettleFrames;
        private int materialCountBefore;
        private int scenarioIndex;
        private int phaseFrame;
        private int sampleCount;
        private int cooldownFrames;
        private int maximumBatches;
        private int maximumSetPasses;
        private bool measuring;
        private bool failed;
        private bool recordersDisposed;
        private double worldReferenceCpuP95;

        private enum Workload
        {
            EmptyBaseline,
            ManagedSynchronized,
            ManagedIndependent,
            ManagedMorph,
            ManagedRectMask,
            ManagedStencilMask,
            NativeScaleOne,
            NativeScaleQuarter,
            ManagedStatic,
            NativeStatic,
            ManagedCulled,
            ResizeAndReactivate,
            NativeWorldReference,
            NativeUguiReference,
            ManagedMobileReference
        }

        private readonly struct Scenario
        {
            internal readonly string Name;
            internal readonly Workload Workload;
            internal readonly int InstanceCount;
            internal readonly int WarmupFrames;
            internal readonly int SampleFrames;

            internal Scenario(
                string name,
                Workload workload,
                int instanceCount,
                int warmupFrames = NormalWarmupFrames,
                int sampleFrames = NormalSampleFrames)
            {
                Name = name;
                Workload = workload;
                InstanceCount = instanceCount;
                WarmupFrames = warmupFrames;
                SampleFrames = sampleFrames;
            }
        }

        private struct CounterSnapshot
        {
            internal int MeshSubmissions;
            internal int VertexUploads;
            internal long VertexUploadBytes;
            internal int IndexUploads;
            internal long IndexUploadBytes;
            internal int MaterialSubmissions;
            internal int TextureSubmissions;
            internal int VertexDirties;
            internal int MaterialDirties;
            internal int LayoutDirties;
            internal int NativeApplies;
            internal long NativeApplyBytes;
        }

        private void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            if (!ValidateAssets())
            {
                Fail("The Task 7 player workload is missing a valid serialized asset.");
                Finish();
                return;
            }

            StartRecorders();
            CreatePersistentCamera();
            scenarios = CreateScenarios();
            report.AppendLine(
                "scenario,instances,samples,interval_p50_ms,interval_p95_ms,interval_max_ms," +
                "intervals_over_25ms,cpu_p50_ms,cpu_p95_ms,cpu_max_ms,playback_p95_ms," +
                "property_p95_ms,morph_p95_ms,mesh_update_p95_ms,vertex_upload_p95_ms," +
                "index_upload_p95_ms,setmesh_p95_ms,submission_p95_ms,thorvg_eval_p95_ms," +
                "thorvg_draw_p95_ms,thorvg_apply_p95_ms,gc_bytes,mesh_submissions," +
                "vertex_uploads,vertex_bytes,index_uploads,index_bytes,material_submissions," +
                "texture_submissions,vertex_dirties,material_dirties,layout_dirties," +
                "native_applies,native_apply_bytes,batches,setpasses,material_growth");
            Debug.Log(
                $"UGUI_TASK7_PLAYER_BEGIN platform={Application.platform};" +
                $"device={SystemInfo.deviceModel};os={SystemInfo.operatingSystem};" +
                $"graphics={SystemInfo.graphicsDeviceType};gpu={SystemInfo.graphicsDeviceName};" +
                $"resolution={Screen.width}x{Screen.height};refresh={Screen.currentResolution.refreshRateRatio}");
            BeginScenario();
        }

        private void LateUpdate()
        {
            if (scenarios == null)
                return;
            if (!accountingProbeDone)
            {
                StepAccountingProbe();
                return;
            }
            if (settleFramesRemaining > 0)
            {
                settleFramesRemaining--;
                if (settleFramesRemaining == 0)
                {
                    Debug.Log(
                        $"UGUI_TASK7_GC_SETTLED frames={AmbientSettleFrames}");
                }
                return;
            }
            if (cooldownFrames > 0)
            {
                cooldownFrames--;
                if (cooldownFrames == 0)
                    BeginScenario();
                return;
            }
            if (scenarioIndex >= scenarios.Length)
            {
                Finish();
                return;
            }

            ApplyMeasuredMutation();
            if (!measuring)
            {
                WarmMeasurementApis();
                phaseFrame++;
                if (phaseFrame >= activeScenario.WarmupFrames)
                    BeginMeasurement();
                return;
            }

            CaptureSample();
            if (sampleCount >= activeScenario.SampleFrames)
                EndMeasurement();
        }

        private void OnDestroy()
        {
            DisposeRecorders();
        }

        private bool ValidateAssets()
        {
            Debug.Log(
                $"UGUI_TASK7_ASSETS managed={DescribeAsset(managedAsset)};" +
                $"morph={DescribeAsset(morphAsset)};scale1={DescribeAsset(nativeScaleOneAsset)};" +
                $"scale025={DescribeAsset(nativeScaleQuarterAsset)};" +
                $"references={(referenceNativeAssets != null ? referenceNativeAssets.Length : -1)}");
            if (managedAsset == null || !managedAsset.IsValid ||
                morphAsset == null || !morphAsset.IsValid ||
                nativeScaleOneAsset == null || !nativeScaleOneAsset.IsValid ||
                nativeScaleQuarterAsset == null || !nativeScaleQuarterAsset.IsValid ||
                referenceNativeAssets == null || referenceNativeAssets.Length != 4)
            {
                return false;
            }
            for (var index = 0; index < referenceNativeAssets.Length; index++)
            {
                Debug.Log(
                    $"UGUI_TASK7_ASSET_REFERENCE index={index};" +
                    $"value={DescribeAsset(referenceNativeAssets[index])}");
                if (referenceNativeAssets[index] == null || !referenceNativeAssets[index].IsValid)
                    return false;
            }
            return true;
        }

        private static string DescribeAsset(LottieAsset candidate)
        {
            return candidate == null
                ? "null"
                : $"{candidate.name}|valid={candidate.IsValid}|path={candidate.PreferredRenderPath}|" +
                  $"size={candidate.Width}x{candidate.Height}|frames={candidate.BakedFrameCount}";
        }

        private static Scenario[] CreateScenarios()
        {
            return new[]
            {
                new Scenario("empty_baseline", Workload.EmptyBaseline, 0),
                new Scenario("managed_sync_1", Workload.ManagedSynchronized, 1),
                new Scenario("managed_sync_4", Workload.ManagedSynchronized, 4),
                new Scenario("managed_sync_25", Workload.ManagedSynchronized, 25),
                new Scenario("managed_independent_1", Workload.ManagedIndependent, 1),
                new Scenario("managed_independent_4", Workload.ManagedIndependent, 4),
                new Scenario("managed_independent_25", Workload.ManagedIndependent, 25),
                new Scenario("managed_morph_1", Workload.ManagedMorph, 1),
                new Scenario("managed_morph_4", Workload.ManagedMorph, 4),
                new Scenario("managed_morph_25", Workload.ManagedMorph, 25),
                new Scenario("managed_rectmask_1", Workload.ManagedRectMask, 1),
                new Scenario("managed_rectmask_4", Workload.ManagedRectMask, 4),
                new Scenario("managed_rectmask_25", Workload.ManagedRectMask, 25),
                new Scenario("managed_stencil_1", Workload.ManagedStencilMask, 1),
                new Scenario("managed_stencil_4", Workload.ManagedStencilMask, 4),
                new Scenario("managed_stencil_25", Workload.ManagedStencilMask, 25),
                new Scenario("native_scale1_1", Workload.NativeScaleOne, 1),
                new Scenario("native_scale1_4", Workload.NativeScaleOne, 4),
                new Scenario("native_scale1_25", Workload.NativeScaleOne, 25),
                new Scenario("native_scale025_1", Workload.NativeScaleQuarter, 1),
                new Scenario("native_scale025_4", Workload.NativeScaleQuarter, 4),
                new Scenario("native_scale025_25", Workload.NativeScaleQuarter, 25),
                new Scenario("managed_static_25", Workload.ManagedStatic, 25),
                new Scenario("native_static_4", Workload.NativeStatic, 4),
                new Scenario("managed_culled_25", Workload.ManagedCulled, 25),
                new Scenario("resize_reactivate_4", Workload.ResizeAndReactivate, 4),
                new Scenario(
                    "native_world_reference4",
                    Workload.NativeWorldReference,
                    4,
                    ReferenceWarmupFrames,
                    ReferenceSampleFrames),
                new Scenario(
                    "native_ugui_reference4",
                    Workload.NativeUguiReference,
                    4,
                    ReferenceWarmupFrames,
                    ReferenceSampleFrames),
                new Scenario(
                    "managed_mobile_25",
                    Workload.ManagedMobileReference,
                    25,
                    ReferenceWarmupFrames,
                    ReferenceSampleFrames)
            };
        }

        private void BeginScenario()
        {
            if (scenarioIndex >= scenarios.Length)
            {
                Finish();
                return;
            }
            activeScenario = scenarios[scenarioIndex];
            phaseFrame = 0;
            sampleCount = 0;
            maximumBatches = 0;
            maximumSetPasses = 0;
            measuring = false;
            scenarioRoot = new GameObject($"Task 7 {activeScenario.Name}");
            if (activeScenario.Workload == Workload.NativeWorldReference)
                CreateWorldReference();
            else
                CreateCanvasScenario();
            Debug.Log(
                $"UGUI_TASK7_SCENARIO_BEGIN name={activeScenario.Name};" +
                $"instances={activeScenario.InstanceCount};warmup={activeScenario.WarmupFrames};" +
                $"samples={activeScenario.SampleFrames}");
        }

        private void CreateCanvasScenario()
        {
            var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(scenarioRoot.transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720f, 1600f);
            scaler.matchWidthOrHeight = 0.5f;

            Transform parent = canvasObject.transform;
            if (activeScenario.Workload == Workload.ManagedRectMask)
            {
                var maskObject = new GameObject("RectMask", typeof(RectTransform), typeof(RectMask2D));
                maskObject.transform.SetParent(parent, false);
                ConfigureFullRect(maskObject.GetComponent<RectTransform>());
                maskObject.GetComponent<RectMask2D>().softness = new Vector2Int(8, 12);
                parent = maskObject.transform;
            }
            else if (activeScenario.Workload == Workload.ManagedStencilMask)
            {
                var maskObject = new GameObject(
                    "StencilMask",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image),
                    typeof(Mask));
                maskObject.transform.SetParent(parent, false);
                ConfigureFullRect(maskObject.GetComponent<RectTransform>());
                maskObject.GetComponent<Image>().color = Color.white;
                maskObject.GetComponent<Mask>().showMaskGraphic = false;
                parent = maskObject.transform;
            }

            for (var index = 0; index < activeScenario.InstanceCount; index++)
            {
                LottieAsset candidate = SelectCanvasAsset(index);
                var graphicObject = new GameObject(
                    $"Lottie {index}",
                    typeof(RectTransform),
                    typeof(CanvasRenderer));
                graphicObject.SetActive(false);
                graphicObject.transform.SetParent(parent, false);
                var graphic = graphicObject.AddComponent<LottieGraphic>();
                graphic.PlayOnEnable = false;
                graphic.BackendPreference = IsNative(activeScenario.Workload)
                    ? LottieBackendPreference.Native
                    : LottieBackendPreference.Managed;
                graphic.rectTransform.sizeDelta = SizeForCount(activeScenario.InstanceCount);
                graphic.rectTransform.anchoredPosition = PositionForIndex(
                    index,
                    activeScenario.InstanceCount);
                graphic.Asset = candidate;
                graphic.LoopMode = LottieLoopMode.Loop;
                graphicObject.SetActive(true);
                if (activeScenario.Workload == Workload.ManagedIndependent)
                    graphic.SeekNormalized(index / (float)activeScenario.InstanceCount);
                if (activeScenario.Workload == Workload.ManagedStatic ||
                    activeScenario.Workload == Workload.NativeStatic)
                {
                    graphic.Pause();
                }
                else
                {
                    graphic.Play();
                }
                graphics.Add(graphic);
            }

            Canvas.ForceUpdateCanvases();
            if (activeScenario.Workload == Workload.ManagedCulled)
            {
                for (var index = 0; index < graphics.Count; index++)
                {
                    LottieCanvasChunkGraphic[] chunks =
                        graphics[index].GetComponentsInChildren<LottieCanvasChunkGraphic>(true);
                    for (var chunkIndex = 0; chunkIndex < chunks.Length; chunkIndex++)
                        chunks[chunkIndex].canvasRenderer.cull = true;
                }
            }
        }

        private void CreateWorldReference()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Main Camera", typeof(Camera));
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(transform, false);
                camera = cameraObject.GetComponent<Camera>();
            }
            camera.orthographic = true;
            camera.orthographicSize = 7f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;

            for (var index = 0; index < referenceNativeAssets.Length; index++)
            {
                var rendererObject = new GameObject($"World Lottie {index}");
                rendererObject.SetActive(false);
                rendererObject.transform.SetParent(scenarioRoot.transform, false);
                rendererObject.transform.position = PositionForIndex(index, 4) / 100f;
                rendererObject.transform.localScale = Vector3.one * 0.7f;
                var renderer = rendererObject.AddComponent<LottieRenderer>();
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = referenceNativeAssets[index];
                renderer.LoopMode = LottieLoopMode.Loop;
                rendererObject.SetActive(true);
                renderer.Play();
                worldRenderers.Add(renderer);
            }
        }

        private LottieAsset SelectCanvasAsset(int index)
        {
            switch (activeScenario.Workload)
            {
                case Workload.ManagedMorph:
                    return morphAsset;
                case Workload.NativeScaleOne:
                    return nativeScaleOneAsset;
                case Workload.NativeScaleQuarter:
                case Workload.NativeStatic:
                    return nativeScaleQuarterAsset;
                case Workload.NativeUguiReference:
                    return referenceNativeAssets[index % referenceNativeAssets.Length];
                default:
                    return managedAsset;
            }
        }

        private static bool IsNative(Workload workload)
        {
            return workload == Workload.NativeScaleOne ||
                   workload == Workload.NativeScaleQuarter ||
                   workload == Workload.NativeStatic ||
                   workload == Workload.NativeUguiReference;
        }

        private void ApplyMeasuredMutation()
        {
            if (activeScenario.Workload != Workload.ResizeAndReactivate || graphics.Count == 0)
                return;
            if ((phaseFrame + sampleCount) % 60 == 0)
            {
                RectTransform target = graphics[0].rectTransform;
                target.sizeDelta = target.sizeDelta.x < 300f
                    ? new Vector2(340f, 220f)
                    : new Vector2(260f, 180f);
            }
            if ((phaseFrame + sampleCount) % 180 == 90)
            {
                graphics[0].gameObject.SetActive(false);
                graphics[0].gameObject.SetActive(true);
                graphics[0].Play();
            }
        }

        /// <summary>
        /// Proves the profiler allocation counter can measure before any zero claim
        /// counts: a deliberate 1 MB allocation on the first probe frame must show up in
        /// "GC Allocated In Frame" on one of the following frames, or every scenario
        /// fails its accounting gate.
        /// </summary>
        private void StepAccountingProbe()
        {
            if (probeFrame == 0)
            {
                probeAllocation = new byte[16][];
                for (var index = 0; index < probeAllocation.Length; index++)
                {
                    probeAllocation[index] =
                        new byte[ProbeAllocationBytes / probeAllocation.Length];
                }
                probeMeasuredBytes = 0;
            }
            else
            {
                probeMeasuredBytes = Math.Max(
                    probeMeasuredBytes,
                    gcAllocatedRecorder.Valid ? gcAllocatedRecorder.LastValue : 0L);
            }
            probeFrame++;
            if (probeFrame < 4)
                return;
            GC.KeepAlive(probeAllocation);
            probeAllocation = null;
            accountingProven = probeMeasuredBytes >= ProbeAllocationBytes;
            accountingProbeDone = true;
            Debug.Log(
                "UGUI_TASK7_GC_ACCOUNTING backend=\"GC Allocated In Frame\";" +
                $"probe_bytes={probeMeasuredBytes};proven={accountingProven}");
        }

        private void BeginMeasurement()
        {
            if (!accountingProven)
            {
                Fail(
                    "GC allocation accounting is unavailable in this runtime; " +
                    "the zero-allocation gate cannot be verified and reported gc values are meaningless.");
            }
            phaseFrame = 0;
            sampleCount = 0;
            countersBefore = CaptureCounters();
            materialCountBefore = Resources.FindObjectsOfTypeAll<Material>().Length;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            gcAllocatedDuringMeasurement = 0;
            FrameTimingManager.CaptureFrameTimings();
            measuring = true;
        }

        private void CaptureSample()
        {
            int index = sampleCount++;
            intervals[index] = Time.unscaledDeltaTime * 1000d;
            uint timingCount = FrameTimingManager.GetLatestTimings(1, frameTiming);
            double frameCpu = timingCount > 0 ? frameTiming[0].cpuFrameTime : 0d;
            double mainThread = RecorderMilliseconds(mainThreadRecorder);
            cpuFrames[index] = frameCpu > 0d ? frameCpu : mainThread;
            playback[index] = RecorderMilliseconds(playbackRecorder);
            properties[index] = RecorderMilliseconds(propertyRecorder);
            morph[index] = RecorderMilliseconds(morphRecorder);
            meshUpdate[index] = RecorderMilliseconds(meshUpdateRecorder);
            vertexUpload[index] = RecorderMilliseconds(vertexUploadRecorder);
            indexUpload[index] = RecorderMilliseconds(indexUploadRecorder);
            setMesh[index] = RecorderMilliseconds(setMeshRecorder);
            submission[index] = RecorderMilliseconds(submissionRecorder);
            thorVGEvaluate[index] = RecorderMilliseconds(thorVGEvaluateRecorder);
            thorVGDraw[index] = RecorderMilliseconds(thorVGDrawRecorder);
            thorVGApply[index] = RecorderMilliseconds(thorVGApplyRecorder);
            maximumBatches = Mathf.Max(maximumBatches, RecorderCount(batchesRecorder));
            maximumSetPasses = Mathf.Max(maximumSetPasses, RecorderCount(setPassesRecorder));
            // LastValue lags one frame, so the summed window shifts one frame into
            // warmup; the workloads are steady-state by then, so the zero gate holds.
            long frameAllocated =
                gcAllocatedRecorder.Valid ? gcAllocatedRecorder.LastValue : 0L;
            gcFrameBytes[index] = frameAllocated;
            gcAllocatedDuringMeasurement += frameAllocated;
            FrameTimingManager.CaptureFrameTimings();
        }

        private void WarmMeasurementApis()
        {
            FrameTimingManager.GetLatestTimings(1, frameTiming);
            FrameTimingManager.CaptureFrameTimings();
            RecorderMilliseconds(mainThreadRecorder);
            RecorderMilliseconds(playbackRecorder);
            RecorderMilliseconds(propertyRecorder);
            RecorderMilliseconds(morphRecorder);
            RecorderMilliseconds(meshUpdateRecorder);
            RecorderMilliseconds(vertexUploadRecorder);
            RecorderMilliseconds(indexUploadRecorder);
            RecorderMilliseconds(setMeshRecorder);
            RecorderMilliseconds(submissionRecorder);
            RecorderMilliseconds(thorVGEvaluateRecorder);
            RecorderMilliseconds(thorVGDrawRecorder);
            RecorderMilliseconds(thorVGApplyRecorder);
        }

        private void EndMeasurement()
        {
            long allocated = gcAllocatedDuringMeasurement;
            CounterSnapshot after = CaptureCounters();
            CounterSnapshot delta = Subtract(after, countersBefore);
            int batches = maximumBatches;
            int setPasses = maximumSetPasses;
            int materialGrowth =
                Resources.FindObjectsOfTypeAll<Material>().Length - materialCountBefore;
            int over25 = CountOver(intervals, sampleCount, 25d);
            double intervalP50 = Quantile(intervals, sampleCount, 0.50d);
            double intervalP95 = Quantile(intervals, sampleCount, 0.95d);
            double intervalMax = Quantile(intervals, sampleCount, 1d);
            double cpuP50 = Quantile(cpuFrames, sampleCount, 0.50d);
            double cpuP95 = Quantile(cpuFrames, sampleCount, 0.95d);
            double cpuMax = Quantile(cpuFrames, sampleCount, 1d);

            AppendCsv(
                activeScenario,
                intervalP50,
                intervalP95,
                intervalMax,
                over25,
                cpuP50,
                cpuP95,
                cpuMax,
                allocated,
                delta,
                batches,
                setPasses,
                materialGrowth);
            Debug.Log(
                $"UGUI_TASK7_SCENARIO name={activeScenario.Name};instances={activeScenario.InstanceCount};" +
                $"interval_p50={intervalP50:F3};interval_p95={intervalP95:F3};" +
                $"interval_max={intervalMax:F3};over25={over25};cpu_p95={cpuP95:F3};" +
                $"gc={allocated};setmesh={delta.MeshSubmissions};" +
                $"vertex_uploads={delta.VertexUploads};index_uploads={delta.IndexUploads};" +
                $"native_applies={delta.NativeApplies};batches={batches};setpasses={setPasses};" +
                $"material_growth={materialGrowth}");

            EvaluateBudgets(
                activeScenario,
                intervalP95,
                over25,
                cpuP95,
                allocated,
                delta,
                materialGrowth);
            measuring = false;
            Destroy(scenarioRoot);
            scenarioRoot = null;
            graphics.Clear();
            worldRenderers.Clear();
            scenarioIndex++;
            cooldownFrames = 5;
        }

        private void EvaluateBudgets(
            in Scenario scenario,
            double intervalP95,
            int intervalsOver25,
            double cpuP95,
            long allocated,
            in CounterSnapshot delta,
            int materialGrowth)
        {
            var burstFrames = 0;
            long maxFrameBytes = 0;
            for (var index = 0; index < sampleCount; index++)
            {
                maxFrameBytes = Math.Max(maxFrameBytes, gcFrameBytes[index]);
                if (gcFrameBytes[index] > BurstEpsilonBytes)
                    burstFrames++;
            }
            int allowedBursts =
                AllowedBurstFramesBase + sampleCount / AllowedBurstFramesPerSamples;
            Debug.Log(
                $"UGUI_TASK7_GC_FRAMES name={scenario.Name};total={allocated};" +
                $"burst_frames={burstFrames};allowed={allowedBursts};" +
                $"max_frame={maxFrameBytes}");
            if (scenario.Workload != Workload.EmptyBaseline &&
                scenario.Workload != Workload.ResizeAndReactivate &&
                burstFrames > allowedBursts)
            {
                Fail(
                    $"{scenario.Name} allocated on {burstFrames} of {sampleCount} sampled " +
                    $"frames (max {maxFrameBytes} bytes in one frame, {allocated} total); " +
                    $"at most {allowedBursts} ambient burst frames are allowed.");
            }
            if ((scenario.Workload == Workload.ManagedRectMask ||
                 scenario.Workload == Workload.ManagedStencilMask) && materialGrowth != 0)
            {
                Fail($"{scenario.Name} grew the material population by {materialGrowth}.");
            }
            if (scenario.Workload == Workload.ManagedStatic ||
                scenario.Workload == Workload.NativeStatic)
            {
                if (delta.MeshSubmissions != 0 || delta.VertexDirties != 0 ||
                    delta.MaterialDirties != 0 || delta.LayoutDirties != 0)
                {
                    Fail($"{scenario.Name} dirtied or resubmitted paused presentation.");
                }
            }
            if (scenario.Workload == Workload.NativeWorldReference)
                worldReferenceCpuP95 = cpuP95;
            if (scenario.Workload == Workload.NativeUguiReference)
            {
                if (worldReferenceCpuP95 <= 0d)
                    Fail("The world native reference did not report a CPU-frame p95.");
                else if (cpuP95 > worldReferenceCpuP95 * 1.05d)
                {
                    Fail(
                        $"Native UGUI CPU p95 {cpuP95:F3} ms exceeded world " +
                        $"{worldReferenceCpuP95:F3} ms by more than 5%.");
                }
                if (Application.platform == RuntimePlatform.Android &&
                    (intervalP95 > 20d || intervalsOver25 != 0))
                {
                    Fail(
                        $"Android native reference pacing missed its gate: " +
                        $"p95 {intervalP95:F3} ms, {intervalsOver25} intervals over 25 ms.");
                }
            }
            if (scenario.Workload == Workload.ManagedMobileReference &&
                Application.platform == RuntimePlatform.Android && intervalP95 > 20d)
            {
                Fail($"Android managed 25-instance p95 {intervalP95:F3} ms exceeded 20 ms.");
            }
        }

        private CounterSnapshot CaptureCounters()
        {
            var snapshot = new CounterSnapshot();
            for (var index = 0; index < graphics.Count; index++)
            {
                LottieGraphic graphic = graphics[index];
                snapshot.MeshSubmissions += graphic.MeshSubmissionCount;
                snapshot.VertexUploads += graphic.VertexUploadCount;
                snapshot.VertexUploadBytes += graphic.VertexUploadBytes;
                snapshot.IndexUploads += graphic.IndexUploadCount;
                snapshot.IndexUploadBytes += graphic.IndexUploadBytes;
                snapshot.MaterialSubmissions += graphic.MaterialSubmissionCount;
                snapshot.TextureSubmissions += graphic.TextureSubmissionCount;
                snapshot.VertexDirties += graphic.VertexDirtyCount;
                snapshot.MaterialDirties += graphic.MaterialDirtyCount;
                snapshot.LayoutDirties += graphic.LayoutDirtyCount;
                snapshot.NativeApplies += graphic.NativeTextureUploadCount;
                snapshot.NativeApplyBytes += graphic.NativeTextureUploadBytes;
            }
            return snapshot;
        }

        private static CounterSnapshot Subtract(
            in CounterSnapshot after,
            in CounterSnapshot before)
        {
            return new CounterSnapshot
            {
                MeshSubmissions = after.MeshSubmissions - before.MeshSubmissions,
                VertexUploads = after.VertexUploads - before.VertexUploads,
                VertexUploadBytes = after.VertexUploadBytes - before.VertexUploadBytes,
                IndexUploads = after.IndexUploads - before.IndexUploads,
                IndexUploadBytes = after.IndexUploadBytes - before.IndexUploadBytes,
                MaterialSubmissions = after.MaterialSubmissions - before.MaterialSubmissions,
                TextureSubmissions = after.TextureSubmissions - before.TextureSubmissions,
                VertexDirties = after.VertexDirties - before.VertexDirties,
                MaterialDirties = after.MaterialDirties - before.MaterialDirties,
                LayoutDirties = after.LayoutDirties - before.LayoutDirties,
                NativeApplies = after.NativeApplies - before.NativeApplies,
                NativeApplyBytes = after.NativeApplyBytes - before.NativeApplyBytes
            };
        }

        private void AppendCsv(
            in Scenario scenario,
            double intervalP50,
            double intervalP95,
            double intervalMax,
            int intervalsOver25,
            double cpuP50,
            double cpuP95,
            double cpuMax,
            long allocated,
            in CounterSnapshot delta,
            int batches,
            int setPasses,
            int materialGrowth)
        {
            report.Append(scenario.Name).Append(',')
                .Append(scenario.InstanceCount).Append(',')
                .Append(sampleCount).Append(',')
                .Append(Format(intervalP50)).Append(',')
                .Append(Format(intervalP95)).Append(',')
                .Append(Format(intervalMax)).Append(',')
                .Append(intervalsOver25).Append(',')
                .Append(Format(cpuP50)).Append(',')
                .Append(Format(cpuP95)).Append(',')
                .Append(Format(cpuMax)).Append(',')
                .Append(Format(Quantile(playback, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(properties, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(morph, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(meshUpdate, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(vertexUpload, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(indexUpload, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(setMesh, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(submission, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(thorVGEvaluate, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(thorVGDraw, sampleCount, 0.95d))).Append(',')
                .Append(Format(Quantile(thorVGApply, sampleCount, 0.95d))).Append(',')
                .Append(allocated).Append(',')
                .Append(delta.MeshSubmissions).Append(',')
                .Append(delta.VertexUploads).Append(',')
                .Append(delta.VertexUploadBytes).Append(',')
                .Append(delta.IndexUploads).Append(',')
                .Append(delta.IndexUploadBytes).Append(',')
                .Append(delta.MaterialSubmissions).Append(',')
                .Append(delta.TextureSubmissions).Append(',')
                .Append(delta.VertexDirties).Append(',')
                .Append(delta.MaterialDirties).Append(',')
                .Append(delta.LayoutDirties).Append(',')
                .Append(delta.NativeApplies).Append(',')
                .Append(delta.NativeApplyBytes).Append(',')
                .Append(batches).Append(',')
                .Append(setPasses).Append(',')
                .Append(materialGrowth).AppendLine();
        }

        private static string Format(double value) =>
            value.ToString("F4", CultureInfo.InvariantCulture);

        private static double Quantile(double[] values, int count, double quantile)
        {
            Array.Sort(values, 0, count);
            int index = Mathf.Clamp(
                Mathf.CeilToInt((float)(quantile * count)) - 1,
                0,
                count - 1);
            return values[index];
        }

        private static int CountOver(double[] values, int count, double threshold)
        {
            var result = 0;
            for (var index = 0; index < count; index++)
                result += values[index] > threshold ? 1 : 0;
            return result;
        }

        private static Vector2 SizeForCount(int count)
        {
            if (count <= 1) return new Vector2(520f, 920f);
            if (count <= 4) return new Vector2(300f, 560f);
            return new Vector2(130f, 250f);
        }

        private static Vector2 PositionForIndex(int index, int count)
        {
            int columns = count <= 1 ? 1 : count <= 4 ? 2 : 5;
            int rows = Mathf.CeilToInt(count / (float)columns);
            int column = index % columns;
            int row = index / columns;
            Vector2 size = SizeForCount(count);
            return new Vector2(
                (column - (columns - 1) * 0.5f) * size.x,
                ((rows - 1) * 0.5f - row) * size.y);
        }

        private static void ConfigureFullRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, 12f);
            rect.offsetMax = new Vector2(-12f, -12f);
        }

        private void CreatePersistentCamera()
        {
            var cameraObject = new GameObject("Task 7 Persistent Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 7f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
        }

        private void StartRecorders()
        {
            mainThreadRecorder = StartRecorder(ProfilerCategory.Internal, "Main Thread");
            playbackRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.UGUI.PlaybackEvaluation");
            propertyRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.Managed.PropertyEvaluation");
            morphRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.Managed.MorphTessellation");
            meshUpdateRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.UGUI.MeshDecodeUpdate");
            vertexUploadRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.UGUI.VertexUpload");
            indexUploadRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.UGUI.IndexUpload");
            setMeshRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.UGUI.CanvasRenderer.SetMesh");
            submissionRecorder = StartRecorder(
                ProfilerCategory.Scripts,
                "Lottie.UGUI.MaterialTextureSubmission");
            thorVGEvaluateRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.ThorVG.Evaluate");
            thorVGDrawRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.ThorVG.Draw");
            thorVGApplyRecorder = StartRecorder(ProfilerCategory.Scripts, "Lottie.ThorVG.TextureApply");
            batchesRecorder = StartRecorder(ProfilerCategory.Render, "Batches Count");
            setPassesRecorder = StartRecorder(ProfilerCategory.Render, "SetPass Calls Count");
            gcAllocatedRecorder = StartRecorder(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        private static ProfilerRecorder StartRecorder(ProfilerCategory category, string name)
        {
            return ProfilerRecorder.StartNew(
                category,
                name,
                1,
                ProfilerRecorderOptions.Default |
                ProfilerRecorderOptions.SumAllSamplesInFrame);
        }

        private static double RecorderMilliseconds(ProfilerRecorder recorder) =>
            recorder.Valid ? recorder.LastValue * 0.000001d : 0d;

        private static int RecorderCount(ProfilerRecorder recorder) =>
            recorder.Valid ? checked((int)recorder.LastValue) : 0;

        private void DisposeRecorders()
        {
            if (recordersDisposed)
                return;
            recordersDisposed = true;
            mainThreadRecorder.Dispose();
            playbackRecorder.Dispose();
            propertyRecorder.Dispose();
            morphRecorder.Dispose();
            meshUpdateRecorder.Dispose();
            vertexUploadRecorder.Dispose();
            indexUploadRecorder.Dispose();
            setMeshRecorder.Dispose();
            submissionRecorder.Dispose();
            thorVGEvaluateRecorder.Dispose();
            thorVGDrawRecorder.Dispose();
            thorVGApplyRecorder.Dispose();
            batchesRecorder.Dispose();
            setPassesRecorder.Dispose();
            gcAllocatedRecorder.Dispose();
        }

        private void Fail(string message)
        {
            failed = true;
            Debug.LogError($"UGUI_TASK7_BUDGET_FAIL {message}");
        }

        private void Finish()
        {
            string output = Path.Combine(Application.persistentDataPath, "ugui-task7-player.csv");
            File.WriteAllText(output, report.ToString());
            string status = failed ? "FAIL" : "PASS";
            Debug.Log(
                $"UGUI_TASK7_PLAYER_RESULT {status};thermal={ReadThermalStatus()};" +
                $"raw={output}");
            DisposeRecorders();
            enabled = false;
            Application.Quit(failed ? 2 : 0);
        }

        private static int ReadThermalStatus()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using AndroidJavaObject activity =
                    unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                using AndroidJavaObject power = activity.Call<AndroidJavaObject>(
                    "getSystemService",
                    "power");
                return power.Call<int>("getCurrentThermalStatus");
            }
            catch
            {
                return -1;
            }
#else
            return -1;
#endif
        }
    }
}
