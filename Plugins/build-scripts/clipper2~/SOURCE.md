# Clipper2 source provenance

- Repository: `https://github.com/AngusJohnson/Clipper2.git`
- Tag: `Clipper2_2.0.1`
- Commit: `21ebba05db8894f0c7217ad35ea518080f324946`
- Version: `2.0.1`
- License: Boost Software License 1.0 (`LICENSE`)

The files under `include/clipper2/` and `src/clipper.engine.cpp` are exact copies from
`CPP/Clipper2Lib` at that commit. Only `clipper.engine.cpp` is compiled. The complete header
set is retained because the exact engine source includes the upstream umbrella header.

Clipper2 is used only by the pinned ThorVG Lottie-loader patch for robust merge-path Boolean
operations. A local polygon-clipping implementation would duplicate a difficult numerical and
topological rendering boundary with materially higher correctness and maintenance risk.
