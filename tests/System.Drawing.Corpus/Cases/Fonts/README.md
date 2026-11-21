# Fonts of the complex-script cases

`ComplexText.cs` loads these files through `PrivateFontCollection`, so Windows (GDI+ goldens) and Linux (SDM) draw
with the same font files and the comparison measures the shaping and layout, not a font difference.

| File | Family | Source |
|---|---|---|
| NotoSansArabic-Regular.ttf | Noto Sans Arabic | Noto project |
| NotoSansHebrew-Regular.ttf | Noto Sans Hebrew | Noto project |
| NotoSansDevanagari-Regular.ttf | Noto Sans Devanagari | Noto project |

The hinted TTF builds published by the Noto project (`fonts/<Family>/hinted/ttf`),
unmodified. Copyright 2022-2024 The Noto Project Authors, licensed under the SIL Open Font License 1.1 (`OFL.txt`).
