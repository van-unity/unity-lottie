#if UNITY_EDITOR_OSX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieUguiFeasibilityTests
    {
        private const int FrameCount = 60;
        private const int InstanceCount = 25;
        private const int VerticesPerFrame = 1024;
        private const int IndicesPerFrame = 1536;
        private const int LottieVertexStride = 36;

        private readonly List<Object> ownedObjects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int index = ownedObjects.Count - 1; index >= 0; index--)
            {
                if (ownedObjects[index] != null)
                    Object.DestroyImmediate(ownedObjects[index]);
            }
            ownedObjects.Clear();
        }

        [Test]
        public void CanvasSubmissionPreservesLottieChannelsAndUInt32Indices()
        {
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            canvas.additionalShaderChannels =
                AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.TexCoord2 |
                AdditionalCanvasShaderChannels.TexCoord3;
            CanvasRenderer renderer = CreateRenderer(canvas.transform);
            Mesh mesh = CreateChannelMesh(70000);

            renderer.SetMesh(mesh);
            Canvas.ForceUpdateCanvases();

            Mesh submitted = renderer.GetMesh();
            Assert.That(submitted, Is.Not.Null);
            Assert.That(submitted.vertexCount, Is.EqualTo(70000));
            Assert.That(submitted.indexFormat, Is.EqualTo(IndexFormat.UInt32));
            Assert.That(submitted.GetIndexCount(0), Is.EqualTo(3));
            Assert.That(submitted.GetIndexStart(0), Is.Zero);
            Assert.That(submitted.GetIndices(0)[2], Is.EqualTo(69999));
            for (int channel = 1; channel <= 4; channel++)
            {
                var values = new List<Vector4>();
                submitted.GetUVs(channel, values);
                Assert.That(values.Count, Is.EqualTo(70000), $"TEXCOORD{channel} was repacked or dropped.");
                Assert.That(values[69999].x, Is.EqualTo(channel + 0.75f).Within(0.0001f));
            }

            Assert.That(mesh.isReadable, Is.True, "Canvas meshes must retain their CPU copy.");
            renderer.Clear();
            mesh.UploadMeshData(true);
            Assert.That(mesh.isReadable, Is.False, "The read/write probe did not discard its CPU copy.");
        }

        [Test]
        public void InPlaceVertexUploadRequiresSecondSetMeshOnUnity6003()
        {
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            CanvasRenderer renderer = CreateRenderer(canvas.transform);
            Mesh mesh = CreateFrameMesh(0f, true);
            renderer.SetMesh(mesh);
            Canvas.ForceUpdateCanvases();

            var vertices = new NativeArray<Vector3>(mesh.vertices, Allocator.Temp);
            try
            {
                vertices[0] = new Vector3(123f, 45f, 0f);
                mesh.SetVertexBufferData(
                    vertices,
                    0,
                    0,
                    vertices.Length,
                    0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            finally
            {
                vertices.Dispose();
            }
            Canvas.ForceUpdateCanvases();

            Mesh submitted = renderer.GetMesh();
            Assert.That(submitted.vertices[0].x, Is.Zero);
            Assert.That(submitted.vertices[0].y, Is.Zero);

            renderer.SetMesh(mesh);
            Canvas.ForceUpdateCanvases();
            submitted = renderer.GetMesh();
            Assert.That(submitted.vertices[0].x, Is.EqualTo(123f).Within(0.0001f));
            Assert.That(submitted.vertices[0].y, Is.EqualTo(45f).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator DirectReadableMeshesSubmitInAllCanvasRenderModes()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Canvas render-mode evidence requires a graphics device.");

            var cameraObject = Own(new GameObject("UGUI feasibility camera"));
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 100f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.transform.position = new Vector3(0f, 0f, -10f);

            RenderMode[] modes =
            {
                RenderMode.ScreenSpaceOverlay,
                RenderMode.ScreenSpaceCamera,
                RenderMode.WorldSpace
            };
            for (int index = 0; index < modes.Length; index++)
            {
                RenderMode mode = modes[index];
                Canvas canvas = CreateCanvas(mode, mode == RenderMode.ScreenSpaceOverlay ? null : camera);
                CanvasRenderer renderer = CreateRenderer(canvas.transform);
                Mesh mesh = CreateFrameMesh(index, false);
                Material material = CreateUiMaterial($"UGUI feasibility {mode}");
                renderer.SetMaterial(material, Texture2D.whiteTexture);
                renderer.SetMesh(mesh);
                Canvas.ForceUpdateCanvases();
                yield return null;

                Assert.That(canvas.rootCanvas.renderMode, Is.EqualTo(mode));
                Assert.That(renderer.materialCount, Is.EqualTo(1));
                Assert.That(renderer.GetMaterial(), Is.SameAs(material));
                Assert.That(renderer.GetMesh().vertexCount, Is.EqualTo(VerticesPerFrame));
                Assert.That(renderer.GetInheritedAlpha(), Is.EqualTo(1f).Within(0.0001f));
            }

            Debug.Log(
                $"UGUI_TASK1_RENDER_MODES graphics={SystemInfo.graphicsDeviceType}; " +
                $"device={SystemInfo.graphicsDeviceName}; modes=Overlay,Camera,World; result=accepted");
        }

        [Test]
        public void MeasuredStrategiesExposeTimeMemoryUploadAndDirtyTradeoffs()
        {
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            Material sharedMaterial = CreateUiMaterial("UGUI feasibility shared material");
            Mesh aggregate = CreateAggregateMesh();
            var cachedFrames = new Mesh[FrameCount];
            for (int frame = 0; frame < FrameCount; frame++)
                cachedFrames[frame] = CreateFrameMesh(frame, false);

            var renderers = new CanvasRenderer[InstanceCount];
            var dynamicMeshes = new Mesh[InstanceCount];
            var aggregateMaterials = new Material[InstanceCount];
            for (int instance = 0; instance < InstanceCount; instance++)
            {
                renderers[instance] = CreateRenderer(canvas.transform);
                dynamicMeshes[instance] = CreateFrameMesh(instance, true);
                aggregateMaterials[instance] = Own(new Material(sharedMaterial)
                {
                    name = $"Aggregate frame state {instance}"
                });
                renderers[instance].SetMesh(cachedFrames[0]);
                renderers[instance].SetMaterial(sharedMaterial, Texture2D.whiteTexture);
            }

            using var dynamicVertices = CreateDynamicVertices();
            RunAggregateUpdates(renderers, aggregateMaterials, 2);
            RunCachedUpdates(renderers, cachedFrames, 2);
            RunDynamicUpdates(renderers, dynamicMeshes, dynamicVertices, 2);

            for (int instance = 0; instance < renderers.Length; instance++)
                renderers[instance].SetMesh(aggregate);
            Measurement aggregateResult = Measure(
                () => RunAggregateUpdates(renderers, aggregateMaterials, FrameCount),
                RuntimeBytes(aggregate) + RuntimeBytes(aggregateMaterials));
            Measurement cachedResult = Measure(
                () => RunCachedUpdates(renderers, cachedFrames, FrameCount),
                RuntimeBytes(cachedFrames) + RuntimeBytes(sharedMaterial));
            Measurement dynamicResult = Measure(
                () => RunDynamicUpdates(renderers, dynamicMeshes, dynamicVertices, FrameCount),
                RuntimeBytes(dynamicMeshes) + RuntimeBytes(sharedMaterial));

            long perFrameBytes =
                (long)VerticesPerFrame * LottieVertexStride +
                (long)IndicesPerFrame * sizeof(ushort);
            long aggregateBytes = perFrameBytes * FrameCount;
            long cachedWorstCaseBytes = aggregateBytes;
            long dynamicBytes = perFrameBytes * InstanceCount;
            long cachedUploadPerNewFrame = perFrameBytes;
            long dynamicUploadPerFrame = perFrameBytes * InstanceCount;

            Assert.That(aggregateResult.AllocatedBytes, Is.Zero);
            Assert.That(cachedResult.AllocatedBytes, Is.Zero);
            Assert.That(dynamicResult.AllocatedBytes, Is.Zero);
            Assert.That(aggregateMaterials.Length, Is.EqualTo(InstanceCount));
            Assert.That(cachedFrames.Length, Is.EqualTo(FrameCount));
            Assert.That(dynamicMeshes.Length, Is.EqualTo(InstanceCount));
            Assert.That(dynamicBytes, Is.LessThan(aggregateBytes));
            Assert.That(cachedUploadPerNewFrame, Is.LessThan(dynamicUploadPerFrame));

            Debug.Log(
                "UGUI_TASK1_MEASUREMENT " +
                $"aggregate_us={aggregateResult.Microseconds};aggregate_gc={aggregateResult.AllocatedBytes};" +
                $"aggregate_runtime_bytes={aggregateResult.RuntimeBytes};aggregate_model_bytes={aggregateBytes};" +
                $"aggregate_mesh_upload_per_frame=0;aggregate_materials={InstanceCount};aggregate_setmesh={InstanceCount};" +
                $"aggregate_material_updates={InstanceCount * FrameCount};" +
                $"aggregate_rebuild_requests={aggregateResult.RebuildRequests}; " +
                $"cached_us={cachedResult.Microseconds};cached_gc={cachedResult.AllocatedBytes};" +
                $"cached_runtime_bytes={cachedResult.RuntimeBytes};cached_model_worst_bytes={cachedWorstCaseBytes};" +
                $"cached_upload_per_new_frame={cachedUploadPerNewFrame};cached_materials=1;cached_setmesh={InstanceCount * FrameCount};" +
                $"cached_rebuild_requests={cachedResult.RebuildRequests}; " +
                $"dynamic_us={dynamicResult.Microseconds};dynamic_gc={dynamicResult.AllocatedBytes};" +
                $"dynamic_runtime_bytes={dynamicResult.RuntimeBytes};dynamic_model_bytes={dynamicBytes};" +
                $"dynamic_upload_per_frame={dynamicUploadPerFrame};dynamic_materials=1;dynamic_setmesh={InstanceCount * FrameCount};" +
                $"dynamic_rebuild_requests={dynamicResult.RebuildRequests}");
        }

        [UnityTest]
        public IEnumerator MaterialIdentityControlsCanvasBatchesAndSetPasses()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Canvas batch evidence requires a graphics device.");

            var cameraObject = Own(new GameObject("UGUI batch camera"));
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            var target = Own(new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32));
            Assert.That(target.Create(), Is.True);
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            Material sharedMaterial = CreateUiMaterial("UGUI batch shared material");
            Mesh mesh = CreateFrameMesh(0f, false);
            var renderers = new CanvasRenderer[InstanceCount];
            var uniqueMaterials = new Material[InstanceCount];
            for (int index = 0; index < InstanceCount; index++)
            {
                renderers[index] = CreateRenderer(canvas.transform);
                renderers[index].SetMesh(mesh);
                uniqueMaterials[index] = Own(new Material(sharedMaterial)
                {
                    name = $"UGUI batch unique material {index}"
                });
                renderers[index].SetMaterial(uniqueMaterials[index], Texture2D.whiteTexture);
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            yield return null;
            int uniqueBatches = UnityStats.batches;
            int uniqueSetPasses = UnityStats.setPassCalls;

            for (int index = 0; index < renderers.Length; index++)
                renderers[index].SetMaterial(sharedMaterial, Texture2D.whiteTexture);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            yield return null;
            int sharedBatches = UnityStats.batches;
            int sharedSetPasses = UnityStats.setPassCalls;

            Assert.That(uniqueBatches, Is.GreaterThan(sharedBatches));
            Assert.That(uniqueSetPasses, Is.GreaterThanOrEqualTo(sharedSetPasses));
            Debug.Log(
                "UGUI_TASK1_BATCHES " +
                $"unique_material_batches={uniqueBatches};unique_material_setpasses={uniqueSetPasses};" +
                $"shared_material_batches={sharedBatches};shared_material_setpasses={sharedSetPasses}");
        }

        [Test]
        public void UguiDependencyAndPublicBaseTypeArePresent()
        {
            Assert.That(typeof(MaskableGraphic).Assembly.GetName().Name, Is.EqualTo("UnityEngine.UI"));
            Assert.That(UnityEngine.UI.CanvasUpdate.PreRender, Is.Not.EqualTo(UnityEngine.UI.CanvasUpdate.Layout));
        }

        private Measurement Measure(Action action, long runtimeBytes)
        {
            GC.Collect();
            action();
            int rebuildRequests = 0;
            CanvasRenderer.OnRequestRebuild onRequestRebuild = () => rebuildRequests++;
            CanvasRenderer.onRequestRebuild += onRequestRebuild;
            long before = GC.GetAllocatedBytesForCurrentThread();
            var stopwatch = Stopwatch.StartNew();
            try
            {
                action();
                stopwatch.Stop();
            }
            finally
            {
                CanvasRenderer.onRequestRebuild -= onRequestRebuild;
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            long microseconds = stopwatch.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            return new Measurement(microseconds, allocated, runtimeBytes, rebuildRequests);
        }

        private static void RunAggregateUpdates(
            CanvasRenderer[] renderers,
            Material[] materials,
            int frameCount)
        {
            for (int frame = 0; frame < frameCount; frame++)
            {
                for (int instance = 0; instance < renderers.Length; instance++)
                {
                    materials[instance].SetFloat("_LottieFrame", (frame + instance) % FrameCount);
                    renderers[instance].SetMaterial(materials[instance], Texture2D.whiteTexture);
                }
            }
        }

        private static void RunCachedUpdates(
            CanvasRenderer[] renderers,
            Mesh[] cachedFrames,
            int frameCount)
        {
            for (int frame = 0; frame < frameCount; frame++)
            {
                for (int instance = 0; instance < renderers.Length; instance++)
                    renderers[instance].SetMesh(cachedFrames[(frame + instance) % cachedFrames.Length]);
            }
        }

        private static void RunDynamicUpdates(
            CanvasRenderer[] renderers,
            Mesh[] dynamicMeshes,
            NativeArray<Vector3> vertices,
            int frameCount)
        {
            for (int frame = 0; frame < frameCount; frame++)
            {
                vertices[0] = new Vector3(frame, 0f, 0f);
                for (int instance = 0; instance < renderers.Length; instance++)
                {
                    Mesh mesh = dynamicMeshes[instance];
                    mesh.SetVertexBufferData(
                        vertices,
                        0,
                        0,
                        vertices.Length,
                        0,
                        MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                    renderers[instance].SetMesh(mesh);
                }
            }
        }

        private NativeArray<Vector3> CreateDynamicVertices()
        {
            var vertices = new NativeArray<Vector3>(
                VerticesPerFrame,
                Allocator.Temp,
                NativeArrayOptions.UninitializedMemory);
            for (int index = 0; index < vertices.Length; index++)
                vertices[index] = Position(index, 0f);
            return vertices;
        }

        private Mesh CreateAggregateMesh()
        {
            int vertexCount = VerticesPerFrame * FrameCount;
            var vertices = new Vector3[vertexCount];
            var indices = new int[IndicesPerFrame * FrameCount];
            for (int frame = 0; frame < FrameCount; frame++)
            {
                int vertexStart = frame * VerticesPerFrame;
                for (int index = 0; index < VerticesPerFrame; index++)
                    vertices[vertexStart + index] = Position(index, frame);
                FillIndices(indices, frame * IndicesPerFrame, vertexStart);
            }
            var mesh = Own(new Mesh
            {
                name = "UGUI aggregate feasibility mesh",
                indexFormat = IndexFormat.UInt16,
                vertices = vertices,
                triangles = indices,
                bounds = new Bounds(Vector3.zero, Vector3.one * 10000f)
            });
            return mesh;
        }

        private Mesh CreateFrameMesh(float offset, bool dynamic)
        {
            var vertices = new Vector3[VerticesPerFrame];
            var indices = new int[IndicesPerFrame];
            for (int index = 0; index < vertices.Length; index++)
                vertices[index] = Position(index, offset);
            FillIndices(indices, 0, 0);
            var mesh = Own(new Mesh
            {
                name = $"UGUI frame feasibility mesh {offset}",
                indexFormat = IndexFormat.UInt16,
                vertices = vertices,
                triangles = indices,
                bounds = new Bounds(Vector3.zero, Vector3.one * 10000f)
            });
            if (dynamic)
                mesh.MarkDynamic();
            return mesh;
        }

        private Mesh CreateChannelMesh(int vertexCount)
        {
            var positions = new List<Vector3>(vertexCount);
            var colors = new List<Color32>(vertexCount);
            var channels = new List<Vector4>[5];
            for (int channel = 0; channel < channels.Length; channel++)
                channels[channel] = new List<Vector4>(vertexCount);
            for (int index = 0; index < vertexCount; index++)
            {
                positions.Add(new Vector3(index, index % 17, 0f));
                colors.Add(new Color32((byte)index, 100, 200, 255));
                for (int channel = 0; channel < channels.Length; channel++)
                    channels[channel].Add(new Vector4(channel + 0.75f, index, -index, 1f));
            }
            var mesh = Own(new Mesh
            {
                name = "UGUI channel feasibility mesh",
                indexFormat = IndexFormat.UInt32
            });
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            for (int channel = 0; channel < channels.Length; channel++)
                mesh.SetUVs(channel, channels[channel]);
            mesh.SetIndices(new[] { 0, 65536, vertexCount - 1 }, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * vertexCount * 2f);
            return mesh;
        }

        private Canvas CreateCanvas(RenderMode mode, Camera camera)
        {
            var gameObject = Own(new GameObject($"UGUI feasibility {mode}", typeof(RectTransform)));
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = mode;
            canvas.worldCamera = camera;
            if (mode != RenderMode.ScreenSpaceOverlay)
                canvas.planeDistance = 1f;
            if (mode == RenderMode.WorldSpace)
            {
                var rect = (RectTransform)gameObject.transform;
                rect.sizeDelta = new Vector2(200f, 200f);
                rect.localScale = Vector3.one * 0.01f;
            }
            return canvas;
        }

        private CanvasRenderer CreateRenderer(Transform parent)
        {
            var gameObject = Own(new GameObject(
                "UGUI feasibility renderer",
                typeof(RectTransform),
                typeof(CanvasRenderer)));
            gameObject.transform.SetParent(parent, false);
            var rect = (RectTransform)gameObject.transform;
            rect.sizeDelta = new Vector2(100f, 100f);
            return gameObject.GetComponent<CanvasRenderer>();
        }

        private Material CreateUiMaterial(string name)
        {
            Shader shader = Shader.Find("UI/Default");
            Assert.That(shader, Is.Not.Null, "Unity's built-in UGUI shader is unavailable.");
            return Own(new Material(shader) { name = name });
        }

        private static Vector3 Position(int index, float offset)
        {
            return new Vector3(index % 32 + offset, index / 32, 0f);
        }

        private static void FillIndices(int[] indices, int indexStart, int vertexStart)
        {
            for (int index = 0; index < IndicesPerFrame; index += 3)
            {
                int vertex = vertexStart + index % (VerticesPerFrame - 2);
                indices[indexStart + index] = vertex;
                indices[indexStart + index + 1] = vertex + 1;
                indices[indexStart + index + 2] = vertex + 2;
            }
        }

        private static long RuntimeBytes(Object value)
        {
            return value == null ? 0L : Profiler.GetRuntimeMemorySizeLong(value);
        }

        private static long RuntimeBytes<T>(T[] values) where T : Object
        {
            long total = 0L;
            for (int index = 0; index < values.Length; index++)
                total += RuntimeBytes(values[index]);
            return total;
        }

        private T Own<T>(T value) where T : Object
        {
            ownedObjects.Add(value);
            return value;
        }

        private readonly struct Measurement
        {
            internal long Microseconds { get; }
            internal long AllocatedBytes { get; }
            internal long RuntimeBytes { get; }
            internal int RebuildRequests { get; }

            internal Measurement(
                long microseconds,
                long allocatedBytes,
                long runtimeBytes,
                int rebuildRequests)
            {
                Microseconds = microseconds;
                AllocatedBytes = allocatedBytes;
                RuntimeBytes = runtimeBytes;
                RebuildRequests = rebuildRequests;
            }
        }
    }
}
#endif
