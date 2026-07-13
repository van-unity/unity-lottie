#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

assert_all_sources
resolve_build_tools

readonly UNITY_INSTALL_ROOT="$(resolve_unity_install_root)"
readonly UNITY_EMSCRIPTEN_ROOT="${UNITY_EMSCRIPTEN_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/WebGLSupport/BuildTools/Emscripten}"
readonly EM_CONFIG_PATH="${EM_CONFIG:-$UNITY_EMSCRIPTEN_ROOT/.emscripten}"
readonly EMCC_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emcc"
readonly EMCXX_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/em++"
readonly EMAR_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emar"
readonly EMSTRIP_BIN="$UNITY_EMSCRIPTEN_ROOT/emscripten/emstrip"
readonly EMSDK_PYTHON_BIN="$UNITY_EMSCRIPTEN_ROOT/python/bin/python3"
readonly PLATFORM_BUILD_ROOT="$BUILD_ROOT/webgl"
readonly PREFIX="$PLATFORM_BUILD_ROOT/prefix"
readonly CROSS_FILE="$PLATFORM_BUILD_ROOT/cross.ini"
readonly OUTPUT_ROOT="$PLUGINS_ROOT/WebGL"

[[ -f "$EM_CONFIG_PATH" ]] || die "Unity Emscripten configuration not found: $EM_CONFIG_PATH. Install WebGL Build Support or set UNITY_EMSCRIPTEN_ROOT."
for tool in "$EMCC_BIN" "$EMCXX_BIN" "$EMAR_BIN" "$EMSTRIP_BIN" "$EMSDK_PYTHON_BIN"; do
  [[ -x "$tool" ]] || die "Unity Emscripten tool is missing or non-executable: $tool"
done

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
EOF

build_all_libraries "$PLATFORM_BUILD_ROOT" "$CROSS_FILE" static false

copy_artifact "$PREFIX/lib/libfreetype.a" "$OUTPUT_ROOT/libfreetype.a" 644
copy_artifact "$PREFIX/lib/libharfbuzz.a" "$OUTPUT_ROOT/libharfbuzz.a" 644
copy_artifact "$PREFIX/lib/libharfbuzz-subset.a" "$OUTPUT_ROOT/libharfbuzz-subset.a" 644
copy_artifact "$PREFIX/lib/libSheenBidi.a" "$OUTPUT_ROOT/libsheenbidi.a" 644
copy_artifact "$PREFIX/lib/libthorvg-1.a" "$OUTPUT_ROOT/libthorvg.a" 644

# Unity imports one WebGL archive per enabled plugin. Fold the text ABI and its exact
# implementation dependencies into one archive so the generated __Internal calls cannot be
# discarded because a separately shipped dependency archive is disabled in the PluginImporter.
readonly TEXT_AGGREGATE="$PLATFORM_BUILD_ROOT/libbabycheese-lottie-text.a"
rm -f -- "$TEXT_AGGREGATE"
"$EMAR_BIN" -M <<EOF
CREATE $TEXT_AGGREGATE
ADDLIB $PREFIX/lib/libbabycheese-lottie-text.a
ADDLIB $PREFIX/lib/libSheenBidi.a
ADDLIB $PREFIX/lib/libharfbuzz-subset.a
ADDLIB $PREFIX/lib/libharfbuzz.a
ADDLIB $PREFIX/lib/libfreetype.a
SAVE
END
EOF
copy_artifact "$TEXT_AGGREGATE" "$OUTPUT_ROOT/libbabycheese-lottie-text.a" 644

log "WebGL static libraries were written to $OUTPUT_ROOT"
