# Metafile recording interop checker (Windows)

Checks that real GDI+ (System.Drawing.Common) reads the EMF+ files that System.Drawing.Managed (SDM) records.

For every script of `MetafileRecordingScripts` (the scripts of the `metafiles/record-*` corpus cases and of the SDM
recording tests) it:

1. records the script with SDM into an EMF+ only metafile (`<out>/<name>.emf`);
2. loads the file with System.Drawing.Common, checks the header (EmfPlusOnly, `MetafileHeader.Bounds` 0, 0, 240, 168),
   enumerates the records and plays the file into a bitmap (`<out>/<name>.gdiplus-play.png`);
3. draws the script directly with GDI+ (`<out>/<name>.gdiplus-direct.png`) and with SDM (`<out>/<name>.sdm-direct.png`);
4. records the script with GDI+ itself, against the screen's device context (`<out>/<name>.gdiplus-record.emf`), plays
   that recording (`<out>/<name>.gdiplus-record-play.png`), and writes `<out>/<name>.compare.txt`: the EMR_HEADER fields,
   the EmfPlusHeader and GDI+'s `MetafileHeader` of both files side by side, then both record sequences side by side
   (type, flags, data size and the first 64 bytes of the data of each record; `*` marks what differs). The console prints
   both record-type sequences after each script's line.

GDI+'s own recording played back vs GDI+ direct is printed too: it is the floor of the edge differences (GDI+'s own
round trip), against which the SDM file's playback can be judged.

The drawings are compared flattened onto white. A pixel differs when a channel differs by more than the threshold
(default 24 levels). A differing pixel is an *edge* pixel when it lies on an edge in both drawings (anti-aliasing,
sub-pixel placement), else a *solid* pixel (something drawn differently, or missing). `<out>/<name>.diff.png` shows the
solid differences in red and the edge differences in orange.

GDI+ playback vs GDI+ direct is the test of the file format: the same engine draws both, so a difference means GDI+
understood a record differently from what SDM meant. A script passes when GDI+ loads and plays the file, the header is
right, and that comparison stays within the solid tolerance (default 0.5 %) and the edge tolerance (default 3 %).
GDI+ playback vs SDM direct is the end-to-end result, printed for information (it also shows SDM engine differences).

An exception names the stage that threw: `record (SDM)`, `load (GDI+)`, `enumerate (GDI+)`, `play (GDI+)`,
`direct drawing (GDI+ script)` (the script itself is invalid for GDI+), `direct drawing (SDM)` or `compare`.

The program prints `PASS`/`FAIL` per script and a `RESULT:` line, and exits with 1 when a script fails (2 when not run on
Windows).

## Build and run

```
# 1. SDM, net8.0 (in the SDM repository)
dotnet build System.Drawing.Managed.csproj -c Release -f net8.0
# 2. The checker, with that DLL
dotnet build tests/System.Drawing.Metafile.Interop -c Release -p:SdmDll=<path>/bin/Release/net8.0/System.Drawing.Managed.dll
dotnet tests/System.Drawing.Metafile.Interop/bin/Release/net8.0/MetafileInterop.dll out [--tolerance 0.5] [--edge-tolerance 3] [--threshold 24]
```

To run it outside the SDM repository (e.g. next to `sdcinterop` in the SVG repository), copy this folder, copy
`tests/System.Drawing.Corpus/Cases/MetafileRecordingScripts.cs` next to `Program.cs` (both projects use that copy when
it exists) and put the prebuilt `System.Drawing.Managed.dll` in `lib/` (the default `SdmDll`).

The GDI+ copy of the scripts (`GdiScripts/`) is compiled with `CORPUS_GDIPLUS`: it records nested metafiles against the
screen's device context, taken for each recording (`MetafileRecordingScripts.ReferenceDevice`).
