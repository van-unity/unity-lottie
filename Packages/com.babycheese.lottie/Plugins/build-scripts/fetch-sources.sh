#!/usr/bin/env bash
set -Eeuo pipefail
IFS=$'\n\t'

readonly SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=build-common.sh
source "$SCRIPT_DIR/build-common.sh"

resolve_git_tool
verify_clipper2_source

fetch_repository "ThorVG" "$THORVG_REPOSITORY" "$THORVG_REF" "$THORVG_COMMIT" "$THORVG_SOURCE"
fetch_repository "HarfBuzz" "$HARFBUZZ_REPOSITORY" "$HARFBUZZ_REF" "$HARFBUZZ_COMMIT" "$HARFBUZZ_SOURCE"
fetch_repository "FreeType" "$FREETYPE_REPOSITORY" "$FREETYPE_REF" "$FREETYPE_COMMIT" "$FREETYPE_SOURCE"
fetch_repository "SheenBidi" "$SHEENBIDI_REPOSITORY" "$SHEENBIDI_REF" "$SHEENBIDI_COMMIT" "$SHEENBIDI_SOURCE"

log "Verified retained Clipper2 $CLIPPER2_VERSION ($CLIPPER2_COMMIT, $CLIPPER2_LICENSE)"
log "Pinned sources are ready under $SOURCES_ROOT"
