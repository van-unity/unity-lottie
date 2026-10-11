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
