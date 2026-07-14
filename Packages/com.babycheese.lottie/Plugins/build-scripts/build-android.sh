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
log "patchelf: $PATCHELF_BIN ($("$PATCHELF_BIN" --version))"

readonly UNITY_INSTALL_ROOT="$(resolve_unity_install_root)"
readonly ANDROID_NDK_ROOT="${ANDROID_NDK_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/AndroidPlayer/NDK}"
readonly ANDROID_API="${ANDROID_API:-23}"
[[ -f "$ANDROID_NDK_ROOT/source.properties" ]] || die "Unity Android NDK not found at $ANDROID_NDK_ROOT. Install Android Build Support or set ANDROID_NDK_ROOT."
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
prepare_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"
mkdir -p -- "$OUTPUT_ROOT"

rewrite_needed_family() {
  local library="$1"
  local dependency_stem="$2"
  local replacement="$3"
  local needed=""

  while IFS= read -r needed; do
    case "$needed" in
      "$dependency_stem".so|"$dependency_stem".so.*)
        "$PATCHELF_BIN" --replace-needed "$needed" "$replacement" "$library"
        ;;
    esac
  done < <("$PATCHELF_BIN" --print-needed "$library")
}

normalize_android_library() {
  local library="$1"
  local soname="$2"

  "$PATCHELF_BIN" --set-soname "$soname" "$library"
  if "$PATCHELF_BIN" --print-needed "$library" | grep -Eq '^lib(freetype|harfbuzz)(-subset)?[.]so[.]|^libSheenBidi[.]so($|[.])'; then
    die "$library still references a versioned or non-packaged project library after ELF normalization"
  fi
}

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

  build_all_libraries "$variant_root" "$cross_file" shared true "$simd_support" true

  if [[ "$simd_support" == true ]]; then
    grep -qF '#define THORVG_NEON_VECTOR_SUPPORT 1' "$variant_root/thorvg/config.h" ||
      die "Android arm64 ThorVG did not select neon-aarch SIMD"
  elif grep -qF '#define THORVG_NEON_VECTOR_SUPPORT 1' "$variant_root/thorvg/config.h"; then
    die "Android $abi unexpectedly enabled ThorVG NEON SIMD"
  fi

  find "$output_directory" -maxdepth 1 -type f \
    \( -name 'libfreetype.so.*' -o -name 'libharfbuzz.so.*' -o -name 'libharfbuzz-subset.so.*' -o -name 'libSheenBidi.so.*' -o -name 'libbabycheese-lottie-text.so.*' -o -name 'libthorvg-1.so.*' \) \
    ! -name '*.meta' \
    -delete
  copy_artifact "$prefix/lib/libfreetype.so" "$output_directory/libfreetype.so" 755
  copy_artifact "$prefix/lib/libharfbuzz.so" "$output_directory/libharfbuzz.so" 755
  copy_artifact "$prefix/lib/libharfbuzz-subset.so" "$output_directory/libharfbuzz-subset.so" 755
  copy_artifact "$prefix/lib/libSheenBidi.so" "$output_directory/libsheenbidi.so" 755
  copy_artifact "$prefix/lib/libbabycheese-lottie-text.so" "$output_directory/libbabycheese-lottie-text.so" 755
  copy_artifact "$prefix/lib/libthorvg-1.so" "$output_directory/libthorvg.so" 755

  rewrite_needed_family "$output_directory/libharfbuzz.so" libfreetype libfreetype.so
  rewrite_needed_family "$output_directory/libharfbuzz-subset.so" libfreetype libfreetype.so
  rewrite_needed_family "$output_directory/libharfbuzz-subset.so" libharfbuzz libharfbuzz.so
  rewrite_needed_family "$output_directory/libbabycheese-lottie-text.so" libfreetype libfreetype.so
  rewrite_needed_family "$output_directory/libbabycheese-lottie-text.so" libharfbuzz libharfbuzz.so
  rewrite_needed_family "$output_directory/libbabycheese-lottie-text.so" libharfbuzz-subset libharfbuzz-subset.so
  rewrite_needed_family "$output_directory/libbabycheese-lottie-text.so" libSheenBidi libsheenbidi.so
  normalize_android_library "$output_directory/libfreetype.so" libfreetype.so
  normalize_android_library "$output_directory/libharfbuzz.so" libharfbuzz.so
  normalize_android_library "$output_directory/libharfbuzz-subset.so" libharfbuzz-subset.so
  normalize_android_library "$output_directory/libsheenbidi.so" libsheenbidi.so
  normalize_android_library "$output_directory/libbabycheese-lottie-text.so" libbabycheese-lottie-text.so
  normalize_android_library "$output_directory/libthorvg.so" libthorvg.so
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libfreetype.so"
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libharfbuzz.so"
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libharfbuzz-subset.so"
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libsheenbidi.so"
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libbabycheese-lottie-text.so"
  "$LLVM_STRIP" --strip-unneeded "$output_directory/libthorvg.so"
}

build_abi arm64-v8a aarch64-linux-android aarch64 aarch64
build_abi armeabi-v7a armv7a-linux-androideabi arm armv7
build_abi x86_64 x86_64-linux-android x86_64 x86_64

log "Android libraries for arm64-v8a, armeabi-v7a, and x86_64 were written to $OUTPUT_ROOT"
