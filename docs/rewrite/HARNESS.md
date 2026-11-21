# System.Drawing corpus and golden harness

The verification harness of `PLAN.md` section 5. It runs the same C# drawing cases against

- **SDM** (this repository, any OS), and
- **System.Drawing.Common on Windows**, i.e. real GDI+, to produce the **goldens**,

and compares result sets image by image and number by number. Every engine phase of the rewrite must show that it is
not worse than the build before it (side by side) and how far it is from GDI+ (against the goldens).

Everything lives in `tests/System.Drawing.Corpus/` (one console app, `DrawingCorpus`, net8.0 by default, net9.0, net10.0 or
net11.0 with `-p:SdmTfm=<tfm>`).

```
tests/System.Drawing.Corpus/
  Cases/            the corpus, one file per API area (static Register(CaseList))
  Harness/          runner, result model, metric, baseline, HTML report, PNG reader/writer, late binding
  Program.cs        command line
  github/           the self-contained Windows golden job (exported to a separate CI repository, see below)
  out/              results and reports (git-ignored)
```

## The corpus

A case is a small script with a stable id `area/name`, a canvas size and the values it records:

```csharp
list.Add("fills/rect-float-half", 40, 30, g => g.FillRectangle(Brushes.Red, 5.5f, 5.5f, 20f, 10f));

list.Add("paths/bounds-arc-0-90", c =>              // c is the Corpus context
{
	using var path = new GraphicsPath();
	path.AddArc(10, 10, 80, 60, 0, 90);
	c.Record("plain", path.GetBounds(), 0.01);         // RectangleF -> 4 numbers, tolerance 0.01
	c.Throws("bad", () => path.AddArc(0, 0, 0, 10, 0, 90));   // exception type or "none"
});
```

- `(Graphics g)` cases draw on a 32bppArgb canvas cleared to white (`AddTransparent` keeps it transparent).
- `(Corpus c)` cases use `c.G`/`c.Canvas` (created on first use), `c.SetImage(bitmap)` to save another bitmap, and
  record values: `Record` (numbers with an absolute tolerance, integers, booleans, strings, enums, colors with a per
  channel tolerance, rectangles, sizes, points, point and float arrays), `Hash`/`HashPixels` (exact SHA-256 prefix,
  e.g. LockBits bytes), `Pixel` (canvas pixel), `Throws` (exception type), `Try` (value or `!ExceptionType`), and
  `Info` (shown in the report, never compared).
- An exception that escapes a script makes the case a **crash**; its type is compared like a value, so a case
  that throws the same exception on GDI+ and on SDM matches.
- Members that SDM 4.2 lacks (e.g. `GraphicsPath.Warp`, `Pen.CompoundArray`, `CustomLineCap`, `Icon`,
  `EncoderParameters`, `MeasureCharacterRanges`, `Graphics.TransformPoints`) are called through `Dyn` (reflection),
  so the same sources compile against both libraries; on SDM those cases record `MissingMethodException` or
  `TypeLoadException`, which is exactly the gap list.
- Ids are lower case (`^[a-z0-9]+(/[a-z0-9][a-z0-9._-]*)+$`), unique, and stable: **never reuse an id for a different
  drawing**. When an existing case changes what it draws or records, bump `CaseRegistry.Version`; result sets record
  the corpus version and the comparer warns when they differ.
- Determinism: no clocks, no randomness (generated images use fixed formulas), invariant culture, one case at a
  time, fonts only from the documented set.

Areas (round 1: 1,112 cases): `fills` 86, `strokes` 161, `paths` 164, `regions` (regions and clipping) 114,
`transforms` (matrix, world/page transforms, Save/Restore, containers) 45, `brushes` (solid, all 53 hatch styles,
linear and path gradients, texture) 156, `drawimage` (overloads, 8 interpolation modes, transforms, source
rectangles) 76, `imageattributes` 29, `bitmap` (pixel formats, GetPixel/SetPixel, LockBits, Clone, RotateFlip,
palettes) 81, `codecs` (round trips through Save, decoding of PNG/BMP/GIF/ICO files generated from the format
specifications, malformed input) 81, `text` (DrawString, MeasureString, MeasureCharacterRanges, StringFormat,
hints, fonts and families) 98, `misc` (colors, stock objects, UI composites: rounded buttons, charts,
thumbnails, avatars, ellipsis grids) 21. The earlier probes (smoke, pen, path, clip, brush, image, font, invalid)
are ported as cases with the same scenarios; the corpus records numbers instead of asserting them, so their
expectations are checked against the goldens rather than hard-coded.

Later areas: `icons` 33 (`Cases/Icons.cs`: a multi-size ICO built from the specification with 4, 8, 24 and 32 bpp
DIB images with AND masks and a PNG image; the size chosen for 17 requested sizes, depth and tie-breaks, copies,
Save, ToBitmap per depth, DrawIcon, DrawIconUnstretched, transforms and clipping); `metafiles` 29 (`Graphics.EnumerateMetafile` and `Metafile.PlayRecord` on a WMF, an EMF, EMF+ dual,
EMF+ only and EMF+ dual with EmfPlusGetDC, all built in `Cases/Metafiles.cs` from the specifications): the `enum-*`
cases record the reported type/flags/size/data-hash sequence, so the goldens show which records GDI+ reports.
The 40 `metafiles/record-*` cases (`Cases/MetafileRecording.cs`) record the drawing scripts of
`Cases/MetafileRecordingScripts.cs` into an EMF+ only metafile with the Metafile API and draw the metafile on the
canvas: the goldens are GDI+ recording and playing its own files, the SDM flavour is SDM's recorder and player. They
also record the record types EnumerateMetafile reports. The scripts are shared with the recording tests
(`tests/System.Drawing.Metafile.Tests`) and the Windows interop checker (`tests/System.Drawing.Metafile.Interop`).

### Fonts

Cases use only `Fonts.Sans` = "Arial", `Fonts.Serif` = "Times New Roman" and `Fonts.Mono` = "Courier New", always
through `new Font(name, ...)` (or `Fonts.Family(name)` for `GraphicsPath.AddString`):

| Name in the case | Windows (goldens) | Linux (SDM) |
|---|---|---|
| Arial | Arial | Liberation Sans (metric compatible; installed, else the faces embedded in SDM) |
| Times New Roman | Times New Roman | Liberation Serif (metric compatible) |
| Courier New | Courier New | Liberation Mono (metric compatible) |

The Liberation fonts have the advance widths of the Windows fonts, so MeasureString and layout numbers are
comparable; glyph shapes differ, which is why the `text` and `fonts` areas get a looser image threshold (3%) and text
measurements a tolerance of 1-1.5 px. Each result set records what the three names resolved to (`fonts` in
`results.json`); `new FontFamily(name)` is not used for these names because it throws for a missing family, like
GDI+. Linux machines that run the corpus need `fonts-liberation` (Debian/Ubuntu) or the equivalent package for the
serif and monospaced families (SDM embeds only Liberation Sans); DejaVu is not used by any case. A machine with Arial
installed (Windows, or Linux with the Microsoft core fonts) draws "Arial" with it, so the `text` images compare the
same glyphs as the goldens there; with Liberation Sans only the glyph shapes and some kerning pairs differ (SDM used to
embed a regular Arial face, which it no longer ships), and `text/font-props` reports `name-is-requested` false (the
font is named "Liberation Sans", as GDI+ names a substituted family).

## Running

```bash
cd tests/System.Drawing.Corpus
dotnet build -c Release                                    # SDM flavour (default)
dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll list       # ids and counts per area
dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll run --engine sdm-4.2 [--filter text/,fills/rect-*] [--exclude ...] [--timeout 10]
```

For SDM's net9.0, net10.0 or net11.0 build, build and run with `-p:SdmTfm=<tfm>` (obj `obj/sdm-<tfm>/`, output
`bin/sdm/Release/<tfm>/`):

```bash
dotnet build -c Release -p:SdmTfm=net9.0
dotnet bin/sdm/Release/net9.0/DrawingCorpus.dll run --engine sdm-net9
dotnet bin/sdm/Release/net9.0/DrawingCorpus.dll compare --actual out/sdm-net9     # picks goldens/gdiplus/v1-net9
dotnet build -c Release -p:SdmTfm=net10.0
dotnet bin/sdm/Release/net10.0/DrawingCorpus.dll run --engine sdm-net10
dotnet bin/sdm/Release/net10.0/DrawingCorpus.dll compare --actual out/sdm-net10   # picks goldens/gdiplus/v1-net10
```

For SDM's net48 build (the engine with its .NET Framework code paths: scalar kernels and polyfills), build
`System.Drawing.Managed.csproj -f net48 -c Release` first, then the `sdm-net48` flavour, which runs that build on .NET 8:
```bash
dotnet build -c Release -p:CorpusTarget=sdm-net48
dotnet bin/sdm-net48/Release/net8.0/DrawingCorpus.dll run --engine sdm-net48
dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll sbs --old out/sdm-net8 --new out/sdm-net48   # parity with net8.0
```
`tools/netfx-windows-check.ps1` runs this and the .NET Framework smoke tests on Windows.

`run` writes `out/<engine>/<id>.png`, `out/<engine>/results.json` (values, tolerances, status, exception, time per
case, environment) and prints the counts per area. `--engine` is only a label for the result set (there is no
runtime engine switch: the library always contains exactly one implementation). A full run (no filter) replaces the
folder; a filtered run writes only the selected cases. While a case runs, `running.txt` names it, so a hard crash of
the process (stack overflow, access violation) still identifies the culprit. A case that exceeds the timeout is
recorded as `timeout` and abandoned.

Images are written and read with the harness's own PNG codec (`Harness/PngCodec.cs`, BCL only), so a broken
SDM codec cannot corrupt the results or the comparison.

The **gdiplus flavour** (`dotnet build -c Release -p:CorpusTarget=gdiplus`, output `bin/gdiplus/`) compiles the same
sources against System.Drawing.Common (8.0.0; 9.0.23, 10.0.15 or 11.0.0 with `-p:SdmTfm=net9.0`, `net10.0` or `net11.0`). It only runs on Windows; on Linux every
case records the `TypeInitializationException` of System.Drawing.Common.

## Comparing

```bash
DrawingCorpus compare [--golden out/gdiplus] --actual out/sdm-4.2 [--report out/report] [--baseline baseline-gdiplus.txt] [--update-baseline]
DrawingCorpus sbs     --old out/sdm-4.2   --new out/sdm-next [--report out/report-sbs] [--baseline ...]
```

- **Golden set**: without `--golden`, `compare` uses `goldens/gdiplus/v1` for a result set recorded on .NET 8,
  `goldens/gdiplus/v1-net9` for .NET 9 and `goldens/gdiplus/v1-net10` for .NET 10 and later (found above the current
  directory or the runner; see "Goldens per target framework"). It warns when the golden set and the result set
  belong to different sets.
- **Image metric**: the full-resolution metric of the SVG conformance harness (`ImageComparer`), extended to alpha:
  both images are flattened over white and over black; a pixel differs when its largest channel difference exceeds
  32 in either composite and the 3x3 antialiasing tolerance does not excuse it (both directions). The score is the
  percentage of differing pixels. A case's image matches when the score is at most its threshold (0.5% by default,
  1% for `drawimage`/`codecs`, 3% for `text`/`fonts`, overridable per case).
- **Values**: numbers within the larger tolerance of both sides, colors per channel, everything else exactly; the
  status (`ok`, `crash <type>`, `timeout`) is compared as a value. A key present on one side only is a mismatch.
- **Verdict** per case: `match`, `differ` or `missing` (only in one set).
- **Baseline** (`id maxScore maxMismatches` per line): a listed case **regresses** when its score or its number of
  mismatching values exceeds the entry; `compare`/`sbs` then exit with code 1. `--update-baseline` adds unlisted cases
  at their current values (+0.05 score margin) and only ever tightens existing entries. This is the W3C baseline
  pattern of the SVG harness: CI fails on regressions, not on known differences.
- **Report** (`<report>/index.html`, self-contained, relative links): totals per area, filters by area/verdict/
  regressions/id, and per case the expected | actual | diff images (diff: grey equal, yellow small or excused, red
  differing, magenta size mismatch) and the values side by side with mismatches highlighted. `summary.json` lists the
  verdicts and the differing values for scripts.
- **Side by side** (`sbs`) is the same comparison between two SDM result sets, e.g. the set recorded from today's 4.2
  build against a build in which an area was replaced by new engine code. It needs no goldens.

## Goldens

### Producing them (Windows job)

The goldens are produced by GitHub Actions in a separate CI repository, not in this repository.
The job is self-contained: the corpus sources plus the runner, built against the System.Drawing.Common NuGet package
on `windows-latest`, with no reference to SDM.

- Layout to copy into that repository's root (kept here under `tests/System.Drawing.Corpus/github/`):
  - `.github/workflows/golden-windows.yml`: on `push` (any branch) touching `golden/**` or the workflow file, and
    `workflow_dispatch` (optional `filter` input). A matrix over the four target frameworks (`net8.0`, `net9.0`, `net10.0`, `net11.0`;
    setup-dotnet installs 8.0.x to 11.0.x): each job builds `golden/DrawingCorpus.Golden.csproj -f <tfm>`, runs
    `DrawingCorpus run --engine gdiplus --out out/<tfm>`, writes `ENVIRONMENT.txt` (commit, run ID, Windows build,
    gdiplus.dll and font file versions, target framework and System.Drawing.Common version) and uploads
    `out/<tfm>/gdiplus` as the artifact `corpus-goldens-gdiplus-<tfm>-<sha>` (90 days). So one run gives four
    artifacts: `net8.0` for `goldens/gdiplus/v1`, `net9.0` for `goldens/gdiplus/v1-net9`, `net10.0` for
    `goldens/gdiplus/v1-net10`, and `net11.0`, which is checked against `v1-net10` (a new set only if it differs).
  - `golden/DrawingCorpus.Golden.csproj` (targets net8.0 to net11.0, defines `CORPUS_GDIPLUS`, references
    System.Drawing.Common 8.0.0, 9.0.23, 10.0.15 and 11.0.0), `golden/Directory.Build.props` (empty: stops the
    import of the host repository's props), `golden/.gitignore`. Cases of .NET 9-only APIs are guarded with
    `#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER`, so the net8.0 set simply lacks them.
  - `golden/src/`: `Program.cs`, `Cases/`, `Harness/`, copied from this repository.
- `tests/System.Drawing.Corpus/github/export.sh <checkout of the CI repository>` writes exactly that layout (it replaces
  `golden/src/`). The coordinator commits it on a branch there and pushes; the push triggers the job (only this one: the
  other workflows of the CI repository filter on their own paths).
  Inside this repository the golden project also builds in place for a compile check (every framework):
  `dotnet build tests/System.Drawing.Corpus/github/golden/DrawingCorpus.Golden.csproj -p:CorpusSource=../../`.
  On Windows it also runs in place: `dotnet run --project <that project> -f net9.0 -p:CorpusSource=../../ -- run
  --engine gdiplus --out out/net9.0`.

### Goldens per target framework

SDM's net8.0 build behaves like System.Drawing.Common 8.0 and its net9.0 build like System.Drawing.Common 9.0.23 where
the two differ (user decision); the differences are implemented under `#if NET9_0_OR_GREATER`, each with a comment that
names the System.Drawing.Common version. On the same GDI+ (10.0.26100) the two packages differ in six recorded values
(Windows golden job, run 43644110050 against `v1`; all images equal), 8.0 -> 9.0:

| Case | Value | 8.0 | 9.0 | SDM |
|---|---|---|---|---|
| brushes/linear-interpolation-invalid | blend-mismatch | ArgumentOutOfRangeException | ArgumentException | `LinearGradientBrush.Blend` setter |
| imageattributes/invalid | colormatrix-null | ArgumentException | ArgumentNullException | `ImageAttributes.SetColorMatrices` |
| paths/zero-size-exceptions | lastpoint-empty | ArgumentException | none | `GraphicsPath.GetLastPoint` returns (0, 0) on .NET 9 (the value is recorded by the new case `paths/lastpoint-empty-value`) |
| strokes/dash-pattern-of-preset | solid.pattern | OutOfMemoryException | InvalidOperationException | `Pen.DashPattern` getter of a solid pen |
| imageattributes/adjusted-palette | entry0 | #FF800000 | #FF000000 | `ImageAttributes.GetAdjustedPalette`: 9.0 leaves the palette unchanged (the adjusted native copy is not copied back) |
| metafiles/record-antialias | types | `... 401E 400E 400E ...` | `... 401E 400E 401E 400E ...` | `Graphics.SmoothingMode` setter: 9.0 also records HighQuality after AntiAlias |

System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory (which GDI+ mostly returns for invalid input) with
`ExternalException` (error code E_UNEXPECTED, message "An object could not be created, possibly due to a lack of
memory, but most likely due to invalid input.") instead of `OutOfMemoryException`; the status InsufficientBuffer
still gives `OutOfMemoryException`. SDM's net10.0 and net11.0 builds do the same (`GdiPlusStatus.OutOfMemory`, under
`#if NET10_0_OR_GREATER`). Its public API adds only an override, `InstalledFontCollection.Dispose(bool)` (the
installed fonts stay usable after `Dispose`); System.Drawing.Common 11.0 has the API and behaviour of 10.0. 9.0 -> 10.0:

| Case | Value | 9.0 | 10.0 |
|---|---|---|---|
| bitmap/clone-rect-formats | outside | OutOfMemoryException | ExternalException |
| bitmap/create-16bpp-argb1555, create-16bpp-gray-scale | graphics | OutOfMemoryException | ExternalException |
| bitmap/graphics-fromimage-formats | format16bpp-argb1555, format16bpp-gray-scale | OutOfMemoryException | ExternalException |
| brushes/linear-interpolation-invalid | same-points | OutOfMemoryException | ExternalException |
| brushes/texture-props | bad-src-rect | OutOfMemoryException | ExternalException |
| codecs/invalid-* (8 cases) | fromfile (and fromstream of wmf-header-only) | OutOfMemoryException | ExternalException |
| paths/widen-arc-tiny-sweep | case exception | OutOfMemoryException | ExternalException |

The golden sets are stored per framework: `goldens/gdiplus/v1` (net8.0), `goldens/gdiplus/v1-net9` (net9.0) and
`goldens/gdiplus/v1-net10` (net10.0 and net11.0). `v1-net10` is the net10.0 set of the Windows golden job, run
44387767761 (System.Drawing.Common 10.0.15 on Windows Server 2025 Datacenter 10.0.26100, gdiplus.dll 10.0.26100.33822,
fonts arial, cour and times); it confirms every value of the table above.
The net11.0 set of the same run (System.Drawing.Common 11.0.0) is identical to it in every value and image, so .NET 11
uses `v1-net10` too and there is no `v1-net11`. The run's net8.0 and net9.0 sets match `v1` and `v1-net9` apart from
GDI+ run-to-run variation in the `text/trimming-*` images and 33 text images of `v1` recorded before the runner
settled the GDI+ process state (goldens/gdiplus/README.md has the details); `v1` and `v1-net9` are kept. Run and
compare the SDM builds:

```bash
dotnet build -c Release && dotnet build -c Release -p:SdmTfm=net9.0 && dotnet build -c Release -p:SdmTfm=net10.0
dotnet build -c Release -p:SdmTfm=net11.0
dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll run --engine sdm-net8 && dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll compare --actual out/sdm-net8
dotnet bin/sdm/Release/net9.0/DrawingCorpus.dll run --engine sdm-net9 && dotnet bin/sdm/Release/net9.0/DrawingCorpus.dll compare --actual out/sdm-net9
dotnet bin/sdm/Release/net10.0/DrawingCorpus.dll run --engine sdm-net10 && dotnet bin/sdm/Release/net10.0/DrawingCorpus.dll compare --actual out/sdm-net10
dotnet bin/sdm/Release/net11.0/DrawingCorpus.dll run --engine sdm-net11 && dotnet bin/sdm/Release/net11.0/DrawingCorpus.dll compare --actual out/sdm-net11
```

With run 44387767761's goldens and the bundled fonts: net8.0 1,109 match, 194 differ, 17 missing (against `v1`);
net10.0 and net11.0 1,112 match, 206 differ, 2 missing (against `v1-net10`). Against the earlier seed every case has
the same verdict and the same value mismatches; only the scores of the ten `text/trimming-*` cases move (by less than
0.03 percentage points), so the real goldens bring no System.Drawing.Common 10 or 11 behaviour change to implement.

### Versioning and storage (decision)

Goldens are **not** stored in the main history and **not** in Git LFS. An accepted golden set is committed to a
dedicated **orphan branch `corpus-goldens`** (in the repository that runs the Linux comparison), one folder per
corpus version: `gdiplus/v<CorpusVersion>/` holding the artifact content (`results.json`, the PNGs,
`ENVIRONMENT.txt`), plus the baseline file of that version.

Why:

- A full set is small (about 1,100 PNGs, 0.8 MB as a tarball, 4 MB on disk); an orphan branch costs nothing in the
  clones of the main branches, while committing it to `main`/`4.2` would add binary churn to every clone and every
  review of code changes.
- Git LFS needs per-repository setup, has bandwidth quotas on GitHub that every CI checkout consumes, and adds a
  failure mode (missing LFS objects) for no benefit at this size.
- Workflow artifacts expire (90 days at most), so they can only be the transport, never the source of truth.
- A branch keeps full history and reviewable diffs of `results.json` (a text file with one value per line), so a
  golden refresh is a reviewed commit like any other; CI fetches it cheaply with
  `git fetch --depth 1 origin corpus-goldens`.

### Refreshing them

Goldens are regenerated only on demand:

1. A new or changed case lands here (changed cases bump `CaseRegistry.Version`).
2. Export and push the golden job (`export.sh`, to the CI repository); or run it manually with
   `workflow_dispatch`.
3. Download the artifacts (net8.0 to net11.0), check `ENVIRONMENT.txt` and a sample of images, compare each with
   the previous golden set of its framework
   (`DrawingCorpus sbs --old <previous gdiplus> --new <new gdiplus>`): differences other than new cases mean the
   runner image (Windows/GDI+ or fonts) changed and must be explained in the commit message. The ten
   `text/trimming-*` images vary between GDI+ runs (two variants, 7 or 8 pixels apart), so they are not a change.
   The stack traces in case messages hold the CI checkout path; cut it to `golden\src\` before committing.
4. Commit the sets (today in this repository: `goldens/gdiplus/v1` from net8.0, `goldens/gdiplus/v1-net9` from
   net9.0, `goldens/gdiplus/v1-net10` from net10.0; under the orphan-branch decision: `gdiplus/v<version>/`,
   `gdiplus/v<version>-net9/` and `gdiplus/v<version>-net10/`), then regenerate
   the baseline:
   `DrawingCorpus compare --golden gdiplus/v<version> --actual out/sdm-current --baseline baseline.txt --update-baseline`
   (start from an empty file for a new corpus version).

### Linux CI (next step)

A Linux job builds the SDM flavour, runs the corpus, fetches `corpus-goldens`, and runs `compare` with the baseline
of the current corpus version; it fails on regressions and uploads the HTML report. Until the first golden set
exists, the same job can run `sbs` against the result set recorded from today's 4.2 build.

## Current engine baseline (4.2 + skeleton)

Recorded locally with `run --engine sdm-4.2` into `tests/System.Drawing.Corpus/out/sdm-4.2/` (git-ignored):
1,112 cases in about 10-15 s on the shared 4-core machine, no hang, no process crash. The cases that crash on SDM
today are listed in the stream H hand-back; most are API members SDM 4.2 does not implement (see `Dyn` above) or
pixel formats it does not support (LockBits to 16bpp/PArgb/indexed, indexed bitmaps created as 32bppArgb).
