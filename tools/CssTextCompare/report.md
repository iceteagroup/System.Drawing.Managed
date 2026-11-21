# Text layout comparison

Measured when the cases had an "arial" family (Cmp Arial) where they now have "liberation" (Cmp Liberation, the
Liberation Sans fonts SDM embeds); the chromium-linux golden file has the liberation cases measured again, the other
golden files leave them out.

- **chromium-windows** 153.0.8010.12 (Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/153.0.8010.12 Safari/537.36)
- **chromium-linux** 153.0.8010.12 (Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/153.0.8010.12 Safari/537.36)
- **chromium-linux-hinted** 153.0.8010.12 (Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/153.0.8010.12 Safari/537.36)
- **firefox-windows** 155.0 (Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:155.0) Gecko/20100101 Firefox/155.0)
- **firefox-linux** 155.0 (Mozilla/5.0 (X11; Linux x86_64; rv:155.0) Gecko/20100101 Firefox/155.0)
- **firefox-linux-hinted** 155.0 (Mozilla/5.0 (X11; Linux x86_64; rv:155.0) Gecko/20100101 Firefox/155.0)
- **sdm-gdi**
- **sdm-typographic**
- **sdm-css-windows**
- **sdm-css-linux**
- **sdm-css-firefox-windows**
- **sdm-css-firefox-linux**

2528 cases. dW: text width difference (unconstrained block width, or widest line), dH: block height difference, in CSS px. "Within 0.5 px": same line breaks and both differences at most 0.5 px.

## Summary

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| sdm-gdi vs chromium-windows | 2528 | 563.70 | 16.53 | 1727.00 | 16.23 | 72.8% | 0.1% | 0.2% | 0.6% |
| sdm-gdi vs chromium-linux | 2528 | 563.70 | 16.53 | 1727.00 | 16.23 | 72.8% | 0.1% | 0.2% | 0.6% |
| sdm-typographic vs chromium-windows | 2528 | 553.70 | 8.93 | 961.38 | 8.75 | 88.9% | 27.9% | 39.1% | 2.0% |
| sdm-css-windows vs chromium-windows | 2528 | 3.13 | 0.00 | 0.00 | 0.00 | 99.9% | 99.9% | 99.9% | 100.0% |
| sdm-css-linux vs chromium-linux | 2528 | 3.13 | 0.00 | 0.00 | 0.00 | 99.9% | 99.9% | 99.9% | 100.0% |
| sdm-css-windows vs chromium-linux | 2528 | 3.13 | 0.00 | 0.00 | 0.00 | 99.9% | 99.8% | 98.1% | 100.0% |
| sdm-css-linux vs chromium-linux-hinted | 2528 | 53.19 | 1.90 | 160.00 | 0.96 | 92.9% | 29.4% | 7.4% | 87.4% |
| sdm-gdi vs chromium-linux-hinted | 2528 | 590.00 | 16.52 | 1727.00 | 16.52 | 73.4% | 0.2% | 2.0% | 0.6% |
| chromium-linux vs chromium-windows | 2528 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 97.0% | 100.0% |
| chromium-linux-hinted vs chromium-linux | 2528 | 53.19 | 1.90 | 160.00 | 0.96 | 92.9% | 29.4% | 7.5% | 87.4% |
| firefox-windows vs chromium-windows | 2528 | 518.50 | 2.55 | 144.00 | 1.30 | 94.8% | 67.3% | 56.9% | 75.5% |
| firefox-linux vs chromium-linux | 2528 | 518.50 | 2.34 | 155.00 | 2.32 | 95.0% | 37.5% | 54.9% | 40.3% |
| firefox-linux-hinted vs chromium-linux-hinted | 2528 | 540.00 | 2.10 | 155.00 | 2.36 | 95.8% | 39.6% | 87.6% | 40.3% |
| sdm-css-firefox-windows vs firefox-windows | 2528 | 3.13 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| sdm-css-firefox-linux vs firefox-linux | 2528 | 1.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| sdm-css-firefox-windows vs firefox-linux | 2528 | 8.67 | 0.27 | 58.00 | 1.40 | 99.6% | 44.5% | 86.2% | 49.4% |
| sdm-css-firefox-linux vs firefox-linux-hinted | 2528 | 53.28 | 2.07 | 160.00 | 0.63 | 92.6% | 31.8% | 8.9% | 97.3% |
| firefox-linux vs firefox-windows | 2528 | 8.67 | 0.27 | 58.00 | 1.40 | 99.6% | 44.5% | 86.2% | 49.4% |
| firefox-linux-hinted vs firefox-linux | 2528 | 53.28 | 2.06 | 160.00 | 0.63 | 92.6% | 31.8% | 8.9% | 97.3% |
| sdm-css-windows vs firefox-windows | 2528 | 518.50 | 2.56 | 144.00 | 1.30 | 94.9% | 67.3% | 57.5% | 75.5% |
| sdm-gdi vs firefox-windows | 2528 | 360.00 | 14.40 | 1689.00 | 15.15 | 73.8% | 0.2% | 0.3% | 0.6% |
| sdm-css-linux vs firefox-linux | 2528 | 518.50 | 2.33 | 155.00 | 2.32 | 95.0% | 37.6% | 55.8% | 40.3% |

## sdm-gdi vs chromium-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 60.09 | 10.25 | 6.38 | 2.05 | 100.0% | 0.0% | 0.0% | 1.0% |
| kern | 252 | 54.72 | 10.31 | 4.06 | 2.12 | 100.0% | 0.0% | 0.0% | 0.0% |
| multiline | 224 | 24.41 | 7.38 | 31.75 | 4.03 | 75.0% | 0.9% | 0.0% | 0.0% |
| wrap | 336 | 240.06 | 19.73 | 1727.00 | 69.49 | 15.5% | 0.0% | 0.6% | 0.0% |
| spaces | 240 | 359.97 | 37.66 | 172.91 | 17.99 | 63.8% | 0.0% | 0.8% | 0.0% |
| longword | 84 | 563.70 | 82.86 | 260.78 | 50.87 | 1.2% | 0.0% | 1.2% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.44 | 40.58 | 31.3% | 0.0% | 0.0% | 4.2% |
| lineheight | 168 | 22.00 | 12.37 | 94.47 | 19.52 | 14.3% | 0.0% | 0.0% | 0.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 382.36 | 16.35 | 858.47 | 14.81 | 75.0% | 0.0% | 0.0% | 0.0% |
| sans | 368 | 413.36 | 16.52 | 853.39 | 16.12 | 74.5% | 0.0% | 0.0% | 0.0% |
| serif | 368 | 263.94 | 16.11 | 1223.88 | 14.41 | 72.8% | 0.0% | 0.0% | 3.3% |
| mono | 368 | 563.70 | 21.67 | 996.50 | 20.86 | 72.8% | 0.0% | 1.1% | 0.0% |
| carlito | 320 | 303.89 | 12.37 | 312.14 | 9.27 | 73.8% | 0.3% | 0.0% | 0.0% |
| caladea | 320 | 304.88 | 13.77 | 818.80 | 12.01 | 73.8% | 0.3% | 0.0% | 0.0% |
| dejavu | 368 | 341.11 | 18.06 | 1727.00 | 21.47 | 72.8% | 0.0% | 0.3% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.44 | 40.58 | 31.3% | 0.0% | 0.0% | 4.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 112 (breaks differ) | -160.36 | 1727.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 85 (breaks differ) | -125.56 | 1223.88 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 64 (breaks differ) | -228.05 | 996.50 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 105 (breaks differ) | -9.20 | 861.13 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 103 / 118 (breaks differ) | -3.00 | 858.47 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 56 (breaks differ) | -181.09 | 853.39 |
| wrap-1913 | caladea B | 16 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 62 (breaks differ) | -65.70 | 818.80 |
| wrap-1963 | dejavu  | 14 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 66 (breaks differ) | -70.53 | 789.34 |
| wrap-1812 | mono  | 16 | 20 | pre-wrap / anywhere / 1.2 | "Wisej applications render forms in the b..." | 52 / 95 (breaks differ) | -9.20 | 726.13 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 115 (breaks differ) | -2.91 | 659.84 |
| wrap-1694 | arial B | 20 | 20 | pre-wrap / break-word / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 59 / 72 (breaks differ) | -3.00 | 617.13 |
| wrap-1742 | sans I | 14 | 20 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 8 / 47 (breaks differ) | -149.20 | 598.39 |
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 14 (breaks differ) | -563.70 | 201.75 |
| wrap-1723 | sans  | 13.333 | 20 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 51 (breaks differ) | -55.41 | 513.58 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 30 (breaks differ) | -199.48 | 500.50 |
| cjk-2341 | cjk  | 24 | 50 | normal / normal / 1.2 | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 16 / 30 (breaks differ) | -24.00 | 484.44 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 38 (breaks differ) | -204.05 | 449.44 |
| wrap-1747 | sans B | 12 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 39 (breaks differ) | -136.03 | 424.53 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -413.36 | 131.98 |
| wrap-1985 | dejavu  | 11 | 20 | normal / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 8 / 40 (breaks differ) | -131.33 | 409.56 |
| wrap-1750 | serif  | 20 | 37.5 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 17 / 32 (breaks differ) | -22.11 | 398.44 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 7 (breaks differ) | -382.36 | 76.78 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 6 (breaks differ) | -359.97 | 77.30 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 24 (breaks differ) | -24.00 | 353.75 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -341.11 | 71.25 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -327.97 | 167.91 |
| longword-2237 | arial  | 16 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 12 (breaks differ) | -319.94 | 168.78 |
| wrap-1890 | carlito  | 11 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 31 (breaks differ) | -107.31 | 312.14 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -304.88 | 48.67 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 12 (breaks differ) | -303.89 | 135.28 |

## sdm-gdi vs chromium-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 60.09 | 10.25 | 6.38 | 2.05 | 100.0% | 0.0% | 0.0% | 1.0% |
| kern | 252 | 54.72 | 10.31 | 4.06 | 2.12 | 100.0% | 0.0% | 0.0% | 0.0% |
| multiline | 224 | 24.41 | 7.38 | 31.75 | 4.03 | 75.0% | 0.9% | 0.0% | 0.0% |
| wrap | 336 | 240.06 | 19.73 | 1727.00 | 69.49 | 15.5% | 0.0% | 0.3% | 0.0% |
| spaces | 240 | 359.91 | 37.66 | 172.91 | 17.99 | 63.8% | 0.0% | 0.8% | 0.0% |
| longword | 84 | 563.70 | 82.85 | 260.78 | 50.87 | 1.2% | 0.0% | 1.2% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.44 | 40.58 | 31.3% | 0.0% | 0.0% | 4.2% |
| lineheight | 168 | 22.00 | 12.37 | 94.47 | 19.52 | 14.3% | 0.0% | 0.0% | 0.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 382.36 | 16.35 | 858.47 | 14.81 | 75.0% | 0.0% | 0.0% | 0.0% |
| sans | 368 | 413.36 | 16.52 | 853.39 | 16.12 | 74.5% | 0.0% | 0.0% | 0.0% |
| serif | 368 | 263.94 | 16.11 | 1223.88 | 14.41 | 72.8% | 0.0% | 0.0% | 3.3% |
| mono | 368 | 563.70 | 21.67 | 996.50 | 20.86 | 72.8% | 0.0% | 0.8% | 0.0% |
| carlito | 320 | 303.89 | 12.36 | 312.14 | 9.27 | 73.8% | 0.3% | 0.0% | 0.0% |
| caladea | 320 | 304.83 | 13.77 | 818.80 | 12.01 | 73.8% | 0.3% | 0.0% | 0.0% |
| dejavu | 368 | 341.11 | 18.06 | 1727.00 | 21.47 | 72.8% | 0.0% | 0.3% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.44 | 40.58 | 31.3% | 0.0% | 0.0% | 4.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 112 (breaks differ) | -160.36 | 1727.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 85 (breaks differ) | -125.56 | 1223.88 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 64 (breaks differ) | -228.05 | 996.50 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 105 (breaks differ) | -9.20 | 861.13 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 103 / 118 (breaks differ) | -3.00 | 858.47 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 56 (breaks differ) | -181.09 | 853.39 |
| wrap-1913 | caladea B | 16 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 62 (breaks differ) | -65.70 | 818.80 |
| wrap-1963 | dejavu  | 14 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 66 (breaks differ) | -70.53 | 789.34 |
| wrap-1812 | mono  | 16 | 20 | pre-wrap / anywhere / 1.2 | "Wisej applications render forms in the b..." | 52 / 95 (breaks differ) | -9.20 | 726.13 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 115 (breaks differ) | -2.91 | 659.84 |
| wrap-1694 | arial B | 20 | 20 | pre-wrap / break-word / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 59 / 72 (breaks differ) | -3.00 | 617.13 |
| wrap-1742 | sans I | 14 | 20 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 8 / 47 (breaks differ) | -149.20 | 598.39 |
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 14 (breaks differ) | -563.70 | 201.75 |
| wrap-1723 | sans  | 13.333 | 20 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 51 (breaks differ) | -55.39 | 513.58 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 30 (breaks differ) | -199.48 | 500.50 |
| cjk-2341 | cjk  | 24 | 50 | normal / normal / 1.2 | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 16 / 30 (breaks differ) | -24.00 | 484.44 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 38 (breaks differ) | -204.05 | 449.44 |
| wrap-1747 | sans B | 12 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 39 (breaks differ) | -136.03 | 424.53 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -413.36 | 131.98 |
| wrap-1985 | dejavu  | 11 | 20 | normal / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 8 / 40 (breaks differ) | -131.33 | 409.56 |
| wrap-1750 | serif  | 20 | 37.5 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 17 / 32 (breaks differ) | -22.11 | 398.44 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 7 (breaks differ) | -382.36 | 76.78 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 6 (breaks differ) | -359.91 | 77.30 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 24 (breaks differ) | -24.00 | 353.75 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -341.11 | 71.25 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -327.92 | 167.91 |
| longword-2237 | arial  | 16 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 12 (breaks differ) | -319.94 | 168.78 |
| wrap-1890 | carlito  | 11 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 31 (breaks differ) | -107.31 | 312.14 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -304.83 | 48.67 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 12 (breaks differ) | -303.89 | 135.28 |

## sdm-typographic vs chromium-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 33.78 | 0.98 | 1.84 | 0.47 | 100.0% | 49.1% | 59.2% | 3.1% |
| kern | 252 | 37.13 | 2.49 | 1.72 | 0.57 | 100.0% | 23.0% | 28.6% | 0.0% |
| multiline | 224 | 43.20 | 4.64 | 30.16 | 3.32 | 75.0% | 8.5% | 57.1% | 0.0% |
| wrap | 336 | 228.06 | 14.63 | 961.38 | 36.32 | 67.6% | 2.1% | 3.3% | 4.5% |
| spaces | 240 | 359.97 | 31.71 | 166.25 | 13.33 | 71.7% | 11.7% | 16.3% | 0.0% |
| longword | 84 | 553.70 | 77.20 | 185.19 | 29.43 | 44.0% | 0.0% | 1.2% | 0.0% |
| cjk | 48 | 3.64 | 0.44 | 41.75 | 4.10 | 100.0% | 33.3% | 75.0% | 0.0% |
| lineheight | 168 | 10.70 | 4.29 | 72.70 | 15.58 | 100.0% | 0.0% | 3.6% | 0.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 369.36 | 8.72 | 432.92 | 7.82 | 89.1% | 22.3% | 34.2% | 1.1% |
| sans | 368 | 408.36 | 9.37 | 620.91 | 9.67 | 89.1% | 24.2% | 42.4% | 0.8% |
| serif | 368 | 256.06 | 8.79 | 651.52 | 8.44 | 88.0% | 18.2% | 39.1% | 0.5% |
| mono | 368 | 553.70 | 14.59 | 586.19 | 10.53 | 86.7% | 52.4% | 66.8% | 3.3% |
| carlito | 320 | 298.89 | 4.47 | 216.77 | 4.83 | 89.1% | 24.4% | 22.2% | 3.8% |
| caladea | 320 | 291.88 | 5.69 | 522.41 | 7.24 | 90.9% | 30.6% | 30.3% | 5.6% |
| dejavu | 368 | 340.11 | 10.98 | 961.38 | 12.65 | 88.3% | 22.6% | 30.7% | 0.0% |
| cjk | 48 | 3.64 | 0.44 | 41.75 | 4.10 | 100.0% | 33.3% | 75.0% | 0.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 71 (breaks differ) | -157.36 | 961.38 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 54 (breaks differ) | -119.56 | 651.52 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 46 (breaks differ) | -173.09 | 620.91 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 46 (breaks differ) | -216.05 | 586.19 |
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 12 (breaks differ) | -553.70 | 163.50 |
| wrap-1913 | caladea B | 16 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 46 (breaks differ) | -59.70 | 522.41 |
| wrap-1963 | dejavu  | 14 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 48 (breaks differ) | -64.53 | 494.25 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 9 (breaks differ) | -408.36 | 111.59 |
| wrap-1742 | sans I | 14 | 20 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 8 / 33 (breaks differ) | -144.20 | 371.25 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -369.36 | 56.39 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 24 (breaks differ) | -192.48 | 360.00 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 6 (breaks differ) | -359.97 | 75.63 |
| wrap-1723 | sans  | 13.333 | 20 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 40 (breaks differ) | -52.41 | 343.27 |
| wrap-1747 | sans B | 12 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 33 (breaks differ) | -133.03 | 340.23 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -340.11 | 69.75 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -327.97 | 166.25 |
| longword-2237 | arial  | 16 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 10 (breaks differ) | -310.94 | 129.98 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 11 (breaks differ) | -298.89 | 119.13 |
| spaces-2201 | dejavu  | 13.333 | 40 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 10 (breaks differ) | -296.98 | 140.20 |
| spaces-2169 | mono  | 12 | 40 | pre / normal / normal | "a  b  c  d  e  f  g  h a  b  c  d  e  f ..." | 1 / 8 (breaks differ) | -296.06 | 94.75 |
| wrap-1985 | dejavu  | 11 | 20 | normal / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 8 / 31 (breaks differ) | -127.33 | 292.94 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 5 (breaks differ) | -291.88 | 31.67 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 31 (breaks differ) | -192.05 | 288.34 |
| wrap-1694 | arial B | 20 | 20 | pre-wrap / break-word / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 59 / 60 (breaks differ) | 0.00 | 276.19 |
| spaces-2203 | dejavu  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 10 (breaks differ) | -263.08 | 140.20 |
| longword-2273 | mono  | 12 | 30 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 12 (breaks differ) | -260.05 | 121.13 |
| longword-2261 | serif  | 16 | 30 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 13 (breaks differ) | -256.06 | 185.19 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -251.94 | 37.80 |
| longword-2264 | mono  | 16 | 80 | normal / normal / normal | "A Supercalifragilisticexpialidocious wor..." | 3 / 6 (breaks differ) | -246.45 | 54.75 |
| longword-2309 | dejavu  | 12 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 9 (breaks differ) | -246.14 | 83.72 |

## sdm-css-windows vs chromium-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 3.13 | 0.00 | 0.00 | 0.00 | 100.0% | 99.9% | 99.9% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| wrap | 336 | 0.02 | 0.01 | 0.00 | 0.00 | 99.7% | 99.7% | 100.0% | 100.0% |
| spaces | 240 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 99.6% | 100.0% |
| longword | 84 | 0.64 | 0.01 | 0.00 | 0.00 | 98.8% | 98.8% | 98.8% | 100.0% |
| cjk | 48 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| lineheight | 168 | 0.02 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 3.13 | 0.01 | 0.00 | 0.00 | 100.0% | 99.7% | 99.7% | 100.0% |
| sans | 368 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 99.7% | 100.0% |
| serif | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| mono | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| carlito | 320 | 0.64 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 99.7% | 100.0% |
| caladea | 320 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| dejavu | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 100.0% | 100.0% |
| cjk | 48 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | -0.64 | 0.00 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 101 (breaks differ) | -0.02 | 0.00 |
| single-67 | arial B | 16 | - | pre / normal / normal | "€ 9,99" | 1 / 1 | 3.13 | 0.00 |
| spaces-2063 | sans  | 13.333 | 40 | pre-wrap / normal / normal | " both   both " | 2 / 2 | -0.03 | 0.00 |

## sdm-css-linux vs chromium-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 3.13 | 0.00 | 0.00 | 0.00 | 100.0% | 99.9% | 99.9% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| wrap | 336 | 0.02 | 0.01 | 0.00 | 0.00 | 99.7% | 99.7% | 100.0% | 100.0% |
| spaces | 240 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| longword | 84 | 0.66 | 0.01 | 0.00 | 0.00 | 98.8% | 98.8% | 98.8% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| lineheight | 168 | 0.02 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 3.13 | 0.01 | 0.00 | 0.00 | 100.0% | 99.7% | 99.7% | 100.0% |
| sans | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| serif | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| mono | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| carlito | 320 | 0.66 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 99.7% | 100.0% |
| caladea | 320 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| dejavu | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 100.0% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | -0.66 | 0.00 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 101 (breaks differ) | -0.02 | 0.00 |
| single-67 | arial B | 16 | - | pre / normal / normal | "€ 9,99" | 1 / 1 | 3.13 | 0.00 |

## sdm-css-windows vs chromium-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 3.13 | 0.00 | 0.00 | 0.00 | 100.0% | 99.9% | 98.7% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 97.8% | 100.0% |
| wrap | 336 | 0.06 | 0.01 | 0.00 | 0.00 | 99.7% | 99.7% | 96.4% | 100.0% |
| spaces | 240 | 0.06 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 96.3% | 100.0% |
| longword | 84 | 0.64 | 0.01 | 0.00 | 0.00 | 97.6% | 97.6% | 95.2% | 100.0% |
| cjk | 48 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 93.8% | 100.0% |
| lineheight | 168 | 0.02 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 3.13 | 0.01 | 0.00 | 0.00 | 99.7% | 99.5% | 98.6% | 100.0% |
| sans | 368 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.9% | 100.0% |
| serif | 368 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.6% | 100.0% |
| mono | 368 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 97.3% | 100.0% |
| carlito | 320 | 0.64 | 0.01 | 0.00 | 0.00 | 99.7% | 99.7% | 98.4% | 100.0% |
| caladea | 320 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.1% | 100.0% |
| dejavu | 368 | 0.06 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 97.3% | 100.0% |
| cjk | 48 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 93.8% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | -0.64 | 0.00 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 101 (breaks differ) | -0.02 | 0.00 |
| longword-2235 | arial  | 13.333 | 80 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 7 / 7 (breaks differ) | 0.00 | 0.00 |
| single-67 | arial B | 16 | - | pre / normal / normal | "€ 9,99" | 1 / 1 | 3.13 | 0.00 |
| wrap-1952 | dejavu  | 13.333 | 400 | pre-wrap / normal / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 3 / 3 | 0.06 | 0.00 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 1 | 0.06 | 0.00 |
| cjk-2332 | cjk  | 13.333 | - | pre / normal / normal | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 1 / 1 | 0.06 | 0.00 |
| single-141 | arial BI | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.05 | 0.00 |
| single-561 | mono B | 13.333 | - | pre / normal / normal | "Sphinx of black quartz, judge my vow." | 1 / 1 | 0.05 | 0.00 |
| single-603 | mono I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.05 | 0.00 |
| single-645 | mono BI | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | 0.05 | 0.00 |
| single-1023 | dejavu  | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | 0.05 | 0.00 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 | 0.05 | 0.00 |
| wrap-1917 | caladea  | 13.333 | 400 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 2 / 2 | 0.05 | 0.00 |
| wrap-1924 | caladea  | 13.333 | 400 | pre-wrap / normal / normal | "Short words a b c d e f g h i j k l m n ..." | 1 / 1 | 0.05 | 0.00 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 1 | 0.05 | 0.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 3 | 0.05 | 0.00 |
| cjk-2348 | cjk  | 13.333 | - | pre / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 1 / 1 | 0.05 | 0.00 |
| single-15 | arial  | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.03 | 0.00 |
| single-267 | sans I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.03 | 0.00 |
| single-393 | serif B | 13.333 | - | pre / normal / normal | "office affluent flow fjord fifty" | 1 / 1 | 0.03 | 0.00 |
| single-435 | serif I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.03 | 0.00 |
| single-813 | carlito BI | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | 0.03 | 0.00 |
| single-855 | caladea  | 13.333 | - | pre / normal / normal | "Sphinx of black quartz, judge my vow." | 1 / 1 | 0.03 | 0.00 |
| single-939 | caladea I | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | 0.03 | 0.00 |
| single-981 | caladea BI | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.03 | 0.00 |
| single-1065 | dejavu B | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | 0.03 | 0.00 |
| multiline-1501 | serif  | 13.333 | - | pre / normal / normal | "Line with trailing spaces   \nnext" | 2 / 2 | 0.03 | 0.00 |
| multiline-1533 | mono B | 13.333 | - | pre / normal / 1.2 | "Line with trailing spaces   \nnext" | 2 / 2 | 0.03 | 0.00 |
| multiline-1537 | mono  | 13.333 | - | pre-wrap / normal / normal | "\nleading empty line" | 2 / 2 | 0.03 | 0.00 |

## sdm-css-linux vs chromium-linux-hinted

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 17.27 | 1.45 | 13.00 | 0.38 | 100.0% | 34.3% | 8.2% | 88.3% |
| kern | 252 | 5.59 | 0.67 | 1.00 | 0.10 | 100.0% | 50.4% | 6.3% | 90.5% |
| multiline | 224 | 11.27 | 1.99 | 14.00 | 0.27 | 100.0% | 29.0% | 3.6% | 95.5% |
| wrap | 336 | 53.19 | 3.29 | 160.00 | 3.40 | 68.2% | 14.9% | 5.4% | 84.2% |
| spaces | 240 | 33.31 | 2.26 | 13.00 | 0.39 | 98.3% | 16.3% | 4.2% | 80.0% |
| longword | 84 | 26.30 | 3.45 | 30.00 | 3.58 | 67.9% | 7.1% | 3.6% | 70.2% |
| cjk | 48 | 9.84 | 0.90 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |
| lineheight | 168 | 13.28 | 3.00 | 33.00 | 2.04 | 75.0% | 10.7% | 0.0% | 87.5% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 33.31 | 1.63 | 64.00 | 3.09 | 94.8% | 6.8% | 7.9% | 28.5% |
| sans | 368 | 24.98 | 1.88 | 20.00 | 0.14 | 95.9% | 33.2% | 6.5% | 99.2% |
| serif | 368 | 10.94 | 1.61 | 48.00 | 0.40 | 91.8% | 29.1% | 5.4% | 98.1% |
| mono | 368 | 26.30 | 2.86 | 80.00 | 0.61 | 95.1% | 32.9% | 16.3% | 97.0% |
| carlito | 320 | 53.19 | 1.88 | 48.00 | 1.01 | 89.1% | 35.3% | 2.2% | 95.6% |
| caladea | 320 | 16.14 | 1.80 | 39.00 | 0.43 | 92.5% | 30.6% | 1.3% | 98.1% |
| dejavu | 368 | 40.91 | 1.77 | 160.00 | 1.06 | 89.4% | 33.2% | 2.2% | 95.9% |
| cjk | 48 | 9.84 | 0.90 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 93 / 101 (breaks differ) | -0.11 | 160.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 25 / 30 (breaks differ) | -6.00 | 80.00 |
| wrap-1867 | carlito B | 14 | 400 | pre-wrap / anywhere / normal | "Wisej applications render forms in the b..." | 2 / 2 (breaks differ) | 53.19 | 0.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 35 / 38 (breaks differ) | -0.95 | 48.00 |
| wrap-1860 | carlito  | 20 | 123.4 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 11 / 9 (breaks differ) | 14.14 | -48.00 |
| wrap-1962 | dejavu  | 13.333 | 300 | normal / normal / normal | "Wisej applications render forms in the b..." | 3 / 3 (breaks differ) | -40.91 | 0.00 |
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 22 / 25 (breaks differ) | 0.02 | 39.00 |
| wrap-1678 | arial B | 14 | 37.5 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 34 / 36 (breaks differ) | 0.34 | 33.59 |
| spaces-2015 | arial  | 12 | 60 | pre-wrap / normal / normal | " both   both " | 1 / 2 (breaks differ) | -33.31 | 13.00 |
| wrap-1667 | arial B | 11 | 50 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 18 / 19 (breaks differ) | -0.52 | 33.00 |
| lineheight-2471 | carlito  | 22 | 150 | normal / normal / 1.5 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.69 | -33.00 |
| longword-2299 | caladea  | 13.333 | 30 | normal / anywhere / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 10 / 12 (breaks differ) | -2.17 | 30.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 43 / 44 (breaks differ) | 0.00 | -28.00 |
| lineheight-2459 | carlito  | 22 | 150 | normal / normal / normal | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.69 | -27.00 |
| lineheight-2467 | carlito  | 22 | 150 | normal / normal / 1.2 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.69 | -26.39 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | -24.98 | 0.00 |
| wrap-1851 | carlito  | 20 | 50 | normal / anywhere / 1.2 | "The quick brown fox jumps over the lazy ..." | 18 / 17 (breaks differ) | -0.50 | -24.00 |
| wrap-1884 | carlito  | 20 | 80 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 12 / 11 (breaks differ) | 2.98 | -24.00 |
| wrap-1821 | mono  | 20 | 300 | pre-wrap / anywhere / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 7 / 8 (breaks differ) | -23.95 | 23.00 |
| wrap-1853 | carlito  | 14 | 150 | normal / normal / 1.2 | "Lorem ipsum dolor sit amet, consectetur ..." | 6 / 6 (breaks differ) | -23.67 | 0.00 |
| lineheight-2463 | carlito  | 22 | 150 | normal / normal / 1 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.69 | -22.00 |
| wrap-1659 | arial  | 14 | 400 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | 21.73 | 0.00 |
| wrap-1846 | carlito  | 11 | 200 | normal / break-word / 1.2 | "The quick brown fox jumps over the lazy ..." | 3 / 2 (breaks differ) | 20.19 | -13.19 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 13 / 12 (breaks differ) | 1.77 | 20.00 |
| wrap-1689 | arial  | 16 | 200 | pre-wrap / break-word / 20px | "Short words a b c d e f g h i j k l m n ..." | 2 / 3 (breaks differ) | -4.23 | 20.00 |
| wrap-1728 | sans B | 20 | 180 | pre-wrap / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 9 / 10 (breaks differ) | -6.58 | 20.00 |
| wrap-1762 | serif  | 12 | 300 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 2 / 3 (breaks differ) | -7.41 | 20.00 |
| wrap-1869 | carlito  | 14 | 400 | normal / break-word / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 2 / 3 (breaks differ) | -12.84 | 20.00 |
| wrap-1947 | dejavu I | 16 | 180 | normal / anywhere / 20px | "The quick brown fox jumps over the lazy ..." | 4 / 5 (breaks differ) | -6.53 | 20.00 |
| lineheight-2448 | mono  | 9 | 150 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 3 / 4 (breaks differ) | -9.58 | 20.00 |

## sdm-gdi vs chromium-linux-hinted

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 55.77 | 10.13 | 18.69 | 2.31 | 100.0% | 0.0% | 0.0% | 1.0% |
| kern | 252 | 54.69 | 10.20 | 4.06 | 2.03 | 100.0% | 0.0% | 0.0% | 0.0% |
| multiline | 224 | 27.50 | 7.62 | 31.75 | 4.19 | 75.0% | 0.0% | 0.0% | 0.0% |
| wrap | 336 | 240.00 | 19.96 | 1727.00 | 70.72 | 16.7% | 1.2% | 8.3% | 0.0% |
| spaces | 240 | 360.00 | 37.70 | 172.91 | 17.87 | 62.9% | 0.4% | 4.6% | 0.0% |
| longword | 84 | 590.00 | 83.44 | 260.78 | 52.64 | 1.2% | 0.0% | 2.4% | 0.0% |
| cjk | 48 | 29.59 | 16.03 | 484.44 | 40.58 | 31.3% | 0.0% | 6.3% | 4.2% |
| lineheight | 168 | 21.00 | 12.21 | 94.47 | 18.93 | 21.4% | 0.0% | 3.6% | 0.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 378.00 | 16.41 | 858.47 | 15.84 | 74.7% | 0.0% | 0.8% | 0.0% |
| sans | 368 | 409.00 | 16.62 | 853.39 | 16.26 | 73.9% | 0.0% | 1.1% | 0.0% |
| serif | 368 | 259.00 | 15.68 | 1223.88 | 14.61 | 74.5% | 0.5% | 1.1% | 3.3% |
| mono | 368 | 590.00 | 22.19 | 996.50 | 20.98 | 72.0% | 0.3% | 3.5% | 0.0% |
| carlito | 320 | 308.00 | 12.23 | 312.14 | 8.76 | 74.4% | 0.0% | 2.2% | 0.0% |
| caladea | 320 | 291.00 | 13.40 | 818.80 | 12.35 | 75.6% | 0.6% | 4.1% | 0.0% |
| dejavu | 368 | 343.00 | 18.24 | 1727.00 | 22.17 | 74.5% | 0.0% | 0.8% | 0.0% |
| cjk | 48 | 29.59 | 16.03 | 484.44 | 40.58 | 31.3% | 0.0% | 6.3% | 4.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 112 (breaks differ) | -158.00 | 1727.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 85 (breaks differ) | -122.00 | 1223.88 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 64 (breaks differ) | -228.00 | 996.50 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 105 (breaks differ) | -10.00 | 861.13 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 103 / 118 (breaks differ) | -3.00 | 858.47 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 56 (breaks differ) | -181.00 | 853.39 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 93 / 115 (breaks differ) | -3.00 | 819.84 |
| wrap-1913 | caladea B | 16 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 62 (breaks differ) | -65.00 | 818.80 |
| wrap-1963 | dejavu  | 14 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 66 (breaks differ) | -72.00 | 789.34 |
| wrap-1812 | mono  | 16 | 20 | pre-wrap / anywhere / 1.2 | "Wisej applications render forms in the b..." | 52 / 95 (breaks differ) | -10.00 | 726.13 |
| wrap-1694 | arial B | 20 | 20 | pre-wrap / break-word / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 59 / 72 (breaks differ) | -3.00 | 617.13 |
| wrap-1742 | sans I | 14 | 20 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 8 / 47 (breaks differ) | -153.00 | 598.39 |
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 14 (breaks differ) | -590.00 | 201.75 |
| wrap-1723 | sans  | 13.333 | 20 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 51 (breaks differ) | -54.00 | 513.58 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 30 (breaks differ) | -199.00 | 500.50 |
| cjk-2341 | cjk  | 24 | 50 | normal / normal / 1.2 | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 16 / 30 (breaks differ) | -24.00 | 484.44 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 38 (breaks differ) | -204.00 | 449.44 |
| wrap-1747 | sans B | 12 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 39 (breaks differ) | -135.00 | 424.53 |
| wrap-1985 | dejavu  | 11 | 20 | normal / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 8 / 40 (breaks differ) | -135.00 | 409.56 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -409.00 | 131.98 |
| wrap-1750 | serif  | 20 | 37.5 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 17 / 32 (breaks differ) | -22.00 | 398.44 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 7 (breaks differ) | -378.00 | 73.78 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 6 (breaks differ) | -360.00 | 77.30 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 24 (breaks differ) | -24.00 | 353.75 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -343.00 | 71.25 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -328.00 | 167.91 |
| longword-2237 | arial  | 16 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 12 (breaks differ) | -324.00 | 165.78 |
| wrap-1678 | arial B | 14 | 37.5 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 34 / 45 (breaks differ) | -5.00 | 319.06 |
| wrap-1890 | carlito  | 11 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 31 (breaks differ) | -109.00 | 312.14 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 12 (breaks differ) | -308.00 | 135.28 |

## chromium-linux vs chromium-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.8% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 97.3% | 100.0% |
| wrap | 336 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 93.8% | 100.0% |
| spaces | 240 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 95.4% | 100.0% |
| longword | 84 | 0.05 | 0.00 | 0.00 | 0.00 | 98.8% | 98.8% | 94.0% | 100.0% |
| cjk | 48 | 0.06 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 87.5% | 100.0% |
| lineheight | 168 | 0.03 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 92.9% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 0.05 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 98.4% | 100.0% |
| sans | 368 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.1% | 100.0% |
| serif | 368 | 0.03 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.1% | 100.0% |
| mono | 368 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 95.4% | 100.0% |
| carlito | 320 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 98.1% | 100.0% |
| caladea | 320 | 0.05 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 95.6% | 100.0% |
| dejavu | 368 | 0.06 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 96.7% | 100.0% |
| cjk | 48 | 0.06 | 0.01 | 0.00 | 0.00 | 100.0% | 100.0% | 87.5% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2235 | arial  | 13.333 | 80 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 7 / 7 (breaks differ) | 0.00 | 0.00 |
| wrap-1952 | dejavu  | 13.333 | 400 | pre-wrap / normal / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 3 / 3 | -0.06 | 0.00 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 1 | -0.06 | 0.00 |
| cjk-2332 | cjk  | 13.333 | - | pre / normal / normal | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 1 / 1 | -0.06 | 0.00 |
| single-141 | arial BI | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.05 | 0.00 |
| single-561 | mono B | 13.333 | - | pre / normal / normal | "Sphinx of black quartz, judge my vow." | 1 / 1 | -0.05 | 0.00 |
| single-603 | mono I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.05 | 0.00 |
| single-645 | mono BI | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | -0.05 | 0.00 |
| single-1023 | dejavu  | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | -0.05 | 0.00 |
| wrap-1688 | arial I | 13.333 | 300 | pre-wrap / anywhere / 1.2 | "Short words a b c d e f g h i j k l m n ..." | 2 / 2 | -0.05 | 0.00 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 | -0.05 | 0.00 |
| wrap-1875 | carlito  | 13.333 | 300 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 3 / 3 | -0.05 | 0.00 |
| wrap-1917 | caladea  | 13.333 | 400 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 2 / 2 | -0.05 | 0.00 |
| wrap-1924 | caladea  | 13.333 | 400 | pre-wrap / normal / normal | "Short words a b c d e f g h i j k l m n ..." | 1 / 1 | -0.05 | 0.00 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 1 | -0.05 | 0.00 |
| spaces-2201 | dejavu  | 13.333 | 40 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 1 | -0.05 | 0.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 3 | -0.05 | 0.00 |
| cjk-2348 | cjk  | 13.333 | - | pre / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 1 / 1 | -0.05 | 0.00 |
| single-15 | arial  | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.03 | 0.00 |
| single-267 | sans I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.03 | 0.00 |
| single-393 | serif B | 13.333 | - | pre / normal / normal | "office affluent flow fjord fifty" | 1 / 1 | -0.03 | 0.00 |
| single-435 | serif I | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.03 | 0.00 |
| single-813 | carlito BI | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | -0.03 | 0.00 |
| single-855 | caladea  | 13.333 | - | pre / normal / normal | "Sphinx of black quartz, judge my vow." | 1 / 1 | -0.03 | 0.00 |
| single-939 | caladea I | 13.333 | - | pre / normal / normal | "The quick brown fox jumps over the lazy ..." | 1 / 1 | -0.03 | 0.00 |
| single-981 | caladea BI | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.03 | 0.00 |
| single-1065 | dejavu B | 13.333 | - | pre / normal / normal | "AVA WAVE To Ty Yo LT Wa P. T, F. VA" | 1 / 1 | -0.03 | 0.00 |
| multiline-1453 | arial B | 13.333 | - | pre / normal / 1.2 | "Name:\tValue" | 1 / 1 | -0.03 | 0.00 |
| multiline-1501 | serif  | 13.333 | - | pre / normal / normal | "Line with trailing spaces   \nnext" | 2 / 2 | -0.03 | 0.00 |
| multiline-1533 | mono B | 13.333 | - | pre / normal / 1.2 | "Line with trailing spaces   \nnext" | 2 / 2 | -0.03 | 0.00 |

## chromium-linux-hinted vs chromium-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 17.27 | 1.45 | 13.00 | 0.38 | 100.0% | 34.3% | 8.2% | 88.3% |
| kern | 252 | 5.59 | 0.67 | 1.00 | 0.10 | 100.0% | 50.4% | 6.3% | 90.5% |
| multiline | 224 | 11.27 | 1.99 | 14.00 | 0.27 | 100.0% | 29.0% | 3.6% | 95.5% |
| wrap | 336 | 53.19 | 3.29 | 160.00 | 3.40 | 68.2% | 14.9% | 5.4% | 84.2% |
| spaces | 240 | 33.30 | 2.26 | 13.00 | 0.39 | 98.3% | 16.3% | 4.6% | 80.0% |
| longword | 84 | 26.30 | 3.43 | 30.00 | 3.58 | 67.9% | 7.1% | 3.6% | 70.2% |
| cjk | 48 | 9.84 | 0.90 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |
| lineheight | 168 | 13.28 | 2.99 | 33.00 | 2.04 | 75.0% | 10.7% | 0.0% | 87.5% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 33.30 | 1.62 | 64.00 | 3.09 | 94.8% | 6.8% | 7.9% | 28.5% |
| sans | 368 | 24.98 | 1.87 | 20.00 | 0.14 | 95.9% | 33.2% | 6.3% | 99.2% |
| serif | 368 | 10.94 | 1.60 | 48.00 | 0.40 | 91.8% | 29.1% | 5.4% | 98.1% |
| mono | 368 | 26.30 | 2.86 | 80.00 | 0.61 | 95.1% | 32.9% | 16.8% | 97.0% |
| carlito | 320 | 53.19 | 1.88 | 48.00 | 1.01 | 89.1% | 35.3% | 2.2% | 95.6% |
| caladea | 320 | 16.13 | 1.80 | 39.00 | 0.43 | 92.5% | 30.6% | 1.3% | 98.1% |
| dejavu | 368 | 40.89 | 1.77 | 160.00 | 1.06 | 89.4% | 33.2% | 2.2% | 95.9% |
| cjk | 48 | 9.84 | 0.90 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 93 (breaks differ) | 0.09 | -160.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 30 / 25 (breaks differ) | 5.98 | -80.00 |
| wrap-1867 | carlito B | 14 | 400 | pre-wrap / anywhere / normal | "Wisej applications render forms in the b..." | 2 / 2 (breaks differ) | -53.19 | 0.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 38 / 35 (breaks differ) | 0.94 | -48.00 |
| wrap-1860 | carlito  | 20 | 123.4 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 9 / 11 (breaks differ) | -14.16 | 48.00 |
| wrap-1962 | dejavu  | 13.333 | 300 | normal / normal / normal | "Wisej applications render forms in the b..." | 3 / 3 (breaks differ) | 40.89 | 0.00 |
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 25 / 22 (breaks differ) | -0.02 | -39.00 |
| wrap-1678 | arial B | 14 | 37.5 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 36 / 34 (breaks differ) | -0.34 | -33.59 |
| spaces-2015 | arial  | 12 | 60 | pre-wrap / normal / normal | " both   both " | 2 / 1 (breaks differ) | 33.30 | -13.00 |
| wrap-1667 | arial B | 11 | 50 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 19 / 18 (breaks differ) | 0.50 | -33.00 |
| lineheight-2471 | carlito  | 22 | 150 | normal / normal / 1.5 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.67 | 33.00 |
| longword-2299 | caladea  | 13.333 | 30 | normal / anywhere / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 12 / 10 (breaks differ) | 2.16 | -30.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 44 / 43 (breaks differ) | 0.00 | 28.00 |
| lineheight-2459 | carlito  | 22 | 150 | normal / normal / normal | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.67 | 27.00 |
| lineheight-2467 | carlito  | 22 | 150 | normal / normal / 1.2 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.67 | 26.39 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | 24.98 | 0.00 |
| wrap-1851 | carlito  | 20 | 50 | normal / anywhere / 1.2 | "The quick brown fox jumps over the lazy ..." | 17 / 18 (breaks differ) | 0.48 | 24.00 |
| wrap-1884 | carlito  | 20 | 80 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 11 / 12 (breaks differ) | -3.00 | 24.00 |
| wrap-1821 | mono  | 20 | 300 | pre-wrap / anywhere / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 8 / 7 (breaks differ) | 23.95 | -23.00 |
| wrap-1853 | carlito  | 14 | 150 | normal / normal / 1.2 | "Lorem ipsum dolor sit amet, consectetur ..." | 6 / 6 (breaks differ) | 23.66 | 0.00 |
| lineheight-2463 | carlito  | 22 | 150 | normal / normal / 1 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.67 | 22.00 |
| wrap-1659 | arial  | 14 | 400 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | -21.73 | 0.00 |
| wrap-1846 | carlito  | 11 | 200 | normal / break-word / 1.2 | "The quick brown fox jumps over the lazy ..." | 2 / 3 (breaks differ) | -20.20 | 13.19 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 12 / 13 (breaks differ) | -1.78 | -20.00 |
| wrap-1689 | arial  | 16 | 200 | pre-wrap / break-word / 20px | "Short words a b c d e f g h i j k l m n ..." | 3 / 2 (breaks differ) | 4.23 | -20.00 |
| wrap-1728 | sans B | 20 | 180 | pre-wrap / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 10 / 9 (breaks differ) | 6.56 | -20.00 |
| wrap-1762 | serif  | 12 | 300 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 3 / 2 (breaks differ) | 7.39 | -20.00 |
| wrap-1869 | carlito  | 14 | 400 | normal / break-word / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 3 / 2 (breaks differ) | 12.83 | -20.00 |
| wrap-1947 | dejavu I | 16 | 180 | normal / anywhere / 20px | "The quick brown fox jumps over the lazy ..." | 5 / 4 (breaks differ) | 6.52 | -20.00 |
| lineheight-2448 | mono  | 9 | 150 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 4 / 3 (breaks differ) | 9.56 | -20.00 |

## firefox-windows vs chromium-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 43.03 | 1.48 | 1.00 | 0.20 | 100.0% | 59.6% | 55.7% | 80.1% |
| kern | 252 | 0.08 | 0.01 | 1.00 | 0.24 | 100.0% | 76.2% | 91.3% | 76.2% |
| multiline | 224 | 13.95 | 0.54 | 4.00 | 0.24 | 100.0% | 81.3% | 55.8% | 77.2% |
| wrap | 336 | 108.06 | 6.18 | 60.00 | 5.54 | 68.5% | 56.0% | 36.0% | 58.6% |
| spaces | 240 | 33.30 | 0.27 | 18.00 | 0.49 | 99.2% | 72.9% | 60.0% | 72.9% |
| longword | 84 | 518.50 | 29.10 | 144.00 | 11.14 | 71.4% | 61.9% | 29.8% | 69.0% |
| cjk | 48 | 0.09 | 0.01 | 0.13 | 0.01 | 100.0% | 100.0% | 87.5% | 79.2% |
| lineheight | 168 | 0.45 | 0.04 | 4.00 | 0.11 | 100.0% | 97.0% | 57.1% | 79.2% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 366.39 | 1.86 | 60.00 | 1.87 | 94.6% | 59.8% | 59.2% | 56.0% |
| sans | 368 | 379.75 | 1.80 | 108.00 | 2.00 | 95.7% | 42.9% | 63.6% | 39.9% |
| serif | 368 | 250.61 | 2.28 | 45.00 | 1.05 | 94.0% | 59.8% | 65.5% | 65.5% |
| mono | 368 | 518.50 | 3.02 | 144.00 | 1.38 | 94.8% | 94.6% | 66.6% | 91.8% |
| carlito | 320 | 279.44 | 2.23 | 98.00 | 0.69 | 95.6% | 82.5% | 56.3% | 93.4% |
| caladea | 320 | 285.94 | 3.82 | 72.00 | 1.10 | 92.8% | 60.0% | 31.3% | 92.5% |
| dejavu | 368 | 330.97 | 3.33 | 70.00 | 1.05 | 95.1% | 68.2% | 48.4% | 93.2% |
| cjk | 48 | 0.09 | 0.01 | 0.13 | 0.01 | 100.0% | 100.0% | 87.5% | 79.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 11 (breaks differ) | -518.50 | 144.00 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 9 (breaks differ) | -379.75 | 108.00 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -366.39 | 54.00 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -330.97 | 70.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 5 (breaks differ) | -285.94 | 30.00 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -279.44 | 98.00 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -250.61 | 45.00 |
| wrap-1837 | mono  | 20 | 80 | pre-wrap / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -108.06 | 48.00 |
| wrap-1839 | mono  | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -108.06 | 20.00 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -96.05 | 46.00 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -96.05 | 48.00 |
| wrap-1791 | serif I | 16 | 400 | normal / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 2 / 2 (breaks differ) | 90.75 | 0.00 |
| wrap-1969 | dejavu  | 20 | 100 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 15 / 17 (breaks differ) | -82.42 | 48.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -78.95 | 46.00 |
| wrap-1693 | arial B | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -78.20 | 20.00 |
| wrap-1840 | mono  | 14 | 100 | pre-wrap / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -75.64 | 32.00 |
| longword-2296 | caladea  | 16 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 22 / 26 (breaks differ) | 0.00 | 72.00 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 10 (breaks differ) | -69.64 | 48.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 12 / 14 (breaks differ) | -61.78 | 38.00 |
| wrap-1793 | serif B | 20 | 180 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 5 / 5 (breaks differ) | -60.30 | 0.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 44 / 45 (breaks differ) | -0.75 | 60.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 25 / 29 (breaks differ) | 0.00 | 60.00 |
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -59.42 | 38.00 |
| wrap-1730 | sans B | 14 | 80 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 16 (breaks differ) | -55.27 | 48.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -53.05 | 36.00 |
| wrap-1824 | mono  | 11 | 37.5 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -52.83 | 40.00 |
| longword-2248 | sans  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 17 / 19 (breaks differ) | 0.00 | 49.00 |
| wrap-1938 | caladea  | 13.333 | 64 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -46.38 | 40.00 |
| wrap-1744 | sans  | 16 | 100 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -45.11 | 20.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 21 / 24 (breaks differ) | -0.31 | 45.00 |

## firefox-linux vs chromium-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 43.02 | 1.06 | 2.00 | 0.78 | 100.0% | 27.2% | 55.2% | 37.2% |
| kern | 252 | 0.08 | 0.01 | 2.00 | 0.67 | 100.0% | 42.9% | 91.3% | 42.9% |
| multiline | 224 | 9.52 | 0.35 | 8.00 | 1.00 | 100.0% | 55.8% | 54.0% | 49.1% |
| wrap | 336 | 108.06 | 6.14 | 67.00 | 7.88 | 69.9% | 40.2% | 35.1% | 41.4% |
| spaces | 240 | 33.30 | 0.28 | 22.00 | 1.30 | 99.2% | 26.7% | 55.0% | 26.7% |
| longword | 84 | 518.50 | 29.10 | 155.00 | 16.01 | 71.4% | 29.8% | 31.0% | 34.5% |
| cjk | 48 | 0.16 | 0.01 | 26.00 | 2.60 | 100.0% | 50.0% | 81.3% | 29.2% |
| lineheight | 168 | 0.45 | 0.04 | 16.00 | 0.74 | 100.0% | 87.5% | 42.9% | 69.6% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 366.39 | 1.87 | 66.00 | 2.62 | 94.6% | 43.5% | 56.3% | 40.2% |
| sans | 368 | 379.75 | 1.80 | 117.00 | 2.10 | 95.7% | 42.9% | 60.1% | 41.3% |
| serif | 368 | 250.61 | 2.06 | 57.00 | 2.06 | 94.0% | 17.9% | 65.2% | 17.9% |
| mono | 368 | 518.50 | 3.03 | 155.00 | 2.86 | 94.8% | 40.8% | 62.0% | 37.8% |
| carlito | 320 | 279.44 | 1.92 | 118.00 | 2.65 | 95.6% | 29.7% | 56.9% | 29.4% |
| caladea | 320 | 285.94 | 3.18 | 72.00 | 0.97 | 93.8% | 57.5% | 29.7% | 85.0% |
| dejavu | 368 | 330.97 | 2.85 | 93.00 | 2.80 | 95.7% | 30.2% | 47.6% | 36.4% |
| cjk | 48 | 0.16 | 0.01 | 26.00 | 2.60 | 100.0% | 50.0% | 81.3% | 29.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 11 (breaks differ) | -518.50 | 155.00 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 9 (breaks differ) | -379.75 | 117.00 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -366.39 | 60.00 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -330.97 | 78.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 5 (breaks differ) | -285.94 | 30.00 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -279.44 | 118.00 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -250.61 | 39.00 |
| wrap-1837 | mono  | 20 | 80 | pre-wrap / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -108.06 | 48.00 |
| wrap-1839 | mono  | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -108.06 | 20.00 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -96.05 | 46.00 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -96.05 | 48.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 21 / 24 (breaks differ) | -0.31 | 93.00 |
| wrap-1791 | serif I | 16 | 400 | normal / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 2 / 2 (breaks differ) | 90.75 | 0.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 25 / 29 (breaks differ) | 0.00 | 89.00 |
| wrap-1969 | dejavu  | 20 | 100 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 15 / 17 (breaks differ) | -82.42 | 48.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -78.95 | 67.00 |
| wrap-1693 | arial B | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -78.20 | 20.00 |
| wrap-1840 | mono  | 14 | 100 | pre-wrap / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -75.64 | 41.00 |
| longword-2296 | caladea  | 16 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 22 / 26 (breaks differ) | 0.00 | 72.00 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 10 (breaks differ) | -69.64 | 48.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 12 / 14 (breaks differ) | -61.78 | 66.00 |
| longword-2308 | dejavu  | 12 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 18 / 21 (breaks differ) | 0.45 | 63.00 |
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -61.69 | 38.00 |
| wrap-1793 | serif B | 20 | 180 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 5 / 5 (breaks differ) | -60.30 | 0.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 44 / 45 (breaks differ) | -0.73 | 60.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -53.05 | 57.00 |
| wrap-1730 | sans B | 14 | 80 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 16 (breaks differ) | -55.27 | 32.00 |
| wrap-1824 | mono  | 11 | 37.5 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -52.83 | 40.00 |
| wrap-1772 | serif  | 14 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -43.53 | 52.00 |
| longword-2248 | sans  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 17 / 19 (breaks differ) | 0.00 | 49.00 |

## firefox-linux-hinted vs chromium-linux-hinted

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 43.00 | 0.77 | 13.00 | 1.09 | 100.0% | 29.2% | 83.9% | 35.2% |
| kern | 252 | 3.00 | 0.06 | 2.00 | 0.67 | 100.0% | 41.3% | 94.4% | 42.9% |
| multiline | 224 | 18.00 | 0.28 | 18.00 | 1.17 | 100.0% | 57.1% | 92.4% | 49.1% |
| wrap | 336 | 108.00 | 5.51 | 86.00 | 7.27 | 75.3% | 44.9% | 76.8% | 43.8% |
| spaces | 240 | 26.00 | 0.21 | 19.00 | 1.19 | 99.6% | 27.9% | 99.2% | 28.3% |
| longword | 84 | 540.00 | 28.80 | 155.00 | 15.33 | 75.0% | 41.7% | 84.5% | 44.0% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.60 | 100.0% | 50.0% | 100.0% | 29.2% |
| lineheight | 168 | 0.00 | 0.00 | 16.00 | 0.67 | 100.0% | 88.7% | 100.0% | 71.4% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 363.00 | 1.99 | 86.00 | 3.20 | 95.9% | 38.6% | 79.6% | 39.4% |
| sans | 368 | 376.00 | 1.80 | 117.00 | 2.04 | 97.0% | 44.3% | 97.3% | 41.6% |
| serif | 368 | 241.00 | 1.73 | 57.00 | 2.06 | 95.4% | 19.0% | 88.6% | 17.7% |
| mono | 368 | 540.00 | 2.99 | 155.00 | 2.81 | 95.9% | 41.6% | 97.8% | 37.8% |
| carlito | 320 | 282.00 | 1.60 | 118.00 | 2.59 | 95.6% | 30.6% | 90.3% | 29.4% |
| caladea | 320 | 272.00 | 2.33 | 72.00 | 0.96 | 94.4% | 69.4% | 74.1% | 85.0% |
| dejavu | 368 | 333.00 | 2.49 | 91.00 | 2.68 | 95.9% | 35.1% | 82.6% | 37.0% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.60 | 100.0% | 50.0% | 100.0% | 29.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 11 (breaks differ) | -540.00 | 155.00 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 9 (breaks differ) | -376.00 | 117.00 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -363.00 | 57.00 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 8 (breaks differ) | -333.00 | 78.00 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 10 (breaks differ) | -282.00 | 118.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 5 (breaks differ) | -272.00 | 30.00 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 3 / 6 (breaks differ) | -241.00 | 39.00 |
| wrap-1837 | mono  | 20 | 80 | pre-wrap / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -108.00 | 48.00 |
| wrap-1839 | mono  | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -108.00 | 20.00 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -96.00 | 46.00 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -96.00 | 48.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 20 / 23 (breaks differ) | 0.00 | 91.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 25 / 29 (breaks differ) | 0.00 | 89.00 |
| wrap-1791 | serif I | 16 | 400 | normal / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 2 / 2 (breaks differ) | 87.00 | 0.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 13 / 14 (breaks differ) | -63.00 | 86.00 |
| wrap-1969 | dejavu  | 20 | 100 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 15 / 17 (breaks differ) | -82.00 | 48.00 |
| wrap-1693 | arial B | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 6 / 7 (breaks differ) | -80.00 | 20.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -79.00 | 67.00 |
| wrap-1840 | mono  | 14 | 100 | pre-wrap / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 7 / 9 (breaks differ) | -72.00 | 41.00 |
| longword-2296 | caladea  | 16 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 21 / 25 (breaks differ) | 0.00 | 72.00 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 8 / 10 (breaks differ) | -69.00 | 48.00 |
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -64.00 | 38.00 |
| wrap-1793 | serif B | 20 | 180 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 5 / 5 (breaks differ) | -62.00 | 0.00 |
| longword-2308 | dejavu  | 12 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 17 / 20 (breaks differ) | 0.00 | 62.00 |
| wrap-1730 | sans B | 14 | 80 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 16 (breaks differ) | -57.00 | 32.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 19 / 21 (breaks differ) | -52.00 | 57.00 |
| wrap-1824 | mono  | 11 | 37.5 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -56.00 | 40.00 |
| wrap-1772 | serif  | 14 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -42.00 | 52.00 |
| longword-2248 | sans  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 17 / 19 (breaks differ) | 0.00 | 49.00 |
| wrap-1918 | caladea B | 13.333 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 18 / 20 (breaks differ) | -46.00 | 30.00 |

## sdm-css-firefox-windows vs firefox-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 3.13 | 0.00 | 0.00 | 0.00 | 100.0% | 99.9% | 99.9% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| wrap | 336 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| spaces | 240 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| longword | 84 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| lineheight | 168 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 3.13 | 0.01 | 0.00 | 0.00 | 100.0% | 99.7% | 99.7% | 100.0% |
| sans | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| serif | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| mono | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| carlito | 320 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| caladea | 320 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| dejavu | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| single-67 | arial B | 16 | - | pre / normal / normal | "€ 9,99" | 1 / 1 | 3.13 | 0.00 |

## sdm-css-firefox-linux vs firefox-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| kern | 252 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| multiline | 224 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| wrap | 336 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| spaces | 240 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| longword | 84 | 1.00 | 0.01 | 0.00 | 0.00 | 98.8% | 98.8% | 98.8% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| lineheight | 168 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| sans | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| serif | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| mono | 368 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| carlito | 320 | 1.00 | 0.00 | 0.00 | 0.00 | 99.7% | 99.7% | 99.7% | 100.0% |
| caladea | 320 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| dejavu | 368 | 0.02 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |
| cjk | 48 | 0.00 | 0.00 | 0.00 | 0.00 | 100.0% | 100.0% | 100.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | -1.00 | 0.00 |

## sdm-css-firefox-windows vs firefox-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 8.67 | 0.43 | 2.00 | 0.74 | 100.0% | 35.5% | 78.5% | 42.9% |
| kern | 252 | 0.00 | 0.00 | 2.00 | 0.90 | 100.0% | 33.3% | 100.0% | 33.3% |
| multiline | 224 | 5.66 | 0.19 | 8.00 | 0.76 | 100.0% | 66.5% | 86.6% | 71.9% |
| wrap | 336 | 7.53 | 0.38 | 58.00 | 3.64 | 97.0% | 63.4% | 85.7% | 69.9% |
| spaces | 240 | 0.00 | 0.00 | 8.00 | 1.21 | 100.0% | 24.6% | 100.0% | 24.6% |
| longword | 84 | 1.00 | 0.01 | 48.00 | 6.06 | 98.8% | 33.3% | 94.0% | 34.5% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.58 | 100.0% | 50.0% | 100.0% | 50.0% |
| lineheight | 168 | 0.05 | 0.00 | 16.00 | 0.63 | 100.0% | 90.5% | 92.9% | 90.5% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 0.19 | 0.00 | 38.00 | 1.45 | 100.0% | 45.4% | 97.3% | 45.4% |
| sans | 368 | 0.31 | 0.00 | 21.00 | 1.08 | 100.0% | 50.8% | 97.8% | 50.8% |
| serif | 368 | 7.28 | 0.29 | 38.00 | 1.34 | 99.5% | 35.9% | 86.4% | 40.8% |
| mono | 368 | 0.00 | 0.00 | 58.00 | 1.54 | 100.0% | 44.3% | 100.0% | 44.3% |
| carlito | 320 | 8.67 | 0.31 | 34.00 | 1.96 | 99.7% | 33.1% | 83.4% | 35.3% |
| caladea | 320 | 8.55 | 0.79 | 26.00 | 0.34 | 98.1% | 69.7% | 60.3% | 90.6% |
| dejavu | 368 | 7.53 | 0.59 | 48.00 | 1.85 | 99.5% | 33.7% | 72.8% | 41.8% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.58 | 100.0% | 50.0% | 100.0% | 50.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 26 / 28 (breaks differ) | 0.05 | 26.00 |
| wrap-1973 | dejavu B | 16 | 50 | normal / break-word / 1.2 | "Short words a b c d e f g h i j k l m n ..." | 10 / 11 (breaks differ) | -0.20 | 19.20 |
| wrap-1916 | caladea B | 14 | 180 | normal / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 5 / 6 (breaks differ) | -3.64 | 16.80 |
| wrap-1928 | caladea B | 14 | 64 | normal / normal / 1.2 | "Short words a b c d e f g h i j k l m n ..." | 6 / 7 (breaks differ) | -5.02 | 16.80 |
| wrap-1912 | caladea B | 12 | 100 | pre-wrap / break-word / 1.2 | "Wisej applications render forms in the b..." | 6 / 7 (breaks differ) | -3.02 | 14.39 |
| wrap-1757 | serif BI | 13.333 | 100 | normal / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 9 / 9 (breaks differ) | -7.28 | 9.00 |
| wrap-1768 | serif BI | 12 | 80 | normal / normal / normal | "Wisej applications render forms in the b..." | 9 / 9 (breaks differ) | 1.42 | 9.00 |
| wrap-1892 | caladea B | 14 | 123.4 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 5 / 5 (breaks differ) | -3.41 | 0.00 |
| wrap-1950 | dejavu B | 11 | 200 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 4 / 4 (breaks differ) | -2.97 | 0.00 |
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | -1.00 | 0.00 |
| wrap-1904 | caladea B | 12 | 100 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 8 / 8 (breaks differ) | -0.13 | 0.00 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 58 | 0.00 | -58.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 24 / 24 | 0.00 | -48.00 |
| wrap-1667 | arial B | 11 | 50 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 19 / 19 | 0.00 | -38.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 38 / 38 | 0.00 | -38.00 |
| wrap-1956 | dejavu  | 13.333 | 37.5 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 18 | 0.00 | -36.00 |
| wrap-1845 | carlito I | 20 | 50 | normal / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 17 / 17 | 0.00 | -34.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 31 / 31 | 0.00 | -31.00 |
| longword-2305 | dejavu  | 13.333 | 30 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 15 / 15 | 0.00 | -30.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 29 / 29 | 0.00 | -29.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 14 | 0.00 | -28.00 |
| wrap-1749 | serif I | 13.333 | 20 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 28 / 28 | 0.00 | 28.00 |
| wrap-1687 | arial I | 16 | 20 | normal / break-word / normal | "Short words a b c d e f g h i j k l m n ..." | 26 / 26 | 0.00 | -26.00 |
| wrap-1857 | carlito B | 12 | 64 | normal / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 13 / 13 | 0.00 | -26.00 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 13 | 0.00 | -26.00 |
| wrap-1884 | carlito  | 20 | 80 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 12 / 12 | 0.00 | -24.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 21 | 0.00 | -21.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 21 | 0.00 | -21.00 |
| longword-2308 | dejavu  | 12 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 21 / 21 | 0.00 | -21.00 |
| wrap-1772 | serif  | 14 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 20 | 0.00 | -20.00 |

## sdm-css-firefox-linux vs firefox-linux-hinted

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 17.20 | 1.75 | 0.00 | 0.00 | 100.0% | 36.1% | 8.6% | 100.0% |
| kern | 252 | 5.58 | 0.66 | 0.00 | 0.00 | 100.0% | 57.5% | 6.7% | 100.0% |
| multiline | 224 | 11.20 | 2.22 | 0.00 | 0.00 | 100.0% | 30.4% | 5.8% | 100.0% |
| wrap | 336 | 53.28 | 3.54 | 160.00 | 3.06 | 66.1% | 15.5% | 8.3% | 89.3% |
| spaces | 240 | 17.00 | 2.17 | 19.00 | 0.08 | 98.8% | 21.3% | 7.9% | 99.6% |
| longword | 84 | 15.33 | 2.93 | 30.00 | 2.55 | 66.7% | 10.7% | 4.8% | 85.7% |
| cjk | 48 | 10.00 | 0.92 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |
| lineheight | 168 | 13.25 | 2.98 | 33.00 | 1.97 | 75.0% | 10.7% | 3.6% | 89.3% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 21.61 | 1.55 | 32.00 | 0.59 | 95.1% | 35.1% | 8.4% | 97.3% |
| sans | 368 | 25.14 | 1.88 | 20.00 | 0.20 | 94.8% | 32.6% | 7.1% | 98.9% |
| serif | 368 | 18.81 | 1.70 | 51.00 | 0.51 | 90.8% | 26.9% | 4.9% | 97.8% |
| mono | 368 | 17.20 | 2.64 | 102.00 | 0.62 | 95.7% | 33.7% | 26.6% | 97.3% |
| carlito | 320 | 53.28 | 2.10 | 52.00 | 0.96 | 90.0% | 34.1% | 2.5% | 95.9% |
| caladea | 320 | 14.67 | 2.33 | 39.00 | 0.44 | 91.9% | 25.6% | 0.9% | 98.1% |
| dejavu | 368 | 40.86 | 2.45 | 160.00 | 1.20 | 88.6% | 28.3% | 1.1% | 95.7% |
| cjk | 48 | 10.00 | 0.92 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 93 / 101 (breaks differ) | -0.09 | 160.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 25 / 31 (breaks differ) | -6.00 | 102.00 |
| wrap-1867 | carlito B | 14 | 400 | pre-wrap / anywhere / normal | "Wisej applications render forms in the b..." | 2 / 2 (breaks differ) | 53.28 | 0.00 |
| wrap-1860 | carlito  | 20 | 123.4 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 11 / 9 (breaks differ) | 14.08 | -52.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 35 / 38 (breaks differ) | -0.95 | 51.00 |
| wrap-1962 | dejavu  | 13.333 | 300 | normal / normal / normal | "Wisej applications render forms in the b..." | 3 / 3 (breaks differ) | -40.86 | 0.00 |
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 23 / 26 (breaks differ) | -0.06 | 39.00 |
| wrap-1944 | dejavu B | 16 | 80 | normal / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 11 / 13 (breaks differ) | -2.98 | 38.00 |
| wrap-1987 | dejavu B | 20 | 400 | normal / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 3 / 3 (breaks differ) | -35.30 | 0.00 |
| wrap-1758 | serif BI | 14 | 64 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 14 / 16 (breaks differ) | -1.08 | 34.00 |
| lineheight-2471 | carlito  | 22 | 150 | normal / normal / 1.5 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.66 | -33.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 43 / 45 (breaks differ) | -0.73 | 32.00 |
| wrap-1679 | arial  | 13.333 | 50 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 22 / 24 (breaks differ) | -0.34 | 32.00 |
| longword-2299 | caladea  | 13.333 | 30 | normal / anywhere / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 10 / 12 (breaks differ) | -2.17 | 30.00 |
| wrap-1984 | dejavu B | 12 | 200 | pre-wrap / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 4 / 4 (breaks differ) | -27.47 | 0.00 |
| lineheight-2459 | carlito  | 22 | 150 | normal / normal / normal | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.66 | -27.00 |
| lineheight-2467 | carlito  | 22 | 150 | normal / normal / 1.2 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.66 | -26.39 |
| wrap-1953 | dejavu B | 16 | 400 | pre-wrap / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 3 / 3 (breaks differ) | -25.55 | 0.00 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | -25.14 | 0.00 |
| wrap-1661 | arial I | 20 | 100 | normal / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 14 / 15 (breaks differ) | -3.31 | 24.00 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 103 / 104 (breaks differ) | 0.08 | 24.00 |
| wrap-1851 | carlito  | 20 | 50 | normal / anywhere / 1.2 | "The quick brown fox jumps over the lazy ..." | 18 / 17 (breaks differ) | -0.50 | -24.00 |
| wrap-1853 | carlito  | 14 | 150 | normal / normal / 1.2 | "Lorem ipsum dolor sit amet, consectetur ..." | 6 / 6 (breaks differ) | -23.70 | 0.00 |
| wrap-1915 | caladea B | 20 | 150 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 7 / 8 (breaks differ) | -9.69 | 23.00 |
| lineheight-2463 | carlito  | 22 | 150 | normal / normal / 1 | "The quick brown fox jumps over the lazy ..." | 7 / 6 (breaks differ) | -1.66 | -22.00 |
| wrap-1659 | arial  | 14 | 400 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | 21.61 | 0.00 |
| wrap-1846 | carlito  | 11 | 200 | normal / break-word / 1.2 | "The quick brown fox jumps over the lazy ..." | 3 / 2 (breaks differ) | 20.19 | -13.19 |
| wrap-1689 | arial  | 16 | 200 | pre-wrap / break-word / 20px | "Short words a b c d e f g h i j k l m n ..." | 2 / 3 (breaks differ) | -4.17 | 20.00 |
| wrap-1728 | sans B | 20 | 180 | pre-wrap / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 9 / 10 (breaks differ) | -6.77 | 20.00 |
| wrap-1741 | sans  | 11 | 50 | normal / break-word / 20px | "Mixed: e-mail user@example.com visit htt..." | 10 / 11 (breaks differ) | -2.61 | 20.00 |

## firefox-linux vs firefox-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 8.67 | 0.43 | 2.00 | 0.74 | 100.0% | 35.4% | 78.4% | 42.9% |
| kern | 252 | 0.00 | 0.00 | 2.00 | 0.90 | 100.0% | 33.3% | 100.0% | 33.3% |
| multiline | 224 | 5.66 | 0.19 | 8.00 | 0.76 | 100.0% | 66.5% | 86.6% | 71.9% |
| wrap | 336 | 7.53 | 0.38 | 58.00 | 3.64 | 97.0% | 63.4% | 85.7% | 69.9% |
| spaces | 240 | 0.00 | 0.00 | 8.00 | 1.21 | 100.0% | 24.6% | 100.0% | 24.6% |
| longword | 84 | 1.00 | 0.01 | 48.00 | 6.06 | 98.8% | 33.3% | 94.0% | 34.5% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.58 | 100.0% | 50.0% | 100.0% | 50.0% |
| lineheight | 168 | 0.05 | 0.00 | 16.00 | 0.63 | 100.0% | 90.5% | 92.9% | 90.5% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 3.13 | 0.01 | 38.00 | 1.45 | 100.0% | 45.1% | 97.0% | 45.4% |
| sans | 368 | 0.31 | 0.00 | 21.00 | 1.08 | 100.0% | 50.8% | 97.8% | 50.8% |
| serif | 368 | 7.28 | 0.29 | 38.00 | 1.34 | 99.5% | 35.9% | 86.4% | 40.8% |
| mono | 368 | 0.00 | 0.00 | 58.00 | 1.54 | 100.0% | 44.3% | 100.0% | 44.3% |
| carlito | 320 | 8.67 | 0.31 | 34.00 | 1.96 | 99.7% | 33.1% | 83.4% | 35.3% |
| caladea | 320 | 8.55 | 0.79 | 26.00 | 0.34 | 98.1% | 69.7% | 60.3% | 90.6% |
| dejavu | 368 | 7.53 | 0.59 | 48.00 | 1.85 | 99.5% | 33.7% | 72.8% | 41.8% |
| cjk | 48 | 0.00 | 0.00 | 26.00 | 2.58 | 100.0% | 50.0% | 100.0% | 50.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 28 / 26 (breaks differ) | -0.05 | -26.00 |
| wrap-1973 | dejavu B | 16 | 50 | normal / break-word / 1.2 | "Short words a b c d e f g h i j k l m n ..." | 11 / 10 (breaks differ) | 0.20 | -19.20 |
| wrap-1916 | caladea B | 14 | 180 | normal / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 6 / 5 (breaks differ) | 3.64 | -16.80 |
| wrap-1928 | caladea B | 14 | 64 | normal / normal / 1.2 | "Short words a b c d e f g h i j k l m n ..." | 7 / 6 (breaks differ) | 5.02 | -16.80 |
| wrap-1912 | caladea B | 12 | 100 | pre-wrap / break-word / 1.2 | "Wisej applications render forms in the b..." | 7 / 6 (breaks differ) | 3.02 | -14.39 |
| wrap-1757 | serif BI | 13.333 | 100 | normal / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 9 / 9 (breaks differ) | 7.28 | -9.00 |
| wrap-1768 | serif BI | 12 | 80 | normal / normal / normal | "Wisej applications render forms in the b..." | 9 / 9 (breaks differ) | -1.42 | -9.00 |
| wrap-1892 | caladea B | 14 | 123.4 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 5 / 5 (breaks differ) | 3.41 | 0.00 |
| wrap-1950 | dejavu B | 11 | 200 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 4 / 4 (breaks differ) | 2.97 | 0.00 |
| longword-2281 | carlito  | 13.333 | 50 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 7 / 7 (breaks differ) | 1.00 | 0.00 |
| wrap-1904 | caladea B | 12 | 100 | normal / break-word / 20px | "Lorem ipsum dolor sit amet, consectetur ..." | 8 / 8 (breaks differ) | 0.13 | 0.00 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 58 | 0.00 | 58.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 24 / 24 | 0.00 | 48.00 |
| wrap-1667 | arial B | 11 | 50 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 19 / 19 | 0.00 | 38.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 38 / 38 | 0.00 | 38.00 |
| wrap-1956 | dejavu  | 13.333 | 37.5 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 18 | 0.00 | 36.00 |
| wrap-1845 | carlito I | 20 | 50 | normal / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 17 / 17 | 0.00 | 34.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 31 / 31 | 0.00 | 31.00 |
| longword-2305 | dejavu  | 13.333 | 30 | normal / anywhere / normal | "A Donaudampfschifffahrtsgesellschaftskap..." | 15 / 15 | 0.00 | 30.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 29 / 29 | 0.00 | 29.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 14 | 0.00 | 28.00 |
| wrap-1749 | serif I | 13.333 | 20 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 28 / 28 | 0.00 | -28.00 |
| wrap-1687 | arial I | 16 | 20 | normal / break-word / normal | "Short words a b c d e f g h i j k l m n ..." | 26 / 26 | 0.00 | 26.00 |
| wrap-1857 | carlito B | 12 | 64 | normal / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 13 / 13 | 0.00 | 26.00 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 13 | 0.00 | 26.00 |
| wrap-1884 | carlito  | 20 | 80 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 12 / 12 | 0.00 | 24.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 21 | 0.00 | 21.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 21 | 0.00 | 21.00 |
| longword-2308 | dejavu  | 12 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 21 / 21 | 0.00 | 21.00 |
| wrap-1772 | serif  | 14 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 20 | 0.00 | 20.00 |

## firefox-linux-hinted vs firefox-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 17.20 | 1.75 | 0.00 | 0.00 | 100.0% | 36.1% | 8.6% | 100.0% |
| kern | 252 | 5.58 | 0.66 | 0.00 | 0.00 | 100.0% | 57.5% | 6.7% | 100.0% |
| multiline | 224 | 11.20 | 2.22 | 0.00 | 0.00 | 100.0% | 30.4% | 5.8% | 100.0% |
| wrap | 336 | 53.28 | 3.54 | 160.00 | 3.06 | 66.1% | 15.5% | 8.3% | 89.3% |
| spaces | 240 | 17.00 | 2.17 | 19.00 | 0.08 | 98.8% | 21.3% | 7.9% | 99.6% |
| longword | 84 | 15.33 | 2.92 | 30.00 | 2.55 | 66.7% | 10.7% | 6.0% | 85.7% |
| cjk | 48 | 10.00 | 0.92 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |
| lineheight | 168 | 13.25 | 2.98 | 33.00 | 1.97 | 75.0% | 10.7% | 3.6% | 89.3% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 21.61 | 1.55 | 32.00 | 0.59 | 95.1% | 35.1% | 8.4% | 97.3% |
| sans | 368 | 25.14 | 1.88 | 20.00 | 0.20 | 94.8% | 32.6% | 7.1% | 98.9% |
| serif | 368 | 18.81 | 1.70 | 51.00 | 0.51 | 90.8% | 26.9% | 4.9% | 97.8% |
| mono | 368 | 17.20 | 2.64 | 102.00 | 0.62 | 95.7% | 33.7% | 26.6% | 97.3% |
| carlito | 320 | 53.28 | 2.10 | 52.00 | 0.96 | 90.0% | 34.1% | 2.8% | 95.9% |
| caladea | 320 | 14.67 | 2.33 | 39.00 | 0.44 | 91.9% | 25.6% | 0.9% | 98.1% |
| dejavu | 368 | 40.86 | 2.45 | 160.00 | 1.20 | 88.6% | 28.3% | 1.1% | 95.7% |
| cjk | 48 | 10.00 | 0.92 | 0.00 | 0.00 | 100.0% | 75.0% | 75.0% | 100.0% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 93 (breaks differ) | 0.09 | -160.00 |
| wrap-1826 | mono I | 14 | 50 | pre-wrap / break-word / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 31 / 25 (breaks differ) | 6.00 | -102.00 |
| wrap-1867 | carlito B | 14 | 400 | pre-wrap / anywhere / normal | "Wisej applications render forms in the b..." | 2 / 2 (breaks differ) | -53.28 | 0.00 |
| wrap-1860 | carlito  | 20 | 123.4 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 9 / 11 (breaks differ) | -14.08 | 52.00 |
| wrap-1767 | serif  | 14 | 20 | normal / anywhere / normal | "Wisej applications render forms in the b..." | 38 / 35 (breaks differ) | 0.95 | -51.00 |
| wrap-1962 | dejavu  | 13.333 | 300 | normal / normal / normal | "Wisej applications render forms in the b..." | 3 / 3 (breaks differ) | 40.86 | 0.00 |
| wrap-1935 | caladea B | 11 | 20 | pre-wrap / anywhere / normal | "Mixed: e-mail user@example.com visit htt..." | 26 / 23 (breaks differ) | 0.06 | -39.00 |
| wrap-1944 | dejavu B | 16 | 80 | normal / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 13 / 11 (breaks differ) | 2.98 | -38.00 |
| wrap-1987 | dejavu B | 20 | 400 | normal / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 3 / 3 (breaks differ) | 35.30 | 0.00 |
| wrap-1758 | serif BI | 14 | 64 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 16 / 14 (breaks differ) | 1.08 | -34.00 |
| lineheight-2471 | carlito  | 22 | 150 | normal / normal / 1.5 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.66 | 33.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 45 / 43 (breaks differ) | 0.73 | -32.00 |
| wrap-1679 | arial  | 13.333 | 50 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 24 / 22 (breaks differ) | 0.34 | -32.00 |
| longword-2299 | caladea  | 13.333 | 30 | normal / anywhere / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 12 / 10 (breaks differ) | 2.17 | -30.00 |
| wrap-1984 | dejavu B | 12 | 200 | pre-wrap / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 4 / 4 (breaks differ) | 27.47 | 0.00 |
| lineheight-2459 | carlito  | 22 | 150 | normal / normal / normal | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.66 | 27.00 |
| lineheight-2467 | carlito  | 22 | 150 | normal / normal / 1.2 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.66 | 26.39 |
| wrap-1953 | dejavu B | 16 | 400 | pre-wrap / normal / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 3 / 3 (breaks differ) | 25.55 | 0.00 |
| wrap-1704 | sans B | 13.333 | 400 | pre-wrap / anywhere / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | 25.14 | 0.00 |
| wrap-1661 | arial I | 20 | 100 | normal / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 15 / 14 (breaks differ) | 3.31 | -24.00 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 104 / 103 (breaks differ) | -0.08 | -24.00 |
| wrap-1851 | carlito  | 20 | 50 | normal / anywhere / 1.2 | "The quick brown fox jumps over the lazy ..." | 17 / 18 (breaks differ) | 0.50 | 24.00 |
| wrap-1853 | carlito  | 14 | 150 | normal / normal / 1.2 | "Lorem ipsum dolor sit amet, consectetur ..." | 6 / 6 (breaks differ) | 23.70 | 0.00 |
| wrap-1915 | caladea B | 20 | 150 | pre-wrap / break-word / normal | "Wisej applications render forms in the b..." | 8 / 7 (breaks differ) | 9.69 | -23.00 |
| lineheight-2463 | carlito  | 22 | 150 | normal / normal / 1 | "The quick brown fox jumps over the lazy ..." | 6 / 7 (breaks differ) | 1.66 | 22.00 |
| wrap-1659 | arial  | 14 | 400 | normal / break-word / normal | "The quick brown fox jumps over the lazy ..." | 2 / 2 (breaks differ) | -21.61 | 0.00 |
| wrap-1846 | carlito  | 11 | 200 | normal / break-word / 1.2 | "The quick brown fox jumps over the lazy ..." | 2 / 3 (breaks differ) | -20.19 | 13.19 |
| wrap-1689 | arial  | 16 | 200 | pre-wrap / break-word / 20px | "Short words a b c d e f g h i j k l m n ..." | 3 / 2 (breaks differ) | 4.17 | -20.00 |
| wrap-1728 | sans B | 20 | 180 | pre-wrap / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 10 / 9 (breaks differ) | 6.77 | -20.00 |
| wrap-1741 | sans  | 11 | 50 | normal / break-word / 20px | "Mixed: e-mail user@example.com visit htt..." | 11 / 10 (breaks differ) | 2.61 | -20.00 |

## sdm-css-windows vs firefox-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 43.03 | 1.48 | 1.00 | 0.20 | 100.0% | 59.5% | 55.6% | 80.1% |
| kern | 252 | 0.08 | 0.01 | 1.00 | 0.24 | 100.0% | 76.2% | 91.3% | 76.2% |
| multiline | 224 | 13.95 | 0.54 | 4.00 | 0.24 | 100.0% | 81.3% | 55.4% | 77.2% |
| wrap | 336 | 108.05 | 6.18 | 60.00 | 5.54 | 68.8% | 56.3% | 42.3% | 58.6% |
| spaces | 240 | 33.31 | 0.27 | 18.00 | 0.49 | 99.2% | 72.9% | 62.1% | 72.9% |
| longword | 84 | 518.50 | 29.10 | 144.00 | 11.14 | 72.6% | 63.1% | 33.3% | 69.0% |
| cjk | 48 | 0.09 | 0.01 | 0.13 | 0.01 | 100.0% | 100.0% | 87.5% | 79.2% |
| lineheight | 168 | 0.45 | 0.04 | 4.00 | 0.11 | 100.0% | 97.0% | 50.0% | 79.2% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 366.39 | 1.86 | 60.00 | 1.87 | 94.6% | 59.5% | 58.7% | 56.0% |
| sans | 368 | 379.75 | 1.80 | 108.00 | 2.00 | 95.7% | 42.9% | 62.2% | 39.9% |
| serif | 368 | 250.61 | 2.28 | 45.00 | 1.05 | 94.0% | 59.8% | 63.3% | 65.5% |
| mono | 368 | 518.50 | 3.02 | 144.00 | 1.38 | 94.8% | 94.6% | 72.6% | 91.8% |
| carlito | 320 | 279.44 | 2.23 | 98.00 | 0.69 | 95.9% | 82.8% | 57.8% | 93.4% |
| caladea | 320 | 285.94 | 3.82 | 72.00 | 1.10 | 92.8% | 60.0% | 30.0% | 92.5% |
| dejavu | 368 | 330.97 | 3.33 | 70.00 | 1.05 | 95.4% | 68.5% | 50.3% | 93.2% |
| cjk | 48 | 0.09 | 0.01 | 0.13 | 0.01 | 100.0% | 100.0% | 87.5% | 79.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 11 / 3 (breaks differ) | 518.50 | -144.00 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 9 / 3 (breaks differ) | 379.75 | -108.00 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 6 / 3 (breaks differ) | 366.39 | -54.00 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 8 / 3 (breaks differ) | 330.97 | -70.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 5 / 3 (breaks differ) | 285.94 | -30.00 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 10 / 3 (breaks differ) | 279.44 | -98.00 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 6 / 3 (breaks differ) | 250.61 | -45.00 |
| wrap-1837 | mono  | 20 | 80 | pre-wrap / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 9 / 7 (breaks differ) | 108.05 | -48.00 |
| wrap-1839 | mono  | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 6 (breaks differ) | 108.05 | -20.00 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 18 (breaks differ) | 96.05 | -46.00 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 96.05 | -48.00 |
| wrap-1791 | serif I | 16 | 400 | normal / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 2 / 2 (breaks differ) | -90.75 | 0.00 |
| wrap-1969 | dejavu  | 20 | 100 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 17 / 15 (breaks differ) | 82.41 | -48.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 78.95 | -46.00 |
| wrap-1693 | arial B | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 6 (breaks differ) | 78.20 | -20.00 |
| wrap-1840 | mono  | 14 | 100 | pre-wrap / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 9 / 7 (breaks differ) | 75.63 | -32.00 |
| longword-2296 | caladea  | 16 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 26 / 22 (breaks differ) | 0.00 | -72.00 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 10 / 8 (breaks differ) | 69.64 | -48.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 12 (breaks differ) | 61.77 | -38.00 |
| wrap-1793 | serif B | 20 | 180 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 5 / 5 (breaks differ) | 60.30 | 0.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 45 / 44 (breaks differ) | 0.73 | -60.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 29 / 25 (breaks differ) | 0.00 | -60.00 |
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 59.41 | -38.00 |
| wrap-1730 | sans B | 14 | 80 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 16 / 14 (breaks differ) | 55.27 | -48.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 53.05 | -36.00 |
| wrap-1824 | mono  | 11 | 37.5 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 18 (breaks differ) | 52.83 | -40.00 |
| longword-2248 | sans  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 19 / 17 (breaks differ) | -0.02 | -49.00 |
| wrap-1938 | caladea  | 13.333 | 64 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 9 / 7 (breaks differ) | 46.38 | -40.00 |
| wrap-1744 | sans  | 16 | 100 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 6 (breaks differ) | 45.11 | -20.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 24 / 21 (breaks differ) | 0.31 | -45.00 |

## sdm-gdi vs firefox-windows

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 58.97 | 9.01 | 6.38 | 1.86 | 100.0% | 0.1% | 0.0% | 1.0% |
| kern | 252 | 54.72 | 10.31 | 4.06 | 1.90 | 100.0% | 0.0% | 0.0% | 0.0% |
| multiline | 224 | 24.34 | 7.11 | 31.75 | 3.80 | 75.0% | 0.9% | 0.0% | 0.0% |
| wrap | 336 | 132.00 | 15.42 | 1689.00 | 65.35 | 22.3% | 0.3% | 0.9% | 0.0% |
| spaces | 240 | 360.00 | 37.68 | 172.91 | 17.70 | 63.8% | 0.4% | 1.3% | 0.0% |
| longword | 84 | 320.00 | 54.00 | 260.78 | 40.10 | 3.6% | 0.0% | 1.2% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.39 | 40.57 | 31.3% | 0.0% | 0.0% | 4.2% |
| lineheight | 168 | 22.00 | 12.40 | 94.47 | 19.48 | 14.3% | 0.0% | 0.0% | 0.0% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 320.00 | 14.85 | 834.47 | 13.38 | 75.0% | 0.0% | 0.0% | 0.0% |
| sans | 368 | 224.67 | 14.81 | 807.39 | 14.46 | 74.5% | 0.3% | 0.3% | 0.0% |
| serif | 368 | 263.00 | 14.52 | 1187.88 | 13.54 | 75.0% | 0.3% | 0.0% | 3.3% |
| mono | 368 | 360.00 | 18.86 | 948.50 | 19.56 | 73.6% | 0.3% | 1.4% | 0.0% |
| carlito | 320 | 169.97 | 10.55 | 285.64 | 8.68 | 74.7% | 0.3% | 0.0% | 0.0% |
| caladea | 320 | 147.33 | 10.88 | 818.80 | 11.25 | 76.3% | 0.3% | 0.0% | 0.0% |
| dejavu | 368 | 302.97 | 15.15 | 1689.00 | 20.53 | 73.6% | 0.0% | 0.3% | 0.0% |
| cjk | 48 | 29.59 | 15.99 | 484.39 | 40.57 | 31.3% | 0.0% | 0.0% | 4.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 112 (breaks differ) | -100.94 | 1689.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 85 (breaks differ) | -72.52 | 1187.88 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 64 (breaks differ) | -132.00 | 948.50 |
| wrap-1811 | mono  | 16 | 20 | pre-wrap / anywhere / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 58 / 105 (breaks differ) | -9.20 | 861.13 |
| wrap-1676 | arial B | 20 | 20 | pre-wrap / anywhere / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 104 / 118 (breaks differ) | -3.08 | 834.47 |
| wrap-1913 | caladea B | 16 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 62 (breaks differ) | -71.69 | 818.80 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 56 (breaks differ) | -102.14 | 807.39 |
| wrap-1963 | dejavu  | 14 | 20 | normal / normal / normal | "Wisej applications render forms in the b..." | 18 / 66 (breaks differ) | -70.50 | 789.34 |
| wrap-1812 | mono  | 16 | 20 | pre-wrap / anywhere / 1.2 | "Wisej applications render forms in the b..." | 52 / 95 (breaks differ) | -9.20 | 725.47 |
| wrap-1968 | dejavu  | 20 | 20 | normal / anywhere / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 101 / 115 (breaks differ) | -2.91 | 659.84 |
| wrap-1694 | arial B | 20 | 20 | pre-wrap / break-word / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 60 / 72 (breaks differ) | -3.00 | 593.13 |
| wrap-1742 | sans I | 14 | 20 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 10 / 47 (breaks differ) | -109.70 | 558.39 |
| wrap-1723 | sans  | 13.333 | 20 | pre-wrap / normal / normal | "Wisej applications render forms in the b..." | 18 / 51 (breaks differ) | -55.44 | 495.58 |
| cjk-2341 | cjk  | 24 | 50 | normal / normal / 1.2 | "漢字とかなが混在する文章です。日本語のテキストを測定します。" | 16 / 30 (breaks differ) | -24.00 | 484.39 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 10 / 30 (breaks differ) | -129.84 | 452.50 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 38 (breaks differ) | -108.00 | 403.44 |
| wrap-1750 | serif  | 20 | 37.5 | normal / normal / 20px | "The quick brown fox jumps over the lazy ..." | 17 / 32 (breaks differ) | -22.11 | 398.44 |
| wrap-1747 | sans B | 12 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 10 / 39 (breaks differ) | -97.03 | 395.66 |
| wrap-1985 | dejavu  | 11 | 20 | normal / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 10 / 40 (breaks differ) | -92.31 | 383.56 |
| spaces-2153 | mono  | 13.333 | 90 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 6 (breaks differ) | -360.00 | 77.30 |
| cjk-2357 | cjk  | 24 | 50 | normal / normal / normal | "中文文本测量，包括标点符号！東京都渋谷区（日本）" | 13 / 24 (breaks differ) | -24.00 | 353.75 |
| spaces-2155 | mono  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -328.00 | 167.91 |
| longword-2237 | arial  | 16 | 50 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 12 (breaks differ) | -320.00 | 168.78 |
| spaces-2201 | dejavu  | 13.333 | 40 | pre / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -302.97 | 172.91 |
| spaces-2169 | mono  | 12 | 40 | pre / normal / normal | "a  b  c  d  e  f  g  h a  b  c  d  e  f ..." | 1 / 8 (breaks differ) | -296.00 | 96.25 |
| wrap-1890 | carlito  | 11 | 20 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 10 / 31 (breaks differ) | -72.83 | 285.64 |
| spaces-2203 | dejavu  | 13.333 | 40 | nowrap / normal / normal | "multiple   spaces   inside multiple   sp..." | 1 / 12 (breaks differ) | -269.09 | 172.91 |
| wrap-1678 | arial B | 14 | 37.5 | pre-wrap / break-word / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 37 / 45 (breaks differ) | -5.33 | 268.56 |
| longword-2273 | mono  | 12 | 30 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 17 (breaks differ) | -267.00 | 190.59 |
| longword-2261 | serif  | 16 | 30 | normal / normal / normal | "A aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa..." | 3 / 17 (breaks differ) | -263.00 | 260.78 |

## sdm-css-linux vs firefox-linux

### By kind

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| single | 1176 | 43.02 | 1.05 | 2.00 | 0.78 | 100.0% | 27.3% | 55.3% | 37.2% |
| kern | 252 | 0.08 | 0.01 | 2.00 | 0.67 | 100.0% | 42.9% | 91.3% | 42.9% |
| multiline | 224 | 9.52 | 0.35 | 8.00 | 1.00 | 100.0% | 55.8% | 53.6% | 49.1% |
| wrap | 336 | 108.05 | 6.14 | 67.00 | 7.88 | 70.2% | 40.5% | 40.5% | 41.4% |
| spaces | 240 | 33.31 | 0.28 | 22.00 | 1.30 | 99.2% | 26.7% | 58.3% | 26.7% |
| longword | 84 | 518.50 | 29.11 | 155.00 | 16.01 | 71.4% | 29.8% | 34.5% | 34.5% |
| cjk | 48 | 0.16 | 0.01 | 26.00 | 2.60 | 100.0% | 50.0% | 81.3% | 29.2% |
| lineheight | 168 | 0.45 | 0.05 | 16.00 | 0.74 | 100.0% | 87.5% | 39.3% | 69.6% |

### By family

| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |
|---|---|---|---|---|---|---|---|---|---|
| arial | 368 | 366.39 | 1.86 | 66.00 | 2.62 | 94.6% | 43.8% | 56.8% | 40.2% |
| sans | 368 | 379.75 | 1.80 | 117.00 | 2.10 | 95.7% | 42.9% | 59.0% | 41.3% |
| serif | 368 | 250.61 | 2.06 | 57.00 | 2.06 | 94.0% | 17.9% | 63.6% | 17.9% |
| mono | 368 | 518.50 | 3.03 | 155.00 | 2.86 | 94.8% | 40.8% | 67.4% | 37.8% |
| carlito | 320 | 279.44 | 1.93 | 118.00 | 2.65 | 95.6% | 29.7% | 58.1% | 29.4% |
| caladea | 320 | 285.92 | 3.18 | 72.00 | 0.97 | 93.8% | 57.5% | 30.0% | 85.0% |
| dejavu | 368 | 330.97 | 2.85 | 93.00 | 2.80 | 95.9% | 30.4% | 49.2% | 36.4% |
| cjk | 48 | 0.16 | 0.01 | 26.00 | 2.60 | 100.0% | 50.0% | 81.3% | 29.2% |

### Worst cases

| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |
|---|---|---|---|---|---|---|---|---|
| longword-2270 | mono  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 11 / 3 (breaks differ) | 518.50 | -155.00 |
| longword-2246 | sans  | 16 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 9 / 3 (breaks differ) | 379.75 | -117.00 |
| longword-2234 | arial  | 16 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 6 / 3 (breaks differ) | 366.39 | -60.00 |
| longword-2306 | dejavu  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 8 / 3 (breaks differ) | 330.97 | -78.00 |
| longword-2294 | caladea  | 13.333 | 120 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 5 / 3 (breaks differ) | 285.92 | -30.00 |
| longword-2282 | carlito  | 12 | 50 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 10 / 3 (breaks differ) | 279.44 | -118.00 |
| longword-2258 | serif  | 12 | 80 | normal / normal / normal | "A https://example.com/a/very/long/path/w..." | 6 / 3 (breaks differ) | 250.61 | -39.00 |
| wrap-1837 | mono  | 20 | 80 | pre-wrap / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 9 / 7 (breaks differ) | 108.05 | -48.00 |
| wrap-1839 | mono  | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 6 (breaks differ) | 108.05 | -20.00 |
| wrap-1820 | mono BI | 20 | 64 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 18 (breaks differ) | 96.05 | -46.00 |
| wrap-1822 | mono  | 20 | 37.5 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 96.05 | -48.00 |
| longword-2307 | dejavu  | 13.333 | 30 | normal / break-word / normal | "A https://example.com/a/very/long/path/w..." | 24 / 21 (breaks differ) | 0.31 | -93.00 |
| wrap-1791 | serif I | 16 | 400 | normal / anywhere / 20px | "Mixed: e-mail user@example.com visit htt..." | 2 / 2 (breaks differ) | -90.75 | 0.00 |
| longword-2272 | mono  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 29 / 25 (breaks differ) | 0.00 | -89.00 |
| wrap-1969 | dejavu  | 20 | 100 | pre-wrap / normal / 1.2 | "AVAWAVE To Ty Yo office affluent fjord, ..." | 17 / 15 (breaks differ) | 82.41 | -48.00 |
| wrap-1727 | sans B | 20 | 37.5 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 78.95 | -67.00 |
| wrap-1693 | arial B | 20 | 180 | pre-wrap / normal / 20px | "Mixed: e-mail user@example.com visit htt..." | 7 / 6 (breaks differ) | 78.20 | -20.00 |
| wrap-1840 | mono  | 14 | 100 | pre-wrap / normal / normal | "Mixed: e-mail user@example.com visit htt..." | 9 / 7 (breaks differ) | 75.63 | -41.00 |
| longword-2296 | caladea  | 16 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 26 / 22 (breaks differ) | 0.00 | -72.00 |
| wrap-1933 | caladea  | 20 | 37.5 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 10 / 8 (breaks differ) | 69.64 | -48.00 |
| wrap-1682 | arial B | 14 | 100 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 14 / 12 (breaks differ) | 61.77 | -66.00 |
| longword-2308 | dejavu  | 12 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 21 / 18 (breaks differ) | -0.45 | -63.00 |
| wrap-1966 | dejavu B | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 61.67 | -38.00 |
| wrap-1793 | serif B | 20 | 180 | normal / normal / 1.2 | "Mixed: e-mail user@example.com visit htt..." | 5 / 5 (breaks differ) | 60.30 | 0.00 |
| wrap-1662 | arial  | 13.333 | 20 | pre-wrap / break-word / normal | "Lorem ipsum dolor sit amet, consectetur ..." | 45 / 44 (breaks differ) | 0.73 | -60.00 |
| wrap-1774 | serif I | 16 | 20 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 21 / 19 (breaks differ) | 53.05 | -57.00 |
| wrap-1730 | sans B | 14 | 80 | pre-wrap / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 16 / 14 (breaks differ) | 55.27 | -32.00 |
| wrap-1824 | mono  | 11 | 37.5 | normal / normal / 20px | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 18 (breaks differ) | 52.83 | -40.00 |
| wrap-1772 | serif  | 14 | 37.5 | normal / normal / normal | "AVAWAVE To Ty Yo office affluent fjord, ..." | 20 / 18 (breaks differ) | 43.53 | -52.00 |
| longword-2248 | sans  | 13.333 | 30 | normal / anywhere / normal | "A https://example.com/a/very/long/path/w..." | 19 / 17 (breaks differ) | -0.02 | -49.00 |
