#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

case "$(uname -s)" in
  Darwin|Linux) ;;
  *) die "Linux cross-builds are supported from macOS or Linux. Current host: $(uname -s)" ;;
esac

assert_all_sources
resolve_build_tools

ZIG_BIN="$(resolve_executable ZIG zig 'Install Zig 0.17.1 (see build-scripts/README.md) or set ZIG.')"
PATCHELF_BIN="$(resolve_executable PATCHELF patchelf 'Install it with `brew install patchelf` or set PATCHELF.')"
readonly ZIG_BIN PATCHELF_BIN
readonly ZIG_VERSION="$("$ZIG_BIN" version)"
readonly PATCHELF_VERSION="$("$PATCHELF_BIN" --version | awk '{ print $2 }')"
assert_exact_version Zig "$ZIG_VERSION" 0.17.1
assert_exact_version patchelf "$PATCHELF_VERSION" 0.19.1
log "Zig: $ZIG_BIN ($ZIG_VERSION)"
log "patchelf: $PATCHELF_BIN ($PATCHELF_VERSION)"

# Zig links against glibc symbol versions no newer than the one named here, so
# the libraries load on any x86_64 glibc distribution from glibc 2.17 onward.
readonly LINUX_TARGET="x86_64-linux-gnu.2.17"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/linux"
readonly VARIANT_ROOT="$PLATFORM_BUILD_ROOT/x86_64"
readonly PREFIX="$VARIANT_ROOT/prefix"
readonly CROSS_FILE="$VARIANT_ROOT/cross.ini"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/Linux/x86_64"
readonly SMOKE_ROOT="$PLATFORM_BUILD_ROOT/smoke"

reset_build_directory "$PLATFORM_BUILD_ROOT"
export ZIG_GLOBAL_CACHE_DIR="$PLATFORM_BUILD_ROOT/zig-cache"
export ZIG_LOCAL_CACHE_DIR="$PLATFORM_BUILD_ROOT/zig-cache"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
mkdir -p -- "$VARIANT_ROOT" "$PREFIX" "$OUTPUT_ROOT" "$SMOKE_ROOT"

cat >"$CROSS_FILE" <<EOF
[binaries]
c = ['$ZIG_BIN', 'cc', '-target', '$LINUX_TARGET']
cpp = ['$ZIG_BIN', 'c++', '-target', '$LINUX_TARGET']
ar = ['$ZIG_BIN', 'ar']
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'linux'
cpu_family = 'x86_64'
cpu = 'x86_64'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$PREFIX/lib/pkgconfig'

[built-in options]
c_args = ['-fPIC']
cpp_args = ['-fPIC']
EOF

build_all_libraries "$VARIANT_ROOT" "$CROSS_FILE" static true false true
if grep -qF '#define THORVG_AVX_VECTOR_SUPPORT 1' "$VARIANT_ROOT/thorvg/config.h"; then
  die "Linux x86_64 ThorVG unexpectedly enabled AVX SIMD"
fi

# Zig folds its own libc++, libc++abi, and libunwind into each shared object;
# the version script keeps everything except the package ABI local.
link_package_library() {
  local component="$1"
  local output_name="libbabycheese-lottie-$component.so"
  local output="$VARIANT_ROOT/$output_name"
  local version_script="$VARIANT_ROOT/$component.exports"
  local archive=""
  local force_archives=()
  local archives=(-lm)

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
    printf '{ global:\n'
    if [[ "$component" == thorvg ]]; then
      write_thorvg_abi_symbols
    else
      write_text_abi_symbols
    fi
    printf 'local: *; };\n'
  } | sed '/^bc_/s/$/;/' >"$version_script"

  for archive in "${force_archives[@]}" "${archives[@]}"; do
    [[ "$archive" == -* ]] || require_artifact "$archive"
  done
  "$ZIG_BIN" c++ \
    -target "$LINUX_TARGET" \
    -shared \
    -s \
    -Wl,--build-id=none \
    "-Wl,-soname,$output_name" \
    "-Wl,--version-script=$version_script" \
    -Wl,--whole-archive \
    "${force_archives[@]}" \
    -Wl,--no-whole-archive \
    "${archives[@]}" \
    -o "$output"
  [[ "$("$PATCHELF_BIN" --print-soname "$output")" == "$output_name" ]] ||
    die "$output does not have the expected SONAME"
  copy_artifact "$output" "$OUTPUT_ROOT/$output_name" 644
}

find "$OUTPUT_ROOT" -maxdepth 1 -type f -name '*.so' -delete
link_package_library thorvg
link_package_library text

# The smokes link against the shared objects, which proves every symbol they
# call is exported. They run only on a Linux x86_64 host.
build_smoke() {
  local name="$1"
  local language="$2"
  local component="$3"
  local source="$SCRIPT_DIR/smoke~/$name.$language"
  local include_directory="$THORVG_BUILD_SOURCE/src/bindings/capi"
  local driver=c++
  local standard=-std=c++17

  if [[ "$language" == c ]]; then
    driver=cc
    standard=-std=c11
    include_directory="$SCRIPT_DIR/text-native~"
  fi
  "$ZIG_BIN" "$driver" \
    -target "$LINUX_TARGET" \
    "$standard" \
    -I "$include_directory" \
    "$source" \
    "$OUTPUT_ROOT/libbabycheese-lottie-$component.so" \
    '-Wl,-rpath,$ORIGIN' \
    -o "$SMOKE_ROOT/$name"
}

build_smoke text_selector_cluster_smoke c text
build_smoke thorvg_unicode_text_smoke cpp thorvg
build_smoke thorvg_geometry_slots_smoke cpp thorvg
build_smoke thorvg_merge_paths_smoke cpp thorvg
build_smoke thorvg_concurrent_canvases_smoke cpp thorvg
install -m 644 "$OUTPUT_ROOT"/libbabycheese-lottie-*.so "$SMOKE_ROOT/"

if [[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]]; then
  "$SMOKE_ROOT/text_selector_cluster_smoke" \
    "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes" \
    "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSansArabic-VF.ttf.bytes" \
    "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSansDevanagari-VF.ttf.bytes"
  "$SMOKE_ROOT/thorvg_unicode_text_smoke"
  "$SMOKE_ROOT/thorvg_geometry_slots_smoke"
  "$SMOKE_ROOT/thorvg_merge_paths_smoke"
  "$SMOKE_ROOT/thorvg_concurrent_canvases_smoke"
else
  log "Linux smokes were linked into $SMOKE_ROOT but not run: this host is not Linux x86_64."
fi

log "Linux x86_64 libraries were written to $OUTPUT_ROOT"
