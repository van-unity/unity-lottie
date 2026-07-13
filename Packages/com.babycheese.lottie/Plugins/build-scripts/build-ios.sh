#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

require_macos_host
assert_all_sources
resolve_build_tools

readonly IOS_DEPLOYMENT_TARGET="${IOS_DEPLOYMENT_TARGET:-13.0}"
[[ "$IOS_DEPLOYMENT_TARGET" =~ ^[0-9]+([.][0-9]+)?$ ]] || die "Invalid IOS_DEPLOYMENT_TARGET: $IOS_DEPLOYMENT_TARGET"

XCRUN_BIN="$(resolve_executable XCRUN xcrun 'Install Xcode command-line tools or set XCRUN.')"
XCODEBUILD_BIN="$(resolve_executable XCODEBUILD xcodebuild 'Install Xcode or set XCODEBUILD.')"
LIPO_BIN="$(resolve_executable LIPO lipo 'Install Xcode command-line tools or set LIPO.')"
LIBTOOL_BIN="$(resolve_executable LIBTOOL libtool 'Install Xcode command-line tools or set LIBTOOL.')"
readonly XCRUN_BIN XCODEBUILD_BIN LIPO_BIN LIBTOOL_BIN

readonly CLANG_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang++)"
readonly AR_BIN="$("$XCRUN_BIN" --sdk iphoneos --find ar)"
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

  build_all_libraries "$variant_root" "$cross_file" static true
}

create_aggregate_archive() {
  local variant="$1"
  local output="$2"
  local prefix="$PLATFORM_BUILD_ROOT/$variant/prefix"
  local freetype="$prefix/lib/libfreetype.a"
  local harfbuzz="$prefix/lib/libharfbuzz.a"
  local harfbuzz_subset="$prefix/lib/libharfbuzz-subset.a"
  local sheenbidi="$prefix/lib/libSheenBidi.a"
  local text_native="$prefix/lib/libbabycheese-lottie-text.a"
  local thorvg="$prefix/lib/libthorvg-1.a"

  require_artifact "$freetype"
  require_artifact "$harfbuzz"
  require_artifact "$harfbuzz_subset"
  require_artifact "$sheenbidi"
  require_artifact "$text_native"
  require_artifact "$thorvg"
  mkdir -p -- "$(dirname -- "$output")"
  "$LIBTOOL_BIN" -static -o "$output" "$thorvg" "$text_native" "$harfbuzz_subset" "$harfbuzz" "$freetype" "$sheenbidi"
}

create_xcframework() {
  local device_library="$XCFRAMEWORK_STAGING/device/libbabycheese_lottie_native.a"
  local simulator_arm64_library="$XCFRAMEWORK_STAGING/simulator-arm64/libbabycheese_lottie_native.a"
  local simulator_x86_64_library="$XCFRAMEWORK_STAGING/simulator-x86_64/libbabycheese_lottie_native.a"
  local simulator_library="$XCFRAMEWORK_STAGING/simulator/libbabycheese_lottie_native.a"
  local output="$OUTPUT_ROOT/BabyCheeseLottieNative.xcframework"
  local obsolete_output=""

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
}

build_variant device-arm64 iphoneos arm64 aarch64 -miphoneos-version-min
build_variant simulator-arm64 iphonesimulator arm64 aarch64 -mios-simulator-version-min
build_variant simulator-x86_64 iphonesimulator x86_64 x86_64 -mios-simulator-version-min

create_xcframework

log "The iOS device/simulator XCFramework was written to $OUTPUT_ROOT"
