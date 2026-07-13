#!/usr/bin/env bash

set -euo pipefail
export LC_ALL=C

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
REPOSITORY_ROOT="$(cd "$PACKAGE_ROOT/../.." && pwd)"

UNITY_CONTENTS="${UNITY_CONTENTS:-/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents}"
ROSLYN_DIR="$UNITY_CONTENTS/Resources/Scripting/DotNetSdkRoslyn"
DOTNET="$UNITY_CONTENTS/Resources/Scripting/NetCoreRuntime/dotnet"
CSC="$ROSLYN_DIR/csc.dll"
UNITY_API="$UNITY_CONTENTS/Resources/Scripting/UnityReferenceAssemblies/unity-4.8-api"
LOCAL_PACKAGE_CACHE="${NUGET_PACKAGES:-${HOME:+$HOME/.nuget/packages}}"

# Unity's compiler directory contains the netcoreapp3.1 Roslyn assemblies. An analyzer
# shipped to Unity must instead reference the netstandard2.0 flavor of the same 4.3.1 API.
# These are reference-only inputs from an existing package cache; this script never restores.
CODE_ANALYSIS="${CODE_ANALYSIS_NETSTANDARD_REF:-${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/microsoft.codeanalysis.common/4.3.1/lib/netstandard2.0/Microsoft.CodeAnalysis.dll}}"
CODE_ANALYSIS_CSHARP="${CODE_ANALYSIS_CSHARP_NETSTANDARD_REF:-${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/microsoft.codeanalysis.csharp/4.3.1/lib/netstandard2.0/Microsoft.CodeAnalysis.CSharp.dll}}"
IMMUTABLE="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.collections.immutable/6.0.0/lib/netstandard2.0/System.Collections.Immutable.dll}"
REFLECTION_METADATA="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.reflection.metadata/5.0.0/lib/netstandard2.0/System.Reflection.Metadata.dll}"
SYSTEM_MEMORY="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.memory/4.5.4/lib/netstandard2.0/System.Memory.dll}"
UNSAFE="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.runtime.compilerservices.unsafe/6.0.0/lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll}"
ENCODING_CODEPAGES="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.text.encoding.codepages/6.0.0/lib/netstandard2.0/System.Text.Encoding.CodePages.dll}"
TASK_EXTENSIONS="${LOCAL_PACKAGE_CACHE:+$LOCAL_PACKAGE_CACHE/system.threading.tasks.extensions/4.5.4/lib/netstandard2.0/System.Threading.Tasks.Extensions.dll}"

GENERATOR_SOURCE="$SCRIPT_DIR/LibraryImportGenerator.cs"
ANALYZER_NAME="BabyCheese.Lottie.LibraryImportGenerator.dll"
ANALYZER_DESTINATION="$PACKAGE_ROOT/Runtime/Analyzers/$ANALYZER_NAME"

fail() {
  echo "error: $*" >&2
  exit 1
}

for required_file in \
  "$DOTNET" \
  "$CSC" \
  "$CODE_ANALYSIS" \
  "$CODE_ANALYSIS_CSHARP" \
  "$IMMUTABLE" \
  "$REFLECTION_METADATA" \
  "$SYSTEM_MEMORY" \
  "$UNSAFE" \
  "$ENCODING_CODEPAGES" \
  "$TASK_EXTENSIONS" \
  "$UNITY_API/mscorlib.dll" \
  "$UNITY_API/System.dll" \
  "$UNITY_API/System.Core.dll" \
  "$UNITY_API/Facades/netstandard.dll" \
  "$GENERATOR_SOURCE"; do
  [[ -f "$required_file" ]] || fail "required file not found: $required_file"
done

CSC_VERSION="$("$DOTNET" "$CSC" -nologo -version)"
case "$CSC_VERSION" in
  4.3.*) ;;
  *) fail "Unity Roslyn 4.3 is required; found $CSC_VERSION at $CSC" ;;
esac

NETSTANDARD_REF_DIR=""
if [[ -n "${NETSTANDARD20_REF:-}" ]]; then
  if [[ -d "$NETSTANDARD20_REF" ]]; then
    NETSTANDARD_REF_DIR="$NETSTANDARD20_REF"
  else
    NETSTANDARD_REF_DIR="$(cd "$(dirname "$NETSTANDARD20_REF")" && pwd)"
  fi
  [[ -f "$NETSTANDARD_REF_DIR/netstandard.dll" ]] || fail "NETSTANDARD20_REF does not contain netstandard.dll: $NETSTANDARD20_REF"
else
  if [[ -n "$LOCAL_PACKAGE_CACHE" ]]; then
    for candidate in \
      "$LOCAL_PACKAGE_CACHE/netstandard.library/2.0.3/build/netstandard2.0/ref/netstandard.dll" \
      "$LOCAL_PACKAGE_CACHE/netstandard.library/2.0.0/build/netstandard2.0/ref/netstandard.dll"; do
      if [[ -f "$candidate" ]]; then
        NETSTANDARD_REF_DIR="$(dirname "$candidate")"
        break
      fi
    done
  fi
fi

[[ -n "$NETSTANDARD_REF_DIR" ]] || fail "a local .NET Standard 2.0 reference contract is required; set NETSTANDARD20_REF to its ref directory or netstandard.dll (no restore or download is performed)"
[[ -f "$NETSTANDARD_REF_DIR/System.Runtime.dll" ]] || fail "NETSTANDARD20_REF must name the complete .NET Standard 2.0 reference directory, not an isolated netstandard.dll"

NETSTANDARD_REFERENCES=()
for reference in "$NETSTANDARD_REF_DIR"/*.dll; do
  NETSTANDARD_REFERENCES+=("-reference:$reference")
done

WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/babycheese-libraryimport.XXXXXX")"
trap 'rm -rf "$WORK_DIR"' EXIT

BUILT_ANALYZER="$WORK_DIR/$ANALYZER_NAME"
COMMON_PATH_MAP="-pathmap:$REPOSITORY_ROOT=/_/unity-lottie"

echo "Building $ANALYZER_NAME with Unity Roslyn $CSC_VERSION"
"$DOTNET" "$CSC" \
  -nologo \
  -noconfig \
  -nostdlib+ \
  -target:library \
  -langversion:10.0 \
  -nullable:disable \
  -deterministic+ \
  -optimize+ \
  -debug- \
  -warnaserror+ \
  "$COMMON_PATH_MAP" \
  "-out:$BUILT_ANALYZER" \
  "${NETSTANDARD_REFERENCES[@]}" \
  "-reference:$IMMUTABLE" \
  "-reference:$REFLECTION_METADATA" \
  "-reference:$SYSTEM_MEMORY" \
  "-reference:$UNSAFE" \
  "-reference:$ENCODING_CODEPAGES" \
  "-reference:$TASK_EXTENSIONS" \
  "-reference:$CODE_ANALYSIS" \
  "-reference:$CODE_ANALYSIS_CSHARP" \
  "$GENERATOR_SOURCE"

SMOKE_ROOT="$WORK_DIR/smoke"
mkdir -p \
  "$SMOKE_ROOT/valid-generated" \
  "$SMOKE_ROOT/invalid-generated" \
  "$SMOKE_ROOT/invalid-metadata-generated" \
  "$SMOKE_ROOT/bcl-present-generated" \
  "$SMOKE_ROOT/generated-shim-consumer-generated" \
  "$SMOKE_ROOT/pointer-generated" \
  "$SMOKE_ROOT/inaccessible-bcl-generated"

SMOKE_COMMON=(
  -nologo
  -noconfig
  -nostdlib+
  -target:library
  -langversion:10.0
  -nullable:disable
  -deterministic+
  -optimize+
  -debug-
  -warnaserror+
  "$COMMON_PATH_MAP"
  "-reference:$UNITY_API/mscorlib.dll"
  "-reference:$UNITY_API/System.dll"
  "-reference:$UNITY_API/System.Core.dll"
  "-reference:$UNITY_API/Facades/netstandard.dll"
)
SMOKE_WITH_ANALYZER=("${SMOKE_COMMON[@]}" "-analyzer:$BUILT_ANALYZER")

echo "Smoke test: supported blittable declaration"
"$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-generatedfilesout:$SMOKE_ROOT/valid-generated" \
  "-out:$SMOKE_ROOT/Valid.dll" \
  "$SCRIPT_DIR/Smoke/Valid.cs"

VALID_GENERATED_FILE="$(find "$SMOKE_ROOT/valid-generated" -type f -name '*.cs' -print -quit)"
[[ -n "$VALID_GENERATED_FILE" ]] || fail "valid smoke test produced no generated C#"
grep -R -q -F "DllImport" "$SMOKE_ROOT/valid-generated" || fail "valid smoke output does not contain a DllImport declaration"

echo "Smoke test: generated compatibility attribute in a referenced assembly"
"$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-reference:$SMOKE_ROOT/Valid.dll" \
  "-generatedfilesout:$SMOKE_ROOT/generated-shim-consumer-generated" \
  "-out:$SMOKE_ROOT/GeneratedShimConsumer.dll" \
  "$SCRIPT_DIR/Smoke/GeneratedShimConsumer.cs"
grep -R -q -F "DllImport" "$SMOKE_ROOT/generated-shim-consumer-generated" || fail "a referenced compatibility attribute incorrectly suppressed generated DllImport source"

echo "Smoke test: pointer signature with unsafe enabled"
"$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  -unsafe+ \
  "-generatedfilesout:$SMOKE_ROOT/pointer-generated" \
  "-out:$SMOKE_ROOT/Pointer.dll" \
  "$SCRIPT_DIR/Smoke/Pointer.cs"
grep -R -q -F "unsafe partial class" "$SMOKE_ROOT/pointer-generated" || fail "pointer smoke output did not request an unsafe context"

echo "Smoke test: unsupported non-blittable declaration"
INVALID_LOG="$SMOKE_ROOT/invalid.log"
if "$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-generatedfilesout:$SMOKE_ROOT/invalid-generated" \
  "-out:$SMOKE_ROOT/Invalid.dll" \
  "$SCRIPT_DIR/Smoke/Invalid.cs" >"$INVALID_LOG" 2>&1; then
  fail "invalid smoke test unexpectedly compiled"
fi
grep -q -F "BCLIG004" "$INVALID_LOG" || {
  sed -n '1,160p' "$INVALID_LOG" >&2
  fail "invalid smoke test did not report BCLIG004"
}

echo "Smoke test: metadata struct with unproven native layout"
INVALID_METADATA_LOG="$SMOKE_ROOT/invalid-metadata.log"
if "$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-generatedfilesout:$SMOKE_ROOT/invalid-metadata-generated" \
  "-out:$SMOKE_ROOT/InvalidMetadataStruct.dll" \
  "$SCRIPT_DIR/Smoke/InvalidMetadataStruct.cs" >"$INVALID_METADATA_LOG" 2>&1; then
  fail "metadata-struct smoke test unexpectedly compiled"
fi
grep -q -F "BCLIG004" "$INVALID_METADATA_LOG" || {
  sed -n '1,160p' "$INVALID_METADATA_LOG" >&2
  fail "metadata-struct smoke test did not report BCLIG004"
}

echo "Smoke test: existing BCL LibraryImportAttribute"
"$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-generatedfilesout:$SMOKE_ROOT/bcl-present-generated" \
  "-out:$SMOKE_ROOT/BclPresent.dll" \
  "$SCRIPT_DIR/Smoke/BclPresent.cs"

BCL_GENERATED_FILE="$(find "$SMOKE_ROOT/bcl-present-generated" -type f -name '*.cs' -print -quit)"
[[ -z "$BCL_GENERATED_FILE" ]] || fail "the generator emitted source even though LibraryImportAttribute was already present: $BCL_GENERATED_FILE"

echo "Smoke test: inaccessible BCL-shaped LibraryImportAttribute"
"$DOTNET" "$CSC" \
  "${SMOKE_COMMON[@]}" \
  "-out:$SMOKE_ROOT/InaccessibleBclReference.dll" \
  "$SCRIPT_DIR/Smoke/InaccessibleBclReference.cs"
"$DOTNET" "$CSC" \
  "${SMOKE_WITH_ANALYZER[@]}" \
  "-reference:$SMOKE_ROOT/InaccessibleBclReference.dll" \
  "-generatedfilesout:$SMOKE_ROOT/inaccessible-bcl-generated" \
  "-out:$SMOKE_ROOT/InaccessibleBclConsumer.dll" \
  "$SCRIPT_DIR/Smoke/InaccessibleBclConsumer.cs"
grep -R -q -F "DllImport" "$SMOKE_ROOT/inaccessible-bcl-generated" || fail "inaccessible BCL-shaped attribute incorrectly suppressed generated DllImport source"

mkdir -p "$(dirname "$ANALYZER_DESTINATION")"
cp "$BUILT_ANALYZER" "$ANALYZER_DESTINATION"

echo "Analyzer: $ANALYZER_DESTINATION"
echo "SHA-256: $(shasum -a 256 "$ANALYZER_DESTINATION" | awk '{print $1}')"
echo "All LibraryImport generator smoke tests passed."
