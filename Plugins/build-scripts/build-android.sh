#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

assert_all_sources
resolve_build_tools

PATCHELF_BIN="$(resolve_executable PATCHELF patchelf 'Install it with `brew install patchelf` or set PATCHELF.')"
readonly PATCHELF_BIN
readonly PATCHELF_VERSION="$("$PATCHELF_BIN" --version | awk '{ print $2 }')"
assert_exact_version patchelf "$PATCHELF_VERSION" 0.19.1
log "patchelf: $PATCHELF_BIN ($PATCHELF_VERSION)"

readonly UNITY_INSTALL_ROOT="$(resolve_unity_install_root)"
readonly ANDROID_NDK_ROOT="${ANDROID_NDK_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/AndroidPlayer/NDK}"
readonly ANDROID_API="${ANDROID_API:-23}"
[[ -f "$ANDROID_NDK_ROOT/source.properties" ]] || die "Unity Android NDK not found at $ANDROID_NDK_ROOT. Install Android Build Support or set ANDROID_NDK_ROOT."
readonly ANDROID_NDK_VERSION="$(awk -F'= ' '/^Pkg.Revision/ { print $2; exit }' "$ANDROID_NDK_ROOT/source.properties")"
assert_exact_version "Android NDK" "$ANDROID_NDK_VERSION" 27.2.12479018
[[ "$ANDROID_API" =~ ^[0-9]+$ ]] || die "ANDROID_API must be an integer: $ANDROID_API"
(( ANDROID_API >= 21 )) || die "ANDROID_API must be at least 21 for the required 64-bit ABIs"

case "$(uname -s)" in
  Darwin) readonly NDK_HOST_PATTERN="darwin-*" ;;
  Linux) readonly NDK_HOST_PATTERN="linux-*" ;;
  *) die "Android cross-builds are supported from macOS or Linux" ;;
esac

NDK_TOOLCHAIN=""
for candidate in "$ANDROID_NDK_ROOT"/toolchains/llvm/prebuilt/$NDK_HOST_PATTERN; do
  if [[ -x "$candidate/bin/clang" ]]; then
    NDK_TOOLCHAIN="$candidate"
    break
  fi
done
[[ -n "$NDK_TOOLCHAIN" ]] || die "No usable LLVM toolchain found under $ANDROID_NDK_ROOT/toolchains/llvm/prebuilt"
readonly NDK_TOOLCHAIN

readonly LLVM_AR="$NDK_TOOLCHAIN/bin/llvm-ar"
readonly LLVM_STRIP="$NDK_TOOLCHAIN/bin/llvm-strip"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/android"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/Android"
[[ -x "$LLVM_AR" && -x "$LLVM_STRIP" ]] || die "Unity NDK LLVM archive/strip tools are incomplete under $NDK_TOOLCHAIN"

reset_build_directory "$PLATFORM_BUILD_ROOT"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
mkdir -p -- "$OUTPUT_ROOT"

build_abi() {
  local abi="$1"
  local clang_triple="$2"
  local cpu_family="$3"
  local cpu="$4"
  local variant_root="$PLATFORM_BUILD_ROOT/$abi"
  local prefix="$variant_root/prefix"
  local cross_file="$variant_root/cross.ini"
  local cc="$NDK_TOOLCHAIN/bin/${clang_triple}${ANDROID_API}-clang"
  local cxx="$NDK_TOOLCHAIN/bin/${clang_triple}${ANDROID_API}-clang++"
  local output_directory="$OUTPUT_ROOT/$abi"
  local simd_support=false
  local clang_version=""

  if [[ "$abi" == arm64-v8a ]]; then
    simd_support=true
  fi

  [[ -x "$cc" && -x "$cxx" ]] || die "NDK compiler wrappers for $abi API $ANDROID_API are missing under $NDK_TOOLCHAIN/bin"
  mkdir -p -- "$variant_root" "$prefix" "$output_directory"
  cat >"$cross_file" <<EOF
[binaries]
c = '$cc'
cpp = '$cxx'
ar = '$LLVM_AR'
strip = '$LLVM_STRIP'
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'android'
cpu_family = '$cpu_family'
cpu = '$cpu'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$prefix/lib/pkgconfig'

[built-in options]
c_args = ['-fPIC']
cpp_args = ['-fPIC']
c_link_args = ['-Wl,-z,max-page-size=16384', '-Wl,-z,common-page-size=16384']
cpp_link_args = ['-Wl,-z,max-page-size=16384', '-Wl,-z,common-page-size=16384']
EOF

  clang_version="$("$cc" --version | sed -n '1s/.*clang version \([0-9][^ ]*\).*/\1/p')"
  assert_exact_version "Android clang" "$clang_version" 18.0.3
  build_all_libraries "$variant_root" "$cross_file" static true "$simd_support" true

  if [[ "$simd_support" == true ]]; then
    grep -qF '#define THORVG_NEON_VECTOR_SUPPORT 1' "$variant_root/thorvg/config.h" ||
      die "Android arm64 ThorVG did not select neon-aarch SIMD"
  elif grep -qF '#define THORVG_NEON_VECTOR_SUPPORT 1' "$variant_root/thorvg/config.h"; then
    die "Android $abi unexpectedly enabled ThorVG NEON SIMD"
  fi

  find "$output_directory" -maxdepth 1 -type f -name '*.so' ! -name '*.meta' -delete
  rm -f -- "$output_directory/thorvg.exports" "$output_directory/text.exports"
  link_package_library "$cxx" "$prefix" "$output_directory" thorvg
  link_package_library "$cxx" "$prefix" "$output_directory" text
}

link_package_library() {
  local cxx="$1"
  local prefix="$2"
  local output_directory="$3"
  local component="$4"
  local output_name="libbabycheese-lottie-$component.so"
  local output="$output_directory/$output_name"
  local version_script="$prefix/$component.exports"
  local archive=""
  local archives=(-lm -ldl)
  local force_archives=()

  if [[ "$component" == thorvg ]]; then
    force_archives+=("$prefix/lib/libthorvg-1.a")
  else
    force_archives+=("$prefix/lib/libbabycheese-lottie-text.a")
    for archive in \
      libharfbuzz-subset.a \
      libharfbuzz.a \
      libfreetype.a \
      libSheenBidi.a; do
      archives+=("$prefix/lib/$archive")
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

  for archive in "${force_archives[@]}"; do
    require_artifact "$archive"
  done
  for archive in "${archives[@]}"; do
    [[ "$archive" == -* ]] || require_artifact "$archive"
  done
  "$cxx" \
    -shared \
    -static-libstdc++ \
    -Wl,--build-id=none \
    "-Wl,-soname,$output_name" \
    "-Wl,--version-script=$version_script" \
    -Wl,-z,max-page-size=16384 \
    -Wl,-z,common-page-size=16384 \
    -Wl,--whole-archive \
    "${force_archives[@]}" \
    -Wl,--no-whole-archive \
    -Wl,--start-group \
    "${archives[@]}" \
    -Wl,--end-group \
    -o "$output"
  "$LLVM_STRIP" --strip-unneeded "$output"
  [[ "$("$PATCHELF_BIN" --print-soname "$output")" == "$output_name" ]] ||
    die "$output does not have the expected Android SONAME"
}

build_abi arm64-v8a aarch64-linux-android aarch64 aarch64
build_abi armeabi-v7a armv7a-linux-androideabi arm armv7
build_abi x86_64 x86_64-linux-android x86_64 x86_64

log "Android libraries for arm64-v8a, armeabi-v7a, and x86_64 were written to $OUTPUT_ROOT"
