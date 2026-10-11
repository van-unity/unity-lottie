#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

if [[ "${1:-}" == --text-wasm2023 && $# == 1 ]]; then
  resolve_git_tool
  assert_pinned_source "HarfBuzz" "$HARFBUZZ_SOURCE" "$HARFBUZZ_COMMIT"
  assert_pinned_source "FreeType" "$FREETYPE_SOURCE" "$FREETYPE_COMMIT"
  assert_pinned_source "SheenBidi" "$SHEENBIDI_SOURCE" "$SHEENBIDI_COMMIT"
  resolve_build_tools

  # Keep this variant readable by the minimum editor's LLVM 17 toolchain.
  readonly SDK_ROOT="${EMSDK_UPSTREAM_ROOT:?Set EMSDK_UPSTREAM_ROOT to the pinned standalone Emscripten 3.1.39 upstream directory}"
  readonly EM_CONFIG_PATH="${EM_CONFIG:?Set EM_CONFIG to the standalone SDK configuration}"
  readonly EMCC_BIN="$SDK_ROOT/emscripten/emcc"
  readonly EMCXX_BIN="$SDK_ROOT/emscripten/em++"
  readonly EMAR_BIN="$SDK_ROOT/emscripten/emar"
  readonly EMSTRIP_BIN="$SDK_ROOT/emscripten/emstrip"
  readonly LLVM_AR_BIN="$SDK_ROOT/bin/llvm-ar"
  readonly LLVM_NM_BIN="$SDK_ROOT/bin/llvm-nm"
  readonly WASM_LD_BIN="$SDK_ROOT/bin/wasm-ld"
  [[ -f "$EM_CONFIG_PATH" ]] || die "Emscripten configuration not found: $EM_CONFIG_PATH"
  for tool in "$EMCC_BIN" "$EMCXX_BIN" "$EMAR_BIN" "$EMSTRIP_BIN" \
    "$LLVM_AR_BIN" "$LLVM_NM_BIN" "$WASM_LD_BIN"; do
    [[ -x "$tool" ]] || die "Emscripten tool is missing or non-executable: $tool"
  done
  assert_exact_version Emscripten \
    "$(tr -d '[:space:]' <"$SDK_ROOT/emscripten/emscripten-version.txt")" 3.1.39-git
  assert_exact_version "WebGL LLVM" \
    "$("$LLVM_AR_BIN" --version | awk '/LLVM version/ { print $3; exit }')" 17.0.0git

  readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/webgl-text-wasm2023"
  readonly PREFIX="$PLATFORM_BUILD_ROOT/prefix"
  readonly CROSS_FILE="$PLATFORM_BUILD_ROOT/cross.ini"
  readonly OUTPUT="$PLUGINS_ROOT/WebGL/libbabycheese-lottie-text-wasm2023.a"
  reset_build_directory "$PLATFORM_BUILD_ROOT"
  mkdir -p -- "$PREFIX" "$(dirname -- "$OUTPUT")"
  export EM_CONFIG="$EM_CONFIG_PATH"

  cat >"$CROSS_FILE" <<EOF
[binaries]
c = '$EMCC_BIN'
cpp = '$EMCXX_BIN'
ar = '$EMAR_BIN'
strip = '$EMSTRIP_BIN'
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'emscripten'
cpu_family = 'wasm32'
cpu = 'wasm32'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$PREFIX/lib/pkgconfig'

[built-in options]
c_args = ['-DHB_NO_MT=1', '-fwasm-exceptions', '-sSUPPORT_LONGJMP=wasm', '-msimd128', '-msse4.2', '-mbulk-memory', '-mnontrapping-fptoint']
cpp_args = ['-DHB_NO_MT=1', '-fwasm-exceptions', '-sSUPPORT_LONGJMP=wasm', '-msimd128', '-msse4.2', '-mbulk-memory', '-mnontrapping-fptoint']
b_lto = true
EOF

  build_freetype "$PLATFORM_BUILD_ROOT/freetype" "$PREFIX" "$CROSS_FILE" static
  build_harfbuzz "$PLATFORM_BUILD_ROOT/harfbuzz" "$PREFIX" "$CROSS_FILE" static
  build_sheenbidi "$PLATFORM_BUILD_ROOT/sheenbidi" "$PREFIX" "$CROSS_FILE" static
  build_text_native "$PLATFORM_BUILD_ROOT/text-native" "$PREFIX" "$CROSS_FILE" static

  readonly ISOLATION_ROOT="$PLATFORM_BUILD_ROOT/text-isolation"
  mkdir -p -- "$ISOLATION_ROOT"
  write_text_abi_symbols | LC_ALL=C sort -u >"$ISOLATION_ROOT/allowed-symbols.txt"
  inputs=()
  exports=()
  index=0
  for archive in libbabycheese-lottie-text.a libharfbuzz-subset.a \
    libharfbuzz.a libfreetype.a libSheenBidi.a; do
    require_artifact "$PREFIX/lib/$archive"
    index=$((index + 1))
    mkdir -p -- "$ISOLATION_ROOT/archive-$index"
    (cd -- "$ISOLATION_ROOT/archive-$index" && "$LLVM_AR_BIN" x "$PREFIX/lib/$archive")
    while IFS= read -r member; do
      if [[ "$index" == 3 && -f "$ISOLATION_ROOT/archive-2/$(basename -- "$member")" ]]; then
        continue
      fi
      inputs+=("$member")
    done < <(find "$ISOLATION_ROOT/archive-$index" -type f -name '*.o' | LC_ALL=C sort)
  done
  ((${#inputs[@]} > 0)) || die "WebGL Text archive extraction produced no bitcode inputs"
  while IFS= read -r symbol; do
    exports+=("--export=$symbol")
  done <"$ISOLATION_ROOT/allowed-symbols.txt"

  # The standalone SDK omits llvm-link/opt. Retain LLVM 17's own pre-optimization
  # internalization output; do not re-encode it with a newer editor's LLVM.
  "$WASM_LD_BIN" --no-entry --allow-undefined --save-temps --lto-O0 \
    "${exports[@]}" "${inputs[@]}" -o "$ISOLATION_ROOT/text.wasm"
  cp -- "$ISOLATION_ROOT/text.wasm.0.2.internalize.bc" "$ISOLATION_ROOT/internal.bc"
  "$LLVM_NM_BIN" -g --defined-only -j "$ISOLATION_ROOT/internal.bc" |
    LC_ALL=C sort -u >"$ISOLATION_ROOT/exported-symbols.txt"
  cmp "$ISOLATION_ROOT/allowed-symbols.txt" "$ISOLATION_ROOT/exported-symbols.txt" ||
    die "WebGL Wasm 2023 Text archive exports do not match its package ABI"
  "$LLVM_AR_BIN" rcsD "$ISOLATION_ROOT/text.a" "$ISOLATION_ROOT/internal.bc"
  install -m 644 "$ISOLATION_ROOT/text.a" "$OUTPUT"
  log "WebGL Wasm 2023 Text archive was written to $OUTPUT"
  exit 0
fi
[[ $# == 0 ]] || die "usage: build-webgl.sh [--text-wasm2023]"

assert_all_sources
resolve_build_tools

readonly UNITY_INSTALL_ROOT="$(resolve_unity_install_root)"
readonly UNITY_EMSCRIPTEN_ROOT="${UNITY_EMSCRIPTEN_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/WebGLSupport/BuildTools/Emscripten}"
readonly EM_CONFIG_PATH="${EM_CONFIG:-$UNITY_EMSCRIPTEN_ROOT/.emscripten}"
readonly EMCC_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emcc"
readonly EMCXX_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/em++"
readonly EMAR_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emar"
readonly EMSTRIP_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emstrip"
readonly LLVM_AR_BIN="$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-ar"
readonly LLVM_LINK_BIN="$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-link"
readonly LLVM_NM_BIN="$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-nm"
readonly LLVM_OPT_BIN="$UNITY_EMSCRIPTEN_ROOT/llvm/opt"
readonly EMSDK_PYTHON_BIN="$UNITY_EMSCRIPTEN_ROOT/python/bin/python3"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/webgl"
readonly PREFIX="$PLATFORM_BUILD_ROOT/prefix"
readonly CROSS_FILE="$PLATFORM_BUILD_ROOT/cross.ini"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/WebGL"

[[ -f "$EM_CONFIG_PATH" ]] || die "Unity Emscripten configuration not found: $EM_CONFIG_PATH. Install WebGL Build Support or set UNITY_EMSCRIPTEN_ROOT."
for tool in \
  "$EMCC_BIN" \
  "$EMCXX_BIN" \
  "$EMAR_BIN" \
  "$EMSTRIP_BIN" \
  "$LLVM_AR_BIN" \
  "$LLVM_LINK_BIN" \
  "$LLVM_NM_BIN" \
  "$LLVM_OPT_BIN" \
  "$EMSDK_PYTHON_BIN"; do
  [[ -x "$tool" ]] || die "Unity Emscripten tool is missing or non-executable: $tool"
done
readonly EMSCRIPTEN_VERSION="$(tr -d '[:space:]' <"$UNITY_EMSCRIPTEN_ROOT/emscripten/emscripten-version.txt")"
readonly WEBGL_LLVM_VERSION="$("$LLVM_LINK_BIN" --version | awk '/LLVM version/ { print $3; exit }')"
assert_exact_version Emscripten "$EMSCRIPTEN_VERSION" 3.1.39-git
assert_exact_version "WebGL LLVM" "$WEBGL_LLVM_VERSION" 17.0.0git

reset_build_directory "$PLATFORM_BUILD_ROOT"
mkdir -p -- "$PREFIX" "$OUTPUT_ROOT"
prepare_static_thorvg_source "$PLATFORM_BUILD_ROOT/thorvg-source"

export EM_CONFIG="$EM_CONFIG_PATH"
export EMSDK_PYTHON="$EMSDK_PYTHON_BIN"
export PYTHON="$EMSDK_PYTHON_BIN"

cat >"$CROSS_FILE" <<EOF
[binaries]
c = '$EMCC_BIN'
cpp = '$EMCXX_BIN'
ar = '$EMAR_BIN'
strip = '$EMSTRIP_BIN'
pkg-config = '$PKG_CONFIG_BIN'

[host_machine]
system = 'emscripten'
cpu_family = 'wasm32'
cpu = 'wasm32'
endian = 'little'

[properties]
needs_exe_wrapper = true
pkg_config_libdir = '$PREFIX/lib/pkgconfig'

[built-in options]
c_args = ['-DHB_NO_MT=1']
cpp_args = ['-DHB_NO_MT=1']
b_lto = true
EOF

build_all_libraries "$PLATFORM_BUILD_ROOT" "$CROSS_FILE" static false false true

link_package_archive() {
  local component="$1"
  local output="$OUTPUT_ROOT/libbabycheese-lottie-$component.a"
  local isolation_root="$PLATFORM_BUILD_ROOT/$component-isolation"
  local linked_bitcode="$isolation_root/linked.bc"
  local internal_bitcode="$isolation_root/internal.bc"
  local allowed_symbols="$isolation_root/allowed-symbols.txt"
  local expected_symbols="$isolation_root/expected-symbols.txt"
  local exported_symbols="$isolation_root/exported-symbols.txt"
  local archive=""
  local member=""
  local index=0
  local archives=()
  local inputs=()

  rm -rf -- "$isolation_root"
  mkdir -p -- "$isolation_root"
  if [[ "$component" == thorvg ]]; then
    write_thorvg_abi_symbols >"$allowed_symbols"
    archives+=("$PREFIX/lib/libthorvg-1.a")
  else
    write_text_abi_symbols >"$allowed_symbols"
    for archive in \
      libbabycheese-lottie-text.a \
      libharfbuzz-subset.a \
      libharfbuzz.a \
      libfreetype.a \
      libSheenBidi.a; do
      archives+=("$PREFIX/lib/$archive")
    done
  fi
  LC_ALL=C sort -u "$allowed_symbols" -o "$allowed_symbols"
  cp -- "$allowed_symbols" "$expected_symbols"

  for archive in "${archives[@]}"; do
    require_artifact "$archive"
    index=$((index + 1))
    mkdir -p -- "$isolation_root/archive-$index"
    (
      cd -- "$isolation_root/archive-$index"
      "$LLVM_AR_BIN" x "$archive"
    )
    while IFS= read -r member; do
      if [[ "$component" == text && "$index" == 3 &&
            -f "$isolation_root/archive-2/$(basename -- "$member")" ]]; then
        continue
      fi
      inputs+=("$member")
    done < <(find "$isolation_root/archive-$index" -type f -name '*.o' | LC_ALL=C sort)
  done
  ((${#inputs[@]} > 0)) || die "WebGL $component archive extraction produced no bitcode inputs"

  "$LLVM_LINK_BIN" "${inputs[@]}" -o "$linked_bitcode"
  "$LLVM_OPT_BIN" \
    --passes=internalize \
    "--internalize-public-api-file=$allowed_symbols" \
    "$linked_bitcode" \
    -o "$internal_bitcode"
  rm -f -- "$output"
  "$LLVM_AR_BIN" rcsD "$output" "$internal_bitcode"
  "$LLVM_NM_BIN" -g --defined-only -j "$output" 2>/dev/null |
    awk 'NF && substr($0, length($0), 1) != ":"' |
    LC_ALL=C sort -u >"$exported_symbols"
  cmp "$expected_symbols" "$exported_symbols" ||
    die "WebGL $component archive exports do not match its package ABI"
}

find "$OUTPUT_ROOT" -maxdepth 1 -type f -name '*.a' ! -name 'libbabycheese-lottie-text-wasm2023.a' -delete
link_package_archive thorvg
link_package_archive text

log "WebGL package-isolated static libraries were written to $OUTPUT_ROOT"
