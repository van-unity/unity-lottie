using UnityEngine;
using UnityEngine.UI;

namespace BabyCheese.Lottie.UGUI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    internal sealed class LottieCanvasChunkGraphic : MaskableGraphic
    {
        private Mesh directMesh;
        private Texture directTexture;

        internal int MeshSubmissionCount { get; private set; }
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
            directTexture = texture;
            SetMaterialDirty();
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

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
        }

        private void SubmitMesh()
        {
            if (directMesh == null || !isActiveAndEnabled)
                return;
            canvasRenderer.SetMesh(directMesh);
            MeshSubmissionCount++;
        }
    }
}
