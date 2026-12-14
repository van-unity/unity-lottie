using System;
using System.Runtime.InteropServices;

namespace BabyCheese.Lottie.LibraryImportSmoke
{
    internal static unsafe partial class PointerNativeMethods
    {
        [LibraryImport("babycheese_lottie_smoke")]
        internal static partial int Count(byte* data, UIntPtr length);
    }
}
