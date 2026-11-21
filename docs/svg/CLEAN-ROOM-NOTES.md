# Clean-room and provenance notes

This renderer is an original implementation. No source code is copied, translated
or paraphrased from third-party projects. The projects below were **read for study
only** (architecture, known pitfalls and spec gaps). Implementation follows the W3C
specifications listed at the end.

The code was developed in a standalone repository and then moved, unchanged apart from
build plumbing, into System.Drawing.Managed (`Shared/System/Drawing/Svg`); these notes
moved with it and still apply. They cover the SVG renderer only.

Rules for everyone working on this code:

- Do not open SVG-NET or ExCSS source while writing the matching component. Work
  from the W3C specs and from the design notes in this file.
- Do not copy identifiers, comments, tables, test files or algorithms specific to
  those projects. Standard algorithms from the specs (e.g. the arc endpoint→center
  conversion in SVG 1.1 Appendix F.6, CSS specificity, the filter primitive
  formulas) are implemented from the spec text.
- Third-party test assets are never committed. They are downloaded at test time.

## Projects studied

### SVG-NET

- Source: the SVG-NET project repository, studied at commit `e74a8b0`
  ("Correct release version to 3.4.8"), shallow clone kept outside the repository.
- License: **Microsoft Public License (Ms-PL)**. Ms-PL is a weak copyleft licence:
  any portion distributed in source form must stay under Ms-PL, and it is not
  compatible with relicensing under MIT or a proprietary licence. **Nothing from it
  may be copied.** Studying the design is fine.
- Studied on 2026-11-13. Files read in full or in large part:
  `Source/SvgDocument.cs`, `SvgDocument.Drawing.cs`, `SvgElement.cs` (outline),
  `SvgAttributeCollection.cs`, `SvgElementFactory.cs`, `SvgTextReader.cs`,
  `Basic Shapes/SvgVisualElement.Drawing.cs`, `DataTypes/SvgUnit.Drawing.cs`,
  `DataTypes/SvgViewBox.Drawing.cs`, `Painting/SvgLinearGradientServer.Drawing.cs`,
  `Painting/SvgRadialGradientServer.Drawing.cs`, `Painting/SvgMarker.Drawing.cs`,
  `Clipping and Masking/SvgClipPath.Drawing.cs`, `Filter Effects/SvgFilter.Drawing.cs`,
  `Text/GdiFontDefn.cs`, `Rendering/ISvgRenderer.cs`, `Rendering/IGraphicsProvider.cs`,
  `Document Structure/SvgUse.Drawing.cs`, `Generators/AvailableElementsGenerator.cs`,
  `Tests/Svg.Tests.Common/ExtensionMethods.cs`, `Tests/Svg.UnitTests/ImageComparisonTest.cs`,
  `Tests/SvgW3CTestRunner/BitmapUtils.cs`, `View.cs`, `Tests/W3CTestSuite/PassingTests.txt`,
  `RunTest-3.4.6.xml`, `license.txt`.
  Skimmed or grepped: the CSS query, style, renderer, pattern, colour, marker,
  image, fragment, symbol, switch, filter primitive, text and arc drawing files,
  plus the test utilities, README and release notes.
- What we learned (ideas only):
  - Separating the DOM from the rendering is good. We use a separate render tree.
  - Inheritance there is resolved on *specified* values, so `em`/`%` resolve in
    the wrong context, and unit values cache their device value. We compute
    styles once per element, top-down, with the proper context.
  - `<use>` is rendered by temporarily re-parenting the referenced node, which is not
    thread-safe. We instantiate a shadow render tree instead.
  - Clipping goes through aliased `Region`s; `<mask>` is not rendered; group
    opacity misbehaves under rotation; markers, radial focal points and filters are
    weak (4 of 16 primitives); `!important` is ignored.
  - Its W3C test metric is lenient (downscaled to 64 px, greyscale, 5% of pixels).
    We use a stricter metric at full resolution.
  - W3C 1.1 suite pass rate there: 203 of 361 tests that run.

### ExCSS

- Source: the ExCSS project repository, shallow clone, studied 2026-11-13.
- License: **MIT**, "Copyright (c) 2024 Tyler Brinks". MIT allows reuse with
  attribution, but we do not reuse any of its code, so no notice is required.
- Files read: `license.txt`, `readme.md`, `Model/ISelector.cs`, `Model/Priority.cs`,
  `Model/Combinator.cs`, `Selectors/SelectorBase.cs`, `ChildSelector.cs`,
  `ComplexSelector.cs`, `Enumerations/TokenType.cs`. Partly read: `Parser/Lexer.cs`,
  `LexerBase.cs`, `SelectorConstructor.cs`, `StylesheetComposer.cs`,
  `StylesheetParser.cs`, `Model/ParserOptions.cs`, `ValueBuilder.cs`,
  `StyleDeclaration.cs`, `StyleProperties/Property.cs`, the pseudo-class and
  attribute selector factories, `NotSelector.cs`, `MatchesSelector.cs`.
- What we learned: it is a parser and object model only; it has **no selector
  matching**. Its tokenizer follows CSS Syntax Level 3, so ours is written from that
  spec. Pitfalls to cover: escapes, comments, `<!--`/`-->`, `url()`,
  bad strings, `1e3px` versus `1em`, `! important` with whitespace, and error recovery.

## Test assets

- W3C SVG 1.1 Second Edition test suite,
  https://www.w3.org/Graphics/SVG/Test/20110816/archives/W3C_SVG_11_TestSuite.tar.gz
  (526 SVG tests, 480×360 reference PNGs). Copyright W3C (MIT, ERCIM, Keio), under the
  W3C document/test-suite licence. **Downloaded at test time into an ignored folder.
  It is never committed or shipped.**
- SVG-NET's `Tests/Issues` files contain third-party art under mixed licences.
  They are **not used**.

## Specifications used for implementation

- SVG 1.1 Second Edition, https://www.w3.org/TR/SVG11/ (primary target)
- SVG 2, https://www.w3.org/TR/SVG2/ (selected behaviours: `href` without xlink,
  `paint-order`, `fr`, `transform-origin`)
- CSS Syntax Level 3, CSS Selectors Level 3, CSS Cascade Level 4, CSS Color Level 3/4
- Filter Effects Module Level 1, CSS Masking Module Level 1
