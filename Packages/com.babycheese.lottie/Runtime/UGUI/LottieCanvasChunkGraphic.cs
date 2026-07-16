using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace BabyCheese.Lottie.UGUI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    internal sealed class LottieCanvasChunkGraphic : MaskableGraphic
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker SetMeshMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.CanvasRenderer.SetMesh");
        private static readonly ProfilerMarker TextureSubmissionMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.UGUI.MaterialTextureSubmission");
        private static int profiledSetMeshCount;
        private static int profiledVertexDirtyCount;
        private static int profiledMaterialDirtyCount;
        private static int profiledLayoutDirtyCount;
        private static int profiledTextureSubmissionCount;
#endif

        private Mesh directMesh;
        private Texture directTexture;

        internal int MeshSubmissionCount { get; private set; }
        internal int TextureSubmissionCount { get; private set; }
        internal int VertexDirtyCount { get; private set; }
        internal int MaterialDirtyCount { get; private set; }
        internal int LayoutDirtyCount { get; private set; }
        internal Mesh DirectMesh => directMesh;
        public override Texture mainTexture => directTexture != null
            ? directTexture
            : base.mainTexture;

        internal void SetDirectMesh(Mesh mesh)
        {
            if (directMesh == mesh)
                return;
            directMesh = mesh;
            SubmitMesh();
        }

        internal void ResubmitMesh()
        {
            SubmitMesh();
        }

        internal void SetDirectTexture(Texture texture)
        {
            if (directTexture == texture)
                return;
#if ENABLE_PROFILER
            using (TextureSubmissionMarker.Auto())
#endif
            {
                directTexture = texture;
                TextureSubmissionCount++;
                SetMaterialDirty();
            }
            RecordTextureSubmission();
        }

        internal void ClearDirectTexture()
        {
            SetDirectTexture(null);
        }

        internal void ClearDirectMesh()
        {
            if (directMesh == null)
                return;
            directMesh = null;
            canvasRenderer.Clear();
        }

        public override void Rebuild(CanvasUpdate update)
        {
            base.Rebuild(update);
            if (update == CanvasUpdate.PreRender && directMesh != null)
                SubmitMesh();
        }

        public override void SetVerticesDirty()
        {
            VertexDirtyCount++;
            RecordVertexDirty();
            base.SetVerticesDirty();
        }

        public override void SetMaterialDirty()
        {
            MaterialDirtyCount++;
            RecordMaterialDirty();
            base.SetMaterialDirty();
        }

        public override void SetLayoutDirty()
        {
            LayoutDirtyCount++;
            RecordLayoutDirty();
            base.SetLayoutDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
        }

        private void SubmitMesh()
        {
            if (directMesh == null || !isActiveAndEnabled)
                return;
#if ENABLE_PROFILER
            using (SetMeshMarker.Auto())
#endif
                canvasRenderer.SetMesh(directMesh);
            MeshSubmissionCount++;
            RecordSetMesh();
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordSetMesh()
        {
#if ENABLE_PROFILER
            profiledSetMeshCount++;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordVertexDirty()
        {
#if ENABLE_PROFILER
            profiledVertexDirtyCount++;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordMaterialDirty()
        {
#if ENABLE_PROFILER
            profiledMaterialDirtyCount++;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordLayoutDirty()
        {
#if ENABLE_PROFILER
            profiledLayoutDirtyCount++;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordTextureSubmission()
        {
#if ENABLE_PROFILER
            profiledTextureSubmissionCount++;
#endif
        }
    }
}
