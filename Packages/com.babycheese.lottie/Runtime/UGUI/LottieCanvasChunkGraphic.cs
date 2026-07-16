using UnityEngine;
using UnityEngine.UI;

namespace BabyCheese.Lottie.UGUI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    internal sealed class LottieCanvasChunkGraphic : MaskableGraphic
    {
        private Mesh directMesh;

        internal int MeshSubmissionCount { get; private set; }
        internal Mesh DirectMesh => directMesh;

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
