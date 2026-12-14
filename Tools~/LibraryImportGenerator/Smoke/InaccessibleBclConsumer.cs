using System.Runtime.InteropServices;

namespace BabyCheese.Lottie.LibraryImportSmoke
{
    internal static partial class InaccessibleBclNativeMethods
    {
        [LibraryImport("inaccessible-bcl-shaped-reference")]
        internal static partial int Identity(int value);
    }
}
