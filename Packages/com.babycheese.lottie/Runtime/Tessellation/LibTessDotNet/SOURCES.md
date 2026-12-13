# LibTessDotNet source provenance

- Upstream: <https://github.com/speps/LibTessDotNet>
- Tag: `v1.1.15`
- Commit: `0f7cf440d1793fbec4cd73e09f3c8daf0becf279`
- Archive: `https://github.com/speps/LibTessDotNet/archive/refs/tags/v1.1.15.tar.gz`
- Archive SHA-256: `82b51ac400b960444cad1d25df7ed11d62e16e5ce1ab8cc8d47c7022d188c3a5`
- Retrieved and verified: 2026-07-13

The files under this directory are the contents of upstream
`LibTessDotNet/Sources/` plus upstream `LICENSE.txt`, with one local change:
the top-level types in `MeshUtils.cs`, `Tess.cs`, and `Sweep.cs` are declared
`internal` instead of `public`, so the package does not export a second
`LibTessDotNet` API into projects that carry their own copy.
