using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    /// <summary>Immutable import-time routing decision for one source layer.</summary>
    [Serializable]
    public struct LottieLayerRouteInfo
    {
        [SerializeField] private int compositionSlot;
        [SerializeField] private int sourceArraySlot;
        [SerializeField] private string layerName;
        [SerializeField] private int layerIndex;
        [SerializeField] private RenderPath renderPath;
        [SerializeField] private LottieFeature features;

        public int CompositionSlot => compositionSlot;
        public int SourceArraySlot => sourceArraySlot;
        public string LayerName => layerName ?? string.Empty;
        public int LayerIndex => layerIndex;
        public RenderPath RenderPath => renderPath;
        public LottieFeature Features => features;

        internal LottieLayerRouteInfo(
            int compositionSlot,
            int sourceArraySlot,
            string layerName,
            int layerIndex,
            RenderPath renderPath,
            LottieFeature features)
        {
            this.compositionSlot = compositionSlot;
            this.sourceArraySlot = sourceArraySlot;
            this.layerName = layerName ?? string.Empty;
            this.layerIndex = layerIndex;
            this.renderPath = renderPath;
            this.features = features;
        }
    }
}
