# GDI+ goldens

Reference results of the corpus produced by real GDI+ (System.Drawing.Common on Windows) through the
`Corpus goldens (Windows GDI+)` workflow, which runs in a separate CI repository (see docs/rewrite/HARNESS.md).

| Version | Corpus | Source run | Environment |
|---|---|---|---|
| v1 | corpus version 1 (1,304 cases) | actions run 43544617801, artifact sha256 681bc489e3e4ab71ef28ec79edf6a6e34993a1cbcac0b86995fcb8ab903e499a; updated from actions run 43648819485 | Windows Server 2025 (10.0.26100), gdiplus.dll 10.0.26100.33648, System.Drawing.Common 8.0.0 on .NET 8 |
| v1-net9 | corpus version 1 (1,319 cases) | actions run 43648819485 (net9.0 artifact) | Windows Server 2025 (10.0.26100), gdiplus.dll 10.0.26100.33648, System.Drawing.Common 9.0.23 on .NET 9 |
| v1-net10 | corpus version 1 (1,319 cases) | Windows golden job, run 44387767761 (net10.0 artifact) | Windows Server 2025 Datacenter (10.0.26100), gdiplus.dll 10.0.26100.33822, System.Drawing.Common 10.0.15 on .NET 10 (SDK 11.0.100) |

There is one set per target framework, because SDM follows the System.Drawing.Common of its target framework where
the versions differ (docs/rewrite/HARNESS.md, "Goldens per target framework"):

- `v1` is the **net8.0** set (System.Drawing.Common 8.0.0 on .NET 8). It is compared with SDM's net8.0 build. Its 34
  WinForms API cases (`Cases/WinFormsApis.cs`) come from a System.Drawing.Common 9.0.23 run; the ones of .NET 9-only
  APIs (rounded rectangles, span overloads; `#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER`) are absent from a net8.0
  golden run.
- `v1-net9` is the **net9.0** set (System.Drawing.Common 9.0.23 on .NET 9). It is compared with SDM's net9.0 build.
  It was first seeded from `v1` with the six values in which System.Drawing.Common 9.0.23 differs from 8.0.0 on the
  same GDI+ (`brushes/linear-interpolation-invalid` blend-mismatch, `imageattributes/invalid` colormatrix-null,
  `paths/zero-size-exceptions` lastpoint-empty, `strokes/dash-pattern-of-preset` solid.pattern,
  `imageattributes/adjusted-palette` entry0 and `metafiles/record-antialias` types), then replaced by the net9.0
  artifact of actions run 43648819485. Run 44387767761 confirmed it (see below), so it is kept.
- `v1-net10` is the **net10.0 and net11.0** set (System.Drawing.Common 10.0.15 on .NET 10), recorded by the Windows
  golden job, run 44387767761, which replaced the earlier seed (`v1-net9` plus the System.Drawing.Common 10.0
  exceptions). Against that seed: the same 1,319 cases and the same values, so the 17 results (16 values, one case
  exception) in which 10.0 reports the GDI+ status OutOfMemory with `ExternalException` instead of
  `OutOfMemoryException` are confirmed (docs/rewrite/HARNESS.md lists them); ten `text/trimming-*` images differ in
  7 or 8 anti-aliased pixels (see "Run-to-run variation" below); the other differences are only the source paths in
  the stack traces of six case messages. In the stack traces the build directory of the CI checkout is cut, so they
  start at `golden\src\`.
- **net11.0** (System.Drawing.Common 11.0.0 on .NET 11) uses `v1-net10`: the net11.0 artifact of the same run is
  identical to the net10.0 one in every value and every image (pixel by pixel), so no `v1-net11` set is stored.
  System.Drawing.Common 11.0 has the API and behaviour of 10.0.

The same run's net8.0 and net9.0 artifacts were checked against `v1` and `v1-net9`, which are kept unchanged:

- Same cases and values in both (only the source paths in the stack traces of six case messages differ).
- `v1-net9`: equal except the ten `text/trimming-*` images.
- `v1`: equal except the ten `text/trimming-*` images and 33 text images (`text/complex-*`, `text/measure-character-ranges*`,
  `text/hint-system-default`, `text/drawstring-arial-12`, `text/style-times-new-roman-italic`,
  `regions/clip-drawstring-translate`, `misc/scenario-*`). Those 33 images in `v1` come from the first golden runs,
  before the runner settled the GDI+ process state ahead of the first case (Harness/Runner.cs): text drawn with
  `TextRenderingHint.SystemDefault` was then rendered without ClearType. Every later run, on .NET 8 to 11, gives the
  images of `v1-net9` there. Not a runner image change: the new run (gdiplus.dll 10.0.26100.33822 instead of 33648,
  same Windows build and fonts) reproduces `v1-net9` exactly apart from the trimming cases.

Run-to-run variation: the ten `text/trimming-*` cases (anti-aliased Arial 10 in a 130 x 30 rectangle) come out in one of
two variants that differ in 7 or 8 edge pixels of one glyph. Both variants occur on both gdiplus.dll builds and on
every System.Drawing.Common version (in run 44387767761: net8.0 one variant; net9.0, net10.0 and net11.0 the other,
which is the one of `v1`), so they are GDI+ variation between processes, not a version difference. The comparer's
tolerance covers it (SDM's scores of these cases change by less than 0.03 percentage points between the variants).

Compare a result set: `dotnet DrawingCorpus.dll compare --actual <out>/<label>` picks `v1` for a set recorded on
.NET 8, `v1-net9` for .NET 9 and `v1-net10` for .NET 10 and later; `--golden tests/System.Drawing.Corpus/goldens/gdiplus/<set>` names one explicitly.
