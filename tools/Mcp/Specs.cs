// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;

namespace SystemDrawing.Mcp;

/// <summary>
/// One drawing operation of the <c>draw</c> tool. The fields an operation reads depend on <see cref="Op"/>; the others
/// are ignored.
/// </summary>
[Description("One drawing operation. 'op' selects it; each op reads only the fields listed for it. Coordinates are pixels of the document (after the current transform). Colors are CSS-like strings: names ('red'), '#rgb', '#rgba', '#rrggbb', '#rrggbbaa', 'rgb(r,g,b)', 'rgba(r,g,b,a)', 'hsl(h,s%,l%)', 'hsla(h,s%,l%,a)' or 'transparent'.")]
public sealed class DrawOp
{
	/// <summary>Gets or sets the operation.</summary>
	[Description("""
		The operation:
		shapes (style: fill/brush and/or stroke/strokeWidth/pen):
		  'line' points (2+ points: a polyline), 'rectangle' rect [+ radius for rounded corners], 'ellipse' rect,
		  'arc' rect startAngle sweepAngle (stroke only), 'pie' rect startAngle sweepAngle, 'polygon' points,
		  'bezier' points (4, 7, 10... points), 'curve' points [tension, closed], 'path' d (SVG path data) [fillMode].
		text: 'text' text + rect (layout box) or points [x,y] (origin), font fields, fill/brush (default black);
		  stroke/pen outlines the letters under the fill (a halo).
		images: 'image' source (document id) + rect (destination [x,y,w,h]) or points (3 points: upper-left, upper-right,
		  lower-left), [srcRect, opacity, frame].
		'barcode' text + rect [format, errorCorrection, fill, background, moduleShape, showText, source (a logo), logoSize]:
		  a QR code, Data Matrix or linear barcode, sharp and as large as fits, with its quiet zone.
		'clear' color: replaces every pixel of the clip area (the whole surface without a clip) with the color.
		state (persists for the following ops and the following draw calls on the document):
		  'transform' translate/rotate/scale/shear/matrix [origin, append], 'reset_transform',
		  'clip' rect | points | d [combine], 'reset_clip',
		  'settings' antialias/textRendering/interpolation/compositing/pixelOffset,
		  'save' and 'restore' (a stack of states, only within one draw call).
		""")]
	public string Op { get; set; } = string.Empty;

	/// <summary>Gets or sets a rectangle.</summary>
	[Description("A rectangle [x, y, width, height].")]
	public float[]? Rect { get; set; }

	/// <summary>Gets or sets points.</summary>
	[Description("Points as a flat list [x1, y1, x2, y2, ...].")]
	public float[]? Points { get; set; }

	/// <summary>Gets or sets SVG path data.</summary>
	[Description("SVG path data, for example 'M10 10 L90 10 Q50 80 10 10 Z' (M L H V C S Q T A Z, absolute and relative). Used by 'path' and 'clip'.")]
	public string? D { get; set; }

	/// <summary>Gets or sets the corner radius of a rounded rectangle.</summary>
	[Description("'rectangle': the corner radius; one value for both axes, or use radiusY too.")]
	public float? Radius { get; set; }

	/// <summary>Gets or sets the vertical corner radius of a rounded rectangle.</summary>
	[Description("'rectangle': the vertical corner radius (default: radius).")]
	public float? RadiusY { get; set; }

	/// <summary>Gets or sets the start angle.</summary>
	[Description("'arc'/'pie': the start angle in degrees, clockwise from the x axis.")]
	public float? StartAngle { get; set; }

	/// <summary>Gets or sets the sweep angle.</summary>
	[Description("'arc'/'pie': the sweep angle in degrees, clockwise.")]
	public float? SweepAngle { get; set; }

	/// <summary>Gets or sets the curve tension.</summary>
	[Description("'curve': the tension (default 0.5; 0 draws straight lines).")]
	public float? Tension { get; set; }

	/// <summary>Gets or sets a value indicating whether the curve is closed.</summary>
	[Description("'curve': true for a closed curve (which can be filled).")]
	public bool? Closed { get; set; }

	/// <summary>Gets or sets the fill mode.</summary>
	[Description("'polygon'/'curve'/'path'/'clip': 'alternate' (even-odd, default) or 'winding' (nonzero).")]
	public string? FillMode { get; set; }

	/// <summary>Gets or sets the fill color.</summary>
	[Description("Fills the shape (or colors the text) with this color.")]
	public string? Fill { get; set; }

	/// <summary>Gets or sets the fill brush.</summary>
	[Description("Fills the shape (or the text) with a gradient, hatch or texture brush; overrides 'fill'.")]
	public BrushSpec? Brush { get; set; }

	/// <summary>Gets or sets the stroke color.</summary>
	[Description("Outlines the shape with this color.")]
	public string? Stroke { get; set; }

	/// <summary>Gets or sets the stroke width.</summary>
	[Description("The width of the outline (default 1).")]
	public float? StrokeWidth { get; set; }

	/// <summary>Gets or sets the pen.</summary>
	[Description("Outlines the shape with a full pen (dashes, caps, joins, brush); overrides 'stroke' and 'strokeWidth'.")]
	public PenSpec? Pen { get; set; }

	/// <summary>Gets or sets the text.</summary>
	[Description("'text': the text to draw ('\\n' starts a new line). 'barcode': the data; GS1 formats take '(01)09501101530003(10)AB-123'.")]
	public string? Text { get; set; }

	/// <summary>Gets or sets the font family.</summary>
	[Description("'text': the font family (default 'Arial'; see list_fonts). Generic names: 'sans-serif', 'serif', 'monospace'.")]
	public string? Font { get; set; }

	/// <summary>Gets or sets the font size.</summary>
	[Description("'text': the font size (default 16).")]
	public float? FontSize { get; set; }

	/// <summary>Gets or sets the unit of the font size.</summary>
	[Description("'text': the unit of fontSize: 'pixel' (default), 'point', 'em' (em = pixel).")]
	public string? FontUnit { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is bold.</summary>
	[Description("'text': bold.")]
	public bool? Bold { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is italic.</summary>
	[Description("'text': italic.")]
	public bool? Italic { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is underlined.</summary>
	[Description("'text': underline.")]
	public bool? Underline { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is struck out.</summary>
	[Description("'text': strikeout.")]
	public bool? Strikeout { get; set; }

	/// <summary>Gets or sets the horizontal alignment.</summary>
	[Description("'text': horizontal alignment in the rect, or relative to the origin: 'left' (default), 'center', 'right'.")]
	public string? Align { get; set; }

	/// <summary>Gets or sets the vertical alignment.</summary>
	[Description("'text': vertical alignment in the rect, or relative to the origin: 'top' (default), 'middle', 'bottom'.")]
	public string? VAlign { get; set; }

	/// <summary>Gets or sets a value indicating whether the text wraps.</summary>
	[Description("'text': wrap lines at the width of the rect (default true).")]
	public bool? Wrap { get; set; }

	/// <summary>Gets or sets the trimming.</summary>
	[Description("'text': how text that does not fit the rect ends: 'none', 'character', 'word' (default), 'ellipsis' (ellipsis after a character), 'ellipsisWord', 'ellipsisPath'.")]
	public string? Trimming { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is right to left.</summary>
	[Description("'text': right-to-left reading order.")]
	public bool? Rtl { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is vertical.</summary>
	[Description("'text': vertical text (top to bottom).")]
	public bool? Vertical { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is clipped to its rect.</summary>
	[Description("'text': clip the text to the rect (default true).")]
	public bool? ClipText { get; set; }

	/// <summary>Gets or sets a value indicating whether typographic formatting is used.</summary>
	[Description("'text': typographic layout (no extra padding around the text); default false (GDI+ default layout).")]
	public bool? Typographic { get; set; }

	/// <summary>Gets or sets the format of a barcode.</summary>
	[Description("'barcode': 'QrCode' (default), 'Gs1QrCode', 'DataMatrix', 'Gs1DataMatrix', 'Code128', 'Gs1Code128', 'Code39', 'Ean13', 'Ean8', 'UpcA', 'UpcE', 'Interleaved2of5', 'Itf14', 'Codabar'. Missing check digits are added.")]
	public string? Format { get; set; }

	/// <summary>Gets or sets the error correction of a QR code.</summary>
	[Description("'barcode': the least error correction of a QR code: 'low', 'medium' (default; 'high' with a logo), 'quartile', 'high'.")]
	public string? ErrorCorrection { get; set; }

	/// <summary>Gets or sets the color behind a barcode.</summary>
	[Description("'barcode': the color behind it (default 'white'; readers need a light one).")]
	public string? Background { get; set; }

	/// <summary>Gets or sets the shape of the modules of a barcode.</summary>
	[Description("'barcode': the modules of a QR code or Data Matrix: 'square' (default), 'rounded', 'dot'.")]
	public string? ModuleShape { get; set; }

	/// <summary>Gets or sets a value indicating whether the text is written under a linear barcode.</summary>
	[Description("'barcode': write the text under a linear code (default true).")]
	public bool? ShowText { get; set; }

	/// <summary>Gets or sets the size of the logo of a QR code.</summary>
	[Description("'barcode': the size of the logo as a part of the code, 0.05 to 0.3 (default: as large as is safe).")]
	public float? LogoSize { get; set; }

	/// <summary>Gets or sets the source document of an image.</summary>
	[Description("'image': the id of the document to draw (any kind: raster, metafile or SVG, which stay vectors). 'barcode': a logo for the middle of a QR code. Also the texture of a 'texture' brush.")]
	public string? Source { get; set; }

	/// <summary>Gets or sets the source rectangle.</summary>
	[Description("'image': the part of the source to draw [x, y, width, height] in source pixels (default: all).")]
	public float[]? SrcRect { get; set; }

	/// <summary>Gets or sets the opacity.</summary>
	[Description("'image': opacity 0..1 (default 1).")]
	public float? Opacity { get; set; }

	/// <summary>Gets or sets the frame of the source.</summary>
	[Description("'image': the frame of a multi-frame source (default: its active frame).")]
	public int? Frame { get; set; }

	/// <summary>Gets or sets the color of a clear.</summary>
	[Description("'clear': the color (default 'transparent').")]
	public string? Color { get; set; }

	/// <summary>Gets or sets the translation.</summary>
	[Description("'transform': translate by [dx, dy].")]
	public float[]? Translate { get; set; }

	/// <summary>Gets or sets the rotation.</summary>
	[Description("'transform': rotate by this angle in degrees, clockwise, about 'origin' (default [0, 0]).")]
	public float? Rotate { get; set; }

	/// <summary>Gets or sets the scale.</summary>
	[Description("'transform': scale by [sx, sy] (or [s]) about 'origin'.")]
	public float[]? Scale { get; set; }

	/// <summary>Gets or sets the shear.</summary>
	[Description("'transform': shear by [shx, shy].")]
	public float[]? Shear { get; set; }

	/// <summary>Gets or sets the matrix.</summary>
	[Description("'transform': multiply by the matrix [m11, m12, m21, m22, dx, dy].")]
	public float[]? Matrix { get; set; }

	/// <summary>Gets or sets the origin of a rotation or scale.</summary>
	[Description("'transform': the point [x, y] that rotate and scale keep in place.")]
	public float[]? Origin { get; set; }

	/// <summary>Gets or sets a value indicating whether the transform is appended.</summary>
	[Description("'transform': apply after the current transform (in device space) instead of before it (default false).")]
	public bool? Append { get; set; }

	/// <summary>Gets or sets how a clip combines with the current clip.</summary>
	[Description("'clip': 'intersect' (default), 'replace', 'union', 'xor', 'exclude' (cut the shape out), 'complement'.")]
	public string? Combine { get; set; }

	/// <summary>Gets or sets antialiasing.</summary>
	[Description("'settings': antialias shapes (default true for new documents).")]
	public bool? Antialias { get; set; }

	/// <summary>Gets or sets the text rendering.</summary>
	[Description("'settings': text rendering: 'antialias' (default), 'antialiasGridFit', 'cleartype', 'gridFit', 'singleBit', 'system'.")]
	public string? TextRendering { get; set; }

	/// <summary>Gets or sets the interpolation.</summary>
	[Description("'settings': image scaling: 'nearest', 'bilinear', 'bicubic', 'highBilinear', 'highBicubic' (default).")]
	public string? Interpolation { get; set; }

	/// <summary>Gets or sets the compositing mode.</summary>
	[Description("'settings': 'over' (blend, default) or 'copy' (replace pixels, alpha included).")]
	public string? Compositing { get; set; }

	/// <summary>Gets or sets the pixel offset.</summary>
	[Description("'settings': 'half' (pixel centers at .5, default for new documents) or 'none'.")]
	public string? PixelOffset { get; set; }
}

/// <summary>
/// A brush: solid, linear or radial gradient, hatch or texture.
/// </summary>
[Description("A brush.")]
public sealed class BrushSpec
{
	/// <summary>Gets or sets the brush type.</summary>
	[Description("""
		'solid' color; 'linear' gradient from 'start' to 'end' (or 'rect' + 'angle') through 'colors' at 'positions';
		'radial' gradient filling the ellipse 'rect' from 'colors'[0] at 'center' (default: the middle) to the last color at the edge;
		'hatch' pattern 'hatch' in 'color' on 'background'; 'texture' tiles the document 'source' ('wrap', 'matrix').
		""")]
	public string Type { get; set; } = "solid";

	/// <summary>Gets or sets the color.</summary>
	[Description("'solid': the color; 'hatch': the pattern color.")]
	public string? Color { get; set; }

	/// <summary>Gets or sets the gradient colors.</summary>
	[Description("'linear'/'radial': the gradient colors (2 or more).")]
	public string[]? Colors { get; set; }

	/// <summary>Gets or sets the gradient positions.</summary>
	[Description("'linear'/'radial': the position 0..1 of each color (default: evenly spaced).")]
	public float[]? Positions { get; set; }

	/// <summary>Gets or sets the start point.</summary>
	[Description("'linear': the point [x, y] of the first color.")]
	public float[]? Start { get; set; }

	/// <summary>Gets or sets the end point.</summary>
	[Description("'linear': the point [x, y] of the last color.")]
	public float[]? End { get; set; }

	/// <summary>Gets or sets the rectangle.</summary>
	[Description("'linear' (with angle): the gradient rectangle [x, y, w, h]; 'radial': the ellipse [x, y, w, h].")]
	public float[]? Rect { get; set; }

	/// <summary>Gets or sets the angle.</summary>
	[Description("'linear' with rect: the gradient angle in degrees (0 = left to right, 90 = top to bottom).")]
	public float? Angle { get; set; }

	/// <summary>Gets or sets the center.</summary>
	[Description("'radial': the center point [x, y] (default: the middle of rect).")]
	public float[]? Center { get; set; }

	/// <summary>Gets or sets the hatch style.</summary>
	[Description("'hatch': the HatchStyle name, e.g. 'Horizontal', 'Vertical', 'Cross', 'DiagonalCross', 'ForwardDiagonal', 'BackwardDiagonal', 'SmallCheckerBoard', 'Percent50', 'DottedGrid', 'Weave', 'ZigZag'.")]
	public string? Hatch { get; set; }

	/// <summary>Gets or sets the background color.</summary>
	[Description("'hatch': the background color (default 'transparent').")]
	public string? Background { get; set; }

	/// <summary>Gets or sets the texture source.</summary>
	[Description("'texture': the id of the document to tile.")]
	public string? Source { get; set; }

	/// <summary>Gets or sets the wrap mode.</summary>
	[Description("'texture'/'linear': 'tile' (default), 'tileFlipX', 'tileFlipY', 'tileFlipXY', 'clamp' (texture only).")]
	public string? Wrap { get; set; }

	/// <summary>Gets or sets the brush transform.</summary>
	[Description("'texture'/'linear'/'radial': the brush transform [m11, m12, m21, m22, dx, dy].")]
	public float[]? Matrix { get; set; }
}

/// <summary>
/// A pen.
/// </summary>
[Description("A pen.")]
public sealed class PenSpec
{
	/// <summary>Gets or sets the color.</summary>
	[Description("The color (default 'black').")]
	public string? Color { get; set; }

	/// <summary>Gets or sets the width.</summary>
	[Description("The width (default 1).")]
	public float? Width { get; set; }

	/// <summary>Gets or sets the brush.</summary>
	[Description("Strokes with a brush instead of 'color'.")]
	public BrushSpec? Brush { get; set; }

	/// <summary>Gets or sets the dash style.</summary>
	[Description("'solid' (default), 'dash', 'dot', 'dashDot', 'dashDotDot'.")]
	public string? Dash { get; set; }

	/// <summary>Gets or sets the dash pattern.</summary>
	[Description("A custom dash pattern [dash, gap, dash, gap, ...] in multiples of the width.")]
	public float[]? DashPattern { get; set; }

	/// <summary>Gets or sets the dash offset.</summary>
	[Description("Where the dash pattern starts, in multiples of the width.")]
	public float? DashOffset { get; set; }

	/// <summary>Gets or sets the start cap.</summary>
	[Description("The cap of the start: 'flat' (default), 'square', 'round', 'triangle', 'arrow' (filled arrow head), 'roundAnchor', 'squareAnchor', 'diamondAnchor', 'arrowAnchor'.")]
	public string? StartCap { get; set; }

	/// <summary>Gets or sets the end cap.</summary>
	[Description("The cap of the end (same values as startCap).")]
	public string? EndCap { get; set; }

	/// <summary>Gets or sets the dash cap.</summary>
	[Description("The cap of the dashes: 'flat' (default), 'round', 'triangle'.")]
	public string? DashCap { get; set; }

	/// <summary>Gets or sets the line join.</summary>
	[Description("'miter' (default), 'bevel', 'round', 'miterClipped'.")]
	public string? Join { get; set; }

	/// <summary>Gets or sets the miter limit.</summary>
	[Description("The miter limit (default 10).")]
	public float? MiterLimit { get; set; }

	/// <summary>Gets or sets the alignment.</summary>
	[Description("'center' (default) or 'inset' (inside closed shapes).")]
	public string? Alignment { get; set; }

	/// <summary>Gets or sets the compound array.</summary>
	[Description("Parallel lines: pairs of [start, end] fractions 0..1 of the width, e.g. [0, 0.3, 0.7, 1].")]
	public float[]? Compound { get; set; }
}

/// <summary>
/// A pixel to write with <c>set_pixels</c>.
/// </summary>
[Description("A pixel.")]
public sealed class PixelSpec
{
	/// <summary>Gets or sets the x coordinate.</summary>
	[Description("The column.")]
	public int X { get; set; }

	/// <summary>Gets or sets the y coordinate.</summary>
	[Description("The row.")]
	public int Y { get; set; }

	/// <summary>Gets or sets the color.</summary>
	[Description("The color.")]
	public string Color { get; set; } = "black";
}
