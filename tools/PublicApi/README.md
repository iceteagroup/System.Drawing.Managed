# Public API baseline

`Microsoft.CodeAnalysis.PublicApiAnalyzers` compares the public API of the library with the files in `PublicAPI/` at the
repository root. A public member that is not in them is warning RS0016, a listed one that no longer exists is RS0017.

| File | Content |
|---|---|
| `PublicAPI/PublicAPI.Shipped.txt` | The API every analyzed target has, as released. |
| `PublicAPI/PublicAPI.Unshipped.txt` | The API added since the last release. |
| `PublicAPI/<target>/PublicAPI.Shipped.txt` and `.Unshipped.txt` | What only that target has (`net48` uses the framework's structs, the `-windows` targets have the casts to System.Drawing.Common). |

A target is analyzed when `PublicAPI/<target>/` exists. The files cover every target: `net48`, `net8.0` to `net11.0`
and `net8.0-windows` to `net11.0-windows` (the net11.0 targets need the .NET 11 SDK). `--baseline` splits the shared
API from the per-target API, which needs every target, so it refuses to run with `--tfm`.

## After changing the public API

```
python3 tools/PublicApi/update.py
```

builds each target against an empty baseline, collects the RS0016 warnings (the API of the code) and adds what the
baseline lacks to the Unshipped files: shared by every target in `PublicAPI/PublicAPI.Unshipped.txt`, specific to some in
`PublicAPI/<target>/PublicAPI.Unshipped.txt`. It lists the lines the code no longer has (remove them by hand).
`--tfm net10.0` (repeatable) limits the targets, and such a run is report-only: it prints what it would add (on every
selected target, and per target) and the RS0017 candidates, and writes nothing, because the API new on the selected
targets may be missing on one that was not built (a line in the shared Unshipped file that a target lacks fails that target
with RS0017). Use it to look at one target; run without `--tfm` to update the files. `--baseline --tfm ...` exits with an
error.

At a release, `python3 tools/PublicApi/update.py --baseline` moves everything to the Shipped files and empties the
Unshipped files. Commit the result.

An IDE code fix for RS0016 also works: it writes to `PublicAPI/PublicAPI.Unshipped.txt`, which is right for an API that
every target has; move target-specific lines to the folder of the target.

RS0022, RS0026 and RS0027 (design rules on constructors and optional parameters) are switched off in the project: the
System.Drawing API does not follow them.
