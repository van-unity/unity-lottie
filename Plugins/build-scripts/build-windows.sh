#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

case "$(uname -s)" in
  Darwin|Linux) ;;
  *) die "Windows cross-builds are supported from macOS or Linux. Current host: $(uname -s)" ;;
esac

assert_all_sources
resolve_build_tools

[[ -n "${LLVM_MINGW_ROOT:-}" ]] ||
  die "Set LLVM_MINGW_ROOT to an extracted llvm-mingw 20261202 UCRT release for this host (see build-scripts/README.md)."
readonly LLVM_MINGW_BIN="$LLVM_MINGW_ROOT/bin"
readonly CC_BIN="$LLVM_MINGW_BIN/x86_64-w64-mingw32-clang"
readonly CXX_BIN="$LLVM_MINGW_BIN/x86_64-w64-mingw32-clang++"
readonly AR_BIN="$LLVM_MINGW_BIN/llvm-ar"
readonly STRIP_BIN="$LLVM_MINGW_BIN/llvm-strip"
readonly WINDRES_BIN="$LLVM_MINGW_BIN/x86_64-w64-mingw32-windres"
for tool in "$CC_BIN" "$CXX_BIN" "$AR_BIN" "$STRIP_BIN" "$WINDRES_BIN"; do
  [[ -x "$tool" ]] || die "llvm-mingw tool is missing or not executable: $tool"
done

readonly CLANG_VERSION="$("$CC_BIN" --version | sed -n '1s/.*clang version \([0-9][^ ]*\).*/\1/p')"
assert_exact_version "llvm-mingw clang" "$CLANG_VERSION" 23.1.7
printf '#include <stdio.h>\n#ifndef _UCRT\n#error not a UCRT toolchain\n#endif\n' |
  "$CC_BIN" -E -x c - >/dev/null 2>&1 ||
  die "LLVM_MINGW_ROOT must be the UCRT variant of llvm-mingw, not the msvcrt variant"
log "llvm-mingw: $LLVM_MINGW_ROOT (clang $CLANG_VERSION, UCRT)"

readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/windows"
readonly VARIANT_ROOT="$PLATFORM_BUILD_ROOT/x86_64"
readonly PREFIX="$VARIANT_ROOT/prefix"
readonly CROSS_FILE="$VARIANT_ROOT/cross.ini"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/Windows/x86_64"
readonly SMOKE_ROOT="$PLATFORM_BUILD_ROOT/smoke"

reset_build_directory "$PLATFORM_BUILD_ROOT"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
mkdir -p -- "$VARIANT_ROOT" "$PREFIX" "$OUTPUT_ROOT" "$SMOKE_ROOT"

cat >"$CROSS_FILE" <<EOF
[binaries]
c = '$CC_BIN'
cpp = '$CXX_BIN'
ar = '$AR_BIN'
strip = '$STRIP_BIN'
windres = '$WINDRES_BIN'
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'windows'
cpu_family = 'x86_64'
cpu = 'x86_64'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$PREFIX/lib/pkgconfig'

[built-in options]
# Pinned Clipper2 2.0.1 uses std::back_inserter without including <iterator>;
# this libc++ no longer provides it transitively.
cpp_args = ['-include', 'iterator']
EOF

build_all_libraries "$VARIANT_ROOT" "$CROSS_FILE" static true false true
if grep -qF '#define THORVG_AVX_VECTOR_SUPPORT 1' "$VARIANT_ROOT/thorvg/config.h"; then
  die "Windows x86_64 ThorVG unexpectedly enabled AVX SIMD"
fi

# Link one DLL per package component. The module-definition file is the export
# allowlist; --exclude-all-symbols turns off MinGW auto-export of everything
# else. -static folds libc++, libunwind, and the MinGW support code into the DLL
# so it depends only on KERNEL32 and the Windows 10 Universal C Runtime.
link_package_library() {
  local component="$1"
  local output_name="babycheese-lottie-$component.dll"
  local output="$VARIANT_ROOT/$output_name"
  local definition="$VARIANT_ROOT/$component.def"
  local archive=""
  local force_archives=()
  local archives=()

  if [[ "$component" == thorvg ]]; then
    force_archives+=("$PREFIX/lib/libthorvg-1.a")
  else
    force_archives+=("$PREFIX/lib/libbabycheese-lottie-text.a")
    for archive in \
      libharfbuzz-subset.a \
      libharfbuzz.a \
      libfreetype.a \
      libSheenBidi.a; do
      archives+=("$PREFIX/lib/$archive")
    done
  fi

  {
    printf 'LIBRARY %s\nEXPORTS\n' "$output_name"
    if [[ "$component" == thorvg ]]; then
      write_thorvg_abi_symbols
    else
      write_text_abi_symbols
    fi
  } >"$definition"

  for archive in "${force_archives[@]}" ${archives[@]+"${archives[@]}"}; do
    require_artifact "$archive"
  done
  "$CXX_BIN" \
    -shared \
    -static \
    -s \
    -Wl,--no-insert-timestamp \
    -Wl,--exclude-all-symbols \
    "-Wl,--out-implib,$VARIANT_ROOT/$output_name.a" \
    "$definition" \
    -Wl,--whole-archive \
    "${force_archives[@]}" \
    -Wl,--no-whole-archive \
    ${archives[@]+"${archives[@]}"} \
    -o "$output"
  copy_artifact "$output" "$OUTPUT_ROOT/$output_name" 644
}

find "$OUTPUT_ROOT" -maxdepth 1 -type f -name '*.dll' -delete
link_package_library thorvg
link_package_library text

# The smokes link against the import libraries, which proves every symbol they
# call is exported. They cannot run on a macOS or Linux host; copy the folder to
# a Windows x64 machine to run them.
build_smoke() {
  local name="$1"
  local language="$2"
  local component="$3"
  local source="$SCRIPT_DIR/smoke~/$name.$language"
  local include_directory="$THORVG_BUILD_SOURCE/src/bindings/capi"
  local compiler="$CXX_BIN"
  local standard=-std=c++17

  if [[ "$language" == c ]]; then
    compiler="$CC_BIN"
    standard=-std=c11
    include_directory="$SCRIPT_DIR/text-native~"
  fi
  "$compiler" \
    "$standard" \
    -static \
    -I "$include_directory" \
    "$source" \
    "$VARIANT_ROOT/babycheese-lottie-$component.dll.a" \
    -o "$SMOKE_ROOT/$name.exe"
}

build_smoke text_selector_cluster_smoke c text
build_smoke thorvg_unicode_text_smoke cpp thorvg
build_smoke thorvg_geometry_slots_smoke cpp thorvg
build_smoke thorvg_merge_paths_smoke cpp thorvg
build_smoke thorvg_concurrent_canvases_smoke cpp thorvg
install -m 644 "$OUTPUT_ROOT"/babycheese-lottie-*.dll "$SMOKE_ROOT/"
for font in NotoSans-VF.ttf.bytes NotoSansArabic-VF.ttf.bytes NotoSansDevanagari-VF.ttf.bytes; do
  install -m 644 "$PACKAGE_ROOT/Editor/Fonts/Bundled/$font" "$SMOKE_ROOT/$font"
done
log "Windows smokes were linked into $SMOKE_ROOT but not run on this host."
log "On Windows x64, run the four thorvg_*_smoke.exe files, then:"
log "  text_selector_cluster_smoke.exe NotoSans-VF.ttf.bytes NotoSansArabic-VF.ttf.bytes NotoSansDevanagari-VF.ttf.bytes"

log "Windows x86_64 libraries were written to $OUTPUT_ROOT"
