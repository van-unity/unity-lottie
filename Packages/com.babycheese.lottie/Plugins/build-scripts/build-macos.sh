#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

require_macos_host
assert_all_sources
resolve_build_tools

readonly MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-11.0}"
[[ "$MACOSX_DEPLOYMENT_TARGET" =~ ^[0-9]+([.][0-9]+)?$ ]] || die "Invalid MACOSX_DEPLOYMENT_TARGET: $MACOSX_DEPLOYMENT_TARGET"
[[ "$MACOSX_DEPLOYMENT_TARGET" == 11.0 ]] ||
  die "Release artifacts must target macOS 11.0, got $MACOSX_DEPLOYMENT_TARGET"

XCRUN_BIN="$(resolve_executable XCRUN xcrun 'Install Xcode command-line tools or set XCRUN.')"
XCODEBUILD_BIN="$(resolve_executable XCODEBUILD xcodebuild 'Install Xcode or set XCODEBUILD.')"
LIPO_BIN="$(resolve_executable LIPO lipo 'Install Xcode command-line tools or set LIPO.')"
OTOOL_BIN="$(resolve_executable OTOOL otool 'Install Xcode command-line tools or set OTOOL.')"
CODESIGN_BIN="$(resolve_executable CODESIGN codesign 'Install Xcode command-line tools or set CODESIGN.')"
readonly XCRUN_BIN XCODEBUILD_BIN LIPO_BIN OTOOL_BIN CODESIGN_BIN

readonly SDK_PATH="$("$XCRUN_BIN" --sdk macosx --show-sdk-path)"
readonly CLANG_BIN="$("$XCRUN_BIN" --sdk macosx --find clang)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk macosx --find clang++)"
readonly AR_BIN="$("$XCRUN_BIN" --sdk macosx --find ar)"
readonly STRIP_BIN="$("$XCRUN_BIN" --sdk macosx --find strip)"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/macos"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/macOS"
readonly XCODE_VERSION="$("$XCODEBUILD_BIN" -version | awk '/^Xcode / { print $2; exit }')"
readonly XCODE_BUILD_VERSION="$("$XCODEBUILD_BIN" -version | awk '/^Build version / { print $3; exit }')"
readonly SDK_VERSION="$("$XCRUN_BIN" --sdk macosx --show-sdk-version)"
readonly CLANG_VERSION="$("$CLANG_BIN" --version | awk 'NR == 1 { print $4 }')"
assert_exact_version Xcode "$XCODE_VERSION" 26.4
assert_exact_version "Xcode build" "$XCODE_BUILD_VERSION" 17E192
assert_exact_version "macOS SDK" "$SDK_VERSION" 26.4
assert_exact_version "Apple clang" "$CLANG_VERSION" 21.0.0

reset_build_directory "$PLATFORM_BUILD_ROOT"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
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

  build_all_libraries "$variant_root" "$cross_file" static true false true
  link_package_library "$variant_root" "$arch" thorvg
  link_package_library "$variant_root" "$arch" text
}

make_universal() {
  local output_name="$1"
  local arm64_library="$PLATFORM_BUILD_ROOT/arm64/$output_name"
  local x86_64_library="$PLATFORM_BUILD_ROOT/x86_64/$output_name"
  local output="$OUTPUT_ROOT/$output_name"
  local architectures=""

  require_artifact "$arm64_library"
  require_artifact "$x86_64_library"
  "$LIPO_BIN" -create "$arm64_library" "$x86_64_library" -output "$output"
  architectures="$("$LIPO_BIN" -archs "$output")"
  [[ "$architectures" == *arm64* && "$architectures" == *x86_64* ]] || die "$output is not universal: $architectures"
}

link_package_library() {
  local variant_root="$1"
  local arch="$2"
  local component="$3"
  local prefix="$variant_root/prefix"
  local output_name="libbabycheese-lottie-$component.dylib"
  local output="$variant_root/$output_name"
  local exports="$variant_root/$component-exports.txt"
  local archive=""
  local force_load=()
  local libraries=(-lpthread)

  if [[ "$component" == thorvg ]]; then
    write_thorvg_abi_symbols | sed 's/^/_/' >"$exports"
    force_load+=("-Wl,-force_load,$prefix/lib/libthorvg-1.a")
  else
    write_text_abi_symbols | sed 's/^/_/' >"$exports"
    force_load+=("-Wl,-force_load,$prefix/lib/libbabycheese-lottie-text.a")
    for archive in \
      libharfbuzz-subset.a \
      libharfbuzz.a \
      libfreetype.a \
      libSheenBidi.a; do
      require_artifact "$prefix/lib/$archive"
      libraries+=("$prefix/lib/$archive")
    done
  fi

  "$CLANGXX_BIN" \
    -dynamiclib \
    -arch "$arch" \
    -isysroot "$SDK_PATH" \
    "-mmacosx-version-min=$MACOSX_DEPLOYMENT_TARGET" \
    -Wl,-dead_strip \
    "-Wl,-install_name,@rpath/$output_name" \
    "-Wl,-exported_symbols_list,$exports" \
    "${force_load[@]}" \
    "${libraries[@]}" \
    -o "$output"
}

write_cross_file arm64 aarch64
write_cross_file x86_64 x86_64

find "$OUTPUT_ROOT" -maxdepth 1 -type f \
  \( -name 'libfreetype.dylib' -o -name 'libharfbuzz*.dylib' -o \
     -name 'libsheenbidi.dylib' -o -name 'libthorvg.dylib' \) \
  ! -name '*.meta' -delete
make_universal libbabycheese-lottie-text.dylib
make_universal libbabycheese-lottie-thorvg.dylib

for library in "$OUTPUT_ROOT"/libbabycheese-lottie-*.dylib; do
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
  "$OUTPUT_ROOT/libbabycheese-lottie-thorvg.dylib" \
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
  "$OUTPUT_ROOT/libbabycheese-lottie-thorvg.dylib" \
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
  "$OUTPUT_ROOT/libbabycheese-lottie-thorvg.dylib" \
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
  "$OUTPUT_ROOT/libbabycheese-lottie-thorvg.dylib" \
  -Wl,-rpath,"$OUTPUT_ROOT" \
  -o "$THORVG_CONCURRENT_CANVASES_SMOKE"
"$THORVG_CONCURRENT_CANVASES_SMOKE"

log "macOS universal libraries were written to $OUTPUT_ROOT"
