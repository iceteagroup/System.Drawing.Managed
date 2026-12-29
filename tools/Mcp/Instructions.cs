// Copyright (c) Ice Tea Group LLC.

namespace SystemDrawing.Mcp;

/// <summary>
/// The instructions the server gives agents at initialization.
/// </summary>
internal static class Instructions
{
	/// <summary>The text.</summary>
	public const string Text = """
		systemdrawing-nt works on images kept in memory as documents with ids ('d1', 'd2', ...). Typical flow:
		load (or create_bitmap / create_metafile / create_svg) -> draw / edits -> preview -> save.

		Document kinds:
		- raster: pixels, possibly several frames (GIF/WebP animation, TIFF pages, icon sizes). All tools work on it; draw and edits use the active frame.
		- metafile: vectors (EMF/EMF+, also loaded WMF). draw records operations; save as emf keeps them as vectors.
		- svg: SVG markup you write. Change it with set_svg_source; it cannot take draw ops, but any document can draw it with an 'image' op.

		Tips:
		- draw takes many ops in one call; it is atomic and returns a preview: look at it and correct.
		- generate draws a template with expressions ("=cx+r*cos(a)"), repeat/let/if and data arrays: many shapes, charts or
		  generative art in one call, and with frames=N a whole animation (t runs 0..1). generate_svg_frames does the same
		  from one SVG template with {{expr}} placeholders. Use them instead of drawing frames or shapes one by one.
		- contact_sheet tiles frames into a sprite sheet or an overview.
		- save reloads the written file and returns what it holds (frames, delays, loop count, size) with a preview of the
		  saved file (a frame sheet for animations): no separate load/preview is needed to check it. GIFs get one adaptive
		  palette shared by all frames, so gradients and glows stay smooth.
		- compare tells what changed between two images (e.g. screenshots before and after a change): the regions with their
		  positions, and with diff=true a picture of them. find_image tells where a screenshot shows an icon or a button.
		- Coordinates are pixels, origin top-left, y down. Angles are degrees, clockwise.
		- Prefer create_svg for illustrations, logos and icons (you write SVG well); use draw for annotating or compositing images.
		- measure_text before placing text in boxes; list_fonts for the available families.
		- Any document saves in any format: e.g. an SVG to .ico (sizes [16,32,48,256]), .png, .emf (vectors), .webp.
		- Files are read and written only inside the server's root folders; save without a path returns base64.
		- close documents you no longer need.
		""";
}
