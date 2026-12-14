using System;
using System.Runtime.InteropServices;

namespace System.Runtime.InteropServices
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class LibraryImportAttribute : Attribute
    {
        public LibraryImportAttribute(string libraryName)
        {
            LibraryName = libraryName;
        }

        public string LibraryName { get; }
    }
}

namespace BabyCheese.Lottie.LibraryImportSmoke
{
    internal static partial class NativeMethods
    {
        [LibraryImport("already-present")]
        internal static partial int Identity(int value);

        internal static partial int Identity(int value) => value;
    }
}
