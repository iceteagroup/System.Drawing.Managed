Chromium references of the rendered text features (Chromium 158 on Linux, `--font-render-hinting=none`, device scale 1):

- `palettes.html` → `palettes-chromium.png`: `font-palette` (normal, light, dark, `--p2` base palette 2, `--p1o` base
  palette 1 with entry 0 overridden to #00ffff) on Cmp Palette (U+E000 COLR layers, U+E001 a COLR version 1 gradient)
  and Cmp Palette V0 (U+E000, COLR version 0), 64 px, one row per palette, 96 px cells from (16, 16).
- `skip-ink.html` → `skip-ink-chromium.png`: underlined "gjpqy Typography", 48 px, Cmp Sans and Cmp Serif with
  `text-decoration-skip-ink: auto`, then the same with `none`.

Screenshot with Playwright: open the page from this directory, wait for `document.fonts.ready`, screenshot the viewport
(288 x 480 and 500 x 330).
