# Editor expression dependencies

Retrieved 2026-07-13 from official NuGet artifacts. Only the `netstandard2.1`
assemblies are vendored, and their Unity plugin metadata enables them for the
Editor only.

## Jint 4.12.0

- NuGet: `https://api.nuget.org/v3-flatcontainer/jint/4.12.0/jint.4.12.0.nupkg`
- NuGet package SHA-256: `5fc6f42eb076fcbfc5e69d377e54a9b05c62b6a007d83d47dbb9a261880929fa`
- Vendored `lib/netstandard2.1/Jint.dll` SHA-256: `31719382c08d2ffa205003791181fd0541be62f3b34c3d422427e1b6b6fce87f`
- Repository commit recorded by the NuGet manifest: `c37378b652fb5a2c34177977e179929e49e1d989`
- License: BSD-2-Clause, copied from `LICENSE.txt` at that commit.
- Exact NuGet dependency for `.NETStandard2.1`: Acornima 1.6.2.

## Acornima 1.6.2

- NuGet: `https://api.nuget.org/v3-flatcontainer/acornima/1.6.2/acornima.1.6.2.nupkg`
- NuGet package SHA-256: `803b026ebb5cbbaadf6c4cf5d2260e3ab9dfc28d68787dff1c162658678d3d5b`
- Vendored `lib/netstandard2.1/Acornima.dll` SHA-256: `279caab125bfd3bb596c40eee102e93faff7c91d0dc522c15e98fdf526f9cdb5`
- Repository commit recorded by the NuGet manifest: `93b19e4e2ce0bd2c0fdca9deb92b39d1f5d9f53b`
- License: BSD-3-Clause, copied from `LICENSE` at that commit; the accompanying
  `NOTICE` is also retained.
- Exact NuGet dependency for `.NETStandard2.1`:
  `System.Runtime.CompilerServices.Unsafe` 6.0.0.

Unity 6000.3.10f1's editor .NET Standard profile already supplies
`System.Runtime.CompilerServices.Unsafe` assembly version 6.0.0.0, so a second
copy is intentionally not vendored. Offline metadata inspection confirmed that
Jint references Acornima 1.6.2.0 and Unsafe 6.0.0.0, while Acornima references
Unsafe 6.0.0.0.
