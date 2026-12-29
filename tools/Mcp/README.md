# systemdrawing-nt: the SystemDrawing-NT MCP server

`systemdrawing-nt` is a [Model Context Protocol](https://modelcontextprotocol.io) server (stdio) that lets an agent load,
create, draw, edit and save images with SystemDrawing-NT, the fully managed System.Drawing engine. It works the same
on Windows, Linux and macOS, with no native graphics library.

| Format | Load | Save |
|---|---|---|
| PNG, JPEG, BMP | yes, an animated PNG as frames | yes, the active frame (JPEG quality; transparency flattened on a background for JPEG/BMP) |
| GIF | yes, animations as frames | yes, animations with delays and loop count; one adaptive palette shared by all frames (or the GDI+ halftone palette), optional dithering |
| TIFF | yes, pages as frames | yes, multi-page, LZW/none/RLE/CCITT |
| WebP | yes, animations as frames | yes (the active frame) |
| JPEG 2000 | yes | no: save as PNG, JPEG or WebP |
| PSD, PSB | yes, the flattened picture | no: save as PNG, JPEG or WebP |
| Camera raw (CR2, NEF, ARW, DNG) | yes, the embedded JPEG preview | no: save as PNG, JPEG or WebP |
| JPEG XL | yes, animations as frames | no: save as PNG, JPEG or WebP |
| ICO | yes, each size as a frame | yes, multi-size (PNG entries) |
| EMF, EMF+ | yes, played as vectors | yes, **recorded as vectors** |
| WMF | yes, played as vectors | only while unchanged (save as EMF otherwise) |
| SVG, SVGZ | yes, rendered by the SVG engine | yes (the source; other documents embed a PNG) |
| AVI (video) | no | yes, a video of all frames, each shown for its delay (Motion JPEG, with a quality; for desktop players and video editors, not browsers) |
| MP4 (video) | no | yes, as AVI but H.264: much smaller, for browsers and phones. It needs an H.264 encoder on the computer: Windows and macOS contain one, on Linux install OpenH264 (`libopenh264`) |

`save` reloads the file it wrote and returns what it really holds (kind, size, frames, delays, loop count) with a
preview of the saved file, a frame sheet for animations, so an agent can check its output without more calls
(`verify: false` skips it).

Any document saves in any format: an SVG becomes an `.ico`, a `.png` or a vector `.emf`; an EMF becomes a `.webp`;
and so on.

## Run

The server ships inside the **IceTeaGroup.SystemDrawing-NT** package, in `tools/mcp` (there is no separate package). It needs
.NET 10 or later and uses the package's own `lib/netX.0` library.

Get the package once, for example with `dotnet add package IceTeaGroup.SystemDrawing-NT --prerelease` in any project, or
`nuget install IceTeaGroup.SystemDrawing-NT -Prerelease -OutputDirectory <folder>`, then point the MCP client at the server:

```json
{
  "mcpServers": {
    "systemdrawing-nt": {
      "command": "dotnet",
      "args": ["/home/me/.nuget/packages/iceteagroup.systemdrawing-nt/<version>/tools/mcp/systemdrawing-nt.dll", "--root", "/path/to/images"]
    }
  }
}
```

(On Windows the package folder is `%UserProfile%\.nuget\packages\iceteagroup.systemdrawing-nt\<version>`; write the full path,
as clients do not expand `~`.)

From a clone of the repository:
`"command": "dotnet", "args": ["run", "--project", "tools/Mcp", "--", "--root", "/path/to/images"]`.

The package build publishes the server with
`dotnet publish tools/Mcp -c Release -o bin/Release/mcp -p:SdmPackageLayout=true`: that leaves out the library, and
`System.Drawing.Managed.nuspec` puts the output in `tools/mcp`.

```
systemdrawing-nt [--root DIR]... [--max-pixels N] [--max-documents N] [--read-only]
```

| Option | Meaning |
|---|---|
| `--root DIR` | A folder the tools may read and write (repeatable). Relative paths resolve against the first root. Default: the current folder. Paths outside the roots are refused. |
| `--max-pixels N` | The largest image, per frame (default 64 MP). |
| `--max-documents N` | The most documents open at once (default 64). |
| `--read-only` | Never write files: `save` returns base64. |

SVG files never read external resources (only `data:` URIs and references inside the document); nothing reaches the
network.

## Documents

Images live in memory as **documents** with ids (`d1`, `d2`, ...) between calls, so an agent can draw in several
steps without reloading or losing quality. There are three kinds:

- **raster**: pixels, with one or more frames (animation frames, TIFF pages, icon sizes). Draw and edit tools work on
  the active frame (`select_frame`).
- **metafile**: vectors. `create_metafile` (or loading an EMF/WMF) gives a document that *records* draw operations;
  saving as `emf` writes them as EMF+ records (dual, EMF+ only or EMF only), so the file stays sharp at any size.
- **svg**: SVG markup the agent writes (`create_svg`) and edits (`get_svg_source` / `set_svg_source`). Agents write
  good SVG, so this is the best way to make icons, logos and illustrations. An SVG cannot take draw operations, but
  any document can draw it with an `image` op, and it stays vectors in a metafile.

## Tools

| Group | Tools |
|---|---|
| Documents | `formats`, `create_bitmap`, `create_metafile`, `create_svg`, `load`, `save`, `info`, `list_documents`, `close`, `duplicate`, `rasterize`, `preview` |
| Drawing | `draw`: a list of operations in one atomic call, with a preview of the result |
| Generating | `generate`: draw ops with expressions, loops and data, once or as N animation frames; `generate_svg_frames`: one SVG template rendered as N frames; `contact_sheet`: frames tiled into a sprite sheet |
| Editing | `resize`, `crop`, `rotate_flip`, `resize_canvas`, `convert_pixel_format`, `apply_effect`, `make_transparent`, `set_resolution`, `get_pixels`, `set_pixels` |
| Frames and metadata | `list_frames`, `select_frame`, `add_frame`, `remove_frame`, `set_animation`, `get_metadata`, `set_metadata`, `remove_metadata` |
| SVG | `get_svg_source`, `set_svg_source`, `set_svg_options` (size, tint, currentColor, background, DPI, default font) |
| Inspection | `list_fonts`, `add_font`, `measure_text`, `metafile_records`, `compare`: what changed between two images, e.g. screenshots: the regions with their positions, the structural similarity, a difference image; `find_image`: where an image shows a smaller one, e.g. a button in a screenshot |

Resources: `sdm://formats`, `sdm://fonts`. Prompts: `icon_set`, `annotate`.

### draw

`draw` takes `ops`, drawn in order; if one fails, nothing is drawn and the error names it (`ops[3] ('text'): ...`).

| Op | Fields |
|---|---|
| `line` | `points` (2 or more: a polyline) |
| `rectangle` | `rect`, `radius` / `radiusY` for rounded corners |
| `ellipse` | `rect` |
| `arc`, `pie` | `rect`, `startAngle`, `sweepAngle` |
| `polygon` | `points`, `fillMode` |
| `bezier` | `points` (4, 7, 10, ...) |
| `curve` | `points`, `tension`, `closed` |
| `path` | `d`: SVG path data (M L H V C S Q T A Z) |
| `text` | `text`, `rect` (layout box) or `points` (origin), `font`, `fontSize`, `fontUnit`, `bold`, `italic`, `underline`, `strikeout`, `align`, `vAlign`, `wrap`, `trimming`, `rtl`, `vertical`, `typographic` |
| `image` | `source` (a document id), `rect` or `points` (3: a parallelogram), `srcRect`, `opacity`, `frame` |
| `barcode` | `text`, `rect`; `format`: `QrCode` (default), `DataMatrix`, `Code128`, `Ean13` and [others](../../README.md#qr-codes-and-barcodes); `errorCorrection`, `fill`, `background`, `moduleShape`, `showText`, `source` (a logo) and `logoSize` |
| `clear` | `color` |
| `transform` | `translate`, `rotate`, `scale`, `shear`, `matrix`, `origin`, `append` |
| `clip` | `rect`, `points` or `d`; `combine` |
| `settings` | `antialias`, `textRendering`, `interpolation`, `compositing`, `pixelOffset` |
| `reset_transform`, `reset_clip`, `save`, `restore` | |

Shapes take `fill` (a color) or `brush` (`linear`, `radial`, `hatch` or `texture` gradients and patterns), and
`stroke` + `strokeWidth` or `pen` (dashes, caps including `arrow`, joins, alignment, compound lines). On text, a
stroke outlines the letters under the fill. Colors are CSS-like: names, `#rgb`, `#rgba`, `#rrggbb`, `#rrggbbaa`,
`rgb()`, `rgba()`, `transparent`.

```json
{ "doc": "d1", "ops": [
  { "op": "rectangle", "rect": [10, 10, 200, 100], "radius": 12, "fill": "#3366cc", "stroke": "black", "strokeWidth": 2 },
  { "op": "text", "text": "Hello", "rect": [10, 10, 200, 100], "fontSize": 32, "bold": true, "align": "center", "vAlign": "middle", "fill": "white" },
  { "op": "line", "points": [20, 130, 200, 130], "pen": { "color": "red", "width": 3, "endCap": "arrow" } }
] }
```

The transform, clip and settings of a document carry over to its next `draw` calls (`info` shows them). Edits that
change the geometry (`resize`, `crop`, ...) reset them.

### generate

`generate` takes the same ops as `draw`, as a **template**:

- A value written `"=expr"` is computed: `"rect": ["=cx-r", "=cy-r", "=2*r", "=2*r"]`. Inside other strings,
  `{{expr}}` is replaced by its value: `"text": "Frame {{frame+1}}"`, `"fill": "hsl({{360*t}}, 80%, 55%)"`.
- Control ops:
  - `{"op":"let","vars":{...}}` defines numbers or arrays.
  - `{"op":"repeat","count":N,"var":"i","ops":[...]}` repeats ops with `i` from 0 to N−1.
  - `{"op":"if","cond":"=...","ops":[...],"else":[...]}` draws ops conditionally.
- Variables:
  - `t`: 0 at the first frame, approaching 1 at the last, so loops are seamless.
  - `frame`, `frames`, and `w`, `h` (the document size).
  - `pi`, `tau`, `e`.
  - `vars`, and `data` (number arrays: `v[i]`, `len(v)`, `maxof(v)`).
- Functions: `sin cos tan asin acos atan atan2 sqrt abs sign min max floor ceil round trunc frac pow exp log hypot
  lerp clamp smoothstep mod deg rad`, plus `rand(seed)` (deterministic, 0 to 1).

With `frames: N` each frame starts from a copy of the active frame (draw a static background first) or a blank one,
and the document's frames are replaced: save as `.gif` for an animation, `.mp4` or `.avi` for a video or `.tiff` for pages. On a metafile document
the expanded ops are recorded as vectors. A 24-frame loading spinner is one call:

```json
{ "doc": "d1", "frames": 24, "base": "blank", "background": "white", "delayMs": 40, "ops": [
  { "op": "repeat", "count": 12, "ops": [
    { "op": "let", "vars": { "a": "=tau*i/12" } },
    { "op": "line", "points": ["=60+22*cos(a)", "=60+22*sin(a)", "=60+44*cos(a)", "=60+44*sin(a)"],
      "pen": { "color": "hsl(210, 80%, {{30+60*mod(i/12-t,1)}}%)", "width": 8, "startCap": "round", "endCap": "round" } } ] } ] }
```

`generate_svg_frames` does the same with a whole SVG: `transform="rotate({{360*t}} 100 100)"` in the markup gives an
animation with the SVG engine's gradients, filters and text.

## Sample

- [samples/northern-lights](samples/northern-lights): a poster Claude Code made through this server alone, with the
  prompt, the result in PNG, EMF+ and ICO, what the server added beyond writing SVG, and what the run found.
- [samples/generate](samples/generate): animated GIFs, generative art and a data chart made with `generate`. The same
  orbit GIF took 3 tool calls with `generate` and 83 without.

## Development

```
dotnet run --project tools/Mcp -- --root /tmp/images
dotnet test tests/System.Drawing.Mcp.Tests
SYSTEMDRAWING_NT_MCP_SERVER=<package>/tools/mcp/systemdrawing-nt.dll dotnet test tests/System.Drawing.Mcp.Tests
npx @modelcontextprotocol/inspector dotnet run --project tools/Mcp
```

The tests start the server as a child process and call it through the MCP client, as an agent does.
