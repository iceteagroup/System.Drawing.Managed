# Unicode table generator (engine stream U)

Generates the Unicode property tables of the engine from the Unicode Character Database (UCD):

- `NET/System/Drawing/Engine/Text/Unicode/UnicodeTables.g.cs`: three-stage tries (`ReadOnlySpan<byte>` data) for
  General_Category + East_Asian_Width, Bidi_Class + Bidi_Mirrored + Bidi_Paired_Bracket_Type, Line_Break +
  Emoji_Presentation + Extended_Pictographic, Grapheme_Cluster_Break + Indic_Conjunct_Break + Extended_Pictographic, Word_Break, Script,
  Script_Extensions and Bidi_Mirroring_Glyph.
- `NET/System/Drawing/Engine/Text/Unicode/UnicodeComposition.g.cs`: the canonical compositions of two code points
  (the two-code-point canonical decompositions of UnicodeData.txt without the Full_Composition_Exclusion ones of
  DerivedNormalizationProps.txt; Hangul syllables are algorithmic and not listed), used by the CSS layout to compose a
  letter and its combining marks as HarfBuzz does.
- `NET/System/Drawing/Engine/Text/Unicode/UnicodeScript.g.cs`: the internal `UnicodeScript` enum (the `sc` lines of
  PropertyValueAliases.txt). Order: `Unknown` (Zzzz) first, so `default(UnicodeScript)` is Unknown, then the other
  `sc` lines in the order of PropertyValueAliases.txt (by ISO 15924 code, with Zinh and Zyyy at the end). The values
  are internal and change when the UCD adds scripts: code must use the names, never the numbers (the trie values,
  `ScriptCodes` and `ScriptExtensionData` are generated together with the enum).
- `Shared/System/Drawing/Text/ScriptClass.cs`: the public `System.Drawing.Text.ScriptClass` enum, one member per
  script, named after the Long_Name alias without underscores. Its values are public API and are pinned: the
  generator reads the members and values of the existing file and keeps them, and appends a member for every script
  of the UCD that has none, after the largest value (in `UnicodeScript` order). Members that are not UCD scripts are
  kept. The doc comments are generated (`ScriptClassGenerator.cs`). Never reorder or renumber this file by hand.
- `NET/System/Drawing/Text/ScriptClassMap.g.cs`: `ScriptClassMap.Get(UnicodeScript)`, a switch from each
  `UnicodeScript` to the `ScriptClass` member of the same name (used by `FontFallbackSource`), so neither enum's
  order or values matter to the other.

`--no-script-class` skips the last two files (for example when generating into another `--out` folder).

## Regenerate

```
dotnet run --project tools/Engine/U                      # UCD 18.0.0 (the version committed)
dotnet run --project tools/Engine/U -- --version 19.0.0  # another version
```

Options: `--cache <dir>` (default `tests/.cache/unicode/<version>/ucd`, git-ignored by a generated `.gitignore`),
`--out <dir>` (default the engine folder above), `--offline` (use only cached files). The files are downloaded from
`https://www.unicode.org/Public/<version>/ucd/`. The generator exits with code 2 when it cannot download them.

After regenerating for a new version:

1. Update the version in `NET/System/Drawing/Engine/Text/Unicode/LICENSE-UNICODE.md`.
2. If the generator reports a property value without an enum member (for example a new Line_Break class), add it to
   `UnicodeEnums.cs` and handle it in the algorithms (read the "Modifications" section of each UAX).
3. Run the conformance tests: `dotnet test tests/System.Drawing.Engine.Tests --filter FullyQualifiedName~Text.Unicode`.
   They download the matching BidiTest, BidiCharacterTest, LineBreakTest, GraphemeBreakTest and WordBreakTest files.

The UCD is under the Unicode License v3, which allows committing the derived tables (see LICENSE-UNICODE.md).
