using System;
using System.Globalization;
using System.Text;
using BabyCheese.Lottie;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[AddComponentMenu("Diagnostics/Runtime Diagnostics Overlay")]
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class RuntimeDiagnosticsOverlay : MonoBehaviour
{
    private const int BenchmarkTargetFrameRate = 60;
    private const int ProfilingSampleCapacity = 120;
    private const float MinimumRefreshIntervalSeconds = 0.25f;
    private const int MaximumDetailedLottieRenderers = 8;
    private const float Megabyte = 1024f * 1024f;

    private static readonly CultureInfo InvariantCulture = CultureInfo.InvariantCulture;
    private static readonly int MainTexturePropertyId = Shader.PropertyToID("_MainTex");

    [SerializeField, Min(MinimumRefreshIntervalSeconds), Tooltip(
        "How often the FPS sample and visible report are refreshed.")]
    private float refreshIntervalSeconds = 1f;

    [SerializeField, Min(1f), Tooltip(
        "How often the overlay searches for active Lottie renderers.")]
    private float lottieSearchIntervalSeconds = 5f;

    [SerializeField, Tooltip(
        "Starts with the full report instead of the compact FPS bar.")]
    private bool startExpanded;

    private readonly StringBuilder reportBuilder = new StringBuilder(4096);
    private readonly GUIContent reportContent = new GUIContent();
    private MaterialPropertyBlock rendererProperties;

    private LottieRenderer[] lottieRenderers = Array.Empty<LottieRenderer>();
    private GUIStyle titleStyle;
    private GUIStyle reportStyle;
    private GUIStyle buttonStyle;
    private Vector2 reportScrollPosition;
    private bool expanded;
    private float nextLottieSearchTime;
    private float sampleElapsedSeconds;
    private float sampleWorstFrameSeconds;
    private int sampleFrameCount;
    private float totalElapsedSeconds;
    private int totalFrameCount;
    private float sampledFramesPerSecond;
    private float sampledFrameMilliseconds;
    private float sampledWorstFrameMilliseconds;
    private float minimumFramesPerSecond;
    private float maximumFramesPerSecond;
    private float worstFrameMillisecondsSinceReset;
    private float copiedFeedbackUntil;
    private float measuredReportWidth = -1f;
    private float measuredReportHeight;
    private bool skipNextFrameSample;
    private bool profilingRecordersInitialized;
    private string reportText = string.Empty;
    private string compactPerformanceText = "FPS: collecting first sample...";
    private ProfilerRecorder thorVGEvaluateRecorder;
    private ProfilerRecorder thorVGTargetRecorder;
    private ProfilerRecorder thorVGSetFrameRecorder;
    private ProfilerRecorder thorVGUpdateRecorder;
    private ProfilerRecorder thorVGDrawRecorder;
    private ProfilerRecorder thorVGSyncRecorder;
    private ProfilerRecorder thorVGWaitRecorder;
    private ProfilerRecorder thorVGUploadRecorder;

    private void OnEnable()
    {
        rendererProperties ??= new MaterialPropertyBlock();
        Application.targetFrameRate = BenchmarkTargetFrameRate;
        expanded = startExpanded;
        ResetStatistics();
        nextLottieSearchTime = Time.unscaledTime +
                               Mathf.Max(1f, lottieSearchIntervalSeconds);
        reportText = string.Empty;
        reportContent.text = string.Empty;
        if (expanded)
        {
            RefreshLottieRenderers();
            RebuildReport();
        }
    }

    private void Update()
    {
        if (!profilingRecordersInitialized)
            InitializeProfilingRecorders();

        float now = Time.unscaledTime;
        if (expanded && now >= nextLottieSearchTime)
        {
            RefreshLottieRenderers();
            nextLottieSearchTime = now + Mathf.Max(1f, lottieSearchIntervalSeconds);
        }

        float deltaSeconds = Time.unscaledDeltaTime;
        if (deltaSeconds <= 0f)
            return;
        if (skipNextFrameSample)
        {
            skipNextFrameSample = false;
            ResetSampleWindow();
            return;
        }

        sampleElapsedSeconds += deltaSeconds;
        sampleFrameCount++;
        sampleWorstFrameSeconds = Mathf.Max(sampleWorstFrameSeconds, deltaSeconds);
        totalElapsedSeconds += deltaSeconds;
        totalFrameCount++;
        worstFrameMillisecondsSinceReset = Mathf.Max(
            worstFrameMillisecondsSinceReset,
            deltaSeconds * 1000f);

        float refreshInterval = Mathf.Max(
            MinimumRefreshIntervalSeconds,
            refreshIntervalSeconds);
        if (sampleElapsedSeconds < refreshInterval)
            return;

        sampledFramesPerSecond = sampleFrameCount / sampleElapsedSeconds;
        sampledFrameMilliseconds = sampleElapsedSeconds * 1000f / sampleFrameCount;
        sampledWorstFrameMilliseconds = sampleWorstFrameSeconds * 1000f;
        minimumFramesPerSecond = Mathf.Min(minimumFramesPerSecond, sampledFramesPerSecond);
        maximumFramesPerSecond = Mathf.Max(maximumFramesPerSecond, sampledFramesPerSecond);
        compactPerformanceText = string.Format(
            InvariantCulture,
            "FPS {0:0.0}  |  {1:0.0} ms",
            sampledFramesPerSecond,
            sampledFrameMilliseconds);

        ResetSampleWindow();
        if (expanded)
            RebuildReport();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused)
        {
            ResetSampleWindow();
            skipNextFrameSample = true;
        }
    }

    private void OnDisable()
    {
        thorVGEvaluateRecorder.Dispose();
        thorVGTargetRecorder.Dispose();
        thorVGSetFrameRecorder.Dispose();
        thorVGUpdateRecorder.Dispose();
        thorVGDrawRecorder.Dispose();
        thorVGSyncRecorder.Dispose();
        thorVGWaitRecorder.Dispose();
        thorVGUploadRecorder.Dispose();
        profilingRecordersInitialized = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
        {
            ResetSampleWindow();
            skipNextFrameSample = true;
        }
    }

    private void OnGUI()
    {
        EventType eventType = Event.current.type;
        if (eventType != EventType.Repaint &&
            eventType != EventType.MouseDown &&
            eventType != EventType.MouseUp &&
            eventType != EventType.MouseDrag &&
            eventType != EventType.ScrollWheel &&
            eventType != EventType.KeyDown)
        {
            return;
        }

        EnsureStyles();

        float scale = CalculateUiScale();
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        try
        {
            Rect safeArea = Screen.safeArea;
            var logicalSafeArea = new Rect(
                safeArea.xMin / scale,
                (Screen.height - safeArea.yMax) / scale,
                safeArea.width / scale,
                safeArea.height / scale);

            if (expanded)
                DrawExpandedOverlay(logicalSafeArea);
            else
                DrawCollapsedOverlay(logicalSafeArea);
        }
        finally
        {
            GUI.matrix = previousMatrix;
        }
    }

    private void DrawExpandedOverlay(Rect safeArea)
    {
        const float margin = 8f;
        const float padding = 12f;
        const float titleHeight = 28f;
        const float buttonHeight = 48f;
        const float gap = 8f;

        float width = Mathf.Max(120f, Mathf.Min(620f, safeArea.width - margin * 2f));
        float height = Mathf.Max(140f, Mathf.Min(680f, safeArea.height - margin * 2f));
        var panel = new Rect(safeArea.x + margin, safeArea.y + margin, width, height);
        DrawPanelBackground(panel);

        string title = Time.unscaledTime < copiedFeedbackUntil
            ? "Runtime Diagnostics - copied and logged"
            : "Runtime Diagnostics";
        GUI.Label(
            new Rect(panel.x + padding, panel.y + padding, width - padding * 2f, titleHeight),
            title,
            titleStyle);

        float buttonsY = panel.yMax - padding - buttonHeight;
        var reportViewport = new Rect(
            panel.x + padding,
            panel.y + padding + titleHeight,
            width - padding * 2f,
            Mathf.Max(20f, buttonsY - gap - (panel.y + padding + titleHeight)));
        float contentWidth = Mathf.Max(80f, reportViewport.width - 18f);
        if (!Mathf.Approximately(contentWidth, measuredReportWidth))
        {
            measuredReportWidth = contentWidth;
            measuredReportHeight = reportStyle.CalcHeight(reportContent, contentWidth) + 4f;
        }
        float contentHeight = Mathf.Max(reportViewport.height, measuredReportHeight);
        reportScrollPosition = GUI.BeginScrollView(
            reportViewport,
            reportScrollPosition,
            new Rect(0f, 0f, contentWidth, contentHeight));
        GUI.Label(
            new Rect(0f, 0f, contentWidth, contentHeight),
            reportContent,
            reportStyle);
        GUI.EndScrollView();

        float buttonWidth = (width - padding * 2f - gap * 2f) / 3f;
        if (GUI.Button(
                new Rect(panel.x + padding, buttonsY, buttonWidth, buttonHeight),
                "Copy + Log",
                buttonStyle))
        {
            RefreshLottieRenderers();
            RebuildReport();
            GUIUtility.systemCopyBuffer = reportText;
            Debug.Log(reportText, this);
            copiedFeedbackUntil = Time.unscaledTime + 2f;
        }

        if (GUI.Button(
                new Rect(panel.x + padding + buttonWidth + gap,
                    buttonsY,
                    buttonWidth,
                    buttonHeight),
                "Reset Stats",
                buttonStyle))
        {
            ResetStatistics();
            RebuildReport();
        }

        if (GUI.Button(
                new Rect(panel.x + padding + (buttonWidth + gap) * 2f,
                    buttonsY,
                    buttonWidth,
                    buttonHeight),
                "Minimize",
                buttonStyle))
        {
            expanded = false;
        }
    }

    private void DrawCollapsedOverlay(Rect safeArea)
    {
        const float margin = 8f;
        const float padding = 10f;
        const float height = 60f;
        const float buttonWidth = 86f;

        float width = Mathf.Max(120f, Mathf.Min(340f, safeArea.width - margin * 2f));
        var panel = new Rect(safeArea.x + margin, safeArea.y + margin, width, height);
        DrawPanelBackground(panel);
        GUI.Label(
            new Rect(panel.x + padding,
                panel.y + padding,
                Mathf.Max(20f, width - buttonWidth - padding * 3f),
                height - padding * 2f),
            compactPerformanceText,
            reportStyle);
        if (GUI.Button(
                new Rect(panel.xMax - buttonWidth - padding,
                    panel.y + 6f,
                    buttonWidth,
                    height - 12f),
                "Details",
                buttonStyle))
        {
            RefreshLottieRenderers();
            nextLottieSearchTime = Time.unscaledTime +
                                   Mathf.Max(1f, lottieSearchIntervalSeconds);
            RebuildReport();
            expanded = true;
        }
    }

    private static void DrawPanelBackground(Rect panel)
    {
        Color previousColor = GUI.color;
        GUI.color = new Color(0.025f, 0.025f, 0.03f, 0.9f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill);
        GUI.color = previousColor;
    }

    private void EnsureStyles()
    {
        if (reportStyle != null)
            return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperLeft
        };
        titleStyle.normal.textColor = Color.white;

        reportStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            wordWrap = true,
            richText = false,
            alignment = TextAnchor.UpperLeft
        };
        reportStyle.normal.textColor = new Color(0.94f, 0.95f, 0.97f, 1f);

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
    }

    private static float CalculateUiScale()
    {
        if (Screen.dpi > 0f)
            return Mathf.Clamp(Screen.dpi / 160f, 1f, 3f);
        float sizeScale = Mathf.Min(Screen.width, Screen.height) / 720f;
        return Mathf.Clamp(sizeScale, 1f, 2f);
    }

    private void ResetStatistics()
    {
        ResetSampleWindow();
        totalElapsedSeconds = 0f;
        totalFrameCount = 0;
        sampledFramesPerSecond = 0f;
        sampledFrameMilliseconds = 0f;
        sampledWorstFrameMilliseconds = 0f;
        minimumFramesPerSecond = float.PositiveInfinity;
        maximumFramesPerSecond = 0f;
        worstFrameMillisecondsSinceReset = 0f;
        compactPerformanceText = "FPS: collecting first sample...";
    }

    private void ResetSampleWindow()
    {
        sampleElapsedSeconds = 0f;
        sampleWorstFrameSeconds = 0f;
        sampleFrameCount = 0;
    }

    private void RefreshLottieRenderers()
    {
        lottieRenderers = FindObjectsByType<LottieRenderer>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
    }

    private void RebuildReport()
    {
        reportBuilder.Clear();
        reportBuilder.Append("Captured: ")
            .Append(DateTime.UtcNow.ToString(
                "yyyy-MM-dd HH:mm:ss 'UTC'",
                InvariantCulture))
            .AppendLine();
        reportBuilder.Append("Uptime: ")
            .Append(FormatDuration(Time.realtimeSinceStartupAsDouble))
            .Append(" | Unity frames: ")
            .Append(Time.frameCount)
            .AppendLine();

        reportBuilder.AppendLine();
        reportBuilder.AppendLine("PERFORMANCE");
        if (sampledFramesPerSecond <= 0f)
        {
            reportBuilder.AppendLine("FPS: collecting first sample...");
        }
        else
        {
            float lifetimeFramesPerSecond = totalElapsedSeconds > 0f
                ? totalFrameCount / totalElapsedSeconds
                : 0f;
            reportBuilder.AppendFormat(
                InvariantCulture,
                "FPS: {0:0.0} | avg {1:0.0} | window min {2:0.0} | window max {3:0.0}\n",
                sampledFramesPerSecond,
                lifetimeFramesPerSecond,
                minimumFramesPerSecond,
                maximumFramesPerSecond);
            reportBuilder.AppendFormat(
                InvariantCulture,
                "Frame: {0:0.00} ms | window worst {1:0.00} ms | reset worst {2:0.00} ms\n",
                sampledFrameMilliseconds,
                sampledWorstFrameMilliseconds,
                worstFrameMillisecondsSinceReset);
        }

        int targetFrameRate = Application.targetFrameRate;
        reportBuilder.Append("Target FPS: ")
            .Append(FormatTargetFrameRate(targetFrameRate))
            .Append(" | vSync: ")
            .Append(QualitySettings.vSyncCount)
            .AppendLine();
        AppendThorVGProfilingReport();

        AppendLottieReport();
        AppendDisplayReport();
        AppendMemoryAndPowerReport();
        AppendBuildAndHardwareReport();

        reportText = reportBuilder.ToString();
        reportContent.text = reportText;
        measuredReportWidth = -1f;
    }

    private void AppendThorVGProfilingReport()
    {
        if (!thorVGEvaluateRecorder.Valid || thorVGEvaluateRecorder.Count == 0)
        {
            reportBuilder.AppendLine("ThorVG timing: unavailable");
            return;
        }

        reportBuilder.AppendFormat(
            InvariantCulture,
            "ThorVG (all native renderers, last frame): work {0:0.00} ms | " +
            "target {1:0.00} | set {2:0.00} | update {3:0.00} | draw {4:0.00} | " +
            "sync {5:0.00} | main wait {6:0.00} | upload {7:0.00}\n",
            ProfilerMilliseconds(thorVGEvaluateRecorder),
            ProfilerMilliseconds(thorVGTargetRecorder),
            ProfilerMilliseconds(thorVGSetFrameRecorder),
            ProfilerMilliseconds(thorVGUpdateRecorder),
            ProfilerMilliseconds(thorVGDrawRecorder),
            ProfilerMilliseconds(thorVGSyncRecorder),
            ProfilerMilliseconds(thorVGWaitRecorder),
            ProfilerMilliseconds(thorVGUploadRecorder));
    }

    private void InitializeProfilingRecorders()
    {
        thorVGEvaluateRecorder = StartProfilingRecorder("Lottie.ThorVG.Evaluate");
        thorVGTargetRecorder = StartProfilingRecorder("Lottie.ThorVG.Target");
        thorVGSetFrameRecorder = StartProfilingRecorder("Lottie.ThorVG.SetFrame");
        thorVGUpdateRecorder = StartProfilingRecorder("Lottie.ThorVG.Update");
        thorVGDrawRecorder = StartProfilingRecorder("Lottie.ThorVG.Draw");
        thorVGSyncRecorder = StartProfilingRecorder("Lottie.ThorVG.Sync");
        thorVGWaitRecorder = StartProfilingRecorder("Lottie.ThorVG.Wait");
        thorVGUploadRecorder = StartProfilingRecorder("Lottie.ThorVG.TextureApply");
        profilingRecordersInitialized = true;
    }

    private static ProfilerRecorder StartProfilingRecorder(string markerName)
    {
        return ProfilerRecorder.StartNew(
            ProfilerCategory.Scripts,
            markerName,
            ProfilingSampleCapacity,
            ProfilerRecorderOptions.Default |
            ProfilerRecorderOptions.SumAllSamplesInFrame);
    }

    private static double ProfilerMilliseconds(ProfilerRecorder recorder)
    {
        return recorder.Valid && recorder.Count > 0
            ? recorder.LastValue * 0.000001d
            : 0d;
    }

    private void AppendLottieReport()
    {
        int activeCount = 0;
        int nativeCount = 0;
        int meshCount = 0;
        int noValidAssetCount = 0;
        for (var index = 0; index < lottieRenderers.Length; index++)
        {
            LottieRenderer renderer = lottieRenderers[index];
            if (renderer == null || !renderer.isActiveAndEnabled)
                continue;
            activeCount++;
            if (renderer.Asset == null || !renderer.Asset.IsValid)
            {
                noValidAssetCount++;
                continue;
            }
            if (renderer.ActiveRenderPath == RenderPath.Native)
                nativeCount++;
            else
                meshCount++;
        }

        reportBuilder.AppendLine();
        reportBuilder.AppendLine("LOTTIE");
        reportBuilder.AppendFormat(
            InvariantCulture,
            "Active renderers: {0} | Native {1} | Mesh {2} | no valid asset {3}\n",
            activeCount,
            nativeCount,
            meshCount,
            noValidAssetCount);

        int detailedCount = 0;
        for (var index = 0; index < lottieRenderers.Length; index++)
        {
            LottieRenderer renderer = lottieRenderers[index];
            if (renderer == null || !renderer.isActiveAndEnabled)
                continue;
            if (detailedCount >= MaximumDetailedLottieRenderers)
                break;

            LottieAsset asset = renderer.Asset;
            string animationName = asset == null
                ? "no asset"
                : string.IsNullOrEmpty(asset.AnimationName) ? asset.name : asset.AnimationName;
            reportBuilder.Append("- ")
                .Append(renderer.name)
                .Append(": ")
                .Append(animationName);

            if (asset == null || !asset.IsValid)
            {
                reportBuilder.Append(asset == null ? " | no asset" : " | invalid asset")
                    .AppendLine();
                detailedCount++;
                continue;
            }

            reportBuilder.Append(" | ")
                .Append(renderer.ActiveRenderPath)
                .Append(" (pref ")
                .Append(renderer.BackendPreference)
                .Append(") | ")
                .Append(renderer.IsPlaying ? "playing" : "stopped");

            reportBuilder.AppendFormat(
                InvariantCulture,
                " | logical {0}x{1} @ {2:0.###} fps",
                asset.Width,
                asset.Height,
                asset.FrameRate);

            Vector2Int requestedTextureSize = asset.RequestedNativeTextureSize;
            reportBuilder.AppendFormat(
                InvariantCulture,
                " | native scale {0:0.###} | requested texture {1}x{2}",
                asset.NativeRenderScale,
                requestedTextureSize.x,
                requestedTextureSize.y);

            Texture outputTexture = null;
            MeshRenderer meshRenderer = renderer.GetComponent<MeshRenderer>();
            if (renderer.ActiveRenderPath == RenderPath.Native && meshRenderer != null)
            {
                rendererProperties.Clear();
                meshRenderer.GetPropertyBlock(rendererProperties);
                outputTexture = rendererProperties.GetTexture(MainTexturePropertyId);
            }
            if (outputTexture != null)
            {
                reportBuilder.Append(" | effective texture ")
                    .Append(outputTexture.width)
                    .Append('x')
                    .Append(outputTexture.height);
            }
            else
            {
                reportBuilder.Append(" | effective texture unavailable | vertices ")
                    .Append(renderer.VertexCount);
            }
            reportBuilder.AppendLine();
            detailedCount++;
        }

        if (activeCount > detailedCount)
        {
            reportBuilder.Append("- ... ")
                .Append(activeCount - detailedCount)
                .AppendLine(" more active renderer(s)");
        }
    }

    private void AppendDisplayReport()
    {
        Resolution resolution = Screen.currentResolution;
        double refreshRate = resolution.refreshRateRatio.value;
        Rect safeArea = Screen.safeArea;
        int qualityIndex = QualitySettings.GetQualityLevel();
        string[] qualityNames = QualitySettings.names;
        string qualityName = qualityIndex >= 0 && qualityIndex < qualityNames.Length
            ? qualityNames[qualityIndex]
            : qualityIndex.ToString(InvariantCulture);
        RenderPipelineAsset renderPipeline = GraphicsSettings.currentRenderPipeline;
        var universalRenderPipeline = renderPipeline as UniversalRenderPipelineAsset;

        reportBuilder.AppendLine();
        reportBuilder.AppendLine("DISPLAY / QUALITY");
        reportBuilder.Append(Screen.width)
            .Append('x')
            .Append(Screen.height)
            .Append(" | refresh ")
            .Append(refreshRate > 0d
                ? refreshRate.ToString("0.###", InvariantCulture) + " Hz"
                : "unavailable")
            .Append(" | DPI ")
            .Append(Screen.dpi > 0f
                ? Screen.dpi.ToString("0.#", InvariantCulture)
                : "unavailable")
            .Append(" | ")
            .Append(Screen.orientation)
            .AppendLine();
        reportBuilder.AppendFormat(
            InvariantCulture,
            "Safe area: {0:0}x{1:0} at ({2:0},{3:0})\n",
            safeArea.width,
            safeArea.height,
            safeArea.x,
            safeArea.y);
        reportBuilder.Append("Quality: ")
            .Append(qualityName)
            .Append(" | MSAA ")
            .Append(QualitySettings.antiAliasing == 0
                ? "off"
                : QualitySettings.antiAliasing.ToString(InvariantCulture) + "x")
            .Append(" | ")
            .Append(QualitySettings.activeColorSpace)
            .AppendLine();
        reportBuilder.Append("Render pipeline: ")
            .Append(renderPipeline != null ? renderPipeline.name : "Built-in");
        if (universalRenderPipeline != null)
        {
            reportBuilder.Append(" | URP render scale ")
                .Append(universalRenderPipeline.renderScale.ToString("0.###", InvariantCulture));
        }
        reportBuilder.AppendLine();
        reportBuilder.AppendFormat(
            InvariantCulture,
            "Dynamic buffer scale: {0:0.###}x{1:0.###}\n",
            ScalableBufferManager.widthScaleFactor,
            ScalableBufferManager.heightScaleFactor);
    }

    private void AppendMemoryAndPowerReport()
    {
        long unityAllocated = Profiler.GetTotalAllocatedMemoryLong();
        long unityReserved = Profiler.GetTotalReservedMemoryLong();
        long managedUsed = Profiler.GetMonoUsedSizeLong();
        long managedHeap = Profiler.GetMonoHeapSizeLong();

        reportBuilder.AppendLine();
        reportBuilder.AppendLine("MEMORY / POWER");
        reportBuilder.Append("Unity allocated: ")
            .Append(FormatBytes(unityAllocated))
            .Append(" | reserved: ")
            .Append(FormatBytes(unityReserved))
            .AppendLine();
        reportBuilder.Append("Managed used: ")
            .Append(FormatBytes(managedUsed))
            .Append(" | heap: ")
            .Append(FormatBytes(managedHeap))
            .AppendLine();
        reportBuilder.Append("System RAM: ")
            .Append(FormatReportedMegabytes(SystemInfo.systemMemorySize))
            .Append(" | GPU memory: ")
            .Append(FormatReportedMegabytes(SystemInfo.graphicsMemorySize))
            .AppendLine();

        float batteryLevel = SystemInfo.batteryLevel;
        reportBuilder.Append("Battery: ");
        if (batteryLevel < 0f)
        {
            reportBuilder.AppendLine("unavailable");
        }
        else
        {
            reportBuilder.Append((batteryLevel * 100f).ToString("0", InvariantCulture))
                .Append("% | ")
                .Append(SystemInfo.batteryStatus)
                .AppendLine();
        }
    }

    private void AppendBuildAndHardwareReport()
    {
        string buildGuid = string.IsNullOrEmpty(Application.buildGUID)
            ? "unavailable"
            : Application.buildGUID;
        string activeScene = SceneManager.GetActiveScene().name;

        reportBuilder.AppendLine();
        reportBuilder.AppendLine("BUILD / DEVICE");
        reportBuilder.Append(Application.productName)
            .Append(' ')
            .Append(Application.version)
            .Append(" | ")
            .Append(Debug.isDebugBuild ? "Development" : "Release")
            .Append(" | ")
            .Append(ScriptingBackend)
            .AppendLine();
        reportBuilder.Append("Identifier: ")
            .Append(NonEmpty(Application.identifier))
            .Append(" | build GUID: ")
            .Append(buildGuid)
            .AppendLine();
        reportBuilder.Append("Unity: ")
            .Append(Application.unityVersion)
            .Append(" | platform: ")
            .Append(Application.platform)
            .Append(" | scene: ")
            .Append(NonEmpty(activeScene))
            .AppendLine();
        reportBuilder.Append("Device: ")
            .Append(NonEmpty(SystemInfo.deviceModel))
            .Append(" | OS: ")
            .Append(NonEmpty(SystemInfo.operatingSystem))
            .AppendLine();
        reportBuilder.Append("CPU: ")
            .Append(NonEmpty(SystemInfo.processorType))
            .Append(" | cores ")
            .Append(SystemInfo.processorCount)
            .Append(" | reported ")
            .Append(SystemInfo.processorFrequency > 0
                ? SystemInfo.processorFrequency.ToString(InvariantCulture) + " MHz"
                : "frequency unavailable")
            .AppendLine();
        reportBuilder.Append("GPU: ")
            .Append(NonEmpty(SystemInfo.graphicsDeviceVendor))
            .Append(' ')
            .Append(NonEmpty(SystemInfo.graphicsDeviceName))
            .Append(" | ")
            .Append(SystemInfo.graphicsDeviceType)
            .AppendLine();
        reportBuilder.Append("Graphics API: ")
            .Append(NonEmpty(SystemInfo.graphicsDeviceVersion))
            .Append(" | shader ")
            .Append((SystemInfo.graphicsShaderLevel / 10f).ToString("0.0", InvariantCulture))
            .Append(" | max texture ")
            .Append(SystemInfo.maxTextureSize)
            .AppendLine();
        reportBuilder.Append("Rendering: ")
            .Append(SystemInfo.renderingThreadingMode)
            .Append(" | multithreaded ")
            .Append(SystemInfo.graphicsMultiThreaded)
            .Append(" | compute ")
            .Append(SystemInfo.supportsComputeShaders)
            .AppendLine();
    }

    private static string FormatTargetFrameRate(int targetFrameRate)
    {
        if (targetFrameRate >= 0)
            return targetFrameRate.ToString(InvariantCulture);
#if UNITY_ANDROID || UNITY_IOS
        return "-1 (mobile default, normally 30)";
#else
        return "-1 (platform default)";
#endif
    }

    private static string FormatDuration(double seconds)
    {
        TimeSpan duration = TimeSpan.FromSeconds(Math.Max(0d, seconds));
        if (duration.TotalDays >= 1d)
        {
            return string.Format(
                InvariantCulture,
                "{0}d {1:00}:{2:00}:{3:00}",
                (int)duration.TotalDays,
                duration.Hours,
                duration.Minutes,
                duration.Seconds);
        }
        return string.Format(
            InvariantCulture,
            "{0:00}:{1:00}:{2:00}",
            duration.Hours,
            duration.Minutes,
            duration.Seconds);
    }

    private static string FormatBytes(long bytes)
    {
        return bytes > 0
            ? (bytes / Megabyte).ToString("0.0", InvariantCulture) + " MB"
            : "unavailable";
    }

    private static string FormatReportedMegabytes(int megabytes)
    {
        return megabytes > 0
            ? megabytes.ToString(InvariantCulture) + " MB reported"
            : "unavailable";
    }

    private static string NonEmpty(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "unavailable" : value;
    }

    private static string ScriptingBackend
    {
        get
        {
#if ENABLE_IL2CPP
            return "IL2CPP";
#elif ENABLE_MONO
            return "Mono";
#else
            return "Unknown backend";
#endif
        }
    }
}
