# Baby Cheese Lottie for Unity

[![CI](https://github.com/van-unity/unity-lottie/actions/workflows/ci.yml/badge.svg)](https://github.com/van-unity/unity-lottie/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Unity 6000.3+](https://img.shields.io/badge/unity-6000.3%2B-black.svg)

Import [Lottie](https://lottie.github.io/) animations into Unity 6 and play
them in three places from one imported asset:

| Where | Component | Notes |
|---|---|---|
| World space (3D scenes) | `LottieRenderer` | Renders through a `MeshRenderer`. |
| UGUI Canvas | `LottieGraphic` | A `MaskableGraphic`; works with masks and layout. |
| UI Toolkit | `LottieElement` | A UXML element for `UIDocument` and Editor panels. |

The package reads `.json`, `.tgs`, and `.lottie` (dotLottie) files, including
dotLottie v2 state machines. Animations play through a managed mesh lane when
their features allow it and through a native [ThorVG](https://www.thorvg.org/)
lane otherwise. Every imported asset reports which lane it uses and why.

The package is pre-1.0 and supports the Universal Render Pipeline only.

## Install

Requires Unity `6000.3` or newer with URP 17.

**Git URL.** In **Window > Package Management > Package Manager**, choose
**+ > Install package from git URL** and enter:

```text
https://github.com/van-unity/unity-lottie.git?path=/Packages/com.babycheese.lottie#v0.7.0
```

**Tarball.** Download `com.babycheese.lottie-<version>.tgz` from the
[releases page](https://github.com/van-unity/unity-lottie/releases) and use
**+ > Install package from tarball**.

Then drop a Lottie file into `Assets/`, add a `LottieRenderer`,
`LottieGraphic`, or `LottieElement`, and assign the imported asset. The
[package README](Packages/com.babycheese.lottie/README.md) covers every
feature, platform, and known limit.

## Repository layout

This repository is a Unity project that hosts the package and the assets used
to develop it.

| Path | Contents |
|---|---|
| `Packages/com.babycheese.lottie/` | The package. This is the only part that ships. |
| `Packages/com.babycheese.lottie/Runtime/` | Player code: model, playback, mesh and native backends, the three hosts. |
| `Packages/com.babycheese.lottie/Editor/` | Importer, inspectors, expression baker, build hooks. |
| `Packages/com.babycheese.lottie/Plugins/` | Prebuilt native libraries and the scripts that rebuild them. |
| `Packages/com.babycheese.lottie/Tests/` | EditMode and PlayMode tests with their fixtures. |
| `Packages/com.babycheese.lottie/Samples~/` | Importable samples for each host. |
| `Assets/` | Development scenes, the UI Toolkit gallery demo, and test animations. Not shipped. |
| `ProjectSettings/` | Settings of the development project. |

## Contributing

Bug reports, fixes, and features are welcome. Start with
[CONTRIBUTING.md](CONTRIBUTING.md); it explains how to open the project, run
the tests, and what a pull request needs. Please follow the
[Code of Conduct](CODE_OF_CONDUCT.md), and report vulnerabilities privately as
described in [SECURITY.md](SECURITY.md). For questions, see
[SUPPORT.md](SUPPORT.md).

AI coding agents are welcome too. [AGENTS.md](AGENTS.md) is the contract they
work under and [PROJECT_GUIDANCE.md](PROJECT_GUIDANCE.md) holds the
project-specific map, commands, and rules.

## License

The package source is released under the [MIT License](LICENSE). Bundled
third-party code, fonts, native libraries, and test fixtures keep their own
licenses, listed in
[THIRD_PARTY_NOTICES.md](Packages/com.babycheese.lottie/THIRD_PARTY_NOTICES.md).
The test animations under `Assets/TestLottie` are covered by
[their own notice](Assets/TestLottie/SOURCE.md), not by the MIT License.

The MIT License covers this software, not the animations you import with it.
