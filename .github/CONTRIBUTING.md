# Contributing

Thanks for helping. This page covers how to set up the project, how to check
a change, and what a pull request needs.

## Ground rules

- Be respectful; the [Code of Conduct](CODE_OF_CONDUCT.md) applies everywhere.
- Report security problems privately, as described in
  [SECURITY.md](SECURITY.md). Do not open a public issue for them.
- For anything larger than a small fix, open an issue first so the approach
  can be agreed before you write code.
- Keep each pull request to one change. Unrelated cleanup belongs in its own
  pull request.

## Setup

The repository root is the package itself, not a Unity project. You work on
it from a Unity project of your own that loads the clone from disk.

1. Install Unity `6000.3.10f1` with the platform modules you need.
2. Clone the repository.
3. Create a Unity `6000.3` project with the Universal Render Pipeline, outside
   the clone. In its `Packages/manifest.json`, add the package as a local
   dependency and mark it testable. The `file:` path is relative to that
   `Packages` folder; this example assumes the project and the clone are
   siblings:

   ```json
   {
     "dependencies": {
       "com.babycheese.lottie": "file:../../unity-lottie"
     },
     "testables": ["com.babycheese.lottie"]
   }
   ```

   Keep the project's other dependencies. Add `com.unity.inputsystem` as well
   to run the Input System adapter tests.
4. Import the samples from **Package Manager > Baby Cheese Lottie > Samples**
   to see the hosts running.

A few golden regression tests compare against
`Assets/TestLottie/Juggling ball.lottie` in the host project and report
Ignored when it is absent. The file and its license notice are in the
`v0.7.0` tag under `Assets/TestLottie/`; copy them into your project's
`Assets/TestLottie/` to run those tests.

The editor's native rendering and text libraries are built for macOS, Windows
x64, and Linux x64. On other editors, such as Windows on Arm, the managed mesh
lane works; native-lane animations and native text do not, and tests that need
them fail. Native player libraries exist for macOS, Windows x64, Linux x64, iOS,
Android, and WebGL.

## Checking a change

Run both test suites before opening a pull request, with `UNITY` set to your
editor binary and `PROJECT` to the Unity project that loads the package:

```bash
"$UNITY" -batchmode -projectPath "$PROJECT" -runTests -testPlatform EditMode -testResults "$PROJECT/TestResults/editmode.xml" -logFile "$PROJECT/TestResults/editmode.log"
```

```bash
"$UNITY" -batchmode -projectPath "$PROJECT" -runTests -testPlatform PlayMode -testResults "$PROJECT/TestResults/playmode.xml" -logFile "$PROJECT/TestResults/playmode.log"
```

Do not add `-quit`; the test runner exits on its own. Close that project in
the Unity Editor first, because two editors cannot open one project. You can also
run the suites from **Window > General > Test Runner**.

Then run the repository checks that CI runs from the root of the clone. They
need Python 3 and npm, not Unity:

```bash
python3 .github/scripts/check_repo.py
```

This verifies that every package asset has a `.meta` file, that the packed
package contains only shippable files, that relative Markdown links resolve,
and that no personal filesystem paths were committed.

## What a pull request needs

- **A test.** Every behavior change comes with a test that fails without it.
  If automation is not reasonable, say why and describe the manual check.
- **A changelog entry.** Add a line to the top section of `CHANGELOG.md` for
  anything a user can observe.
- **`.meta` files.** Unity generates one for each new file or folder in the
  package. Commit them. Folders ending in `~` and names starting with `.` are
  the exception: Unity ignores them.
- **What you verified.** State the Unity version and platform you ran the
  tests on. Do not claim platforms you did not run.
- **No generated files.** `Library/`, `Temp/`, `Logs/`, `*.csproj`, `*.sln`,
  test results, and build output stay out of commits.

## Code style

Read [coding-standards.md](../coding-standards.md). In short: implement exactly
the requested behavior in the smallest direct design, put behavior with the
code that owns the state, and do not add layers, interfaces, or helpers that
the current problem has not earned.

Unity support starts at `6000.3`. Do not add version guards or shims for older
editors; [PROJECT_GUIDANCE.md](../PROJECT_GUIDANCE.md) has the full rule.

## Third-party material

- **Animations and fixtures.** Add a Lottie file only if you created it or its
  license allows redistribution, and record its source and license next to it
  (see `Tests/Fixtures/` for examples).
  Prefer small animations written for the test over downloaded ones.
- **Code and fonts.** Vendored code needs a pinned revision, its license text,
  and an entry in
  `THIRD_PARTY_NOTICES.md`. Do not reformat
  vendored files.
- **Native libraries.** The binaries under `Plugins/` are built by the scripts
  in `Plugins/build-scripts` from pinned sources. Do not commit a binary you
  built by other means. Describe native changes in the pull request and a
  maintainer will rebuild, or include the script change that produces them.
  See `NATIVE_INTEGRATION.md`.

## Using AI coding agents

Agent-assisted contributions are welcome and held to the same bar as any
other. You are responsible for what you submit: read it, run the checks above
yourself, and report only results you observed.

The repository is set up for agents. [AGENTS.md](../AGENTS.md) is the contract
(scope, the pre-change gate, testing, and the final self-check), and
[PROJECT_GUIDANCE.md](../PROJECT_GUIDANCE.md) adds the repository map, commands,
and project rules. `CLAUDE.md` and `GEMINI.md` import the same contract for
those tools. Do not commit agent run logs, plans, or handoff notes.

## License

By contributing you agree that your contribution is licensed under the
[MIT License](../LICENSE.md) that covers the project.
