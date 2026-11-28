# Sample: animations, generative art and charts with `generate`

Claude Code (the `claude` CLI, headless) made these files using **only** the systemdrawing-nt tools. It was told to
prefer `generate`, `generate_svg_frames` and `contact_sheet` over drawing shapes or frames one by one.

| File | What it is | Tool calls |
|---|---|---|
| ![](orbit.gif) `orbit.gif` | 320×320, 36 frames: three planets at 3, 2 and 1 turns per loop, a moon at 6, twinkling stars, a seamless loop | 3: `create_bitmap`, `generate`, `save` |
| ![](pulse.gif) `pulse.gif` | 200×200, 30 frames from **one SVG template** (`generate_svg_frames`): a gradient ring that spins and pulses | 2 |
| [`flowfield.png`](flowfield.png) | 800×800 generative art: 3,000 strokes following a sin/cos angle field, also recorded as EMF vectors | 4 for PNG and EMF |
| [`sales-chart.png`](sales-chart.png) | 900×500 bar-and-line chart from a `data` array: bars, labels, gridlines and a least-squares trend line all computed | 5, two of them fixes |

![flow field](flowfield.png)

![sales chart](sales-chart.png)

All five files together (the fifth is a sprite sheet of `pulse.gif`, made with `contact_sheet` and not kept here):
**19 tool calls, about $0.95**.

## Before `generate`

The same orbit GIF, asked for with only the earlier tools, took **83 tool calls (about $3.87)**. Claude created each
frame, selected it and drew it: `add_frame` ×23, `select_frame` ×23 and `draw` ×24. It also tried to compute the
orbit positions with a Python script, which the run did not allow. The result is in `orbit-frame-by-frame.gif`. Its
own suggestion was a way to draw several frames in one call, which is what `generate` is.

`orbit-frames.png` is every third frame of `orbit.gif`, tiled by `contact_sheet`.

## The prompt

> Using only the systemdrawing-nt MCP tools (prefer the generate, generate_svg_frames and contact_sheet tools over
> drawing shapes or frames one by one), make these five files and keep each to as few tool calls as you reasonably can:
> 1. orbit.gif: a seamless 320x320, 36-frame looping solar system (glowing sun, three planets on dashed elliptical
>    orbits at different speeds, one with a moon, twinkling stars, caption 'systemdrawing-nt'), 50 ms per frame.
> 2. flowfield.png and flowfield.emf: an 800x800 generative-art piece: a few thousand short curved strokes following a
>    smooth angle field built from sin/cos, colored by hsl along a palette, on a dark background. The EMF must be
>    vectors (record it in a metafile document).
> 3. sales-chart.png: a 900x500 polished bar-and-line chart from this data: revenue [12,19,15,27,31,24,38,42,36,47,51,58]
>    by month Jan-Dec, with axis, gridlines, value labels, a trend line and a title, generated from a data array, not
>    hand-placed bars.
> 4. pulse.gif: a 200x200 animated logo from one SVG template (generate_svg_frames): a gradient ring that pulses and
>    rotates, 30 frames.
> 5. pulse-sprites.png: a sprite sheet of pulse.gif's frames (6 columns).
> Check previews and fix problems. At the end report, per file: the number of tool calls it took, and any tool
> problems or limitations.

## What the runs found

Still open, except where marked fixed:

- **GIF banding** (now fixed). GIF frames were mapped to the fixed GDI+ halftone palette, so glows and gradient
  backgrounds banded; you can see it in the sun and the corners of `orbit.gif`. `save` now gives GIFs one adaptive
  palette shared by all frames, with optional dithering, and returns a preview of the saved file.
- **Expressions are numbers only.** `c ? '#aaa' : '#eee'` is rejected. The workaround is to compute the number inside
  the color: `"hsl(220,8%,{{c ? 64 : 91}}%)"`. Data arrays hold numbers, so labels such as month names are separate
  text ops.
- **`let` is scoped.** A variable set inside a `repeat` does not carry out of it: Claude's first trend line
  accumulated a sum in a loop and silently came out flat. It wrote the slope as one expression instead.
- **The flow-field EMF is 7.6 MB.** The default dual format adds a plain-EMF copy of 3,000 strokes; EMF+ only would be
  smaller.
