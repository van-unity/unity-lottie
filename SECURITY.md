# Security Policy

## Supported versions

Security fixes are made on the latest released version of
`com.babycheese.lottie`. Older versions do not receive fixes.

## Reporting a vulnerability

Please report vulnerabilities privately. On GitHub, open the repository's
**Security** tab and choose **Report a vulnerability**. Do not open a public
issue or pull request for a suspected vulnerability.

Include what you can of:

- the package version, Unity version, and platform;
- the file or input that triggers the problem (a minimal Lottie, `.tgs`, or
  `.lottie` file is ideal);
- what happens and what you expected.

You should receive an acknowledgement within a week. Once a fix is available
it is released and described in the changelog, with credit to the reporter
unless you prefer otherwise.

## What is in scope

The package parses files that may come from untrusted sources, so these areas
matter most:

- importing `.json`, `.tgs`, and `.lottie` files, including archive handling,
  embedded images, fonts, and decompression limits;
- the native ThorVG rendering and text libraries shipped under `Plugins/`;
- expression baking in the editor;
- dotLottie state-machine actions, including the Open URL action and its
  allow-list.

Problems in Unity itself or in a third-party dependency should also be
reported to the respective project.
