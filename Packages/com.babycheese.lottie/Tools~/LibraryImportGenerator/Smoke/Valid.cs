using System;
using System.Runtime.InteropServices;

namespace BabyCheese.Lottie.LibraryImportSmoke
{
    internal static partial class NativeMethods
    {
        [LibraryImport("babycheese_lottie_smoke", EntryPoint = "bc_smoke", SetLastError = true)]
        internal static partial int Call(int value, ref float scale, IntPtr context);
    }
}
