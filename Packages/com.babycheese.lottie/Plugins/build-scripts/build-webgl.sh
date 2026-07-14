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
readonly LLVM_NM_BIN="$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-nm"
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
  "$LLVM_NM_BIN" \
  "$EMSDK_PYTHON_BIN"; do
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

build_all_libraries "$PLATFORM_BUILD_ROOT" "$CROSS_FILE" static false false true

copy_artifact "$PREFIX/lib/libfreetype.a" "$OUTPUT_ROOT/libfreetype.a" 644
copy_artifact "$PREFIX/lib/libharfbuzz.a" "$OUTPUT_ROOT/libharfbuzz.a" 644
copy_artifact "$PREFIX/lib/libharfbuzz-subset.a" "$OUTPUT_ROOT/libharfbuzz-subset.a" 644
copy_artifact "$PREFIX/lib/libSheenBidi.a" "$OUTPUT_ROOT/libsheenbidi.a" 644
copy_artifact "$PREFIX/lib/libthorvg-1.a" "$OUTPUT_ROOT/libthorvg.a" 644

# Unity's TextRenderingModule already defines FreeType. Namespace this package's pinned
# FreeType at compile time, including its internal global symbols, and compile every consumer
# against the same names. Unity's WebAssembly objcopy only supports section operations, so
# post-build symbol rewriting is not available for these archives.
readonly TEXT_ISOLATION_ROOT="$PLATFORM_BUILD_ROOT/text-isolated"
readonly TEXT_ISOLATION_PREFIX="$TEXT_ISOLATION_ROOT/prefix"
readonly TEXT_ISOLATION_CROSS_FILE="$TEXT_ISOLATION_ROOT/cross.ini"
readonly TEXT_ISOLATION_FREETYPE_SOURCE="$TEXT_ISOLATION_ROOT/freetype-source"
readonly TEXT_SYMBOL_LIST="$TEXT_ISOLATION_ROOT/freetype-symbols.txt"
readonly TEXT_SYMBOL_HEADER="$TEXT_ISOLATION_ROOT/freetype-symbol-prefix.h"
readonly TEXT_DEFINED_SYMBOLS="$TEXT_ISOLATION_ROOT/aggregate-defined.txt"
readonly TEXT_UNDEFINED_SYMBOLS="$TEXT_ISOLATION_ROOT/aggregate-undefined.txt"
readonly TEXT_EXPECTED_PREFIXED_SYMBOLS="$TEXT_ISOLATION_ROOT/expected-prefixed-symbols.txt"
readonly TEXT_UNPREFIXED_DEFINITIONS="$TEXT_ISOLATION_ROOT/unprefixed-definitions.txt"
readonly TEXT_UNPREFIXED_REFERENCES="$TEXT_ISOLATION_ROOT/unprefixed-references.txt"
readonly TEXT_MISSING_PREFIXED_DEFINITIONS="$TEXT_ISOLATION_ROOT/missing-prefixed-definitions.txt"
readonly TEXT_UNRESOLVED_PREFIXED_REFERENCES="$TEXT_ISOLATION_ROOT/unresolved-prefixed-references.txt"
readonly TEXT_NATIVE_ISOLATED="$TEXT_ISOLATION_PREFIX/lib/libbabycheese-lottie-text.a"
readonly FREETYPE_ISOLATED="$TEXT_ISOLATION_PREFIX/lib/libfreetype.a"
readonly HARFBUZZ_ISOLATED="$TEXT_ISOLATION_PREFIX/lib/libharfbuzz.a"
readonly HARFBUZZ_SUBSET_ISOLATED="$TEXT_ISOLATION_PREFIX/lib/libharfbuzz-subset.a"
readonly SHEENBIDI_ISOLATED="$TEXT_ISOLATION_PREFIX/lib/libSheenBidi.a"
mkdir -p -- "$TEXT_ISOLATION_ROOT" "$TEXT_ISOLATION_PREFIX"

"$LLVM_NM_BIN" \
  -g \
  --defined-only \
  -j \
  "$PREFIX/lib/libfreetype.a" \
  2>/dev/null |
  awk 'NF && substr($0, length($0), 1) != ":"' |
  LC_ALL=C sort -u >"$TEXT_SYMBOL_LIST"
[[ -s "$TEXT_SYMBOL_LIST" ]] || die "WebGL FreeType symbol discovery produced an empty map"
awk '
  BEGIN { print "#ifndef BABYCHEESE_LOTTIE_FREETYPE_SYMBOL_PREFIX_H";
          print "#define BABYCHEESE_LOTTIE_FREETYPE_SYMBOL_PREFIX_H";
          print "#define BABYCHEESE_LOTTIE_FREETYPE_PREFIX 1" }
  /^[A-Za-z_][A-Za-z0-9_]*$/ {
    print "#define " $0 " bc_lottie_text_private_" $0
    count++
  }
  END {
    print "#endif";
    if (count == 0) exit 1
  }
' "$TEXT_SYMBOL_LIST" >"$TEXT_SYMBOL_HEADER" ||
  die "WebGL FreeType symbol-prefix header generation failed"

cat >"$TEXT_ISOLATION_CROSS_FILE" <<EOF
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
pkg_config_libdir = '$TEXT_ISOLATION_PREFIX/lib/pkgconfig'

[built-in options]
c_args = ['-DHB_NO_MT=1', '-include', '$TEXT_SYMBOL_HEADER']
cpp_args = ['-DHB_NO_MT=1', '-include', '$TEXT_SYMBOL_HEADER']
EOF

prepare_prefixed_freetype_source "$TEXT_ISOLATION_FREETYPE_SOURCE"
build_freetype \
  "$TEXT_ISOLATION_ROOT/freetype" \
  "$TEXT_ISOLATION_PREFIX" \
  "$TEXT_ISOLATION_CROSS_FILE" \
  static
build_harfbuzz \
  "$TEXT_ISOLATION_ROOT/harfbuzz" \
  "$TEXT_ISOLATION_PREFIX" \
  "$TEXT_ISOLATION_CROSS_FILE" \
  static
build_sheenbidi \
  "$TEXT_ISOLATION_ROOT/sheenbidi" \
  "$TEXT_ISOLATION_PREFIX" \
  "$TEXT_ISOLATION_CROSS_FILE" \
  static
build_text_native \
  "$TEXT_ISOLATION_ROOT/text-native" \
  "$TEXT_ISOLATION_PREFIX" \
  "$TEXT_ISOLATION_CROSS_FILE" \
  static

# Unity imports one WebGL archive per enabled plugin. Fold the isolated text ABI and its exact
# implementation dependencies into one archive so the generated __Internal calls cannot be
# discarded because a separately shipped dependency archive is disabled in the PluginImporter.
readonly TEXT_AGGREGATE="$PLATFORM_BUILD_ROOT/libbabycheese-lottie-text.a"
rm -f -- "$TEXT_AGGREGATE"
"$EMAR_BIN" -M <<EOF
CREATE $TEXT_AGGREGATE
ADDLIB $TEXT_NATIVE_ISOLATED
ADDLIB $SHEENBIDI_ISOLATED
ADDLIB $HARFBUZZ_SUBSET_ISOLATED
ADDLIB $HARFBUZZ_ISOLATED
ADDLIB $FREETYPE_ISOLATED
SAVE
END
EOF

"$LLVM_NM_BIN" -g --defined-only -j "$TEXT_AGGREGATE" 2>/dev/null |
  awk 'NF && substr($0, length($0), 1) != ":"' |
  LC_ALL=C sort -u >"$TEXT_DEFINED_SYMBOLS"
"$LLVM_NM_BIN" -g --undefined-only -j "$TEXT_AGGREGATE" 2>/dev/null |
  awk 'NF && substr($0, length($0), 1) != ":"' |
  LC_ALL=C sort -u >"$TEXT_UNDEFINED_SYMBOLS"
awk '{ print "bc_lottie_text_private_" $0 }' "$TEXT_SYMBOL_LIST" \
  >"$TEXT_EXPECTED_PREFIXED_SYMBOLS"
comm -12 "$TEXT_SYMBOL_LIST" "$TEXT_DEFINED_SYMBOLS" >"$TEXT_UNPREFIXED_DEFINITIONS"
comm -12 "$TEXT_SYMBOL_LIST" "$TEXT_UNDEFINED_SYMBOLS" >"$TEXT_UNPREFIXED_REFERENCES"
comm -23 \
  "$TEXT_EXPECTED_PREFIXED_SYMBOLS" \
  "$TEXT_DEFINED_SYMBOLS" >"$TEXT_MISSING_PREFIXED_DEFINITIONS"
awk '/^bc_lottie_text_private_/' "$TEXT_UNDEFINED_SYMBOLS" |
  comm -23 - "$TEXT_DEFINED_SYMBOLS" >"$TEXT_UNRESOLVED_PREFIXED_REFERENCES"
[[ ! -s "$TEXT_UNPREFIXED_DEFINITIONS" ]] ||
  die "WebGL text aggregate still defines unprefixed dependency symbols"
[[ ! -s "$TEXT_UNPREFIXED_REFERENCES" ]] ||
  die "WebGL text aggregate still references unprefixed dependency symbols"
[[ ! -s "$TEXT_MISSING_PREFIXED_DEFINITIONS" ]] ||
  die "WebGL text aggregate is missing prefixed FreeType definitions"
[[ ! -s "$TEXT_UNRESOLVED_PREFIXED_REFERENCES" ]] ||
  die "WebGL text aggregate has unresolved prefixed FreeType references"
for symbol in \
  bc_text_font_create \
  bc_text_font_destroy \
  bc_text_font_has_glyph \
  bc_text_font_shape \
  bc_text_font_get_outline \
  bc_text_font_subset \
  bc_text_bidi_runs \
  bc_text_script_runs \
  bc_text_bidi_mirrors; do
  grep -Fxq "$symbol" "$TEXT_DEFINED_SYMBOLS" ||
    die "WebGL text aggregate is missing required export $symbol"
done
copy_artifact "$TEXT_AGGREGATE" "$OUTPUT_ROOT/libbabycheese-lottie-text.a" 644

log "WebGL static libraries were written to $OUTPUT_ROOT"
