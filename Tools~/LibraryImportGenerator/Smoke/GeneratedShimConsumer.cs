using System.Runtime.InteropServices;

namespace BabyCheese.Lottie.LibraryImportSmoke.Consumer
{
    internal static partial class NativeMethods
    {
        [LibraryImport("generated-shim-reference")]
        internal static partial int Identity(int value);
    }
}
