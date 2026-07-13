# Bundled Noto font sources

The files in this directory are editor-only import resources. Static Lottie text is
subset at import time and only the resulting font bytes are stored in the imported
asset. A full font is retained only when a text layer is explicitly marked dynamic.

All fonts and `OFL.txt` were downloaded from the official Google Fonts repository at
commit `ec0464b978de222073645d6d3366f3fdf03376d8` (2026-07-09):

| Local file | Upstream path | SHA-256 |
| --- | --- | --- |
| `NotoSans-VF.ttf.bytes` | `ofl/notosans/NotoSans[wdth,wght].ttf` | `bfb7bb691513f12e734dc346c03a03f784912432d7e3fa8e56efcf906fe86b3d` |
| `NotoSansArabic-VF.ttf.bytes` | `ofl/notosansarabic/NotoSansArabic[wdth,wght].ttf` | `63111b5b2e074dd48cc67692e0a2726d86ee94c1c37fe8598257b7b4e87e869e` |
| `NotoSansDevanagari-VF.ttf.bytes` | `ofl/notosansdevanagari/NotoSansDevanagari[wdth,wght].ttf` | `9ce7b04f60e363d8870e5997744cf85cf69d38a4d7d129d364d92a3b14b461d7` |
| `NotoSansSC-VF.ttf.bytes` | `ofl/notosanssc/NotoSansSC[wght].ttf` | `a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da` |
| `NotoEmoji-VF.ttf.bytes` | `ofl/notoemoji/NotoEmoji[wght].ttf` | `de6c18832938afc99caf132b39d6a30a19bac7f2e812e28db2535b4608d27551` |
| `OFL.txt` | `ofl/notosans/OFL.txt` | `cee9892f9f0cc8fe882c9e9537ee6a89621d86ee7ceaf70b02e2b2b1c25c061a` |

License: SIL Open Font License 1.1, reproduced in `OFL.txt`.
