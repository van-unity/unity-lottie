# Project Guidance

## Unity version support

This rule applies to the entire repository, including the embedded
`Packages/com.babycheese.lottie` package, its tests, samples, and build tools.

- Support Unity 6 and newer only. Unity releases before Unity 6 (`6000.x`)
  are out of scope.
- The package currently requires Unity `6000.3` or newer, as declared in
  `Packages/com.babycheese.lottie/package.json`. Keep that existing minimum;
  this policy does not add support for Unity `6000.0` through `6000.2`.
- Do not implement, fix, backport, restore, or test support for Unity versions
  below the declared minimum. Do not lower the minimum editor version or
  downgrade dependencies to accommodate them.
- Do not add or retain version guards, alternate API paths, reflection probes,
  polyfills, or compatibility shims whose only purpose is supporting an
  unsupported Unity version. Remove such code when found and use the supported
  API directly.
- Maintain compatibility within the supported Unity 6-and-newer range. Address
  API changes in newer releases using evidence from those releases, and report
  which versions were actually verified rather than claiming untested support.
- Platform, scripting-runtime, optional-package, and file-format compatibility
  are separate concerns. Keep code that is still required on supported Unity
  versions, including the `LibraryImport` generator for Unity 6 profiles that
  lack the BCL implementation. A name such as "legacy" or "compatibility" alone
  is not evidence that code supports an obsolete Unity version.

## Repository map

This is a public open-source repository. It is a Unity project whose only
shipped product is the embedded package.

| Path | What it is | Notes for changes |
|---|---|---|
| `Packages/com.babycheese.lottie/Runtime/Model` | Imported asset data (`LottieAsset`) | Serialized; changing fields changes stored data. |
| `Packages/com.babycheese.lottie/Runtime/Components` | `LottieRenderer` and the shared `LottiePlaybackRuntime` | Playback state lives here for all three hosts. |
| `Packages/com.babycheese.lottie/Runtime/UGUI` | `LottieGraphic` (own assembly) | |
| `Packages/com.babycheese.lottie/Runtime/UIToolkit` | `LottieElement` (own assembly) | |
| `Packages/com.babycheese.lottie/Runtime/Eval`, `Tessellation` | Managed mesh lane | `Tessellation/LibTessDotNet` is vendored; keep its bytes. |
| `Packages/com.babycheese.lottie/Runtime/Backends`, `Text` | P/Invoke to the native ThorVG and text libraries | Native signatures must match the shipped binaries. |
| `Packages/com.babycheese.lottie/Runtime/InputSystem` | Optional Input System adapter (own assembly) | |
| `Packages/com.babycheese.lottie/Editor/Import` | `ScriptedImporter` for `.json`, `.tgs`, `.lottie` | Parses untrusted files; failures become import diagnostics. |
| `Packages/com.babycheese.lottie/Editor/Expression` | Expression baker (Jint) | Editor only. |
| `Packages/com.babycheese.lottie/Editor/ThirdParty`, `Editor/Fonts/Bundled` | Vendored binaries and fonts | Do not edit; update only with source, revision, and license. |
| `Packages/com.babycheese.lottie/Plugins` | Prebuilt native libraries and `build-scripts` | Binaries come only from the build scripts. |
| `Packages/com.babycheese.lottie/Tests` | EditMode, PlayMode, UGUI, UIToolkit, InputSystem tests and `Fixtures` | Fixtures are third-party files with recorded licenses. |
| `Packages/com.babycheese.lottie/Samples~`, `Tools~` | Importable samples; packaging tools | `~` folders are invisible to Unity and have no `.meta` files. |
| `Assets/` | Development scenes, gallery demo, test animations | Not shipped. Some tests read `Assets/TestLottie`. |
| `.github/` | Issue and pull-request templates, CI, `scripts/check_repo.py` | |

`README.md`, `CONTRIBUTING.md`, `SECURITY.md`, and `CODE_OF_CONDUCT.md` at the
root are the public contributor documents. Keep them consistent with any
change to commands, layout, or policy.

## Verification commands

Run from the repository root. `UNITY` is the editor binary for the version in
`ProjectSettings/ProjectVersion.txt`. Do not add `-quit` to test runs. A
project that is open in the Unity Editor cannot be opened by a second editor
process; run against a copy of the tracked files in that case.

```bash
"$UNITY" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode.xml -logFile TestResults/editmode.log
"$UNITY" -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode.xml -logFile TestResults/playmode.log
python3 .github/scripts/check_repo.py
```

- A test run passed only if the process exited with code 0 and the result XML
  reports `failed="0"`. Read the XML; do not infer success from the log.
- `check_repo.py` needs no Unity. It checks `.meta` coverage, the contents of
  the packed package, relative Markdown links, and committed personal paths.
  CI runs exactly this script. CI does not run the Unity suites, so they must
  be run locally and their result stated in the pull request.
- The editor's native libraries exist for macOS only. On Windows and Linux
  editors, native-lane and native-text tests cannot pass; say so instead of
  editing those tests.
- Report the Unity version and platform each check ran on.

## Contribution rules for agents

These add to `AGENTS.md` and `coding-standards.md`.

- **Everything committed is public.** Never commit secrets, license files or
  serials, personal filesystem paths, e-mail addresses, private URLs, device
  identifiers, or logs. Never commit agent plans, handoffs, run reports, or
  evidence dumps; put what a reviewer needs in the pull-request description.
- **One change per pull request.** No drive-by refactors or formatting of
  files the change does not need. Do not reformat vendored code.
- **`.meta` files.** Every new file or folder Unity can see under
  `Packages/com.babycheese.lottie` or `Assets` needs its `.meta` committed,
  and a deleted or moved file takes its `.meta` with it. Never regenerate an
  existing `.meta`: its GUID is referenced by scenes, assets, and users'
  projects.
- **Public API and serialized data are contracts.** Public types and members,
  UXML attribute names, serialized field names, importer settings, and asset
  formats are used by other people's projects. Ask before changing or removing
  one, and record every such change in the changelog.
- **Changelog.** Add user-visible changes to the top section of
  `Packages/com.babycheese.lottie/CHANGELOG.md`. Do not change the package
  version or create tags; maintainers do that at release time.
- **Third-party material.** Do not add code, fonts, binaries, or animations
  without a recorded source, pinned revision, and license compatible with
  redistribution, plus an entry in
  `Packages/com.babycheese.lottie/THIRD_PARTY_NOTICES.md`. Prefer writing a
  small animation for a test over downloading one.
- **Native libraries.** Never hand-edit, replace, or delete a binary under
  `Plugins/`. A native change is a change to `Plugins/build-scripts` plus
  binaries rebuilt by those scripts, with the artifact identities updated in
  `NATIVE_INTEGRATION.md`. If you cannot rebuild every platform, stop and
  say which platforms are missing.
- **Untrusted input.** Importer and archive code must keep its size, depth,
  and count limits. A malformed file ends in an import diagnostic, not an
  exception or an unbounded allocation.
- **Shipped files.** A new top-level file or folder in the package ships only
  if it is listed in the `files` array of `package.json`. Decide deliberately
  and keep `check_repo.py` passing.
- **Git.** Work on a branch, never on `master`. Do not force-push shared
  branches, rewrite published history, or push tags.
