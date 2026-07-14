#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

require_macos_host
assert_all_sources
resolve_build_tools

readonly MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-12.0}"
[[ "$MACOSX_DEPLOYMENT_TARGET" =~ ^[0-9]+([.][0-9]+)?$ ]] || die "Invalid MACOSX_DEPLOYMENT_TARGET: $MACOSX_DEPLOYMENT_TARGET"

XCRUN_BIN="$(resolve_executable XCRUN xcrun 'Install Xcode command-line tools or set XCRUN.')"
LIPO_BIN="$(resolve_executable LIPO lipo 'Install Xcode command-line tools or set LIPO.')"
OTOOL_BIN="$(resolve_executable OTOOL otool 'Install Xcode command-line tools or set OTOOL.')"
INSTALL_NAME_TOOL_BIN="$(resolve_executable INSTALL_NAME_TOOL install_name_tool 'Install Xcode command-line tools or set INSTALL_NAME_TOOL.')"
CODESIGN_BIN="$(resolve_executable CODESIGN codesign 'Install Xcode command-line tools or set CODESIGN.')"
readonly XCRUN_BIN LIPO_BIN OTOOL_BIN INSTALL_NAME_TOOL_BIN CODESIGN_BIN

readonly SDK_PATH="$("$XCRUN_BIN" --sdk macosx --show-sdk-path)"
readonly CLANG_BIN="$("$XCRUN_BIN" --sdk macosx --find clang)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk macosx --find clang++)"
readonly AR_BIN="$("$XCRUN_BIN" --sdk macosx --find ar)"
readonly STRIP_BIN="$("$XCRUN_BIN" --sdk macosx --find strip)"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/macos"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/macOS"

reset_build_directory "$PLATFORM_BUILD_ROOT"
prepare_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
mkdir -p -- "$OUTPUT_ROOT"

write_cross_file() {
  local arch="$1"
  local cpu_family="$2"
  local variant_root="$PLATFORM_BUILD_ROOT/$arch"
  local cross_file="$variant_root/cross.ini"
  local prefix="$variant_root/prefix"

  mkdir -p -- "$variant_root" "$prefix"
  cat >"$cross_file" <<EOF
[binaries]
c = '$CLANG_BIN'
cpp = '$CLANGXX_BIN'
ar = '$AR_BIN'
strip = '$STRIP_BIN'
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'darwin'
cpu_family = '$cpu_family'
cpu = '$arch'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$prefix/lib/pkgconfig'

[built-in options]
c_args = ['-arch', '$arch', '-isysroot', '$SDK_PATH', '-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET']
cpp_args = ['-arch', '$arch', '-isysroot', '$SDK_PATH', '-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET']
c_link_args = ['-arch', '$arch', '-isysroot', '$SDK_PATH', '-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET']
cpp_link_args = ['-arch', '$arch', '-isysroot', '$SDK_PATH', '-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET']
EOF

  build_all_libraries "$variant_root" "$cross_file" shared true false true
}

make_universal() {
  local output_name="$1"
  local installed_relative_path="$2"
  local arm64_library="$PLATFORM_BUILD_ROOT/arm64/prefix/$installed_relative_path"
  local x86_64_library="$PLATFORM_BUILD_ROOT/x86_64/prefix/$installed_relative_path"
  local output="$OUTPUT_ROOT/$output_name"
  local architectures=""

  require_artifact "$arm64_library"
  require_artifact "$x86_64_library"
  "$LIPO_BIN" -create "$arm64_library" "$x86_64_library" -output "$output"
  architectures="$("$LIPO_BIN" -archs "$output")"
  [[ "$architectures" == *arm64* && "$architectures" == *x86_64* ]] || die "$output is not universal: $architectures"
  "$INSTALL_NAME_TOOL_BIN" -id "@rpath/$output_name" "$output"
}

rewrite_dependency() {
  local binary="$1"
  local dependency_stem="$2"
  local replacement="$3"
  local dependency=""
  local dependency_name=""

  while IFS= read -r dependency; do
    dependency_name="$(basename -- "$dependency")"
    case "$dependency_name" in
      "$dependency_stem".dylib|"$dependency_stem".*.dylib)
        "$INSTALL_NAME_TOOL_BIN" -change "$dependency" "$replacement" "$binary"
        ;;
    esac
  done < <("$OTOOL_BIN" -L "$binary" | awk 'NR > 1 { print $1 }')
}

write_cross_file arm64 aarch64
write_cross_file x86_64 x86_64

make_universal libfreetype.dylib lib/libfreetype.dylib
make_universal libharfbuzz.dylib lib/libharfbuzz.dylib
make_universal libharfbuzz-subset.dylib lib/libharfbuzz-subset.dylib
make_universal libsheenbidi.dylib lib/libSheenBidi.dylib
make_universal libbabycheese-lottie-text.dylib lib/libbabycheese-lottie-text.dylib
make_universal libthorvg.dylib lib/libthorvg-1.dylib

rewrite_dependency "$OUTPUT_ROOT/libharfbuzz.dylib" libfreetype @loader_path/libfreetype.dylib
rewrite_dependency "$OUTPUT_ROOT/libharfbuzz-subset.dylib" libfreetype @loader_path/libfreetype.dylib
rewrite_dependency "$OUTPUT_ROOT/libharfbuzz-subset.dylib" libharfbuzz @loader_path/libharfbuzz.dylib
rewrite_dependency "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" libfreetype @loader_path/libfreetype.dylib
rewrite_dependency "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" libharfbuzz @loader_path/libharfbuzz.dylib
rewrite_dependency "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" libharfbuzz-subset @loader_path/libharfbuzz-subset.dylib
rewrite_dependency "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" libSheenBidi @loader_path/libsheenbidi.dylib

for library in \
  "$OUTPUT_ROOT/libfreetype.dylib" \
  "$OUTPUT_ROOT/libharfbuzz.dylib" \
  "$OUTPUT_ROOT/libharfbuzz-subset.dylib" \
  "$OUTPUT_ROOT/libsheenbidi.dylib" \
  "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" \
  "$OUTPUT_ROOT/libthorvg.dylib"; do
  "$CODESIGN_BIN" --force --sign - --timestamp=none "$library"
done

readonly TEXT_SELECTOR_CLUSTER_SMOKE="$PLATFORM_BUILD_ROOT/text-selector-cluster-smoke"
"$CLANG_BIN" \
  -std=c11 \
  -arch "$(uname -m)" \
  -isysroot "$SDK_PATH" \
  "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
  -I "$SCRIPT_DIR/text-native~" \
  "$SCRIPT_DIR/smoke~/text_selector_cluster_smoke.c" \
  "$OUTPUT_ROOT/libbabycheese-lottie-text.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$TEXT_SELECTOR_CLUSTER_SMOKE"
"$TEXT_SELECTOR_CLUSTER_SMOKE" \
  "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes" \
  "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSansArabic-VF.ttf.bytes" \
  "$PACKAGE_ROOT/Editor/Fonts/Bundled/NotoSansDevanagari-VF.ttf.bytes"

readonly THORVG_UNICODE_SMOKE="$PLATFORM_BUILD_ROOT/thorvg-unicode-text-smoke"
"$CLANGXX_BIN" \
  -std=c++17 \
  -arch "$(uname -m)" \
  -isysroot "$SDK_PATH" \
  "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
  -I "$THORVG_BUILD_SOURCE/src/bindings/capi" \
  "$SCRIPT_DIR/smoke~/thorvg_unicode_text_smoke.cpp" \
  "$OUTPUT_ROOT/libthorvg.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$THORVG_UNICODE_SMOKE"
"$THORVG_UNICODE_SMOKE"

readonly THORVG_GEOMETRY_SLOTS_SMOKE="$PLATFORM_BUILD_ROOT/thorvg-geometry-slots-smoke"
"$CLANGXX_BIN" \
  -std=c++17 \
  -arch "$(uname -m)" \
  -isysroot "$SDK_PATH" \
  "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
  -I "$THORVG_BUILD_SOURCE/src/bindings/capi" \
  "$SCRIPT_DIR/smoke~/thorvg_geometry_slots_smoke.cpp" \
  "$OUTPUT_ROOT/libthorvg.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$THORVG_GEOMETRY_SLOTS_SMOKE"
"$THORVG_GEOMETRY_SLOTS_SMOKE"

readonly THORVG_MERGE_PATHS_SMOKE="$PLATFORM_BUILD_ROOT/thorvg-merge-paths-smoke"
"$CLANGXX_BIN" \
  -std=c++17 \
  -arch "$(uname -m)" \
  -isysroot "$SDK_PATH" \
  "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
  -I "$THORVG_BUILD_SOURCE/src/bindings/capi" \
  "$SCRIPT_DIR/smoke~/thorvg_merge_paths_smoke.cpp" \
  "$OUTPUT_ROOT/libthorvg.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$THORVG_MERGE_PATHS_SMOKE"
"$THORVG_MERGE_PATHS_SMOKE"

readonly THORVG_CONCURRENT_CANVASES_SMOKE="$PLATFORM_BUILD_ROOT/thorvg-concurrent-canvases-smoke"
"$CLANGXX_BIN" \
  -std=c++17 \
  -arch "$(uname -m)" \
  -isysroot "$SDK_PATH" \
  "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
  -I "$THORVG_BUILD_SOURCE/src/bindings/capi" \
  "$SCRIPT_DIR/smoke~/thorvg_concurrent_canvases_smoke.cpp" \
  "$OUTPUT_ROOT/libthorvg.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$THORVG_CONCURRENT_CANVASES_SMOKE"
"$THORVG_CONCURRENT_CANVASES_SMOKE"

log "macOS universal libraries were written to $OUTPUT_ROOT"
