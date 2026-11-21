# Word list generator (dictionary-based line breaking)

Generates the word lists of the dictionary-based line breaking of Thai, Lao, Khmer and Myanmar
(`NET/System/Drawing/Engine/Text/Unicode/Dictionaries/*.bin`, embedded resources loaded by `WordDictionary` when such
text is first laid out) from the ICU dictionary sources `thaidict.txt`, `laodict.txt`, `khmerdict.txt` and
`burmesedict.txt` (`icu4c/source/data/brkitr/dictionaries` of https://github.com/unicode-org/icu, Unicode License v3,
reproduced with the notices of the lists in `Resources/LICENSE-Unicode-ICU-dictionaries.txt`, which the NuGet package
ships). Only the word lists are used; the segmentation (`DictionaryWordBreaker`) is our own.

Format (zlib-compressed, little endian): the magic `SDMW`, the format version (1), the alphabet size A (one byte), the
A UTF-16 code units of the alphabet in ascending order (symbol k + 1 is code unit k), the word count N (int32), then
the N words in ascending order, front-coded: the length of the prefix shared with the previous word (one byte), the
length of the rest (one byte) and the symbols of the rest. At run time a list is a sorted array of one-byte symbols:
the words with a given prefix are a contiguous range, so the dictionary words at a text position are found by
narrowing that range one character at a time.

Chromium (the reference of the CSS layout) ships older, smaller Lao and Khmer lists in its ICU copy
(https://chromium.googlesource.com/chromium/deps/icu) without most of the compound words of the current ICU lists, so
it breaks compounds such as ມື້|ນີ້ or កុំ|ព្យូទ័រ that the current lists keep whole. By default the Lao and Khmer lists keep only the
words that Chromium's lists (at a pinned commit) also contain; every word still comes from the ICU release. `--full`
keeps the complete ICU lists.

| List    | Words  | Resource |
|---------|--------|----------|
| Thai    | 26,383 | 70,083 bytes |
| Lao     | 11,205 | 27,782 bytes |
| Khmer   | 18,215 | 47,315 bytes |
| Myanmar | 41,120 | 129,381 bytes |

## Regenerate

```
dotnet run --project tools/Engine/Dictionaries                          # ICU release-76-1, Chromium subset (committed)
dotnet run --project tools/Engine/Dictionaries -- --release release-77-1 # another ICU release
dotnet run --project tools/Engine/Dictionaries -- --full                 # the complete ICU lists
```

Options: `--chromium <commit>` (the chromium/deps/icu commit of the subset), `--cache <dir>` (default
`tests/.cache/icu`, git-ignored), `--out <dir>` (default the folder above), `--offline` (use only cached files). The
generator exits with code 2 when it cannot download the files.

## Comparing with Chromium

The segmentation was tuned against the line breaks of Chromium (Playwright): natural sentences of each script in a
`white-space: pre-wrap` box of width 0 (every break opportunity becomes a line break; the break positions are read
with `Range.getClientRects` per character) and at widths of 60 to 250 pixels with `overflow-wrap: break-word`,
compared with `CssTextMeasurer.Measure` (the start of each line) in the same fonts. Text made of dictionary words
agrees almost completely; the remaining differences are in unknown words (names, loan words), where ICU's engines
group characters in ways that depend on the script.
