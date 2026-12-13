#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
readonly PACKAGE_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd -P)"
readonly PROJECT_ROOT="$(cd -- "$PACKAGE_ROOT/../.." && pwd -P)"
readonly PLUGINS_ROOT="$PACKAGE_ROOT/Plugins"
readonly COLLISION_SOURCE="$SCRIPT_DIR/smoke~/native_collision_smoke.cpp"

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

log() {
  printf '==> %s\n' "$*"
}

resolve_tool() {
  local override="$1"
  local fallback="$2"
  local resolved=""

  if [[ -n "$override" ]]; then
    if [[ "$override" == */* ]]; then
      [[ -x "$override" ]] || die "Tool override is not executable: $override"
      printf '%s\n' "$override"
      return
    fi
    resolved="$(command -v -- "$override" || true)"
    [[ -n "$resolved" ]] || die "Tool override is not on PATH: $override"
    printf '%s\n' "$resolved"
    return
  fi

  resolved="$(command -v -- "$fallback" || true)"
  [[ -n "$resolved" ]] || die "Required tool is not on PATH: $fallback"
  printf '%s\n' "$resolved"
}

require_file() {
  local file="$1"
  [[ -f "$file" ]] || die "Required file is missing: $file"
}

require_directory() {
  local directory="$1"
  [[ -d "$directory" ]] || die "Required directory is missing: $directory"
}

project_unity_version() {
  local version_file="$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt"
  local version=""

  require_file "$version_file"
  version="$(awk '/^m_EditorVersion: / { print $2; exit }' "$version_file")"
  [[ -n "$version" ]] || die "Could not read the Unity editor version from $version_file"
  printf '%s\n' "$version"
}

print_thorvg_exports() {
  printf '%s\n' \
    bc_lottie_tvg_accessor_generate_id \
    bc_lottie_tvg_animation_del \
    bc_lottie_tvg_animation_get_duration \
    bc_lottie_tvg_animation_get_picture \
    bc_lottie_tvg_animation_get_total_frame \
    bc_lottie_tvg_animation_set_frame \
    bc_lottie_tvg_canvas_add \
    bc_lottie_tvg_canvas_destroy \
    bc_lottie_tvg_canvas_draw \
    bc_lottie_tvg_canvas_sync \
    bc_lottie_tvg_canvas_update \
    bc_lottie_tvg_engine_init \
    bc_lottie_tvg_engine_term \
    bc_lottie_tvg_lottie_animation_apply_slot \
    bc_lottie_tvg_lottie_animation_del_slot \
    bc_lottie_tvg_lottie_animation_gen_slot \
    bc_lottie_tvg_lottie_animation_new \
    bc_lottie_tvg_paint_get_obb \
    bc_lottie_tvg_picture_get_paint \
    bc_lottie_tvg_picture_load_data \
    bc_lottie_tvg_picture_load_raw \
    bc_lottie_tvg_picture_set_asset_resolver \
    bc_lottie_tvg_picture_set_size \
    bc_lottie_tvg_swcanvas_create \
    bc_lottie_tvg_swcanvas_set_target
}

print_text_exports() {
  printf '%s\n' \
    bc_text_bidi_mirrors \
    bc_text_bidi_runs \
    bc_text_font_create \
    bc_text_font_destroy \
    bc_text_font_get_outline \
    bc_text_font_has_glyph \
    bc_text_font_shape \
    bc_text_font_subset \
    bc_text_script_runs
}

readonly HOST_SYSTEM="$(uname -s)"
[[ "$HOST_SYSTEM" == Darwin ]] ||
  die "The complete native audit requires macOS for Mach-O inspection and the collision smoke. Current host: $HOST_SYSTEM"

readonly UNITY_VERSION="$(project_unity_version)"
readonly UNITY_INSTALL_ROOT="${UNITY_ROOT:-/Applications/Unity/Hub/Editor/$UNITY_VERSION}"
readonly ANDROID_NDK_ROOT="${ANDROID_NDK_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/AndroidPlayer/NDK}"
readonly UNITY_EMSCRIPTEN_ROOT="${UNITY_EMSCRIPTEN_ROOT:-$UNITY_INSTALL_ROOT/PlaybackEngines/WebGLSupport/BuildTools/Emscripten}"
readonly ANDROID_TOOLCHAIN_ROOT="$ANDROID_NDK_ROOT/toolchains/llvm/prebuilt/darwin-x86_64"

XCRUN_BIN="$(resolve_tool "${XCRUN:-}" xcrun)"
LIPO_BIN="$(resolve_tool "${LIPO:-}" lipo)"
OTOOL_BIN="$(resolve_tool "${OTOOL:-}" otool)"
CODESIGN_BIN="$(resolve_tool "${CODESIGN:-}" codesign)"
PLUTIL_BIN="$(resolve_tool "${PLUTIL:-}" plutil)"
readonly XCRUN_BIN LIPO_BIN OTOOL_BIN CODESIGN_BIN PLUTIL_BIN

readonly APPLE_NM_BIN="$("$XCRUN_BIN" --sdk macosx --find nm)"
readonly CLANGXX_BIN="$("$XCRUN_BIN" --sdk macosx --find clang++)"
readonly MACOS_SDK_PATH="$("$XCRUN_BIN" --sdk macosx --show-sdk-path)"
readonly ANDROID_READELF_BIN="${ANDROID_READELF:-$ANDROID_TOOLCHAIN_ROOT/bin/llvm-readelf}"
readonly ANDROID_NM_BIN="${ANDROID_NM:-$ANDROID_TOOLCHAIN_ROOT/bin/llvm-nm}"
readonly WINDOWS_READOBJ_BIN="${WINDOWS_READOBJ:-$ANDROID_TOOLCHAIN_ROOT/bin/llvm-readobj}"
readonly WEBGL_NM_BIN="${WEBGL_NM:-$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-nm}"
readonly WEBGL_AR_BIN="${WEBGL_AR:-$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-ar}"
readonly WEBGL_DIS_BIN="${WEBGL_DIS:-$UNITY_EMSCRIPTEN_ROOT/llvm/llvm-dis}"

for tool in \
  "$APPLE_NM_BIN" \
  "$CLANGXX_BIN" \
  "$ANDROID_READELF_BIN" \
  "$ANDROID_NM_BIN" \
  "$WINDOWS_READOBJ_BIN" \
  "$WEBGL_NM_BIN" \
  "$WEBGL_AR_BIN" \
  "$WEBGL_DIS_BIN"; do
  [[ -x "$tool" ]] || die "Required native audit tool is missing or non-executable: $tool"
done

readonly TEMP_PARENT="${TMPDIR:-/tmp}"
readonly NORMALIZED_TEMP_PARENT="${TEMP_PARENT%/}"
readonly AUDIT_TEMP_ROOT="$(mktemp -d "$NORMALIZED_TEMP_PARENT/babycheese-native-audit.XXXXXX")"
readonly THORVG_EXPECTED="$AUDIT_TEMP_ROOT/thorvg-expected.txt"
readonly TEXT_EXPECTED="$AUDIT_TEMP_ROOT/text-expected.txt"
readonly COMBINED_EXPECTED="$AUDIT_TEMP_ROOT/combined-expected.txt"

cleanup_audit_temp() {
  case "$AUDIT_TEMP_ROOT" in
    "$NORMALIZED_TEMP_PARENT"/babycheese-native-audit.*)
      rm -rf -- "$AUDIT_TEMP_ROOT"
      ;;
    *)
      printf 'warning: refusing to remove unexpected audit temporary path: %s\n' "$AUDIT_TEMP_ROOT" >&2
      ;;
  esac
}
trap cleanup_audit_temp EXIT

print_thorvg_exports | LC_ALL=C sort -u >"$THORVG_EXPECTED"
print_text_exports | LC_ALL=C sort -u >"$TEXT_EXPECTED"
{
  print_thorvg_exports
  print_text_exports
} | LC_ALL=C sort -u >"$COMBINED_EXPECTED"

[[ "$(wc -l <"$THORVG_EXPECTED" | tr -d '[:space:]')" == 25 ]] ||
  die "The checked-in ThorVG ABI allowlist must contain exactly 25 symbols"
[[ "$(wc -l <"$TEXT_EXPECTED" | tr -d '[:space:]')" == 9 ]] ||
  die "The checked-in text ABI allowlist must contain exactly 9 symbols"

SET_COMPARISON_INDEX=0
assert_exact_set() {
  local label="$1"
  local expected="$2"
  local actual="$3"
  local difference=""

  SET_COMPARISON_INDEX=$((SET_COMPARISON_INDEX + 1))
  difference="$AUDIT_TEMP_ROOT/set-difference-$SET_COMPARISON_INDEX.txt"
  comm -3 "$expected" "$actual" >"$difference"
  if [[ -s "$difference" ]]; then
    printf 'ABI set mismatch for %s (expected-only has no indent; actual-only is indented):\n' "$label" >&2
    sed -n '1,120p' "$difference" >&2
    die "$label does not match its explicit export allowlist"
  fi
}

assert_meta_guid() {
  local artifact="$1"
  local expected_guid="$2"
  local meta="$artifact.meta"
  local actual_guid=""

  require_file "$meta"
  actual_guid="$(awk '/^guid: / { print $2; exit }' "$meta")"
  [[ "$actual_guid" == "$expected_guid" ]] ||
    die "$meta has GUID '$actual_guid', expected preserved GUID '$expected_guid'"
  grep -qF 'isPreloaded: 0' "$meta" ||
    die "$meta must not preload the native plugin"
}

assert_platform_enabled() {
  local meta="$1"
  local platform="$2"

  awk -v platform="$platform" '
    $1 == platform ":" {
      found = 1
      inside = 1
      next
    }
    inside && $1 == "enabled:" {
      enabled = ($2 == "1")
      exit
    }
    END {
      exit !(found && enabled)
    }
  ' "$meta" || die "$meta does not enable only the expected $platform entry"
}

assert_platform_disabled() {
  local meta="$1"
  local platform="$2"

  awk -v platform="$platform" '
    $1 == platform ":" {
      found = 1
      inside = 1
      next
    }
    inside && $1 == "enabled:" {
      disabled = ($2 == "0")
      exit
    }
    END {
      exit !(found && disabled)
    }
  ' "$meta" || die "$meta must disable the $platform entry"
}

assert_any_platform_disabled() {
  local meta="$1"

  awk '
    $1 == "Any:" {
      found = 1
      inside = 1
      next
    }
    inside && $1 == "enabled:" {
      disabled = ($2 == "0")
      exit
    }
    END {
      exit !(found && disabled)
    }
  ' "$meta" || die "$meta must disable Any Platform"
}

PLATFORM_COMPARISON_INDEX=0
assert_only_enabled_platforms() {
  local meta="$1"
  local expected=""
  local actual=""
  shift

  PLATFORM_COMPARISON_INDEX=$((PLATFORM_COMPARISON_INDEX + 1))
  expected="$AUDIT_TEMP_ROOT/platform-expected-$PLATFORM_COMPARISON_INDEX.txt"
  actual="$AUDIT_TEMP_ROOT/platform-actual-$PLATFORM_COMPARISON_INDEX.txt"
  printf '%s\n' "$@" | LC_ALL=C sort -u >"$expected"
  awk '
    /^  platformData:$/ {
      inside_platform_data = 1
      next
    }
    inside_platform_data && /^  [^ ]/ {
      exit
    }
    inside_platform_data && /^    [^ ]+:[[:space:]]*$/ {
      platform = $1
      sub(/:$/, "", platform)
      next
    }
    inside_platform_data && $1 == "enabled:" && $2 == "1" {
      print platform
    }
  ' "$meta" | LC_ALL=C sort -u >"$actual"
  if ! cmp -s "$expected" "$actual"; then
    printf 'Enabled Unity platform mismatch for %s (expected / actual):\n' "$meta" >&2
    paste "$expected" "$actual" >&2
    die "$meta enables an unexpected native plugin target"
  fi
}

assert_platform_setting() {
  local meta="$1"
  local platform="$2"
  local key="$3"
  local expected="$4"

  awk -v platform="$platform" -v key="$key" -v expected="$expected" '
    $0 == "    " platform ":" {
      found_platform = 1
      inside_platform = 1
      next
    }
    inside_platform && ($0 ~ /^    [^ ]/ || $0 ~ /^  [^ ]/) {
      inside_platform = 0
    }
    inside_platform {
      line = $0
      sub(/^[[:space:]]+/, "", line)
      prefix = key ": "
      if (index(line, prefix) == 1) {
        count++
        if (substr(line, length(prefix) + 1) == expected) matched = 1
      }
    }
    END {
      exit !(found_platform && count == 1 && matched)
    }
  ' "$meta" ||
    die "$meta must set $platform $key to exactly '$expected'"
}

assert_two_artifact_layout() {
  local directory="$1"
  local extension="$2"
  local first_name="$3"
  local second_name="$4"
  local artifact_count=""
  local meta_count=""

  require_directory "$directory"
  require_file "$directory/$first_name"
  require_file "$directory/$second_name"
  require_file "$directory/$first_name.meta"
  require_file "$directory/$second_name.meta"

  artifact_count="$(find "$directory" -maxdepth 1 -type f -name "*.$extension" | wc -l | tr -d '[:space:]')"
  meta_count="$(find "$directory" -maxdepth 1 -type f -name "*.$extension.meta" | wc -l | tr -d '[:space:]')"
  [[ "$artifact_count" == 2 ]] ||
    die "$directory must contain exactly the two package-native .$extension artifacts; found $artifact_count"
  [[ "$meta_count" == 2 ]] ||
    die "$directory must contain exactly two matching .$extension.meta files; found $meta_count"
}

extract_elf_public_definitions() {
  local library="$1"
  local output="$2"
  local records="$output.records"
  local invalid="$output.invalid"

  "$ANDROID_READELF_BIN" --dyn-syms --wide "$library" |
    awk '
      $1 ~ /^[0-9]+:$/ && $5 != "LOCAL" && $7 != "UND" {
        print $4, $5, $6, $7, $8
      }
    ' >"$records"
  awk '
    $1 != "FUNC" ||
    $2 != "GLOBAL" ||
    $3 != "DEFAULT" ||
    $4 !~ /^[0-9]+$/ ||
    $5 ~ /@/ {
      print
    }
  ' "$records" >"$invalid"
  if [[ -s "$invalid" ]]; then
    printf 'Non-strong-function ELF definitions found in %s:\n' "$library" >&2
    sed -n '1,80p' "$invalid" >&2
    die "$library exports a versioned, weak, non-function, non-default, or non-section ABI symbol"
  fi
  awk '{ print $5 }' "$records" | LC_ALL=C sort -u >"$output"
}

extract_macho_public_exports() {
  local binary="$1"
  local architecture="$2"
  local output="$3"
  local records="$output.records"
  local invalid="$output.invalid"

  "$APPLE_NM_BIN" -arch "$architecture" -m "$binary" 2>/dev/null |
    awk '
      /\(undefined\)/ { next }
      / private external / { next }
      / external / {
        print
      }
    ' >"$records"
  awk '
    NF != 4 || $2 != "(__TEXT,__text)" || $3 != "external" {
      print
    }
  ' "$records" >"$invalid"
  if [[ -s "$invalid" ]]; then
    printf 'Non-strong-function Mach-O definitions found in %s (%s):\n' "$binary" "$architecture" >&2
    sed -n '1,80p' "$invalid" >&2
    die "$binary ($architecture) exports a weak or non-text ABI symbol"
  fi
  awk '{
    name = $4
    sub(/^_/, "", name)
    print name
  }' "$records" | LC_ALL=C sort -u >"$output"
}

extract_webgl_function_exports() {
  local archive="$1"
  local output="$2"
  local records="$output.records"
  local invalid="$output.invalid"

  "$WEBGL_NM_BIN" -g --defined-only "$archive" 2>/dev/null |
    awk 'NF && $0 !~ /:$/ { print }' >"$records"
  awk '
    NF != 3 || $2 != "T" {
      print
    }
  ' "$records" >"$invalid"
  if [[ -s "$invalid" ]]; then
    printf 'Non-strong-function WebGL definitions found in %s:\n' "$archive" >&2
    sed -n '1,80p' "$invalid" >&2
    die "$archive exports a weak or non-function ABI symbol"
  fi
  awk '{ print $3 }' "$records" | LC_ALL=C sort -u >"$output"
}

assert_no_generic_symbols() {
  local label="$1"
  local all_symbols="$2"
  local defined_symbols="$3"
  local macho="$4"
  local generic="$AUDIT_TEMP_ROOT/generic-symbols.txt"
  local allocators="$AUDIT_TEMP_ROOT/generic-allocators.txt"

  awk -v macho="$macho" '
    {
      name = $0
      if (macho == "true") sub(/^_/, "", name)
      if (name ~ /^(tvg_|FT_|FTC_|ft_|_ft_|hb_|_hb_|SB[A-Za-z0-9_]*|SheenBidi)/) print name
    }
  ' "$all_symbols" | LC_ALL=C sort -u >"$generic"

  awk -v macho="$macho" '
    {
      name = $0
      if (macho == "true") sub(/^_/, "", name)
      if (name ~ /^_Z(nw|na|dl|da)/) print name
    }
  ' "$defined_symbols" | LC_ALL=C sort -u >"$allocators"

  if [[ -s "$generic" ]]; then
    printf 'Generic upstream symbols found in %s:\n' "$label" >&2
    sed -n '1,80p' "$generic" >&2
    die "$label retains generic ThorVG/FreeType/HarfBuzz/SheenBidi symbols"
  fi
  if [[ -s "$allocators" ]]; then
    printf 'Global allocator definitions found in %s:\n' "$label" >&2
    sed -n '1,80p' "$allocators" >&2
    die "$label defines allocator symbols that can interpose with another plugin"
  fi
}

assert_android_dependencies() {
  local library="$1"
  local expected_soname="$2"
  local soname=""
  local needed=""

  soname="$("$ANDROID_READELF_BIN" -d "$library" |
    sed -n 's/.*Library soname: \[\([^]]*\)\].*/\1/p')"
  [[ "$soname" == "$expected_soname" ]] ||
    die "$library has SONAME '$soname', expected '$expected_soname'"

  while IFS= read -r needed; do
    case "$needed" in
      libc.so|libm.so|libdl.so)
        ;;
      *) die "$library has unexpected Android dependency $needed" ;;
    esac
  done < <(
    "$ANDROID_READELF_BIN" -d "$library" |
      sed -n 's/.*Shared library: \[\([^]]*\)\].*/\1/p'
  )
}

assert_elf_shared_object() {
  local library="$1"
  local expected_class="$2"
  local expected_machine="$3"
  local minimum_load_alignment="$4"
  local actual_class=""
  local actual_data=""
  local actual_type=""
  local actual_machine=""
  local load_count=""
  local load_alignment=""
  local load_alignment_value=""

  actual_class="$("$ANDROID_READELF_BIN" -h "$library" |
    awk -F: '$1 ~ /^[[:space:]]*Class[[:space:]]*$/ {
      value = $2
      sub(/^[[:space:]]+/, "", value)
      sub(/[[:space:]]+$/, "", value)
      print value
    }')"
  actual_data="$("$ANDROID_READELF_BIN" -h "$library" |
    awk -F: '$1 ~ /^[[:space:]]*Data[[:space:]]*$/ {
      value = $2
      sub(/^[[:space:]]+/, "", value)
      sub(/[[:space:]]+$/, "", value)
      print value
    }')"
  actual_type="$("$ANDROID_READELF_BIN" -h "$library" |
    awk -F: '$1 ~ /^[[:space:]]*Type[[:space:]]*$/ {
      value = $2
      sub(/^[[:space:]]+/, "", value)
      split(value, fields, /[[:space:]]+/)
      print fields[1]
    }')"
  actual_machine="$("$ANDROID_READELF_BIN" -h "$library" |
    awk -F: '$1 ~ /^[[:space:]]*Machine[[:space:]]*$/ {
      value = $2
      sub(/^[[:space:]]+/, "", value)
      sub(/[[:space:]]+$/, "", value)
      print value
    }')"
  [[ "$actual_class" == "$expected_class" ]] ||
    die "$library has ELF class '$actual_class', expected '$expected_class'"
  [[ "$actual_data" == "2's complement, little endian" ]] ||
    die "$library has ELF data encoding '$actual_data', expected little endian"
  [[ "$actual_type" == DYN ]] ||
    die "$library has ELF type '$actual_type', expected DYN shared object"
  [[ "$actual_machine" == "$expected_machine" ]] ||
    die "$library has ELF machine '$actual_machine', expected '$expected_machine'"

  load_count="$("$ANDROID_READELF_BIN" -lW "$library" |
    awk '$1 == "LOAD" { count++ } END { print count + 0 }')"
  [[ "$load_count" -gt 0 ]] ||
    die "$library has no ELF LOAD segments"
  while IFS= read -r load_alignment; do
    [[ "$load_alignment" =~ ^0x[0-9a-fA-F]+$ ]] ||
      die "$library has invalid ELF LOAD alignment '$load_alignment'"
    load_alignment_value=$((16#${load_alignment#0x}))
    [[ "$load_alignment_value" -ge "$minimum_load_alignment" ]] ||
      die "$library has LOAD alignment '$load_alignment', expected at least $minimum_load_alignment bytes"
  done < <(
    "$ANDROID_READELF_BIN" -lW "$library" |
      awk '$1 == "LOAD" { print $NF }'
  )
}

audit_android() {
  local android_root="$PLUGINS_ROOT/Android"
  local abi=""
  local cpu=""
  local elf_class=""
  local elf_machine=""
  local text_guid=""
  local thorvg_guid=""
  local library=""
  local basename=""
  local expected=""
  local exports=""
  local all_symbols=""
  local defined_symbols=""

  for abi in arm64-v8a armeabi-v7a x86_64; do
    case "$abi" in
      arm64-v8a)
        cpu=ARM64
        elf_class=ELF64
        elf_machine=AArch64
        text_guid=d94a923496d74bb086a57e988fea9c43
        thorvg_guid=d4f268e2ffea348f0a801e7def45368d
        ;;
      armeabi-v7a)
        cpu=ARMv7
        elf_class=ELF32
        elf_machine=ARM
        text_guid=86bd405d19a04f07b0a06986697cc10e
        thorvg_guid=8dd1e4bb34a61470c8fc422ff157451e
        ;;
      x86_64)
        cpu=x86_64
        elf_class=ELF64
        elf_machine='Advanced Micro Devices X86-64'
        text_guid=6950b506271b4f8c9eb2274ebf147ab0
        thorvg_guid=2245b6cf8c9c84972b15d535751d0caa
        ;;
    esac

    assert_two_artifact_layout \
      "$android_root/$abi" \
      so \
      libbabycheese-lottie-thorvg.so \
      libbabycheese-lottie-text.so

    assert_meta_guid "$android_root/$abi/libbabycheese-lottie-thorvg.so" "$thorvg_guid"
    assert_meta_guid "$android_root/$abi/libbabycheese-lottie-text.so" "$text_guid"
    for library in \
      "$android_root/$abi/libbabycheese-lottie-thorvg.so" \
      "$android_root/$abi/libbabycheese-lottie-text.so"; do
      assert_platform_enabled "$library.meta" Android
      assert_platform_disabled "$library.meta" Editor
      assert_any_platform_disabled "$library.meta"
      assert_only_enabled_platforms "$library.meta" Android
      assert_platform_setting "$library.meta" Android CPU "$cpu"
      assert_platform_setting "$library.meta" Android Is16KbAligned true

      basename="${library##*/}"
      assert_elf_shared_object "$library" "$elf_class" "$elf_machine" 16384
      assert_android_dependencies "$library" "$basename"
      if [[ "$basename" == libbabycheese-lottie-thorvg.so ]]; then
        expected="$THORVG_EXPECTED"
      else
        expected="$TEXT_EXPECTED"
      fi

      exports="$AUDIT_TEMP_ROOT/android-$abi-$basename-exports.txt"
      all_symbols="$AUDIT_TEMP_ROOT/android-$abi-$basename-all.txt"
      defined_symbols="$AUDIT_TEMP_ROOT/android-$abi-$basename-defined.txt"
      extract_elf_public_definitions "$library" "$exports"
      "$ANDROID_NM_BIN" -D -g -j "$library" 2>/dev/null |
        awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$all_symbols"
      "$ANDROID_NM_BIN" -D -g --defined-only -j "$library" 2>/dev/null |
        awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$defined_symbols"
      assert_exact_set "Android $abi $basename" "$expected" "$exports"
      assert_no_generic_symbols "Android $abi $basename" "$all_symbols" "$defined_symbols" false
    done
  done

  log "Android ELF ABI, 16 KiB LOAD alignment, SONAME, dependency, export, and metadata audit passed"
}

assert_linux_dependencies() {
  local library="$1"
  local expected_soname="$2"
  local soname=""
  local needed=""
  local glibc_versions="$AUDIT_TEMP_ROOT/linux-glibc-versions.txt"

  soname="$("$ANDROID_READELF_BIN" -d "$library" |
    sed -n 's/.*Library soname: \[\([^]]*\)\].*/\1/p')"
  [[ "$soname" == "$expected_soname" ]] ||
    die "$library has SONAME '$soname', expected '$expected_soname'"

  while IFS= read -r needed; do
    case "$needed" in
      libc.so.6|libm.so.6|libpthread.so.0|libdl.so.2|ld-linux-x86-64.so.2)
        ;;
      *) die "$library has unexpected Linux dependency $needed" ;;
    esac
  done < <(
    "$ANDROID_READELF_BIN" -d "$library" |
      sed -n 's/.*Shared library: \[\([^]]*\)\].*/\1/p'
  )

  # Every glibc symbol version must be 2.17 or older, so the library loads on
  # glibc 2.17 and every later distribution.
  "$ANDROID_READELF_BIN" -V "$library" |
    grep -o 'GLIBC_[0-9][0-9.]*' |
    LC_ALL=C sort -u >"$glibc_versions"
  [[ -s "$glibc_versions" ]] ||
    die "$library has no glibc symbol versions; expected a glibc-linked shared object"
  awk -F'[_.]' '
    {
      major = $2 + 0
      minor = $3 + 0
      if (major > 2 || (major == 2 && minor > 17)) {
        print
        bad = 1
      }
    }
    END { exit bad }
  ' "$glibc_versions" ||
    die "$library requires a glibc symbol version newer than GLIBC_2.17"
}

audit_linux() {
  local linux_root="$PLUGINS_ROOT/Linux/x86_64"
  local library=""
  local basename=""
  local expected=""
  local exports=""
  local all_symbols=""
  local defined_symbols=""

  assert_two_artifact_layout \
    "$linux_root" \
    so \
    libbabycheese-lottie-thorvg.so \
    libbabycheese-lottie-text.so
  assert_meta_guid "$linux_root/libbabycheese-lottie-thorvg.so" 7bcc490b246249d2832fe45c1e6f2287
  assert_meta_guid "$linux_root/libbabycheese-lottie-text.so" 3da084f9f97b429e95807a4519e56793

  for library in \
    "$linux_root/libbabycheese-lottie-thorvg.so" \
    "$linux_root/libbabycheese-lottie-text.so"; do
    assert_platform_enabled "$library.meta" Linux64
    assert_platform_enabled "$library.meta" Editor
    assert_any_platform_disabled "$library.meta"
    assert_only_enabled_platforms "$library.meta" Editor Linux64
    assert_platform_setting "$library.meta" Editor CPU x86_64
    assert_platform_setting "$library.meta" Editor OS Linux
    assert_platform_setting "$library.meta" Linux64 CPU x86_64

    basename="${library##*/}"
    assert_elf_shared_object "$library" ELF64 'Advanced Micro Devices X86-64' 4096
    assert_linux_dependencies "$library" "$basename"
    if [[ "$basename" == libbabycheese-lottie-thorvg.so ]]; then
      expected="$THORVG_EXPECTED"
    else
      expected="$TEXT_EXPECTED"
    fi

    exports="$AUDIT_TEMP_ROOT/linux-$basename-exports.txt"
    all_symbols="$AUDIT_TEMP_ROOT/linux-$basename-all.txt"
    defined_symbols="$AUDIT_TEMP_ROOT/linux-$basename-defined.txt"
    extract_elf_public_definitions "$library" "$exports"
    "$ANDROID_NM_BIN" -D -g -j "$library" 2>/dev/null |
      awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$all_symbols"
    "$ANDROID_NM_BIN" -D -g --defined-only -j "$library" 2>/dev/null |
      awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$defined_symbols"
    assert_exact_set "Linux x86_64 $basename" "$expected" "$exports"
    assert_no_generic_symbols "Linux x86_64 $basename" "$all_symbols" "$defined_symbols" false
  done

  log "Linux ELF ABI, SONAME, dependency, glibc 2.17 ceiling, export, and metadata audit passed"
}

assert_windows_pe() {
  local library="$1"
  local headers="$AUDIT_TEMP_ROOT/windows-headers.txt"
  local imports="$AUDIT_TEMP_ROOT/windows-imports.txt"
  local dll=""

  "$WINDOWS_READOBJ_BIN" --file-headers "$library" >"$headers"
  grep -qF 'Format: COFF-x86-64' "$headers" ||
    die "$library is not a COFF x86-64 image"
  grep -qF 'IMAGE_FILE_MACHINE_AMD64' "$headers" ||
    die "$library does not target IMAGE_FILE_MACHINE_AMD64"
  grep -qF 'IMAGE_FILE_DLL' "$headers" ||
    die "$library is not a DLL image"
  grep -qF 'IMAGE_DLL_CHARACTERISTICS_DYNAMIC_BASE' "$headers" ||
    die "$library does not opt into ASLR (DYNAMIC_BASE)"
  grep -qF 'IMAGE_DLL_CHARACTERISTICS_NX_COMPAT' "$headers" ||
    die "$library does not opt into DEP (NX_COMPAT)"

  "$WINDOWS_READOBJ_BIN" --coff-imports "$library" >"$imports"
  if grep -q '^DelayImport {' "$imports"; then
    die "$library has delay-loaded imports"
  fi
  while IFS= read -r dll; do
    case "$dll" in
      KERNEL32.dll|api-ms-win-crt-*-l1-1-0.dll)
        ;;
      *) die "$library has unexpected Windows dependency $dll" ;;
    esac
  done < <(
    awk '
      /^Import \{/ { inside = 1; next }
      inside && $1 == "Name:" { print $2; inside = 0 }
    ' "$imports"
  )
}

extract_windows_exports() {
  local library="$1"
  local output="$2"

  "$WINDOWS_READOBJ_BIN" --coff-exports "$library" |
    awk '$1 == "Name:" && NF == 2 { print $2 }' |
    LC_ALL=C sort -u >"$output"
}

audit_windows() {
  local windows_root="$PLUGINS_ROOT/Windows/x86_64"
  local library=""
  local basename=""
  local expected=""
  local exports=""

  assert_two_artifact_layout \
    "$windows_root" \
    dll \
    babycheese-lottie-thorvg.dll \
    babycheese-lottie-text.dll
  assert_meta_guid "$windows_root/babycheese-lottie-thorvg.dll" db26fd5248fa484597014d7af81a3ba3
  assert_meta_guid "$windows_root/babycheese-lottie-text.dll" f4a70bc8d6fc4704b232c1652dc1afe1

  for library in \
    "$windows_root/babycheese-lottie-thorvg.dll" \
    "$windows_root/babycheese-lottie-text.dll"; do
    assert_platform_enabled "$library.meta" Win64
    assert_platform_enabled "$library.meta" Editor
    assert_any_platform_disabled "$library.meta"
    assert_only_enabled_platforms "$library.meta" Editor Win64
    assert_platform_setting "$library.meta" Editor CPU x86_64
    assert_platform_setting "$library.meta" Editor OS Windows
    assert_platform_setting "$library.meta" Win64 CPU x86_64

    basename="${library##*/}"
    assert_windows_pe "$library"
    if [[ "$basename" == babycheese-lottie-thorvg.dll ]]; then
      expected="$THORVG_EXPECTED"
    else
      expected="$TEXT_EXPECTED"
    fi

    exports="$AUDIT_TEMP_ROOT/windows-$basename-exports.txt"
    extract_windows_exports "$library" "$exports"
    assert_exact_set "Windows x86_64 $basename" "$expected" "$exports"
    assert_no_generic_symbols "Windows x86_64 $basename exports" "$exports" "$exports" false
  done

  log "Windows PE machine, ASLR/DEP, UCRT-only dependency, export, and metadata audit passed"
}

assert_macos_dependencies() {
  local library="$1"
  local architecture="$2"
  local expected_id="@rpath/${library##*/}"
  local actual_id=""
  local dependency=""

  actual_id="$("$OTOOL_BIN" -arch "$architecture" -D "$library" |
    awk 'NR > 1 && NF { print $1; exit }')"
  [[ "$actual_id" == "$expected_id" ]] ||
    die "$library ($architecture) has install ID '$actual_id', expected '$expected_id'"

  while IFS= read -r dependency; do
    [[ "$dependency" == "$actual_id" ]] && continue
    case "$dependency" in
      /usr/lib/*|/System/Library/*)
        ;;
      @loader_path/libbabycheese-lottie-thorvg.dylib|@loader_path/libbabycheese-lottie-text.dylib|@rpath/libbabycheese-lottie-thorvg.dylib|@rpath/libbabycheese-lottie-text.dylib)
        ;;
      *libthorvg*.dylib|*libfreetype*.dylib|*libharfbuzz*.dylib|*libsheenbidi*.dylib|*libSheenBidi*.dylib)
        die "$library ($architecture) retains generic package dependency $dependency"
        ;;
      *)
        die "$library ($architecture) has unexpected non-system dependency $dependency"
        ;;
    esac
  done < <(
    "$OTOOL_BIN" -arch "$architecture" -L "$library" |
      awk 'NR > 1 && NF { print $1 }'
  )
}

assert_macos_minimum() {
  local library="$1"
  local architecture="$2"
  local minimums=""

  minimums="$("$OTOOL_BIN" -arch "$architecture" -l "$library" |
    awk '$1 == "minos" { print $2 }' |
    LC_ALL=C sort -u)"
  [[ "$minimums" == 11.0 ]] ||
    die "$library ($architecture) has macOS minimum '$minimums', expected exactly 11.0"
}

audit_macos() {
  local macos_root="$PLUGINS_ROOT/macOS"
  local library=""
  local basename=""
  local architecture=""
  local architectures=""
  local expected=""
  local exports=""
  local public_symbols=""

  assert_two_artifact_layout \
    "$macos_root" \
    dylib \
    libbabycheese-lottie-thorvg.dylib \
    libbabycheese-lottie-text.dylib
  assert_meta_guid "$macos_root/libbabycheese-lottie-thorvg.dylib" e4c6ea6474eb44a3da7f1a939d9aae56
  assert_meta_guid "$macos_root/libbabycheese-lottie-text.dylib" 6781aebc1655472490de0d0f271f90b1

  for library in \
    "$macos_root/libbabycheese-lottie-thorvg.dylib" \
    "$macos_root/libbabycheese-lottie-text.dylib"; do
    assert_platform_enabled "$library.meta" OSXUniversal
    assert_platform_enabled "$library.meta" Editor
    assert_any_platform_disabled "$library.meta"
    assert_only_enabled_platforms "$library.meta" Editor OSXUniversal
    assert_platform_setting "$library.meta" Editor CPU AnyCPU
    assert_platform_setting "$library.meta" Editor OS OSX
    assert_platform_setting "$library.meta" OSXUniversal CPU AnyCPU

    architectures="$("$LIPO_BIN" -archs "$library" |
      tr ' ' '\n' |
      awk 'NF' |
      LC_ALL=C sort -u |
      paste -sd ' ' -)"
    [[ "$architectures" == 'arm64 x86_64' ]] ||
      die "$library must contain exactly arm64 and x86_64 slices: $architectures"

    basename="${library##*/}"
    if [[ "$basename" == libbabycheese-lottie-thorvg.dylib ]]; then
      expected="$THORVG_EXPECTED"
    else
      expected="$TEXT_EXPECTED"
    fi

    for architecture in arm64 x86_64; do
      assert_macos_dependencies "$library" "$architecture"
      assert_macos_minimum "$library" "$architecture"
      exports="$AUDIT_TEMP_ROOT/macos-$architecture-$basename-exports.txt"
      public_symbols="$AUDIT_TEMP_ROOT/macos-$architecture-$basename-public.txt"
      extract_macho_public_exports "$library" "$architecture" "$exports"
      cp -- "$exports" "$public_symbols"
      assert_exact_set "macOS $architecture $basename" "$expected" "$exports"
      assert_no_generic_symbols "macOS $architecture $basename exports" "$public_symbols" "$public_symbols" false
    done

    "$CODESIGN_BIN" --verify --strict "$library" >/dev/null 2>&1 ||
      die "$library does not have a valid ad-hoc or release signature"
  done

  log "macOS install ID, dependency, minos, export, signature, and metadata audit passed"
}

audit_ios_slice() {
  local library="$1"
  local architecture="$2"
  local label="$3"
  local expected_platform="$4"
  local expected_minimum="$5"
  local all_symbols="$AUDIT_TEMP_ROOT/ios-$label-all.txt"
  local defined_symbols="$AUDIT_TEMP_ROOT/ios-$label-defined.txt"
  local abi_symbols="$AUDIT_TEMP_ROOT/ios-$label-abi.txt"
  local platforms=""
  local minimums=""

  platforms="$("$OTOOL_BIN" -arch "$architecture" -l "$library" |
    awk '$1 == "platform" { print $2 }' |
    LC_ALL=C sort -u)"
  minimums="$("$OTOOL_BIN" -arch "$architecture" -l "$library" |
    awk '$1 == "minos" { print $2 }' |
    LC_ALL=C sort -u)"
  [[ "$platforms" == "$expected_platform" ]] ||
    die "$library ($architecture) has platform '$platforms', expected '$expected_platform'"
  [[ "$minimums" == "$expected_minimum" ]] ||
    die "$library ($architecture) has minimum '$minimums', expected '$expected_minimum'"

  "$APPLE_NM_BIN" -arch "$architecture" -gj "$library" 2>/dev/null |
    awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$all_symbols"
  "$APPLE_NM_BIN" -arch "$architecture" -gUj "$library" 2>/dev/null |
    awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$defined_symbols"
  extract_macho_public_exports "$library" "$architecture" "$abi_symbols"
  assert_exact_set "iOS $label aggregate ABI" "$COMBINED_EXPECTED" "$abi_symbols"
  assert_no_generic_symbols "iOS $label aggregate" "$all_symbols" "$defined_symbols" true
}

audit_ios() {
  local ios_root="$PLUGINS_ROOT/iOS"
  local framework="$ios_root/BabyCheeseLottieNative.xcframework"
  local device="$framework/ios-arm64/libbabycheese_lottie_native.a"
  local simulator="$framework/ios-arm64_x86_64-simulator/libbabycheese_lottie_native.a"
  local framework_count=""
  local framework_meta_count=""
  local architectures=""

  require_directory "$framework"
  require_file "$framework/Info.plist"
  require_file "$device"
  require_file "$simulator"
  require_file "$framework.meta"

  framework_count="$(find "$ios_root" -maxdepth 1 -type d -name '*.xcframework' | wc -l | tr -d '[:space:]')"
  framework_meta_count="$(find "$ios_root" -maxdepth 1 -type f -name '*.xcframework.meta' | wc -l | tr -d '[:space:]')"
  [[ "$framework_count" == 1 && "$framework_meta_count" == 1 ]] ||
    die "$ios_root must contain exactly the one BabyCheeseLottieNative XCFramework and its metadata"

  assert_meta_guid "$framework" b7bbd9bb02c1a46b79234d544d426582
  assert_platform_enabled "$framework.meta" iOS
  assert_platform_disabled "$framework.meta" Editor
  assert_any_platform_disabled "$framework.meta"
  assert_only_enabled_platforms "$framework.meta" iOS
  assert_platform_setting "$framework.meta" iOS AddToEmbeddedBinaries false
  "$PLUTIL_BIN" -lint "$framework/Info.plist" >/dev/null ||
    die "$framework/Info.plist is invalid"
  [[ "$("$PLUTIL_BIN" -extract CFBundlePackageType raw -o - "$framework/Info.plist")" == XFWK ]] ||
    die "$framework/Info.plist must declare CFBundlePackageType XFWK"
  [[ "$("$PLUTIL_BIN" -extract XCFrameworkFormatVersion raw -o - "$framework/Info.plist")" == 1.0 ]] ||
    die "$framework/Info.plist must declare XCFrameworkFormatVersion 1.0"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries raw -o - "$framework/Info.plist")" == 2 ]] ||
    die "$framework/Info.plist must declare exactly two available libraries"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.LibraryIdentifier raw -o - "$framework/Info.plist")" == ios-arm64 ]] ||
    die "$framework/Info.plist has an invalid device LibraryIdentifier"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.BinaryPath raw -o - "$framework/Info.plist")" == libbabycheese_lottie_native.a ]] ||
    die "$framework/Info.plist has an invalid device BinaryPath"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.LibraryPath raw -o - "$framework/Info.plist")" == libbabycheese_lottie_native.a ]] ||
    die "$framework/Info.plist has an invalid device LibraryPath"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.SupportedPlatform raw -o - "$framework/Info.plist")" == ios ]] ||
    die "$framework/Info.plist has an invalid device SupportedPlatform"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.SupportedArchitectures raw -o - "$framework/Info.plist")" == 1 ]] ||
    die "$framework/Info.plist must declare exactly one device architecture"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.0.SupportedArchitectures.0 raw -o - "$framework/Info.plist")" == arm64 ]] ||
    die "$framework/Info.plist must declare the arm64 device architecture"
  if "$PLUTIL_BIN" -extract AvailableLibraries.0.SupportedPlatformVariant raw -o - "$framework/Info.plist" >/dev/null 2>&1; then
    die "$framework/Info.plist device library must not declare a platform variant"
  fi
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.LibraryIdentifier raw -o - "$framework/Info.plist")" == ios-arm64_x86_64-simulator ]] ||
    die "$framework/Info.plist has an invalid simulator LibraryIdentifier"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.BinaryPath raw -o - "$framework/Info.plist")" == libbabycheese_lottie_native.a ]] ||
    die "$framework/Info.plist has an invalid simulator BinaryPath"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.LibraryPath raw -o - "$framework/Info.plist")" == libbabycheese_lottie_native.a ]] ||
    die "$framework/Info.plist has an invalid simulator LibraryPath"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.SupportedPlatform raw -o - "$framework/Info.plist")" == ios ]] ||
    die "$framework/Info.plist has an invalid simulator SupportedPlatform"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.SupportedPlatformVariant raw -o - "$framework/Info.plist")" == simulator ]] ||
    die "$framework/Info.plist has an invalid simulator SupportedPlatformVariant"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.SupportedArchitectures raw -o - "$framework/Info.plist")" == 2 ]] ||
    die "$framework/Info.plist must declare exactly two simulator architectures"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.SupportedArchitectures.0 raw -o - "$framework/Info.plist")" == arm64 ]] ||
    die "$framework/Info.plist must declare simulator arm64 first"
  [[ "$("$PLUTIL_BIN" -extract AvailableLibraries.1.SupportedArchitectures.1 raw -o - "$framework/Info.plist")" == x86_64 ]] ||
    die "$framework/Info.plist must declare simulator x86_64 second"

  architectures="$("$LIPO_BIN" -archs "$device")"
  [[ "$architectures" == arm64 ]] ||
    die "$device must be an arm64 device archive: $architectures"
  architectures="$("$LIPO_BIN" -archs "$simulator" |
    tr ' ' '\n' |
    awk 'NF' |
    LC_ALL=C sort -u |
    paste -sd ' ' -)"
  [[ "$architectures" == 'arm64 x86_64' ]] ||
    die "$simulator must contain exactly arm64 and x86_64 slices: $architectures"

  audit_ios_slice "$device" arm64 device-arm64 2 13.0
  audit_ios_slice "$simulator" arm64 simulator-arm64 7 14.0
  audit_ios_slice "$simulator" x86_64 simulator-x86_64 7 14.0

  log "iOS XCFramework manifest, slice, explicit ABI allowlist, isolation, and metadata audit passed"
}

audit_webgl_archive() {
  local archive="$1"
  local expected="$2"
  local label="$3"
  local all_symbols="$AUDIT_TEMP_ROOT/webgl-$label-all.txt"
  local defined_symbols="$AUDIT_TEMP_ROOT/webgl-$label-defined.txt"
  local abi_symbols="$AUDIT_TEMP_ROOT/webgl-$label-abi.txt"
  local archive_root="$AUDIT_TEMP_ROOT/webgl-$label-archive"
  local archive_members=""
  local target_triple=""

  archive_members="$("$WEBGL_AR_BIN" t "$archive")"
  [[ "$archive_members" == internal.bc ]] ||
    die "$archive must contain exactly one internal.bc LLVM bitcode member; found '$archive_members'"
  mkdir -p -- "$archive_root"
  (
    cd -- "$archive_root"
    "$WEBGL_AR_BIN" x "$archive" internal.bc
  )
  require_file "$archive_root/internal.bc"
  target_triple="$("$WEBGL_DIS_BIN" -o - "$archive_root/internal.bc" |
    sed -n 's/^target triple = "\([^"]*\)"/\1/p')"
  [[ "$target_triple" == wasm32-unknown-emscripten ]] ||
    die "$archive has LLVM target triple '$target_triple', expected wasm32-unknown-emscripten"

  "$WEBGL_NM_BIN" -g -j "$archive" 2>/dev/null |
    awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$all_symbols"
  "$WEBGL_NM_BIN" -g --defined-only -j "$archive" 2>/dev/null |
    awk 'NF && $0 !~ /:$/ { print }' | LC_ALL=C sort -u >"$defined_symbols"
  extract_webgl_function_exports "$archive" "$abi_symbols"
  assert_exact_set "WebGL $label ABI" "$expected" "$abi_symbols"
  assert_no_generic_symbols "WebGL $label" "$all_symbols" "$defined_symbols" false
}

audit_webgl() {
  local webgl_root="$PLUGINS_ROOT/WebGL"
  local artifact_count=""
  local meta_count=""
  local artifact=""

  require_directory "$webgl_root"
  for artifact in libbabycheese-lottie-thorvg.a libbabycheese-lottie-text.a \
    libbabycheese-lottie-text-wasm2023.a; do
    require_file "$webgl_root/$artifact"
    require_file "$webgl_root/$artifact.meta"
  done
  artifact_count="$(find "$webgl_root" -maxdepth 1 -type f -name '*.a' | wc -l | tr -d '[:space:]')"
  meta_count="$(find "$webgl_root" -maxdepth 1 -type f -name '*.a.meta' | wc -l | tr -d '[:space:]')"
  [[ "$artifact_count" == 3 && "$meta_count" == 3 ]] ||
    die "$webgl_root must contain exactly ThorVG and the two Text feature variants with matching metadata"
  assert_meta_guid "$webgl_root/libbabycheese-lottie-thorvg.a" 46a8a8a1d02894be2adc22879f572637
  assert_meta_guid "$webgl_root/libbabycheese-lottie-text.a" 8c32ed47fdad4a3e9443fb8eced75876
  assert_meta_guid "$webgl_root/libbabycheese-lottie-text-wasm2023.a" 925d6d2aeb634b6e9386a2e789c2e69c

  assert_platform_enabled "$webgl_root/libbabycheese-lottie-thorvg.a.meta" WebGL
  assert_platform_enabled "$webgl_root/libbabycheese-lottie-text.a.meta" WebGL
  assert_platform_disabled "$webgl_root/libbabycheese-lottie-thorvg.a.meta" Editor
  assert_platform_disabled "$webgl_root/libbabycheese-lottie-text.a.meta" Editor
  assert_any_platform_disabled "$webgl_root/libbabycheese-lottie-thorvg.a.meta"
  assert_any_platform_disabled "$webgl_root/libbabycheese-lottie-text.a.meta"
  assert_only_enabled_platforms "$webgl_root/libbabycheese-lottie-thorvg.a.meta" WebGL
  assert_only_enabled_platforms "$webgl_root/libbabycheese-lottie-text.a.meta" WebGL
  assert_platform_enabled "$webgl_root/libbabycheese-lottie-text-wasm2023.a.meta" WebGL
  assert_platform_disabled "$webgl_root/libbabycheese-lottie-text-wasm2023.a.meta" Editor
  assert_any_platform_disabled "$webgl_root/libbabycheese-lottie-text-wasm2023.a.meta"
  assert_only_enabled_platforms "$webgl_root/libbabycheese-lottie-text-wasm2023.a.meta" WebGL

  audit_webgl_archive \
    "$webgl_root/libbabycheese-lottie-thorvg.a" \
    "$THORVG_EXPECTED" \
    thorvg
  audit_webgl_archive \
    "$webgl_root/libbabycheese-lottie-text.a" \
    "$TEXT_EXPECTED" \
    text
  audit_webgl_archive \
    "$webgl_root/libbabycheese-lottie-text-wasm2023.a" \
    "$TEXT_EXPECTED" \
    text-wasm2023

  log "WebGL archive format, wasm32 target, explicit ABI allowlist, isolation, and metadata audit passed"
}

run_collision_smoke() {
  local collision_library="$AUDIT_TEMP_ROOT/libbabycheese-collision.dylib"
  local collision_runner="$AUDIT_TEMP_ROOT/native-collision-smoke"
  local macos_root="$PLUGINS_ROOT/macOS"

  require_file "$COLLISION_SOURCE"
  "$CLANGXX_BIN" \
    -std=c++17 \
    -arch "$(uname -m)" \
    -isysroot "$MACOS_SDK_PATH" \
    -mmacosx-version-min=11.0 \
    -DBABYCHEESE_BUILD_COLLISION_PLUGIN=1 \
    -dynamiclib \
    -Wl,-install_name,@rpath/libbabycheese-collision.dylib \
    "$COLLISION_SOURCE" \
    -o "$collision_library"
  "$CLANGXX_BIN" \
    -std=c++17 \
    -arch "$(uname -m)" \
    -isysroot "$MACOS_SDK_PATH" \
    -mmacosx-version-min=11.0 \
    "$COLLISION_SOURCE" \
    -o "$collision_runner"
  "$CODESIGN_BIN" --force --sign - --timestamp=none "$collision_library" >/dev/null
  "$CODESIGN_BIN" --force --sign - --timestamp=none "$collision_runner" >/dev/null

  "$collision_runner" \
    "$collision_library" \
    "$macos_root/libbabycheese-lottie-thorvg.dylib" \
    "$macos_root/libbabycheese-lottie-text.dylib"
}

audit_android
audit_linux
audit_windows
audit_macos
audit_ios
audit_webgl
run_collision_smoke

log "Native package isolation audit and synthetic collision smoke passed"
