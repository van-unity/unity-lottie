#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

resolve_ios_llvm_objcopy() {
  local override="${LLVM_OBJCOPY:-}"
  local resolved=""
  local unity_root=""
  local candidate=""

  if [[ -n "$override" ]]; then
    if [[ "$override" == */* ]]; then
      [[ -x "$override" ]] || die "LLVM_OBJCOPY points to a non-executable path: $override"
      printf '%s\n' "$override"
      return
    fi

    resolved="$(command -v -- "$override" || true)"
    [[ -n "$resolved" ]] || die "LLVM_OBJCOPY names '$override', but it is not on PATH"
    printf '%s\n' "$resolved"
    return
  fi

  resolved="$(command -v llvm-objcopy || true)"
  if [[ -n "$resolved" ]]; then
    printf '%s\n' "$resolved"
    return
  fi

  unity_root="$(resolve_unity_install_root)"
  for candidate in \
    "$unity_root"/PlaybackEngines/AndroidPlayer/NDK/toolchains/llvm/prebuilt/*/bin/llvm-objcopy \
    "$unity_root"/PlaybackEngines/WebGLSupport/BuildTools/Emscripten/llvm/llvm-objcopy; do
    if [[ -x "$candidate" ]]; then
      printf '%s\n' "$candidate"
      return
    fi
  done

  die "llvm-objcopy was not found. Install LLVM, set LLVM_OBJCOPY, or install Unity Android/WebGL Build Support."
}

require_macos_host
assert_all_sources
resolve_build_tools

readonly IOS_DEPLOYMENT_TARGET="${IOS_DEPLOYMENT_TARGET:-13.0}"
[[ "$IOS_DEPLOYMENT_TARGET" =~ ^[0-9]+([.][0-9]+)?$ ]] || die "Invalid IOS_DEPLOYMENT_TARGET: $IOS_DEPLOYMENT_TARGET"

XCRUN_BIN="$(resolve_executable XCRUN xcrun 'Install Xcode command-line tools or set XCRUN.')"
XCODEBUILD_BIN="$(resolve_executable XCODEBUILD xcodebuild 'Install Xcode or set XCODEBUILD.')"
LIPO_BIN="$(resolve_executable LIPO lipo 'Install Xcode command-line tools or set LIPO.')"
LIBTOOL_BIN="$(resolve_executable LIBTOOL libtool 'Install Xcode command-line tools or set LIBTOOL.')"
PLUTIL_BIN="$(resolve_executable PLUTIL plutil 'Install Xcode command-line tools or set PLUTIL.')"
LLVM_OBJCOPY_BIN="$(resolve_ios_llvm_objcopy)"
readonly XCRUN_BIN XCODEBUILD_BIN LIPO_BIN LIBTOOL_BIN PLUTIL_BIN LLVM_OBJCOPY_BIN

readonly CLANG_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang++)"
readonly AR_BIN="$("$XCRUN_BIN" --sdk iphoneos --find ar)"
readonly NM_BIN="$("$XCRUN_BIN" --sdk iphoneos --find nm)"
readonly RANLIB_BIN="$("$XCRUN_BIN" --sdk iphoneos --find ranlib)"
readonly STRIP_BIN="$("$XCRUN_BIN" --sdk iphoneos --find strip)"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/ios"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/iOS"
readonly XCFRAMEWORK_STAGING="$PLATFORM_BUILD_ROOT/xcframework-staging"

reset_build_directory "$PLATFORM_BUILD_ROOT"
mkdir -p -- "$OUTPUT_ROOT" "$XCFRAMEWORK_STAGING"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"

build_variant() {
  local variant="$1"
  local sdk="$2"
  local arch="$3"
  local cpu_family="$4"
  local minimum_flag="$5"
  local variant_root="$PLATFORM_BUILD_ROOT/$variant"
  local prefix="$variant_root/prefix"
  local cross_file="$variant_root/cross.ini"
  local sdk_path=""

  sdk_path="$("$XCRUN_BIN" --sdk "$sdk" --show-sdk-path)"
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
c_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$IOS_DEPLOYMENT_TARGET']
cpp_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$IOS_DEPLOYMENT_TARGET']
c_link_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$IOS_DEPLOYMENT_TARGET']
cpp_link_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$IOS_DEPLOYMENT_TARGET']
EOF

  # The archive must remain readable by llvm-objcopy for private text-symbol isolation.
  build_all_libraries "$variant_root" "$cross_file" static true false false
}

create_aggregate_archive() {
  local variant="$1"
  local output="$2"
  local prefix="$PLATFORM_BUILD_ROOT/$variant/prefix"
  local isolation_root="$PLATFORM_BUILD_ROOT/$variant/text-isolation"
  local isolation_lib="$isolation_root/lib"
  local dependency_symbols="$isolation_root/dependency-symbols.txt"
  local symbol_map="$isolation_root/symbol-map.txt"
  local expected_private_symbols="$isolation_root/expected-private-symbols.txt"
  local aggregate_defined="$isolation_root/aggregate-defined.txt"
  local aggregate_undefined="$isolation_root/aggregate-undefined.txt"
  local unprefixed_definitions="$isolation_root/unprefixed-definitions.txt"
  local unprefixed_references="$isolation_root/unprefixed-references.txt"
  local missing_private_definitions="$isolation_root/missing-private-definitions.txt"
  local unresolved_private_references="$isolation_root/unresolved-private-references.txt"
  local freetype="$isolation_lib/libfreetype.a"
  local harfbuzz="$isolation_lib/libharfbuzz.a"
  local harfbuzz_subset="$isolation_lib/libharfbuzz-subset.a"
  local sheenbidi="$isolation_lib/libSheenBidi.a"
  local text_native="$isolation_lib/libbabycheese-lottie-text.a"
  local thorvg="$isolation_lib/libthorvg-1.a"
  local archive=""
  local symbol=""

  rm -rf -- "$isolation_root"
  mkdir -p -- "$isolation_lib"
  for archive in \
    libfreetype.a \
    libharfbuzz.a \
    libharfbuzz-subset.a \
    libSheenBidi.a \
    libbabycheese-lottie-text.a \
    libthorvg-1.a; do
    require_artifact "$prefix/lib/$archive"
    cp -- "$prefix/lib/$archive" "$isolation_lib/$archive"
  done

  for archive in "$freetype" "$harfbuzz" "$harfbuzz_subset" "$sheenbidi"; do
    "$NM_BIN" -gjU "$archive" 2>/dev/null | awk '/^_/ { print }'
  done | LC_ALL=C sort -u >"$dependency_symbols"
  [[ -s "$dependency_symbols" ]] || die "iOS $variant text dependency symbol discovery produced an empty map"
  awk '{ print $0 " _bc_lottie_text_private" $0 }' "$dependency_symbols" >"$symbol_map"
  awk '{ print "_bc_lottie_text_private" $0 }' "$dependency_symbols" >"$expected_private_symbols"

  # Unity's generated iOS player already contains its own FreeType and HarfBuzz. Rewrite every
  # private text-dependency definition and reference in our aggregate constituents so the linker
  # cannot combine opaque objects from Unity's versions with this package's pinned versions.
  for archive in "$freetype" "$harfbuzz" "$harfbuzz_subset" "$sheenbidi" "$text_native" "$thorvg"; do
    "$LLVM_OBJCOPY_BIN" --redefine-syms="$symbol_map" "$archive"
    "$RANLIB_BIN" -D "$archive"
  done

  mkdir -p -- "$(dirname -- "$output")"
  "$LIBTOOL_BIN" -static -D -o "$output" \
    "$thorvg" "$text_native" "$harfbuzz_subset" "$harfbuzz" "$freetype" "$sheenbidi"

  "$NM_BIN" -gjU "$output" 2>/dev/null |
    awk '/^_/ { print }' | LC_ALL=C sort -u >"$aggregate_defined"
  "$NM_BIN" -gju "$output" 2>/dev/null |
    awk '/^_/ { print }' | LC_ALL=C sort -u >"$aggregate_undefined"
  comm -12 "$dependency_symbols" "$aggregate_defined" >"$unprefixed_definitions"
  comm -12 "$dependency_symbols" "$aggregate_undefined" >"$unprefixed_references"
  comm -23 "$expected_private_symbols" "$aggregate_defined" >"$missing_private_definitions"
  awk '/^_bc_lottie_text_private_/' "$aggregate_undefined" |
    comm -23 - "$aggregate_defined" >"$unresolved_private_references"
  [[ ! -s "$unprefixed_definitions" ]] ||
    die "iOS $variant aggregate still defines unprefixed text dependency symbols"
  [[ ! -s "$unprefixed_references" ]] ||
    die "iOS $variant aggregate still references unprefixed text dependency symbols"
  [[ ! -s "$missing_private_definitions" ]] ||
    die "iOS $variant aggregate is missing isolated text dependency definitions"
  [[ ! -s "$unresolved_private_references" ]] ||
    die "iOS $variant aggregate has unresolved isolated text dependency references"

  for symbol in \
    tvg_engine_init \
    tvg_engine_term \
    tvg_swcanvas_create \
    tvg_swcanvas_set_target \
    tvg_canvas_add \
    tvg_canvas_update \
    tvg_canvas_draw \
    tvg_canvas_sync \
    tvg_canvas_destroy \
    tvg_lottie_animation_new \
    tvg_lottie_animation_gen_slot \
    tvg_lottie_animation_apply_slot \
    tvg_lottie_animation_del_slot \
    tvg_animation_set_frame \
    tvg_animation_get_picture \
    tvg_animation_get_total_frame \
    tvg_animation_get_duration \
    tvg_animation_del \
    tvg_picture_load_data \
    tvg_picture_set_size \
    bc_text_font_create \
    bc_text_font_destroy \
    bc_text_font_has_glyph \
    bc_text_font_shape \
    bc_text_font_get_outline \
    bc_text_font_subset \
    bc_text_bidi_runs \
    bc_text_script_runs \
    bc_text_bidi_mirrors; do
    grep -Fxq "_$symbol" "$aggregate_defined" ||
      die "iOS $variant aggregate is missing required export $symbol"
  done
}

create_xcframework() {
  local device_library="$XCFRAMEWORK_STAGING/device/libbabycheese_lottie_native.a"
  local simulator_arm64_library="$XCFRAMEWORK_STAGING/simulator-arm64/libbabycheese_lottie_native.a"
  local simulator_x86_64_library="$XCFRAMEWORK_STAGING/simulator-x86_64/libbabycheese_lottie_native.a"
  local simulator_library="$XCFRAMEWORK_STAGING/simulator/libbabycheese_lottie_native.a"
  local output="$OUTPUT_ROOT/BabyCheeseLottieNative.xcframework"
  local obsolete_output=""
  local available_libraries='[
    {
      "BinaryPath": "libbabycheese_lottie_native.a",
      "LibraryIdentifier": "ios-arm64",
      "LibraryPath": "libbabycheese_lottie_native.a",
      "SupportedArchitectures": ["arm64"],
      "SupportedPlatform": "ios"
    },
    {
      "BinaryPath": "libbabycheese_lottie_native.a",
      "LibraryIdentifier": "ios-arm64_x86_64-simulator",
      "LibraryPath": "libbabycheese_lottie_native.a",
      "SupportedArchitectures": ["arm64", "x86_64"],
      "SupportedPlatform": "ios",
      "SupportedPlatformVariant": "simulator"
    }
  ]'

  create_aggregate_archive device-arm64 "$device_library"
  create_aggregate_archive simulator-arm64 "$simulator_arm64_library"
  create_aggregate_archive simulator-x86_64 "$simulator_x86_64_library"
  mkdir -p -- "$(dirname -- "$simulator_library")"
  "$LIPO_BIN" -create "$simulator_arm64_library" "$simulator_x86_64_library" -output "$simulator_library"

  for obsolete_output in \
    "$OUTPUT_ROOT/FreeType.xcframework" \
    "$OUTPUT_ROOT/HarfBuzz.xcframework" \
    "$OUTPUT_ROOT/HarfBuzzSubset.xcframework" \
    "$OUTPUT_ROOT/ThorVG.xcframework" \
    "$output"; do
    case "$obsolete_output/" in
      "$OUTPUT_ROOT/"*) rm -rf -- "$obsolete_output" ;;
      *) die "Refusing to replace XCFramework outside $OUTPUT_ROOT: $obsolete_output" ;;
    esac
  done

  "$XCODEBUILD_BIN" -create-xcframework \
    -library "$device_library" \
    -library "$simulator_library" \
    -output "$output"
  "$PLUTIL_BIN" -replace AvailableLibraries -json "$available_libraries" "$output/Info.plist"
  "$PLUTIL_BIN" -lint "$output/Info.plist" >/dev/null
}

build_variant device-arm64 iphoneos arm64 aarch64 -miphoneos-version-min
build_variant simulator-arm64 iphonesimulator arm64 aarch64 -mios-simulator-version-min
build_variant simulator-x86_64 iphonesimulator x86_64 x86_64 -mios-simulator-version-min

create_xcframework

log "The iOS device/simulator XCFramework was written to $OUTPUT_ROOT"
