# Sample: a poster made by Claude through the MCP server

![Northern Lights Observatory poster](poster.png)

Claude Code (the `claude` CLI, headless) made this poster using **only** the systemdrawing-nt tools: no shell, no
file access of its own, no image generator. Every pixel came from the SystemDrawing-NT engine.

```
claude -p "<the prompt below>" --mcp-config mcp.json --strict-mcp-config --allowedTools "mcp__systemdrawing-nt"
```

> Using only the systemdrawing-nt MCP tools, create a complex, polished 1200x800 poster titled 'Northern Lights
> Observatory'. It must combine: an SVG illustration you write (night sky with an aurora gradient, stars, mountains
> silhouette, an observatory dome), drawn into a raster document; a semi-transparent rounded info panel with a small
> bar chart of 'visibility by month' (gradient bars, axis, labels), a pie chart, dashed grid lines, an arrow
> annotation, text measured to fit, a rotated badge, and a vignette or other effect. Check your previews and fix
> problems. Save it as poster.png, poster.jpg (quality 90), poster.webp and a vector poster.emf (recreate the panel
> in a metafile document with the SVG drawn as vectors), plus an icon observatory.ico (16-256) from the dome. At the
> end, list what you saved and any tool problems or limitations you hit.

**Run:** 78 tool calls, 0 tool errors, about 9 minutes. The calls: `create_svg` 7, `set_svg_source` 6, `draw` 14,
`measure_text` 7, `save` 11, `create_metafile` 8, `metafile_records` 8, `load` 7, and a few others.

**Files here:**
- `poster.png`: 1200×800, 293 KB.
- `poster.emf`: the same poster as EMF+ vectors, 26 KB, with no embedded images.
- `observatory.ico`: 7 sizes from 16 to 256.

The JPEG and WebP copies were also saved, but they are left out of this folder.

## What the server added beyond writing SVG

Claude can write SVG on its own, and it did: the whole illustration is SVG it wrote. The server added what plain SVG
text can't do:

- **It could see its work.** Every create, draw and edit returned a rendered preview. Claude used the previews to fix
  an aurora band with hard edges and a vignette that dulled the title.
- **Text measured with real fonts.** `measure_text` showed the title at 780 px at size 52, too wide, so Claude chose
  44 (660 px). It measured all the text before placing it.
- **Formats SVG can't be.** From one session: PNG, JPEG, WebP, a multi-size ICO and a vector EMF. None of these can
  be produced as text.
- **Mixing vector and raster work.** The SVG illustration was drawn into a bitmap, then the chart, pie, arrow and
  rotated badge were drawn on top with `draw` ops: gradients, dashed pens, an arrow cap, a transform.
- **Checking the output.** `metafile_records` and reloading the saved files let Claude find out what the EMF really
  contained. That is how it found the bug below.
- **The same engine as the apps.** WinForms-NT, WPF-NT and Wisej render the same pixels, with no browser,
  ImageMagick or native library installed.

## What the run found

1. **SVG gradients disappeared from EMF+ files:** they were written as transparent fills. This is now **fixed** in
   the library. SVG linear gradients are recorded as `LinearGradientBrush` (vectors). Radial gradients become a
   `PathGradientBrush` when one is exact over the shape. Anything else (patterns, focal radius, a radial spread that
   shows outside its circle) becomes a PNG texture of the paint. The test is
   `tests/System.Drawing.Svg.Tests/Paint/SvgMetafileGradientTests.cs`. Claude had worked around the bug by drawing
   the gradients with `draw` ops instead.
2. **SVG group `opacity` is stored as an embedded image** in a metafile. Opacity on single elements stays vector.
   Claude used `fill-opacity` instead.
3. **Dual EMF (EMF+ with a plain-EMF fallback) is large with gradients.** The plain-EMF fallback stores gradients as
   bitmaps: 18–20 MB for this poster, against 26 KB as EMF+ only. Programs that read only plain EMF need that
   fallback.
4. **Smaller MCP issues:**
   - New drawing on a metafile adds to it, so fixing a mistake means rebuilding it.
   - WebP save has no quality setting.
   - A reloaded EMF+-only file is reported as "dual".
