# LibraryImport generator tooling

This directory contains the reproducible build and compiler smoke tests for the package's Unity-only `LibraryImport` compatibility generator. Unity ignores `Tools~` when importing the package; the checked-in analyzer DLL lives in `Runtime/Analyzers` and is imported only through its `RoslynAnalyzer` label.

## Build and verify

From the repository root:

```sh
./Packages/com.babycheese.lottie/Tools~/LibraryImportGenerator/build.sh
```

The script defaults to Unity `6000.3.10f1` at:

```text
/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents
```

Set `UNITY_CONTENTS` to another Unity installation's `Contents` directory when necessary. The selected Unity compiler must report Roslyn `4.3.x`; the script deliberately fails for any other compiler line.

The generator is compiled deterministically against the .NET Standard 2.0 reference contract and the 4.3.1 .NET Standard Roslyn API assemblies. Unity ships its 4.3 compiler API assemblies only in `netcoreapp3.1` form, which is unsuitable for a portable analyzer, so the build consumes the exact 4.3.1 reference-only inputs from an existing local package cache. No `dotnet restore`, NuGet command, download, or network request is performed.

Set `NETSTANDARD20_REF` to either a complete .NET Standard 2.0 `ref` directory or its `netstandard.dll`. If that variable is unset, the script may reuse an already-present `NETStandard.Library` 2.0.3 or 2.0.0 reference contract from the local package cache. `CODE_ANALYSIS_NETSTANDARD_REF` and `CODE_ANALYSIS_CSHARP_NETSTANDARD_REF` can override the two Roslyn reference paths; their 4.3.1 transitive reference assemblies must still exist in `NUGET_PACKAGES` (or the default local package cache).

The analyzer is copied to `Runtime/Analyzers/BabyCheese.Lottie.LibraryImportGenerator.dll` only after all smoke tests pass. The script prints the final SHA-256 hash so repeated builds can be compared.

## Smoke coverage

- `Smoke/Valid.cs` compiles a supported blittable declaration without enabling unsafe code against Unity's Mono/.NET Framework reference assemblies and verifies that generated source contains a `DllImport` entry point.
- `Smoke/Invalid.cs` verifies that a non-blittable string parameter is rejected with `BCLIG004`.
- `Smoke/InvalidMetadataStruct.cs` verifies that a metadata struct whose CLI native layout cannot be proven is rejected with `BCLIG004` instead of being mistaken for blittable.
- `Smoke/BclPresent.cs` supplies a real `System.Runtime.InteropServices.LibraryImportAttribute` plus a manual partial implementation. It verifies the compatibility generator emits no source when the BCL attribute already exists.
- `Smoke/GeneratedShimConsumer.cs` references the valid smoke assembly and verifies that this generator's public compatibility attribute is not mistaken for the real BCL in downstream assemblies.
- `Smoke/Pointer.cs` verifies that pointer signatures request an unsafe generated context only when the caller explicitly enables unsafe code.
- `Smoke/InaccessibleBclReference.cs` and `Smoke/InaccessibleBclConsumer.cs` verify that an internal BCL-shaped attribute in a referenced assembly does not suppress generation. This reproduces Unity's inaccessible compatibility symbols.

The smoke tests exercise the same Unity `csc.dll` used for the analyzer build. They validate compiler integration only; they do not load or call a native library.
