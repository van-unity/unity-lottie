using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    public enum LottieBindingValueKind
    {
        Number = 0,
        Vector2 = 1,
        Vector3 = 2,
        Vector4 = 3,
        Boolean = 4,
        Text = 5,
        Json = 6
    }

    /// <summary>
    /// A runtime-mutable expression input emitted by the importer. Its fallback remains valid
    /// when the application does not assign a value.
    /// </summary>
    [Serializable]
    public sealed class LottieBinding
    {
        [SerializeField] private string id;
        [SerializeField] private string propertyPath;
        [SerializeField] private string slotId;
        [SerializeField] private int expressionIndex;
        [SerializeField] private LottieBindingValueKind valueKind;
        [SerializeField] private Vector4 numericFallback;
        [SerializeField] private bool booleanFallback;
        [SerializeField] private string textFallback;
        [SerializeField, TextArea(1, 4)] private string diagnostic;

        public string Id => id;
        public string PropertyPath => propertyPath;
        public int ExpressionIndex => expressionIndex;
        public LottieBindingValueKind ValueKind => valueKind;
        public Vector4 NumericFallback => numericFallback;
        public bool BooleanFallback => booleanFallback;
        public string TextFallback => textFallback;
        public string Diagnostic => diagnostic;
        internal string SlotId => slotId;

        internal LottieBinding(
            string importedId,
            string importedPropertyPath,
            string importedSlotId,
            int importedExpressionIndex,
            LottieBindingValueKind importedValueKind,
            Vector4 importedNumericFallback,
            bool importedBooleanFallback,
            string importedTextFallback,
            string importedDiagnostic)
        {
            id = importedId ?? string.Empty;
            propertyPath = importedPropertyPath ?? string.Empty;
            slotId = importedSlotId ?? string.Empty;
            expressionIndex = importedExpressionIndex;
            valueKind = importedValueKind;
            numericFallback = importedNumericFallback;
            booleanFallback = importedBooleanFallback;
            textFallback = importedTextFallback ?? string.Empty;
            diagnostic = importedDiagnostic ?? string.Empty;
        }
    }
}
