#!/usr/bin/env bash
set -euo pipefail

export LC_ALL=C

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="${PACKAGE_ROOT:-$(cd -- "$SCRIPT_DIR/.." && pwd)}"
REPO_ROOT="${REPO_ROOT:-$PACKAGE_ROOT}"
EVIDENCE_ROOT="${LOTTIE_PHASE5_EVIDENCE:-$REPO_ROOT/.artifacts/phase5}"
UNITY="${UNITY:-/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity}"

mkdir -p "$EVIDENCE_ROOT"

die() {
    printf 'clean-package-gate: %s\n' "$*" >&2
    exit 1
}

require_command() {
    command -v "$1" >/dev/null 2>&1 || die "required command not found: $1"
}

require_command git
require_command node
require_command npm
require_command tar

package_relative_path() {
    case "$PACKAGE_ROOT" in
        "$REPO_ROOT") printf '%s\n' . ;;
        "$REPO_ROOT"/*) printf '%s\n' "${PACKAGE_ROOT#"$REPO_ROOT"/}" ;;
        *) die "PACKAGE_ROOT must be inside REPO_ROOT" ;;
    esac
}

PACKAGE_RELATIVE_PATH="$(package_relative_path)"

tracked_package_entries() {
    local source_package="$1"
    local source_repo="$2"
    local source_relative="$3"
    node - "$source_package" "$source_repo" "$source_relative" <<'NODE'
const fs = require('fs');
const childProcess = require('child_process');
const path = require('path');

const packageRoot = process.argv[2];
const repoRoot = process.argv[3];
const packageRelativePath = process.argv[4];
const manifest = JSON.parse(fs.readFileSync(`${packageRoot}/package.json`, 'utf8'));
const files = Array.isArray(manifest.files) ? manifest.files : [];
const tracked = childProcess.execFileSync(
  'git',
  ['-C', repoRoot, 'ls-files', '--cached', '--others', '--exclude-standard', '--', packageRelativePath],
  { encoding: 'utf8' }
).trim().split(/\r?\n/).filter(Boolean).map((entry) =>
  packageRelativePath === '.' ? entry : entry.slice(packageRelativePath.length + 1)
).filter((entry) => fs.existsSync(path.join(packageRoot, entry)));

const roots = new Set(['package.json']);
for (const entry of files) {
  roots.add(entry.replace(/\/$/, ''));
}

const selected = tracked.filter((entry) => {
  for (const root of roots) {
    if (entry === root || entry.startsWith(`${root}/`))
      return true;
  }
  return false;
});
process.stdout.write(`${selected.sort().join('\n')}\n`);
NODE
}

packed_entries() {
    local package_root="$1"
    local result_json="$2"
    npm pack --ignore-scripts --dry-run --json "$package_root" > "$result_json"
    node - "$result_json" <<'NODE'
const fs = require('fs');
const result = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const files = result[0] && Array.isArray(result[0].files) ? result[0].files : [];
process.stdout.write(`${files.map((entry) => entry.path).sort().join('\n')}\n`);
NODE
}

compare_package_entries() {
    local expected_package="$1"
    local packed_package="$2"
    local expected_repo="$3"
    local expected_relative="$4"
    local label="$5"
    local comparison_root="$EVIDENCE_ROOT/package-entry-check/$label"
    mkdir -p "$comparison_root"

    tracked_package_entries "$expected_package" "$expected_repo" "$expected_relative" \
        > "$comparison_root/tracked.txt"
    packed_entries "$packed_package" "$comparison_root/pack.json" \
        > "$comparison_root/packed.txt"

    comm -23 "$comparison_root/tracked.txt" "$comparison_root/packed.txt" \
        > "$comparison_root/missing.txt"
    comm -13 "$comparison_root/tracked.txt" "$comparison_root/packed.txt" \
        > "$comparison_root/untracked.txt"
    if [ -s "$comparison_root/missing.txt" ] || [ -s "$comparison_root/untracked.txt" ]; then
        printf 'Package entry comparison failed (%s).\n' "$label" >&2
        if [ -s "$comparison_root/missing.txt" ]; then
            printf '%s\n' 'Missing from packed entries:' >&2
            sed 's/^/  /' "$comparison_root/missing.txt" >&2
        fi
        if [ -s "$comparison_root/untracked.txt" ]; then
            printf '%s\n' 'Packed but not tracked package entries:' >&2
            sed 's/^/  /' "$comparison_root/untracked.txt" >&2
        fi
        return 1
    fi
    printf 'Package entry comparison passed (%s).\n' "$label"
}

pack_package() {
    local package_output="$EVIDENCE_ROOT/package"
    mkdir -p "$package_output"
    npm pack --ignore-scripts --json --pack-destination "$package_output" \
        "$PACKAGE_ROOT" > "$EVIDENCE_ROOT/pack.json"
    node - "$EVIDENCE_ROOT/pack.json" "$package_output" <<'NODE'
const fs = require('fs');
const path = require('path');
const result = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const filename = result[0] && result[0].filename;
if (!filename)
  throw new Error('npm pack did not report a tarball filename');
process.stdout.write(path.resolve(process.argv[3], filename));
NODE
}

write_project_manifest() {
    local project_root="$1"
    local tarball="$2"
    local include_input_system="$3"
    node - "$project_root" "$tarball" "$include_input_system" <<'NODE'
const fs = require('fs');
const projectRoot = process.argv[2];
const tarball = process.argv[3];
const includeInputSystem = process.argv[4] === 'true';
const dependencies = {
  'com.babycheese.lottie': `file:${tarball}`,
  'com.unity.test-framework': '1.6.0',
  'com.unity.modules.imageconversion': '1.0.0',
  'com.unity.modules.androidjni': '1.0.0'
};
if (includeInputSystem)
  dependencies['com.unity.inputsystem'] = '1.18.0';
const settingsPath = `${projectRoot}/ProjectSettings/ProjectSettings.asset`;
if (fs.existsSync(settingsPath)) {
  const settings = fs.readFileSync(settingsPath, 'utf8');
  fs.writeFileSync(
    settingsPath,
    settings.replace(/activeInputHandler: \d+/, `activeInputHandler: ${includeInputSystem ? 1 : 0}`)
  );
}
fs.writeFileSync(
  `${projectRoot}/Packages/manifest.json`,
  `${JSON.stringify({
    dependencies,
    testables: ['com.babycheese.lottie']
  }, null, 2)}\n`
);
NODE
}

create_fresh_project() {
    local project_root="$1"
    local tarball="$2"
    local include_input_system="$3"
    local create_log="$4"
    [ ! -e "$project_root" ] || die "fresh project path already exists: $project_root"
    mkdir -p "$(dirname -- "$project_root")"
    "$UNITY" -batchmode -nographics -createProject "$project_root" -quit \
        -logFile "$create_log"
    write_project_manifest "$project_root" "$tarball" "$include_input_system"
}

run_unity() {
    local project_root="$1"
    local evidence_name="$2"
    shift 2
    LOTTIE_PHASE5_EVIDENCE="$EVIDENCE_ROOT" "$UNITY" \
        -batchmode -nographics -projectPath "$project_root" "$@" \
        -logFile "$EVIDENCE_ROOT/$evidence_name.log"
}

assert_test_results() {
    local result_path="$1"
    node - "$result_path" <<'NODE'
const fs = require('fs');
const xml = fs.readFileSync(process.argv[2], 'utf8');
const result = xml.match(/<test-run\b[^>]*\bresult="([^"]+)"/);
const count = xml.match(/<test-run\b[^>]*\btest(?:case|-case)count="([0-9]+)"/);
if (!result || result[1] !== 'Passed' || !count || Number(count[1]) < 1)
  throw new Error(`Focused test result was not a non-empty passing run: ${process.argv[2]}`);
NODE
}

run_package_entry_self_test() {
    local self_test_root
    local omitted_root
    local seed_json
    local seed_filename

    self_test_root="$(mktemp -d "$EVIDENCE_ROOT/omitted-package.XXXXXX")"
    seed_json="$self_test_root/seed-pack.json"
    npm pack --ignore-scripts --json --pack-destination "$self_test_root" \
        "$PACKAGE_ROOT" > "$seed_json"
    seed_filename="$(node - "$seed_json" <<'NODE'
const fs = require('fs');
const result = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const filename = result[0] && result[0].filename;
if (!filename)
  throw new Error('npm pack did not report a self-test tarball filename');
process.stdout.write(filename);
NODE
)"
    tar -xzf "$self_test_root/$seed_filename" -C "$self_test_root"
    omitted_root="$self_test_root/package"
    rm -f "$omitted_root/README.md"

    if compare_package_entries \
        "$PACKAGE_ROOT" \
        "$omitted_root" \
        "$REPO_ROOT" \
        "$PACKAGE_RELATIVE_PATH" \
        omitted-entry; then
        die "deliberate package-entry omission unexpectedly passed"
    fi
    printf '%s\n' 'Deliberate package-entry omission failed as expected.' \
        > "$EVIDENCE_ROOT/package-entry-check/omitted-entry/expected-failure.txt"

    cp "$PACKAGE_ROOT/README.md" "$omitted_root/README.md"
    compare_package_entries \
        "$PACKAGE_ROOT" \
        "$omitted_root" \
        "$REPO_ROOT" \
        "$PACKAGE_RELATIVE_PATH" \
        restored-entry
    printf '%s\n' 'Restored package-entry comparison passed.' \
        > "$EVIDENCE_ROOT/package-entry-check/restored-entry/passed.txt"
}

run_clean_package_gate() {
    [ -x "$UNITY" ] || die "Unity executable not found or not executable: $UNITY"

    compare_package_entries \
        "$PACKAGE_ROOT" \
        "$PACKAGE_ROOT" \
        "$REPO_ROOT" \
        "$PACKAGE_RELATIVE_PATH" \
        clean-source
    local tarball
    tarball="$(pack_package)"

    local baseline_project="$EVIDENCE_ROOT/projects/baseline"
    create_fresh_project \
        "$baseline_project" \
        "$tarball" \
        false \
        "$EVIDENCE_ROOT/baseline-create.log"
    run_unity \
        "$baseline_project" \
        baseline-editmode \
        -runTests \
        -testPlatform EditMode \
        -testFilter BabyCheese.Lottie.Tests.LottieGraphicContractTests \
        -testResults "$EVIDENCE_ROOT/baseline-editmode.xml"
    assert_test_results "$EVIDENCE_ROOT/baseline-editmode.xml"
    run_unity \
        "$baseline_project" \
        baseline-android-high \
        -executeMethod BabyCheese.Lottie.Tests.LottiePlayerBuildSmoke.BuildAndroidArm64Il2CppHigh
    run_unity \
        "$baseline_project" \
        baseline-webgl-high \
        -executeMethod BabyCheese.Lottie.Tests.LottiePlayerBuildSmoke.BuildWebGlHigh
    run_unity \
        "$baseline_project" \
        baseline-performance-macos \
        -executeMethod BabyCheese.Lottie.Tests.LottieUguiPerformanceBuild.BuildMacOS
    run_unity \
        "$baseline_project" \
        baseline-performance-android \
        -executeMethod BabyCheese.Lottie.Tests.LottieUguiPerformanceBuild.BuildAndroid

    local optional_project="$EVIDENCE_ROOT/projects/optional-input-system"
    create_fresh_project \
        "$optional_project" \
        "$tarball" \
        true \
        "$EVIDENCE_ROOT/optional-create.log"
    run_unity \
        "$optional_project" \
        optional-input-system-playmode \
        -runTests \
        -testPlatform PlayMode \
        -testFilter BabyCheese.Lottie.Tests.InputSystem.LottieInputSystemPointerAdapterTests \
        -testResults "$EVIDENCE_ROOT/optional-input-system-playmode.xml"
    assert_test_results "$EVIDENCE_ROOT/optional-input-system-playmode.xml"
    run_unity \
        "$optional_project" \
        optional-input-system-android-high \
        -executeMethod BabyCheese.Lottie.Tests.LottiePlayerBuildSmoke.BuildAndroidArm64Il2CppHighWithInputSystem
}

run_certified_baseline_smoke() {
    local tarball="${LOTTIE_CERTIFIED_TARBALL:-}"
    [ -n "$tarball" ] || die "LOTTIE_CERTIFIED_TARBALL is required for --certified-baseline"
    [ -f "$tarball" ] || die "certified tarball not found: $tarball"

    local baseline_project="$EVIDENCE_ROOT/projects/certified-baseline"
    create_fresh_project \
        "$baseline_project" \
        "$tarball" \
        false \
        "$EVIDENCE_ROOT/certified-baseline-create.log"
    run_unity \
        "$baseline_project" \
        certified-baseline-editmode \
        -runTests \
        -testPlatform EditMode \
        -testFilter BabyCheese.Lottie.Tests.LottieGraphicContractTests \
        -testResults "$EVIDENCE_ROOT/certified-baseline-editmode.xml"
    assert_test_results "$EVIDENCE_ROOT/certified-baseline-editmode.xml"
    run_unity \
        "$baseline_project" \
        certified-baseline-webgl-high \
        -executeMethod BabyCheese.Lottie.Tests.LottiePlayerBuildSmoke.BuildWebGlHigh
}

case "${1:---all}" in
    --package-entry-self-test)
        run_package_entry_self_test
        ;;
    --clean-package)
        run_clean_package_gate
        ;;
    --certified-baseline)
        run_certified_baseline_smoke
        ;;
    --all)
        run_package_entry_self_test
        run_clean_package_gate
        ;;
    *)
        die "usage: $0 [--package-entry-self-test|--clean-package|--certified-baseline|--all]"
        ;;
esac

printf 'Package gate command %s completed. Evidence: %s\n' "${1:---all}" "$EVIDENCE_ROOT"
