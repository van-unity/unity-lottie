#!/usr/bin/env bash

if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then
  printf 'build-common.sh is sourced by the platform build scripts; do not run it directly.\n' >&2
  exit 64
fi

if [[ -n "${BABYCHEESE_LOTTIE_BUILD_COMMON_LOADED:-}" ]]; then
  return 0
fi
readonly BABYCHEESE_LOTTIE_BUILD_COMMON_LOADED=1

set -Eeuo pipefail
IFS=$'\n\t'

readonly BUILD_SCRIPTS_ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
readonly PACKAGE_ROOT="$(cd -- "$BUILD_SCRIPTS_ROOT/../.." && pwd -P)"
readonly PROJECT_ROOT="$(cd -- "$PACKAGE_ROOT/../.." && pwd -P)"
readonly PLUGINS_ROOT="$PACKAGE_ROOT/Plugins"
readonly SOURCES_ROOT="$PLUGINS_ROOT/sources~"
readonly BUILD_ROOT="$PLUGINS_ROOT/build~"

# These refs and commits were verified against the primary upstream repositories.
readonly THORVG_VERSION="1.0.7"
readonly THORVG_REF="v1.0.7"
readonly THORVG_COMMIT="1eef89b3ae16e7a00ccc7d8fadb493cc27f56d26"
readonly THORVG_REPOSITORY="https://github.com/thorvg/thorvg.git"
readonly THORVG_SOURCE="$SOURCES_ROOT/thorvg"
readonly THORVG_STATIC_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-static-weak-allocators.patch"
readonly THORVG_UNICODE_TEXT_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-lottie-unicode-text.patch"
readonly THORVG_MERGE_PATHS_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-lottie-merge-paths.patch"
readonly THORVG_GEOMETRY_SLOTS_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-lottie-geometry-slots.patch"
readonly THORVG_DIRTY_REGIONS_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-lottie-dirty-regions.patch"
readonly THORVG_CONCURRENT_CANVASES_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-concurrent-canvases.patch"
readonly THORVG_EXACT_NEON_BLEND_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-exact-neon-blend.patch"
readonly THORVG_RASTER_HOTPATHS_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-raster-hotpaths.patch"
readonly THORVG_PACKAGE_ABI_PATCH="$BUILD_SCRIPTS_ROOT/thorvg-package-abi.patch"

readonly CLIPPER2_VERSION="2.0.1"
readonly CLIPPER2_REF="Clipper2_2.0.1"
readonly CLIPPER2_COMMIT="21ebba05db8894f0c7217ad35ea518080f324946"
readonly CLIPPER2_REPOSITORY="https://github.com/AngusJohnson/Clipper2.git"
readonly CLIPPER2_LICENSE="Boost-1.0"
readonly CLIPPER2_SOURCE="$BUILD_SCRIPTS_ROOT/clipper2~"

readonly HARFBUZZ_VERSION="14.2.1"
readonly HARFBUZZ_REF="14.2.1"
readonly HARFBUZZ_COMMIT="56feae4035bdd48f62ba2b8d8c16232d4d89b3a4"
readonly HARFBUZZ_REPOSITORY="https://github.com/harfbuzz/harfbuzz.git"
readonly HARFBUZZ_SOURCE="$SOURCES_ROOT/harfbuzz"

readonly FREETYPE_VERSION="2.14.3"
readonly FREETYPE_REF="VER-2-14-3"
readonly FREETYPE_COMMIT="0a0221a1347e2f1e07c395263540026e9a0aa7c7"
readonly FREETYPE_REPOSITORY="https://gitlab.freedesktop.org/freetype/freetype.git"
readonly FREETYPE_SOURCE="$SOURCES_ROOT/freetype"
readonly FREETYPE_WEBGL_PREFIX_PATCH="$BUILD_SCRIPTS_ROOT/freetype-webgl-symbol-prefix.patch"

readonly SHEENBIDI_VERSION="3.0.0"
readonly SHEENBIDI_REF="v3.0.0"
readonly SHEENBIDI_COMMIT="cfe430e7375a7845b679adae9d51dac6deaa8858"
readonly SHEENBIDI_REPOSITORY="https://github.com/Tehreer/SheenBidi.git"
readonly SHEENBIDI_SOURCE="$SOURCES_ROOT/sheenbidi"
readonly TEXT_NATIVE_SOURCE="$BUILD_SCRIPTS_ROOT/text-native~"

readonly EXPECTED_GIT_VERSION="2.52.0"
readonly EXPECTED_MESON_VERSION="1.11.2"
readonly EXPECTED_NINJA_VERSION="1.13.2"
readonly EXPECTED_PKG_CONFIG_VERSION="0.29.2"

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

log() {
  printf '==> %s\n' "$*"
}

assert_exact_version() {
  local tool_name="$1"
  local actual="$2"
  local expected="$3"

  [[ "$actual" == "$expected" ]] ||
    die "$tool_name version is $actual, expected the release toolchain version $expected"
}

write_thorvg_abi_symbols() {
  cat <<'EOF'
bc_lottie_tvg_engine_init
bc_lottie_tvg_engine_term
bc_lottie_tvg_swcanvas_create
bc_lottie_tvg_swcanvas_set_target
bc_lottie_tvg_canvas_add
bc_lottie_tvg_canvas_update
bc_lottie_tvg_canvas_draw
bc_lottie_tvg_canvas_sync
bc_lottie_tvg_canvas_destroy
bc_lottie_tvg_lottie_animation_new
bc_lottie_tvg_lottie_animation_gen_slot
bc_lottie_tvg_lottie_animation_apply_slot
bc_lottie_tvg_lottie_animation_del_slot
bc_lottie_tvg_animation_set_frame
bc_lottie_tvg_animation_get_picture
bc_lottie_tvg_animation_get_total_frame
bc_lottie_tvg_animation_get_duration
bc_lottie_tvg_animation_del
bc_lottie_tvg_picture_load_data
bc_lottie_tvg_picture_load_raw
bc_lottie_tvg_picture_set_asset_resolver
bc_lottie_tvg_picture_set_size
bc_lottie_tvg_accessor_generate_id
bc_lottie_tvg_picture_get_paint
bc_lottie_tvg_paint_get_obb
EOF
}

write_text_abi_symbols() {
  cat <<'EOF'
bc_text_font_create
bc_text_font_destroy
bc_text_font_has_glyph
bc_text_font_shape
bc_text_font_get_outline
bc_text_font_subset
bc_text_bidi_runs
bc_text_script_runs
bc_text_bidi_mirrors
EOF
}

write_native_abi_symbols() {
  write_thorvg_abi_symbols
  write_text_abi_symbols
}

resolve_executable() {
  local override_name="$1"
  local command_name="$2"
  local install_hint="$3"
  local override="${!override_name:-}"
  local resolved=""

  if [[ -n "$override" ]]; then
    if [[ "$override" == */* ]]; then
      [[ -x "$override" ]] || die "$override_name points to a non-executable path: $override"
      resolved="$override"
    else
      resolved="$(command -v -- "$override" || true)"
      [[ -n "$resolved" ]] || die "$override_name names '$override', but it is not on PATH"
    fi
  else
    resolved="$(command -v -- "$command_name" || true)"
    [[ -n "$resolved" ]] || die "$command_name was not found. $install_hint"
  fi

  printf '%s\n' "$resolved"
}

project_unity_version() {
  local project_version_file="$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt"
  local version=""

  [[ -f "$project_version_file" ]] || die "Unity version file not found: $project_version_file"
  version="$(awk '/^m_EditorVersion: / { print $2; exit }' "$project_version_file")"
  [[ -n "$version" ]] || die "Could not read m_EditorVersion from $project_version_file"
  printf '%s\n' "$version"
}

resolve_unity_install_root() {
  local root="${UNITY_ROOT:-}"
  local version=""

  if [[ -z "$root" ]]; then
    version="$(project_unity_version)"
    root="/Applications/Unity/Hub/Editor/$version"
  fi

  [[ -d "$root" ]] || die "Unity install root not found: $root. Set UNITY_ROOT to the editor's version directory."
  printf '%s\n' "$root"
}

resolve_ninja() {
  local override="${NINJA:-}"
  local resolved=""
  local unity_root=""
  local candidate=""

  if [[ -n "$override" ]]; then
    NINJA="$override" resolve_executable NINJA ninja "Install Ninja or set NINJA to its executable."
    return
  fi

  resolved="$(command -v ninja || true)"
  if [[ -n "$resolved" ]]; then
    printf '%s\n' "$resolved"
    return
  fi

  unity_root="$(resolve_unity_install_root)"
  for candidate in "$unity_root"/PlaybackEngines/AndroidPlayer/SDK/cmake/*/bin/ninja; do
    if [[ -x "$candidate" ]]; then
      printf '%s\n' "$candidate"
      return
    fi
  done

  die "ninja was not found. Install Ninja, set NINJA, or install Unity Android Build Support with SDK tools."
}

resolve_build_tools() {
  MESON_BIN="$(resolve_executable MESON meson 'Install it with `brew install meson` or set MESON.')"
  NINJA_BIN="$(resolve_ninja)"
  PKG_CONFIG_BIN="$(resolve_executable PKG_CONFIG pkg-config 'Install pkgconf or set PKG_CONFIG.')"
  readonly MESON_BIN NINJA_BIN PKG_CONFIG_BIN

  export NINJA="$NINJA_BIN"
  export PATH="$(dirname -- "$NINJA_BIN"):$PATH"

  local meson_version="$("$MESON_BIN" --version)"
  local ninja_version="$("$NINJA_BIN" --version)"
  local pkg_config_version="$("$PKG_CONFIG_BIN" --version)"
  assert_exact_version Meson "$meson_version" "$EXPECTED_MESON_VERSION"
  assert_exact_version Ninja "$ninja_version" "$EXPECTED_NINJA_VERSION"
  assert_exact_version pkg-config "$pkg_config_version" "$EXPECTED_PKG_CONFIG_VERSION"
  log "Meson: $MESON_BIN ($meson_version)"
  log "Ninja: $NINJA_BIN ($ninja_version)"
  log "pkg-config: $PKG_CONFIG_BIN ($pkg_config_version)"
}

resolve_git_tool() {
  if [[ -z "${GIT_BIN:-}" ]]; then
    GIT_BIN="$(resolve_executable GIT git 'Install Git or set GIT to its executable.')"
    readonly GIT_BIN
  fi
  local git_version="$("$GIT_BIN" --version | awk '{ print $3 }')"
  assert_exact_version Git "$git_version" "$EXPECTED_GIT_VERSION"
}

require_macos_host() {
  [[ "$(uname -s)" == "Darwin" ]] || die "This build requires macOS. Current host: $(uname -s)"
}

reset_build_directory() {
  local directory="$1"

  case "$directory/" in
    "$BUILD_ROOT/"*) ;;
    *) die "Refusing to reset a directory outside $BUILD_ROOT: $directory" ;;
  esac

  rm -rf -- "$directory"
  mkdir -p -- "$directory"
}

assert_pinned_source() {
  local name="$1"
  local source_directory="$2"
  local expected_commit="$3"
  local actual_commit=""
  local status=""

  [[ -d "$source_directory/.git" ]] || die "$name source is missing. Run $BUILD_SCRIPTS_ROOT/fetch-sources.sh first."
  actual_commit="$("$GIT_BIN" -C "$source_directory" rev-parse HEAD)"
  [[ "$actual_commit" == "$expected_commit" ]] || die "$name is at $actual_commit, expected $expected_commit. Run fetch-sources.sh."
  status="$("$GIT_BIN" -C "$source_directory" status --porcelain --untracked-files=normal -- . ':(exclude)**/*.meta' ':(exclude)*.meta')"
  [[ -z "$status" ]] || die "$name source contains local changes. Preserve them elsewhere, then restore the pinned clean tree."
}

verify_clipper2_source() {
  local shasum_bin=""
  local source_file_count=""

  [[ -f "$CLIPPER2_SOURCE/SHA256SUMS" ]] ||
    die "Clipper2 checksum manifest is missing: $CLIPPER2_SOURCE/SHA256SUMS"
  [[ -f "$CLIPPER2_SOURCE/LICENSE" ]] || die "Clipper2 Boost license is missing"
  grep -qF 'constexpr auto CLIPPER2_VERSION = "2.0.1";' \
    "$CLIPPER2_SOURCE/include/clipper2/clipper.version.h" ||
    die "Clipper2 version header does not identify $CLIPPER2_VERSION"
  source_file_count="$(find "$CLIPPER2_SOURCE/include" "$CLIPPER2_SOURCE/src" -type f | wc -l | tr -d '[:space:]')"
  [[ "$source_file_count" == 10 ]] ||
    die "Clipper2 retained source set has $source_file_count files, expected 10"
  shasum_bin="$(resolve_executable CLIPPER2_SHASUM shasum 'Install Perl shasum or set CLIPPER2_SHASUM.')"
  (
    cd -- "$CLIPPER2_SOURCE"
    "$shasum_bin" -a 256 -c SHA256SUMS >/dev/null
  ) || die "Clipper2 $CLIPPER2_VERSION retained-source checksum verification failed"
}

assert_all_sources() {
  resolve_git_tool
  verify_clipper2_source
  assert_pinned_source "ThorVG" "$THORVG_SOURCE" "$THORVG_COMMIT"
  assert_pinned_source "HarfBuzz" "$HARFBUZZ_SOURCE" "$HARFBUZZ_COMMIT"
  assert_pinned_source "FreeType" "$FREETYPE_SOURCE" "$FREETYPE_COMMIT"
  assert_pinned_source "SheenBidi" "$SHEENBIDI_SOURCE" "$SHEENBIDI_COMMIT"
}

extract_pinned_thorvg_source() {
  local destination="$1"
  local archive="$destination.tar"

  case "$destination/" in
    "$BUILD_ROOT/"*) ;;
    *) die "Refusing to prepare a patched source outside $BUILD_ROOT: $destination" ;;
  esac

  reset_build_directory "$destination"
  "$GIT_BIN" -C "$THORVG_SOURCE" archive \
    --format=tar \
    --output="$archive" \
    "$THORVG_COMMIT"
  tar -xf "$archive" -C "$destination"
  rm -f -- "$archive"
}

apply_thorvg_patch() {
  local destination="$1"
  local patch="$2"

  [[ -f "$patch" ]] || die "ThorVG patch is missing: $patch"
  (
    cd -- "$destination"
    GIT_CEILING_DIRECTORIES="$BUILD_ROOT" "$GIT_BIN" apply --check --verbose "$patch"
    GIT_CEILING_DIRECTORIES="$BUILD_ROOT" "$GIT_BIN" apply --verbose "$patch"
  )
}

install_clipper2_into_thorvg() {
  local destination="$1"
  local target="$destination/src/loaders/lottie/thirdparty/clipper2"

  verify_clipper2_source
  mkdir -p -- "$target/include/clipper2" "$target/src"
  cp -R "$CLIPPER2_SOURCE/include/clipper2/." "$target/include/clipper2/"
  install -m 644 "$CLIPPER2_SOURCE/src/clipper.engine.cpp" "$target/src/clipper.engine.cpp"
  install -m 644 "$CLIPPER2_SOURCE/LICENSE" "$target/LICENSE"
  diff -qr "$CLIPPER2_SOURCE/include/clipper2" "$target/include/clipper2" >/dev/null ||
    die "Prepared ThorVG Clipper2 headers differ from the pinned retained source"
  cmp -s "$CLIPPER2_SOURCE/src/clipper.engine.cpp" "$target/src/clipper.engine.cpp" ||
    die "Prepared ThorVG Clipper2 engine differs from the pinned retained source"
  cmp -s "$CLIPPER2_SOURCE/LICENSE" "$target/LICENSE" ||
    die "Prepared ThorVG Clipper2 license differs from the pinned retained source"
}

verify_thorvg_unicode_text_patch() {
  local destination="$1"
  local builder="$destination/src/loaders/lottie/tvgLottieBuilder.cpp"
  local header="$destination/src/loaders/lottie/tvgLottieBuilder.h"

  grep -qF 'nChars(countChars(p))' "$header" ||
    die "ThorVG Unicode text patch did not replace byte-counted selector length"
  grep -qF 'ctx.p += _utf8CharSize(ctx.p);' "$builder" ||
    die "ThorVG Unicode text patch did not install codepoint advancement"
  grep -qF '++ctx.idx;' "$builder" ||
    die "ThorVG Unicode text patch did not install codepoint selector indices"
  grep -qF '_utf8Continuation(static_cast<uint8_t>(p[3]))' "$builder" ||
    die "ThorVG Unicode text patch did not validate truncated UTF-8 sequences"
}

verify_thorvg_merge_paths_patch() {
  local destination="$1"
  local builder="$destination/src/loaders/lottie/tvgLottieBuilder.cpp"
  local model="$destination/src/loaders/lottie/tvgLottieModel.cpp"
  local parser="$destination/src/loaders/lottie/tvgLottieParser.cpp"
  local meson="$destination/src/loaders/lottie/meson.build"

  grep -qF 'return parseMergePath();' "$parser" ||
    die "ThorVG merge-path patch did not install mm parsing"
  grep -qF '_absorbMergePaths(children);' "$model" ||
    die "ThorVG merge-path patch did not install operand ownership"
  grep -qF 'MERGE_PATH_MAX_DEPTH = 12' "$builder" ||
    die "ThorVG merge-path patch did not install bounded adaptive cubic flattening"
  grep -qF 'Clipper2Lib::Clipper64 clipper;' "$builder" ||
    die "ThorVG merge-path patch did not install Clipper2 Boolean operations"
  grep -qF '_applyMergeModifiers(path, ctx->mergeModifiers, processedPath)' "$builder" ||
    die "ThorVG merge-path patch did not apply ordered modifiers before Boolean operations"
  grep -qF 'updateMergePathContents(group, group->children, LottieMergePath::Mode::Merge' "$builder" ||
    die "ThorVG merge-path patch did not preserve nested group modifier scopes"
  grep -qF 'ctx->mergeModifiers.push({RenderMergeModifier::Type::Repeater, {}, r});' "$builder" ||
    die "ThorVG merge-path patch did not capture repeaters as merge operands"
  grep -qF 'auto transformed = (repeater.transform * transform) * inverseTransform;' "$builder" ||
    die "ThorVG merge-path patch did not preserve transformed repeater coordinates"
  grep -qF 'RenderMergeModifier::Type::Trim,' "$builder" ||
    die "ThorVG merge-path patch did not capture trim paths as merge operands"
  grep -qF 'thirdparty/clipper2/src/clipper.engine.cpp' "$meson" ||
    die "ThorVG merge-path patch did not compile the pinned Clipper2 engine"
}

verify_thorvg_geometry_slots_patch() {
  local destination="$1"
  local model="$destination/src/loaders/lottie/tvgLottieModel.h"
  local parser="$destination/src/loaders/lottie/tvgLottieParser.cpp"

  grep -qF 'else if (size.sid == prop->sid)' "$model" ||
    die "ThorVG geometry-slot patch did not install rectangle slot ownership"
  grep -qF 'if (!obj || !sid) return;' "$parser" ||
    die "ThorVG geometry-slot patch did not reject ownerless slot targets"
  grep -qF 'parseProperty(rect->size, rect);' "$parser" ||
    die "ThorVG geometry-slot patch did not register rectangle size slots"
}

verify_thorvg_dirty_regions_patch() {
  local destination="$1"
  local builder="$destination/src/loaders/lottie/tvgLottieBuilder.cpp"
  local raster="$destination/src/renderer/cpu_engine/tvgSwRaster.cpp"
  local renderer="$destination/src/renderer/cpu_engine/tvgSwRenderer.cpp"

  grep -qF 'keep the root unfixed so child damage remains available for partial rendering' "$builder" ||
    die "ThorVG dirty-region patch did not enable Lottie child damage tracking"
  if grep -qF 'to<SceneImpl>(comp->root->scene)->size({comp->w, comp->h});' "$builder"; then
    die "ThorVG dirty-region patch left the Lottie root fixed"
  fi
  grep -qF 'void rasterUnpremultiply(RenderSurface* surface, const RenderRegion& region)' "$raster" ||
    die "ThorVG dirty-region patch did not install region-scoped straight-alpha conversion"
  grep -qF '#include <arm_neon.h>' "$raster" ||
    die "ThorVG dirty-region patch did not install arm64 alpha endpoint classification"
  [[ "$(grep -cF '#if defined(__aarch64__)' "$raster" || true)" == 2 ]] ||
    die "ThorVG dirty-region patch did not isolate NEON code from non-arm64 builds"
  grep -qF 'for (; x + 16 <= region.w(); x += 16)' "$raster" ||
    die "ThorVG dirty-region patch did not scan arm64 alpha endpoints in sixteen-pixel blocks"
  grep -qF 'vminvq_u8(endpoint) == 0xffu' "$raster" ||
    die "ThorVG dirty-region patch did not require all sixteen arm64 alpha lanes to be endpoints"
  grep -qF 'for (; x + 4 <= region.w(); x += 4)' "$raster" ||
    die "ThorVG dirty-region patch did not retain the portable four-pixel endpoint scan"
  grep -qF 'if (alpha == 0 || alpha == 255) continue;' "$raster" ||
    die "ThorVG dirty-region patch did not skip conversion and stores in the scalar tail"
  grep -qF 'buffer[x] = rasterUnpremultiply(data);' "$raster" ||
    die "ThorVG dirty-region patch did not preserve partial-alpha conversion"
  grep -qF 'if (fulldraw || dirtyRegion.deactivated())' "$renderer" ||
    die "ThorVG dirty-region patch did not preserve full-frame straight-alpha conversion"
  grep -qF 'rasterUnpremultiply(surface, *p);' "$renderer" ||
    die "ThorVG dirty-region patch did not convert committed partial regions"
}

verify_thorvg_concurrent_canvases_patch() {
  local destination="$1"
  local raster="$destination/src/renderer/cpu_engine/tvgSwRasterTexmap.h"
  local renderer="$destination/src/renderer/cpu_engine/tvgSwRenderer.cpp"

  grep -qF 'Keep texture-mapping state isolated when external schedulers draw canvases concurrently.' "$raster" ||
    die "ThorVG concurrent-canvas patch did not document thread-local texture-mapping state"
  if grep -qF 'Shared resource, No support threading' "$raster"; then
    die "ThorVG concurrent-canvas patch left the obsolete non-thread-safe texture-mapping warning"
  fi
  grep -qF 'static thread_local float dudx, dvdx;' "$raster" ||
    die "ThorVG concurrent-canvas patch did not isolate texture-mapping coefficients"
  grep -qF 'static thread_local float dxdya, dxdyb, dudya, dvdya;' "$raster" ||
    die "ThorVG concurrent-canvas patch did not isolate texture-mapping edge increments"
  grep -qF 'static thread_local float xa, xb, ua, va;' "$raster" ||
    die "ThorVG concurrent-canvas patch did not isolate texture-mapping edge state"
  if grep -qF 'mpool = mpoolReq();' "$renderer"; then
    die "ThorVG concurrent-canvas patch left software-renderer scratch pools shared"
  fi
  [[ "$(grep -cF 'mpool = new SwMpool(threads);' "$renderer" || true)" == 1 ]] ||
    die "ThorVG concurrent-canvas patch did not install one renderer-owned scratch pool"
  [[ "$(grep -cF 'delete(mpool);' "$renderer" || true)" == 1 ]] ||
    die "ThorVG concurrent-canvas patch did not install scratch-pool cleanup"
}

verify_thorvg_exact_neon_blend_patch() {
  local destination="$1"
  local raster="$destination/src/renderer/cpu_engine/tvgSwRasterNeon.h"

  grep -qF 'uint16x8_t t = vaddw_u8(vmull_u8(c, a), c);' "$raster" ||
    die "ThorVG exact-NEON patch did not install scalar-equivalent alpha blending"
  if grep -qF 'uint16x8_t t = vmull_u8(c, a);' "$raster"; then
    die "ThorVG exact-NEON patch left the inexact alpha blend active"
  fi
}

verify_thorvg_raster_hotpaths_patch() {
  local destination="$1"
  local common="$destination/src/renderer/cpu_engine/tvgSwCommon.h"
  local fill="$destination/src/renderer/cpu_engine/tvgSwFill.cpp"
  local raster="$destination/src/renderer/cpu_engine/tvgSwRaster.cpp"

  grep -qF '#define DEFAULT_POOL_SIZE 65520' "$common" ||
    die "ThorVG raster-hotpath patch did not install the measured RLE cell-pool size"
  grep -qF 'void fillLinearSolid(' "$fill" ||
    die "ThorVG raster-hotpath patch did not install direct opaque linear-gradient fills"
  grep -qF 'void fillLinearTranslucent(' "$fill" ||
    die "ThorVG raster-hotpath patch did not install direct translucent linear-gradient fills"
  grep -qF 'fillMethod().solid(fill, dst, span->y, span->x, span->len);' "$raster" ||
    die "ThorVG raster-hotpath patch did not route opaque gradient runs directly"
  grep -qF 'fillMethod().translucent(fill, dst, span->y, span->x, span->len);' "$raster" ||
    die "ThorVG raster-hotpath patch did not route translucent gradient runs directly"
  grep -qF 'auto pixels = vld4q_u8(reinterpret_cast<const uint8_t*>(buffer + x));' "$raster" ||
    die "ThorVG raster-hotpath patch did not install the arm64 alpha-channel scan"
  if grep -qF 'fillLinearSolidRle' "$common" "$fill" "$raster"; then
    die "ThorVG raster-hotpath patch retained the rejected row-cache experiment"
  fi
}

verify_thorvg_package_abi_patch() {
  local destination="$1"
  local header="$destination/src/bindings/capi/thorvg_capi.h"
  local symbol=""

  grep -qF '#define TVG_API __attribute__ ((visibility("default")))' "$header" ||
    die "ThorVG package ABI patch did not preserve C entry-point visibility in static builds"
  while IFS= read -r symbol; do
    grep -qF "#define ${symbol#bc_lottie_} $symbol" "$header" ||
      die "ThorVG package ABI patch is missing the rename for $symbol"
  done < <(write_thorvg_abi_symbols)
}

prepare_thorvg_source() {
  local destination="$1"

  extract_pinned_thorvg_source "$destination"
  install_clipper2_into_thorvg "$destination"
  apply_thorvg_patch "$destination" "$THORVG_UNICODE_TEXT_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_MERGE_PATHS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_GEOMETRY_SLOTS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_DIRTY_REGIONS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_CONCURRENT_CANVASES_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_EXACT_NEON_BLEND_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_RASTER_HOTPATHS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_PACKAGE_ABI_PATCH"
  verify_thorvg_unicode_text_patch "$destination"
  verify_thorvg_merge_paths_patch "$destination"
  verify_thorvg_geometry_slots_patch "$destination"
  verify_thorvg_dirty_regions_patch "$destination"
  verify_thorvg_concurrent_canvases_patch "$destination"
  verify_thorvg_exact_neon_blend_patch "$destination"
  verify_thorvg_raster_hotpaths_patch "$destination"
  verify_thorvg_package_abi_patch "$destination"
  THORVG_BUILD_SOURCE="$destination"
  log "Prepared ThorVG source with Unicode text, geometry slots, dirty regions, concurrent canvases, exact raster hotpaths, and Clipper2-backed Lottie merge paths"
}

prepare_static_thorvg_source() {
  local destination="$1"
  local weak_allocator_count=""

  extract_pinned_thorvg_source "$destination"
  install_clipper2_into_thorvg "$destination"
  apply_thorvg_patch "$destination" "$THORVG_UNICODE_TEXT_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_MERGE_PATHS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_GEOMETRY_SLOTS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_DIRTY_REGIONS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_CONCURRENT_CANVASES_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_EXACT_NEON_BLEND_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_RASTER_HOTPATHS_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_STATIC_PATCH"
  apply_thorvg_patch "$destination" "$THORVG_PACKAGE_ABI_PATCH"
  verify_thorvg_unicode_text_patch "$destination"
  verify_thorvg_merge_paths_patch "$destination"
  verify_thorvg_geometry_slots_patch "$destination"
  verify_thorvg_dirty_regions_patch "$destination"
  verify_thorvg_concurrent_canvases_patch "$destination"
  verify_thorvg_exact_neon_blend_patch "$destination"
  verify_thorvg_raster_hotpaths_patch "$destination"
  verify_thorvg_package_abi_patch "$destination"
  weak_allocator_count="$(grep -cF '__attribute__((weak))' "$destination/src/renderer/tvgInitializer.cpp" || true)"
  [[ "$weak_allocator_count" == 4 ]] || die "ThorVG static-link allocator patch verification failed"

  THORVG_BUILD_SOURCE="$destination"
  log "Prepared ThorVG static-link source with weak replaceable allocators"
}

prepare_prefixed_freetype_source() {
  local destination="$1"
  local archive="$destination.tar"
  local calculation_source="$destination/src/base/ftcalc.c"

  case "$destination/" in
    "$BUILD_ROOT/"*) ;;
    *) die "Refusing to prepare a patched source outside $BUILD_ROOT: $destination" ;;
  esac
  [[ -f "$FREETYPE_WEBGL_PREFIX_PATCH" ]] ||
    die "FreeType WebGL symbol-prefix patch is missing: $FREETYPE_WEBGL_PREFIX_PATCH"

  reset_build_directory "$destination"
  "$GIT_BIN" -C "$FREETYPE_SOURCE" archive \
    --format=tar \
    --output="$archive" \
    "$FREETYPE_COMMIT"
  tar -xf "$archive" -C "$destination"
  rm -f -- "$archive"
  (
    cd -- "$destination"
    GIT_CEILING_DIRECTORIES="$BUILD_ROOT" "$GIT_BIN" apply \
      --check \
      --verbose \
      "$FREETYPE_WEBGL_PREFIX_PATCH"
    GIT_CEILING_DIRECTORIES="$BUILD_ROOT" "$GIT_BIN" apply \
      --verbose \
      "$FREETYPE_WEBGL_PREFIX_PATCH"
  )
  grep -qF 'bc_lottie_text_private_FT_MulFix' "$calculation_source" ||
    die "FreeType WebGL symbol-prefix patch verification failed"
  FREETYPE_BUILD_SOURCE="$destination"
  log "Prepared FreeType source with WebGL text symbol isolation"
}

fetch_repository() {
  local name="$1"
  local repository="$2"
  local ref="$3"
  local expected_commit="$4"
  local destination="$5"
  local remote=""
  local fetched_commit=""
  local status=""

  resolve_git_tool
  mkdir -p -- "$SOURCES_ROOT"
  if [[ ! -e "$destination" ]]; then
    mkdir -p -- "$destination"
    "$GIT_BIN" -C "$destination" init --quiet
    "$GIT_BIN" -C "$destination" remote add origin "$repository"
  else
    [[ -d "$destination/.git" ]] || die "$destination exists but is not a Git worktree"
    remote="$("$GIT_BIN" -C "$destination" remote get-url origin)"
    [[ "$remote" == "$repository" ]] || die "$name origin is $remote, expected $repository"
    status="$("$GIT_BIN" -C "$destination" status --porcelain --untracked-files=normal -- . ':(exclude)**/*.meta' ':(exclude)*.meta')"
    [[ -z "$status" ]] || die "$name source contains local changes; refusing to replace them"
  fi

  log "Fetching $name $ref"
  "$GIT_BIN" -C "$destination" fetch --depth=1 --no-tags origin "refs/tags/$ref"
  fetched_commit="$("$GIT_BIN" -C "$destination" rev-parse 'FETCH_HEAD^{commit}')"
  [[ "$fetched_commit" == "$expected_commit" ]] || die "$name tag $ref resolved to $fetched_commit, expected $expected_commit"
  "$GIT_BIN" -C "$destination" checkout --detach "$expected_commit"
  [[ "$("$GIT_BIN" -C "$destination" rev-parse HEAD)" == "$expected_commit" ]] || die "$name checkout verification failed"
}

build_freetype() {
  local build_directory="$1"
  local prefix="$2"
  local cross_file="$3"
  local library_type="$4"
  local source="${FREETYPE_BUILD_SOURCE:-$FREETYPE_SOURCE}"

  reset_build_directory "$build_directory"
  log "Configuring FreeType $FREETYPE_VERSION ($library_type)"
  "$MESON_BIN" setup "$build_directory" "$source" \
    --cross-file "$cross_file" \
    --prefix "$prefix" \
    --libdir lib \
    --buildtype release \
    --strip \
    --wrap-mode nodownload \
    -Db_ndebug=true \
    -Ddefault_library="$library_type" \
    -Dbrotli=disabled \
    -Dbzip2=disabled \
    -Dharfbuzz=disabled \
    -Dmmap=disabled \
    -Dpng=disabled \
    -Dtests=disabled \
    -Dzlib=disabled
  "$NINJA_BIN" -C "$build_directory"
  "$MESON_BIN" install -C "$build_directory"
}

build_harfbuzz() {
  local build_directory="$1"
  local prefix="$2"
  local cross_file="$3"
  local library_type="$4"
  local pkg_config_directories="$prefix/lib/pkgconfig:$prefix/share/pkgconfig"

  reset_build_directory "$build_directory"
  log "Configuring HarfBuzz $HARFBUZZ_VERSION ($library_type)"
  PKG_CONFIG="$PKG_CONFIG_BIN" \
  PKG_CONFIG_PATH="$pkg_config_directories" \
  PKG_CONFIG_LIBDIR="$pkg_config_directories" \
  "$MESON_BIN" setup "$build_directory" "$HARFBUZZ_SOURCE" \
    --cross-file "$cross_file" \
    --prefix "$prefix" \
    --libdir lib \
    --buildtype release \
    --strip \
    --wrap-mode nodownload \
    -Db_ndebug=true \
    -Ddefault_library="$library_type" \
    -Dbenchmark=disabled \
    -Dcairo=disabled \
    -Dchafa=disabled \
    -Dcoretext=disabled \
    -Ddocs=disabled \
    -Dfontations=disabled \
    -Dfreetype=enabled \
    -Dglib=disabled \
    -Dgobject=disabled \
    -Dgpu=disabled \
    -Dgpu_demo=disabled \
    -Dgraphite2=disabled \
    -Dharfrust=disabled \
    -Dicu=disabled \
    -Dintrospection=disabled \
    -Dkbts=disabled \
    -Dpng=disabled \
    -Draster=disabled \
    -Dsubset=enabled \
    -Dtests=disabled \
    -Dutilities=disabled \
    -Dvector=disabled \
    -Dwasm=disabled \
    -Dzlib=disabled
  "$NINJA_BIN" -C "$build_directory"
  "$MESON_BIN" install -C "$build_directory"
}

build_sheenbidi() {
  local build_directory="$1"
  local prefix="$2"
  local cross_file="$3"
  local library_type="$4"

  reset_build_directory "$build_directory"
  log "Configuring SheenBidi $SHEENBIDI_VERSION ($library_type)"
  "$MESON_BIN" setup "$build_directory" "$SHEENBIDI_SOURCE" \
    --cross-file "$cross_file" \
    --prefix "$prefix" \
    --libdir lib \
    --buildtype release \
    --strip \
    --wrap-mode nodownload \
    -Db_ndebug=true \
    -Ddefault_library="$library_type" \
    -Dgenerator=disabled \
    -Dtext_api=disabled \
    -Dunity_mode=enabled
  "$NINJA_BIN" -C "$build_directory"
  "$MESON_BIN" install -C "$build_directory"
}

build_thorvg() {
  local build_directory="$1"
  local prefix="$2"
  local cross_file="$3"
  local library_type="$4"
  local thread_support="$5"
  local simd_support="$6"
  local lto_support="$7"
  local source="${THORVG_BUILD_SOURCE:-$THORVG_SOURCE}"

  [[ "$simd_support" == true || "$simd_support" == false ]] ||
    die "ThorVG SIMD selection must be true or false: $simd_support"
  [[ "$lto_support" == true || "$lto_support" == false ]] ||
    die "ThorVG LTO selection must be true or false: $lto_support"

  reset_build_directory "$build_directory"
  log "Configuring ThorVG $THORVG_VERSION ($library_type, threads=$thread_support, SIMD=$simd_support, LTO=$lto_support)"
  "$MESON_BIN" setup "$build_directory" "$source" \
    --cross-file "$cross_file" \
    --prefix "$prefix" \
    --libdir lib \
    --buildtype release \
    --strip \
    --wrap-mode nodownload \
    -Db_lto="$lto_support" \
    -Dcpp_std=c++17 \
    -Db_ndebug=true \
    -Ddefault_library="$library_type" \
    -Dbindings=capi \
    -Dengines=cpu \
    -Dextra= \
    -Dfile=true \
    -Dloaders=lottie,svg,png,jpg,webp \
    -Dlog=false \
    -Dpartial=true \
    -Dsavers= \
    -Dsimd="$simd_support" \
    -Dstatic=true \
    -Dtests=false \
    -Dthreads="$thread_support" \
    -Dtools=
  "$NINJA_BIN" -C "$build_directory"
  "$MESON_BIN" install -C "$build_directory"
}

build_text_native() {
  local build_directory="$1"
  local prefix="$2"
  local cross_file="$3"
  local library_type="$4"
  local pkg_config_directories="$prefix/lib/pkgconfig:$prefix/share/pkgconfig"

  reset_build_directory "$build_directory"
  log "Configuring BabyCheese text ABI ($library_type)"
  PKG_CONFIG="$PKG_CONFIG_BIN" \
  PKG_CONFIG_PATH="$pkg_config_directories" \
  PKG_CONFIG_LIBDIR="$pkg_config_directories" \
  "$MESON_BIN" setup "$build_directory" "$TEXT_NATIVE_SOURCE" \
    --cross-file "$cross_file" \
    --prefix "$prefix" \
    --libdir lib \
    --buildtype release \
    --strip \
    --wrap-mode nodownload \
    -Db_ndebug=true \
    -Ddefault_library="$library_type"
  "$NINJA_BIN" -C "$build_directory"
  "$MESON_BIN" install -C "$build_directory"
}

build_all_libraries() {
  local variant_root="$1"
  local cross_file="$2"
  local library_type="$3"
  local thread_support="$4"
  local simd_support="$5"
  local lto_support="$6"
  local prefix="$variant_root/prefix"

  mkdir -p -- "$prefix"
  build_freetype "$variant_root/freetype" "$prefix" "$cross_file" "$library_type"
  build_harfbuzz "$variant_root/harfbuzz" "$prefix" "$cross_file" "$library_type"
  build_sheenbidi "$variant_root/sheenbidi" "$prefix" "$cross_file" "$library_type"
  build_text_native "$variant_root/text-native" "$prefix" "$cross_file" "$library_type"
  build_thorvg "$variant_root/thorvg" "$prefix" "$cross_file" "$library_type" "$thread_support" "$simd_support" "$lto_support"
}

require_artifact() {
  local artifact="$1"
  [[ -f "$artifact" ]] || die "Expected build artifact was not produced: $artifact"
}

copy_artifact() {
  local source="$1"
  local destination="$2"
  local mode="$3"

  require_artifact "$source"
  mkdir -p -- "$(dirname -- "$destination")"
  install -m "$mode" "$source" "$destination"
}
