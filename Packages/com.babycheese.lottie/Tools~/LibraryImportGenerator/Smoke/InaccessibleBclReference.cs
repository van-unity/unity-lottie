using System;

namespace System.Runtime.InteropServices
{
    internal enum StringMarshalling
    {
        Custom = 0,
        Utf8 = 1,
        Utf16 = 2
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class LibraryImportAttribute : Attribute
    {
        public LibraryImportAttribute(string libraryName)
        {
            LibraryName = libraryName;
        }

        public string LibraryName { get; }
    }
}
