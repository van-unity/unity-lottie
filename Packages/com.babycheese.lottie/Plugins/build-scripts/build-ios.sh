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
[[ "$IOS_DEPLOYMENT_TARGET" == 13.0 ]] ||
  die "Release artifacts must target iOS 13.0, got $IOS_DEPLOYMENT_TARGET"
readonly IOS_SIMULATOR_DEPLOYMENT_TARGET="${IOS_SIMULATOR_DEPLOYMENT_TARGET:-14.0}"
[[ "$IOS_SIMULATOR_DEPLOYMENT_TARGET" =~ ^[0-9]+([.][0-9]+)?$ ]] ||
  die "Invalid IOS_SIMULATOR_DEPLOYMENT_TARGET: $IOS_SIMULATOR_DEPLOYMENT_TARGET"
[[ "$IOS_SIMULATOR_DEPLOYMENT_TARGET" == 14.0 ]] ||
  die "Release artifacts must target iOS Simulator 14.0, got $IOS_SIMULATOR_DEPLOYMENT_TARGET"

XCRUN_BIN="$(resolve_executable XCRUN xcrun 'Install Xcode command-line tools or set XCRUN.')"
XCODEBUILD_BIN="$(resolve_executable XCODEBUILD xcodebuild 'Install Xcode or set XCODEBUILD.')"
LIPO_BIN="$(resolve_executable LIPO lipo 'Install Xcode command-line tools or set LIPO.')"
LIBTOOL_BIN="$(resolve_executable LIBTOOL libtool 'Install Xcode command-line tools or set LIBTOOL.')"
PLUTIL_BIN="$(resolve_executable PLUTIL plutil 'Install Xcode command-line tools or set PLUTIL.')"
readonly XCRUN_BIN XCODEBUILD_BIN LIPO_BIN LIBTOOL_BIN PLUTIL_BIN

readonly CLANG_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk iphoneos --find clang++)"
readonly AR_BIN="$("$XCRUN_BIN" --sdk iphoneos --find ar)"
readonly NM_BIN="$("$XCRUN_BIN" --sdk iphoneos --find nm)"
readonly NMEDIT_BIN="$("$XCRUN_BIN" --sdk iphoneos --find nmedit)"
readonly RANLIB_BIN="$("$XCRUN_BIN" --sdk iphoneos --find ranlib)"
readonly STRIP_BIN="$("$XCRUN_BIN" --sdk iphoneos --find strip)"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/ios"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/iOS"
readonly XCFRAMEWORK_STAGING="$PLATFORM_BUILD_ROOT/xcframework-staging"
readonly XCODE_VERSION="$("$XCODEBUILD_BIN" -version | awk '/^Xcode / { print $2; exit }')"
readonly XCODE_BUILD_VERSION="$("$XCODEBUILD_BIN" -version | awk '/^Build version / { print $3; exit }')"
readonly IOS_SDK_VERSION="$("$XCRUN_BIN" --sdk iphoneos --show-sdk-version)"
readonly CLANG_VERSION="$("$CLANG_BIN" --version | awk 'NR == 1 { print $4 }')"
assert_exact_version Xcode "$XCODE_VERSION" 26.4
assert_exact_version "Xcode build" "$XCODE_BUILD_VERSION" 17E192
assert_exact_version "iOS SDK" "$IOS_SDK_VERSION" 26.4
assert_exact_version "Apple clang" "$CLANG_VERSION" 21.0.0

reset_build_directory "$PLATFORM_BUILD_ROOT"
mkdir -p -- "$OUTPUT_ROOT" "$XCFRAMEWORK_STAGING"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"

build_variant() {
  local variant="$1"
  local sdk="$2"
  local arch="$3"
  local cpu_family="$4"
  local minimum_flag="$5"
  local minimum_version="$6"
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
c_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$minimum_version']
cpp_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$minimum_version']
c_link_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$minimum_version']
cpp_link_args = ['-arch', '$arch', '-isysroot', '$sdk_path', '$minimum_flag=$minimum_version']
EOF

  # The archive must remain ordinary Mach-O so Xcode nmedit can isolate private symbols.
  build_all_libraries "$variant_root" "$cross_file" static true false false
}

create_aggregate_archive() {
  local variant="$1"
  local output="$2"
  local prefix="$PLATFORM_BUILD_ROOT/$variant/prefix"
  local isolation_root="$PLATFORM_BUILD_ROOT/$variant/native-isolation"
  local linked_object="$isolation_root/babycheese-lottie-native.o"
  local allowed_symbols="$isolation_root/allowed-symbols.txt"
  local defined_symbols="$isolation_root/defined-symbols.txt"
  local private_symbols="$isolation_root/private-symbols.txt"
  local exported_symbols="$isolation_root/exported-symbols.txt"
  local expected_symbols="$isolation_root/expected-symbols.txt"
  local sdk=""
  local sdk_path=""
  local platform=""
  local minimum_version=""
  local arch=""
  local ld_bin=""
  local archive=""
  local thorvg="$prefix/lib/libthorvg-1.a"
  local text_native="$prefix/lib/libbabycheese-lottie-text.a"
  local libraries=(
    "$prefix/lib/libharfbuzz-subset.a"
    "$prefix/lib/libharfbuzz.a"
    "$prefix/lib/libfreetype.a"
    "$prefix/lib/libSheenBidi.a"
  )

  rm -rf -- "$isolation_root"
  mkdir -p -- "$isolation_root"
  for archive in \
    libfreetype.a \
    libharfbuzz.a \
    libharfbuzz-subset.a \
    libSheenBidi.a \
    libbabycheese-lottie-text.a \
    libthorvg-1.a; do
    require_artifact "$prefix/lib/$archive"
  done

  case "$variant" in
    device-arm64)
      sdk=iphoneos
      platform=ios
      minimum_version="$IOS_DEPLOYMENT_TARGET"
      arch=arm64
      ;;
    simulator-arm64)
      sdk=iphonesimulator
      platform=ios-simulator
      minimum_version="$IOS_SIMULATOR_DEPLOYMENT_TARGET"
      arch=arm64
      ;;
    simulator-x86_64)
      sdk=iphonesimulator
      platform=ios-simulator
      minimum_version="$IOS_SIMULATOR_DEPLOYMENT_TARGET"
      arch=x86_64
      ;;
    *)
      die "Unknown iOS aggregate variant: $variant"
      ;;
  esac
  sdk_path="$("$XCRUN_BIN" --sdk "$sdk" --show-sdk-path)"
  ld_bin="$("$XCRUN_BIN" --sdk "$sdk" --find ld)"

  write_native_abi_symbols | sed 's/^/_/' | LC_ALL=C sort -u >"$allowed_symbols"
  cp -- "$allowed_symbols" "$expected_symbols"
  "$ld_bin" \
    -r \
    -arch "$arch" \
    -syslibroot "$sdk_path" \
    -platform_version "$platform" "$minimum_version" "$IOS_SDK_VERSION" \
    -force_load "$thorvg" \
    -force_load "$text_native" \
    "${libraries[@]}" \
    -o "$linked_object"
  "$NM_BIN" -gjU "$linked_object" 2>/dev/null |
    awk '/^_/ { print }' | LC_ALL=C sort -u >"$defined_symbols"
  comm -23 "$defined_symbols" "$allowed_symbols" >"$private_symbols"
  [[ -s "$private_symbols" ]] ||
    die "iOS $variant aggregate did not contain private implementation symbols"
  "$NMEDIT_BIN" -s "$allowed_symbols" "$linked_object"

  mkdir -p -- "$(dirname -- "$output")"
  "$LIBTOOL_BIN" -static -D -o "$output" "$linked_object"
  "$RANLIB_BIN" -D "$output"
  "$NM_BIN" -gjU "$output" 2>/dev/null |
    awk '/^_/ { print }' | LC_ALL=C sort -u >"$exported_symbols"
  cmp "$expected_symbols" "$exported_symbols" ||
    die "iOS $variant aggregate exports do not match the 34-entry package ABI"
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

build_variant device-arm64 iphoneos arm64 aarch64 -miphoneos-version-min "$IOS_DEPLOYMENT_TARGET"
build_variant simulator-arm64 iphonesimulator arm64 aarch64 -mios-simulator-version-min "$IOS_SIMULATOR_DEPLOYMENT_TARGET"
build_variant simulator-x86_64 iphonesimulator x86_64 x86_64 -mios-simulator-version-min "$IOS_SIMULATOR_DEPLOYMENT_TARGET"

create_xcframework

log "The iOS device/simulator XCFramework was written to $OUTPUT_ROOT"
