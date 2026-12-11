// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>
/// Plays the records of an enhanced metafile ([MS-EMF]) onto an SDM <see cref="Graphics"/>: the record loop, the object
/// table (3.1.1.1), the device context state and the mapping of logical coordinates to the destination. EMF+ records
/// carried by EMR_COMMENT go to <see cref="EmfPlusPlayback"/>; in EMF+ files the EMF records are a fallback that is
/// only played after EmfPlusGetDC ([MS-EMFPLUS] 2.3.3.2).
/// </summary>
/// <remarks>
/// <para>
/// Coordinates go through the world transform (world to page space), the window/viewport mapping of the mapping mode
/// (page to reference device pixels), the mapping of the picture frame (in reference device pixels) onto the
/// destination rectangle, and the caller's world transform. Their product is set as the world transform of the
/// graphics while records draw.
/// </para>
/// <para>
/// GDI concepts defined in device pixels (cosmetic pens, hatch and pattern brushes, raster operations) use the pixels
/// of the target. Paths are kept in reference device pixels, as GDI keeps them in device space.
/// </para>
/// </remarks>
internal sealed partial class EmfPlayback : IDisposable
{
	private readonly Graphics graphics;
	private readonly EmfPlaybackReport report;
	private readonly EmfHeader header;
	private readonly Matrix3x2 refToTarget;
	private readonly Region baseClip;
	private readonly MetafileCompositor compositor;
	private readonly MetafileFontResolver fonts = new();
	private readonly EmfStockObjects stock = new();
	private readonly List<WmfObject?> objects = new();
	private readonly Stack<EmfDeviceContext> savedStates = new();
	private readonly int nestingDepth;
	private EmfDeviceContext dc = new();
	private bool transformDirty = true;
	private bool degenerate;
	private Matrix3x2 logicalToRef;
	private Matrix3x2 logicalToTarget;
	private GraphicsPath? path;
	private bool pathOpen;
	private EmfPlusPlayback? plus;
	private int plusRecordsSeen;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlayback"/> class: maps the frame onto
	/// <paramref name="destination"/> and clips the graphics to it. The caller saves and restores the graphics state
	/// and calls <see cref="Begin"/> before the first record.
	/// </summary>
	/// <param name="graphics">The target.</param>
	/// <param name="header">The header.</param>
	/// <param name="destination">The destination of the frame, in the world coordinates of <paramref name="graphics"/>.</param>
	/// <param name="report">The diagnostics.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in.</param>
	internal EmfPlayback(Graphics graphics, EmfHeader header, RectangleF destination, EmfPlaybackReport report, int nestingDepth)
	{
		this.graphics = graphics;
		this.header = header;
		this.report = report;
		this.nestingDepth = nestingDepth;
		RectangleF frame = header.PlaybackFrame;
		this.refToTarget = Matrix3x2.CreateTranslation(-frame.X, -frame.Y)
			* Matrix3x2.CreateScale(destination.Width / frame.Width, destination.Height / frame.Height)
			* Matrix3x2.CreateTranslation(destination.X, destination.Y)
			* graphics.TransformElementsCore;

		// Metafile drawing is clipped to the destination, under the caller's clip.
		graphics.IntersectClip(destination);
		this.baseClip = graphics.GetDeviceClip();
		this.compositor = new MetafileCompositor(graphics, report.Warn);
		this.dc.Font = this.stock.DefaultFont;
	}

	/// <summary>Gets the mapping of reference device pixels to target pixels.</summary>
	internal Matrix3x2 RefToTarget => this.refToTarget;

	/// <summary>Gets the clip of the caller (and the destination), in target pixels.</summary>
	internal Region BaseClip => this.baseClip;

	/// <summary>Gets the header.</summary>
	internal EmfHeader Header => this.header;

	/// <summary>Gets the nesting depth of the metafile.</summary>
	internal int NestingDepth => this.nestingDepth;

	/// <summary>Gets the font substitution of the playback.</summary>
	internal MetafileFontResolver Fonts => this.fonts;

	/// <summary>Gets the scale of logical units to target pixels along the x and y axes.</summary>
	private Vector2 DeviceScale
		=> new(new Vector2(this.logicalToTarget.M11, this.logicalToTarget.M12).Length(), new Vector2(this.logicalToTarget.M21, this.logicalToTarget.M22).Length());

	/// <summary>
	/// Gets a value indicating whether EMF records are skipped: in EMF+ files once EMF+ drawing started, except after
	/// EmfPlusGetDC.
	/// </summary>
	private bool DrawingSuppressed => this.plus is not null && this.plusRecordsSeen > 0 && !this.plus.GetDCActive;

	private FillMode CurrentFillMode => this.dc.PolyFillMode == 2 ? FillMode.Winding : FillMode.Alternate;

	/// <summary>
	/// Plays an enhanced metafile. Never throws for malformed data: a malformed record stops playback and keeps what
	/// was drawn. The graphics state is restored afterwards.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame, in the world coordinates of <paramref name="graphics"/>.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in.</param>
	/// <param name="parentReport">The report of the playback this metafile is nested in (it shares its record budget), or <see langword="null"/>.</param>
	/// <returns>The diagnostics of the playback.</returns>
	public static EmfPlaybackReport Play(ReadOnlySpan<byte> data, EmfHeader header, Graphics graphics, RectangleF destination, int nestingDepth, EmfPlaybackReport? parentReport = null)
	{
		EmfPlaybackReport report = new(parentReport);
		if (!CanPlay(header, destination, nestingDepth, out string? reason))
		{
			report.StopReason = reason;
			return report;
		}

		GraphicsState state = graphics.Save();
		try
		{
			using EmfPlayback playback = new(graphics, header, destination, report, nestingDepth);
			playback.Run(data, header.RecordsOffset);
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			report.StopReason ??= "Playback failed: " + e.GetType().Name + ": " + e.Message;
		}
		finally
		{
			graphics.Restore(state);
		}

		return report;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		HashSet<WmfObject> all = new(ReferenceEqualityComparer.Instance);
		foreach (WmfObject? o in this.objects)
		{
			if (o is not null)
			{
				all.Add(o);
			}
		}

		foreach (EmfDeviceContext state in this.savedStates.Append(this.dc))
		{
			all.Add(state.Pen);
			all.Add(state.Brush);
			all.Add(state.Font);
			state.DisposeRegions();
		}

		foreach (WmfObject o in all)
		{
			if (!this.stock.IsStock(o))
			{
				o.Dispose();
			}
		}

		this.stock.Dispose();
		this.path?.Dispose();
		this.plus?.Dispose();
		this.baseClip.Dispose();
		this.typographicFormat?.Dispose();
	}

	/// <summary>
	/// Returns whether a metafile can be played into <paramref name="destination"/>: not nested too deeply, with a
	/// frame and a destination that are not empty.
	/// </summary>
	/// <param name="header">The header.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in.</param>
	/// <param name="reason">Why the metafile is not played, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the metafile can be played.</returns>
	internal static bool CanPlay(EmfHeader header, RectangleF destination, int nestingDepth, out string? reason)
	{
		RectangleF frame = header.PlaybackFrame;
		reason = nestingDepth > EmfLimits.MaxNestingDepth
			? "Metafiles nested too deeply."
			: !(MathCompat.IsFinite(destination.X) && MathCompat.IsFinite(destination.Y) && MathCompat.IsFinite(destination.Width) && MathCompat.IsFinite(destination.Height))
				|| destination.Width == 0 || destination.Height == 0 || !(frame.Width > 0 && frame.Height > 0)
				? "Empty frame or destination."
				: null;
		return reason is null;
	}

	/// <summary>Prepares the playback of the records: the EMF+ player of an EMF+ metafile.</summary>
	internal void Begin()
	{
		if (this.header.IsEmfPlus)
		{
			this.plus ??= new EmfPlusPlayback(this.graphics, this, this.report);
		}
	}

	/// <summary>
	/// Plays one EMF record (not EMR_EOF). A record that fails, or a malformed EMF+ record it carries, stops the
	/// playback, as in <see cref="Play"/>: the reason is reported and <see langword="false"/> is returned.
	/// </summary>
	/// <param name="record">The record, Type and Size included.</param>
	/// <param name="start">The offset of the record in the metafile, for the diagnostics.</param>
	/// <returns><see langword="false"/> when playback stops.</returns>
	internal bool PlaySingle(in EmfRecord record, int start)
	{
		EmfRecordType kind = (EmfRecordType)record.Type;
		WmfRecordStatus status;
		try
		{
			status = this.PlayRecord(record);
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			this.report.StopReason = $"{kind} at offset {start}: {e.GetType().Name}: {e.Message}";
			this.report.Add(kind, WmfRecordStatus.Ignored);
			return false;
		}

		this.report.Add(kind, status);
		if (this.plus is { Stopped: true })
		{
			this.report.StopReason ??= this.plus.StopReason;
			return false;
		}

		return true;
	}

	/// <summary>
	/// Plays one EMF+ record of an EMF+ metafile, as if an EMR_COMMENT carried it alone. Ignored in a metafile without
	/// an EMF+ header. A malformed record stops the playback: <see langword="false"/> is returned.
	/// </summary>
	/// <param name="type">The EMF+ record type.</param>
	/// <param name="flags">The record flags.</param>
	/// <param name="data">The record data (after the 12-byte record header).</param>
	/// <returns><see langword="false"/> when playback stops.</returns>
	internal bool PlayPlusRecord(ushort type, ushort flags, ReadOnlySpan<byte> data)
	{
		if (this.plus is null)
		{
			return true;
		}

		int before = this.report.PlusRecordCount;
		this.plus.PlaySingle(type, flags, data);
		this.plusRecordsSeen += this.report.PlusRecordCount - before;
		if (this.plus.Stopped)
		{
			this.report.StopReason ??= this.plus.StopReason;
			return false;
		}

		return true;
	}

	private void Run(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length)
		{
			this.report.StopReason = "Invalid records offset.";
			return;
		}

		this.Begin();
		int position = offset;
		while (position <= data.Length - 8)
		{
			if (this.report.RecordBudgetExhausted)
			{
				this.report.StopReason = "Too many records.";
				return;
			}

			uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
			uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
			if (size < 8 || size > (uint)(data.Length - position))
			{
				this.report.StopReason = $"Malformed record size at offset {position}.";
				return;
			}

			this.report.CountRecord();
			EmfRecord record = new(type, data.Slice(position, (int)size));
			int start = position;
			position += (int)((size + 3) & ~3u);
			if ((EmfRecordType)type == EmfRecordType.Eof)
			{
				this.report.Add(EmfRecordType.Eof, WmfRecordStatus.Played);
				break;
			}

			if (!this.PlaySingle(record, start))
			{
				return;
			}
		}
	}

	private WmfRecordStatus PlayRecord(in EmfRecord r)
	{
		EmfRecordType type = (EmfRecordType)r.Type;
		if (type == EmfRecordType.Comment)
		{
			return this.Comment(r);
		}

		if (this.DrawingSuppressed)
		{
			// The EMF part of an EMF+ dual metafile is not played, state records included ([MS-EMFPLUS] 2.3.3.2: only
			// the EMF records after EmfPlusGetDC are); GDI+ draws those with the default pen, not one the EMF part
			// selected (real GDI+ 10.0.26100, corpus cases metafiles/*-emfplus-getdc).
			return WmfRecordStatus.Ignored;
		}

		switch (type)
		{
			case EmfRecordType.Header:
				return WmfRecordStatus.Ignored;

			// State records ([MS-EMF] 2.3.11).
			case EmfRecordType.SetBkMode:
				if (r.U32(8) is not (1 or 2))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.BkMode = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetBkColor:
				this.dc.BkColor = r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetTextColor:
				this.dc.TextColor = r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetTextAlign:
				this.dc.TextAlign = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetPolyFillMode:
				if (r.U32(8) is not (1 or 2))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.PolyFillMode = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetRop2:
				if (r.U32(8) is not (>= 1 and <= 16))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.Rop2 = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetStretchBltMode:
				if (r.U32(8) is not (>= 1 and <= 4))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.StretchMode = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetArcDirection:
				if (r.U32(8) is not (1 or 2))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.ArcDirection = (int)r.U32(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SetMiterLimit:
			{
				// The field is documented as an unsigned integer, but GDI writes a FLOAT.
				uint raw = r.U32(8);
				float limit = raw is > 0 and < 100000 ? raw : r.F32(8);
				if (!(limit >= 1 && limit < 100000))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.MiterLimit = limit;
				return WmfRecordStatus.Played;
			}

			case EmfRecordType.SetTextJustification:
				this.dc.BreakExtra = r.I32(8);
				this.dc.BreakCount = r.I32(12);
				return WmfRecordStatus.Played;
			case EmfRecordType.MoveToEx:
				this.dc.Position = r.PointL(8);
				this.path?.StartFigure();
				return WmfRecordStatus.Played;
			case EmfRecordType.SetBrushOrgEx:
				this.dc.BrushOrigin = r.PointL(8);
				return WmfRecordStatus.Played;
			case EmfRecordType.SaveDC:
				return this.SaveDC();
			case EmfRecordType.RestoreDC:
				return this.RestoreDC(r.I32(8));
			case EmfRecordType.SetLayout:
				if ((r.U32(8) & 1) != 0)
				{
					this.report.Warn("EMR_SETLAYOUT LAYOUT_RTL (mirrored drawing) is not supported.");
				}

				return WmfRecordStatus.Ignored;
			case EmfRecordType.SetMapperFlags:
			case EmfRecordType.SetIcmMode:
			case EmfRecordType.CreateColorSpace:
			case EmfRecordType.CreateColorSpaceW:
			case EmfRecordType.SetColorSpace:
			case EmfRecordType.DeleteColorSpace:
			case EmfRecordType.SetIcmProfileA:
			case EmfRecordType.SetIcmProfileW:
			case EmfRecordType.ColorMatchToTargetW:
			case EmfRecordType.ColorCorrectPalette:
			case EmfRecordType.SetColorAdjustment:
			case EmfRecordType.PixelFormat:
			case EmfRecordType.GlsRecord:
			case EmfRecordType.GlsBoundedRecord:
			case EmfRecordType.DrawEscape:
			case EmfRecordType.ExtEscape:
			case EmfRecordType.NamedEscape:
			case EmfRecordType.ForceUfiMapping:
			case EmfRecordType.SetLinkedUfis:
				// Colour management, colour adjustment (halftoning on printers), OpenGL, printer escapes and font mapping
				// hints: no effect on the picture.
				return WmfRecordStatus.Ignored;

			// Mapping and transforms ([MS-EMF] 2.3.11, 2.3.12).
			case EmfRecordType.SetMapMode:
				if (r.U32(8) is not (>= 1 and <= 8))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.MapMode = (int)r.U32(8);
				return this.MappingChanged();
			case EmfRecordType.SetWindowOrgEx:
				this.dc.WindowOrg = r.PointL(8);
				return this.MappingChanged();
			case EmfRecordType.SetViewportOrgEx:
				this.dc.ViewportOrg = r.PointL(8);
				return this.MappingChanged();
			case EmfRecordType.SetWindowExtEx:
			{
				Vector2 ext = r.PointL(8);
				if (ext.X == 0 || ext.Y == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.WindowExt = ext;
				return this.MappingChanged();
			}

			case EmfRecordType.SetViewportExtEx:
			{
				Vector2 ext = r.PointL(8);
				if (ext.X == 0 || ext.Y == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.ViewportExt = ext;
				return this.MappingChanged();
			}

			case EmfRecordType.ScaleViewportExtEx:
			case EmfRecordType.ScaleWindowExtEx:
			{
				int xNum = r.I32(8), xDenom = r.I32(12), yNum = r.I32(16), yDenom = r.I32(20);
				if (xNum == 0 || xDenom == 0 || yNum == 0 || yDenom == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				Vector2 scale = new((float)xNum / xDenom, (float)yNum / yDenom);
				if (type == EmfRecordType.ScaleWindowExtEx)
				{
					this.dc.WindowExt *= scale;
				}
				else
				{
					this.dc.ViewportExt *= scale;
				}

				return this.MappingChanged();
			}

			case EmfRecordType.SetWorldTransform:
			{
				Matrix3x2 m = r.XForm(8);
				if (!IsUsable(m))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.World = m;
				return this.MappingChanged();
			}

			case EmfRecordType.ModifyWorldTransform:
				return this.ModifyWorldTransform(r.XForm(8), r.U32(32));

			// Objects ([MS-EMF] 2.3.7, 2.3.8).
			case EmfRecordType.CreatePen:
				return this.CreateObject(r.U32(8), new EmfPen { Style = (int)r.U32(12), Width = r.I32(16), Color = r.U32(24), IsLogPen = true });
			case EmfRecordType.ExtCreatePen:
				return this.CreateObject(r.U32(8), this.ReadExtPen(r));
			case EmfRecordType.CreateBrushIndirect:
				return this.CreateObject(r.U32(8), ReadLogBrush(r));
			case EmfRecordType.CreateMonoBrush:
			case EmfRecordType.CreateDIBPatternBrushPt:
				return this.CreateObject(r.U32(8), this.ReadPatternBrush(r));
			case EmfRecordType.ExtCreateFontIndirectW:
				return this.CreateObject(r.U32(8), ReadFont(r));
			case EmfRecordType.CreatePalette:
				return this.CreateObject(r.U32(8), ReadPalette(r, 16, r.U16(14)));
			case EmfRecordType.SelectObject:
				return this.SelectObject(r.U32(8));
			case EmfRecordType.DeleteObject:
				return this.DeleteObject(r.U32(8));
			case EmfRecordType.SelectPalette:
				return this.SelectObject(r.U32(8));
			case EmfRecordType.RealizePalette:
				return WmfRecordStatus.Played;
			case EmfRecordType.SetPaletteEntries:
				return this.SetPaletteEntries(r);
			case EmfRecordType.ResizePalette:
				return this.ResizePalette(r.U32(8), r.U32(12));

			// Clipping ([MS-EMF] 2.3.2).
			case EmfRecordType.IntersectClipRect:
				return this.ClipRect(r.RectL(8), exclude: false);
			case EmfRecordType.ExcludeClipRect:
				return this.ClipRect(r.RectL(8), exclude: true);
			case EmfRecordType.OffsetClipRgn:
				return this.OffsetClip(r.PointL(8));
			case EmfRecordType.ExtSelectClipRgn:
				return this.ExtSelectClipRgn(r);
			case EmfRecordType.SetMetaRgn:
				return this.SetMetaRegion();
			case EmfRecordType.SelectClipPath:
				return this.SelectClipPath((int)r.U32(8));

			// Paths ([MS-EMF] 2.3.10).
			case EmfRecordType.BeginPath:
				this.path?.Dispose();
				this.path = new GraphicsPath();
				this.pathOpen = true;
				return WmfRecordStatus.Played;
			case EmfRecordType.EndPath:
				if (!this.pathOpen)
				{
					return WmfRecordStatus.Ignored;
				}

				this.pathOpen = false;
				return WmfRecordStatus.Played;
			case EmfRecordType.AbortPath:
				this.path?.Dispose();
				this.path = null;
				this.pathOpen = false;
				return WmfRecordStatus.Played;
			case EmfRecordType.CloseFigure:
				if (!this.pathOpen || this.path is null)
				{
					return WmfRecordStatus.Ignored;
				}

				this.path.CloseFigure();
				return WmfRecordStatus.Played;
			case EmfRecordType.FillPath:
				return this.DrawPath(fill: true, stroke: false);
			case EmfRecordType.StrokePath:
				return this.DrawPath(fill: false, stroke: true);
			case EmfRecordType.StrokeAndFillPath:
				return this.DrawPath(fill: true, stroke: true);
			case EmfRecordType.FlattenPath:
				if (this.pathOpen || this.path is null)
				{
					return WmfRecordStatus.Ignored;
				}

				this.path.Flatten();
				return WmfRecordStatus.Played;
			case EmfRecordType.WidenPath:
				return this.WidenPath();

			// Drawing ([MS-EMF] 2.3.5).
			case EmfRecordType.LineTo:
				return this.LineTo(r.PointL(8));
			case EmfRecordType.Rectangle:
				return this.Rectangle(Ltrb(r.RectL(8)));
			case EmfRecordType.Ellipse:
				return this.Ellipse(Ltrb(r.RectL(8)));
			case EmfRecordType.RoundRect:
				return this.RoundRect(Ltrb(r.RectL(8)), r.I32(24), r.I32(28));
			case EmfRecordType.Arc:
			case EmfRecordType.ArcTo:
			case EmfRecordType.Chord:
			case EmfRecordType.Pie:
				return this.ArcLike(type, Ltrb(r.RectL(8)), r.PointL(24), r.PointL(32));
			case EmfRecordType.AngleArc:
				return this.AngleArc(r.PointL(8), r.U32(16), r.F32(20), r.F32(24));
			case EmfRecordType.PolyBezier:
			case EmfRecordType.Polygon:
			case EmfRecordType.Polyline:
			case EmfRecordType.PolyBezierTo:
			case EmfRecordType.PolylineTo:
				return this.Poly(type, ReadPoints(r, 28, r.U32(24), small: false));
			case EmfRecordType.PolyBezier16:
			case EmfRecordType.Polygon16:
			case EmfRecordType.Polyline16:
			case EmfRecordType.PolyBezierTo16:
			case EmfRecordType.PolylineTo16:
				return this.Poly(type, ReadPoints(r, 28, r.U32(24), small: true));
			case EmfRecordType.PolyPolyline:
			case EmfRecordType.PolyPolygon:
				return this.PolyPoly(r, closed: type == EmfRecordType.PolyPolygon, small: false);
			case EmfRecordType.PolyPolyline16:
			case EmfRecordType.PolyPolygon16:
				return this.PolyPoly(r, closed: type == EmfRecordType.PolyPolygon16, small: true);
			case EmfRecordType.PolyDraw:
			case EmfRecordType.PolyDraw16:
				return this.PolyDraw(r, small: type == EmfRecordType.PolyDraw16);
			case EmfRecordType.SetPixelV:
				return this.SetPixel(r.PointL(8), r.U32(16));
			case EmfRecordType.ExtFloodFill:
				return this.FloodFill(r.PointL(8), r.U32(16), surface: r.U32(20) == 1);

			// Regions ([MS-EMF] 2.3.5).
			case EmfRecordType.FillRgn:
				return this.FillRgn(r);
			case EmfRecordType.FrameRgn:
				return this.FrameRgn(r);
			case EmfRecordType.InvertRgn:
				return this.InvertRgn(r);
			case EmfRecordType.PaintRgn:
				return this.PaintRgn(r);

			// Text ([MS-EMF] 2.3.5).
			case EmfRecordType.ExtTextOutA:
			case EmfRecordType.ExtTextOutW:
				return this.ExtTextOut(r, 36, wide: type == EmfRecordType.ExtTextOutW, r.U32(24));
			case EmfRecordType.PolyTextOutA:
			case EmfRecordType.PolyTextOutW:
				return this.PolyTextOut(r, wide: type == EmfRecordType.PolyTextOutW);
			case EmfRecordType.SmallTextOut:
				return this.SmallTextOut(r);

			// Bitmaps ([MS-EMF] 2.3.1).
			case EmfRecordType.BitBlt:
			case EmfRecordType.StretchBlt:
				return this.BitBlt(r, stretch: type == EmfRecordType.StretchBlt);
			case EmfRecordType.MaskBlt:
				return this.MaskBlt(r);
			case EmfRecordType.PlgBlt:
				return this.PlgBlt(r);
			case EmfRecordType.SetDIBitsToDevice:
				return this.SetDIBitsToDevice(r);
			case EmfRecordType.StretchDIBits:
				return this.StretchDIBits(r);
			case EmfRecordType.AlphaBlend:
				return this.AlphaBlend(r);
			case EmfRecordType.TransparentBlt:
				return this.TransparentBlt(r);
			case EmfRecordType.GradientFill:
				return this.GradientFill(r);

			default:
				this.report.Warn($"Unknown record type {r.Type}.");
				return WmfRecordStatus.Ignored;
		}
	}

	private static bool IsUsable(Matrix3x2 m)
		=> MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
			&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32) && MathF.Abs(m.GetDeterminant()) > 1e-20f;

	private WmfRecordStatus Comment(in EmfRecord r)
	{
		// EMR_COMMENT: DataSize, then the data; EMF+ records follow the "EMF+" identifier ([MS-EMFPLUS] 2.3.1).
		if (r.Length < 16)
		{
			return WmfRecordStatus.Ignored;
		}

		uint dataSize = r.U32(8);
		ReadOnlySpan<byte> payload = r.Slice(12, Math.Min(dataSize, (uint)(r.Length - 12)));
		if (payload.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(payload) == EmfHeader.EmfPlusIdentifier)
		{
			if (this.plus is null)
			{
				this.report.Warn("EMF+ records in a metafile without an EMF+ header are ignored.");
				return WmfRecordStatus.Ignored;
			}

			int before = this.report.PlusRecordCount;
			this.plus.Play(payload[4..]);
			this.plusRecordsSeen += this.report.PlusRecordCount - before;
			return WmfRecordStatus.Played;
		}

		// EMR_COMMENT_PUBLIC (GDIC: groups, embedded Windows metafiles, multiple formats) and private data: no effect.
		return WmfRecordStatus.Ignored;
	}

	private WmfRecordStatus MappingChanged()
	{
		this.transformDirty = true;
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus ModifyWorldTransform(Matrix3x2 m, uint mode)
	{
		Matrix3x2 world = this.dc.World;
		Matrix3x2 result = mode switch
		{
			1 => Matrix3x2.Identity,
			2 => m * world, // MWT_LEFTMULTIPLY
			3 => world * m, // MWT_RIGHTMULTIPLY
			4 => m, // MWT_SET
			_ => world,
		};

		if (mode is < 1 or > 4 || !IsUsable(result))
		{
			return WmfRecordStatus.Ignored;
		}

		this.dc.World = result;
		return this.MappingChanged();
	}

	private WmfRecordStatus SaveDC()
	{
		if (this.savedStates.Count >= EmfLimits.MaxSavedStates)
		{
			this.report.Warn("Too many nested EMR_SAVEDC records.");
			return WmfRecordStatus.Ignored;
		}

		this.savedStates.Push(this.dc.Clone());
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus RestoreDC(int n)
	{
		// Negative: relative to the current state; positive: the n-th saved state (1 is the first SaveDC).
		int pops = n < 0 ? -n : this.savedStates.Count - n + 1;
		if (n == 0 || pops <= 0 || pops > this.savedStates.Count)
		{
			return WmfRecordStatus.Ignored;
		}

		EmfDeviceContext restored = this.dc;
		for (int i = 0; i < pops; i++)
		{
			if (!ReferenceEquals(restored, this.dc))
			{
				restored.DisposeRegions();
			}

			restored = this.savedStates.Pop();
		}

		this.dc.DisposeRegions();
		this.dc = restored;
		this.transformDirty = true;
		this.ApplyClip();
		return WmfRecordStatus.Played;
	}

	/// <summary>Updates the world transform of the graphics to the current logical mapping.</summary>
	/// <returns><c>false</c> when the mapping is degenerate (nothing can be drawn).</returns>
	private bool EnsureTransform()
	{
		if (this.transformDirty)
		{
			this.logicalToRef = this.dc.World * this.PageToDevice();
			this.logicalToTarget = this.logicalToRef * this.refToTarget;
			this.degenerate = !IsUsable(this.logicalToTarget);
			this.transformDirty = false;
		}

		if (!this.degenerate)
		{
			this.graphics.TransformElementsCore = this.logicalToTarget;
		}

		return !this.degenerate;
	}

	/// <summary>Returns the mapping of page space to reference device pixels of the current mapping mode.</summary>
	private Matrix3x2 PageToDevice()
	{
		EmfDeviceContext d = this.dc;
		float sx, sy;
		switch (d.MapMode)
		{
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
			{
				// The metric modes: fixed units, y axis up.
				float perInch = d.MapMode switch { 2 => 254f, 3 => 2540f, 4 => 100f, 5 => 1000f, _ => 1440f };
				sx = this.header.DpiX / perInch;
				sy = -this.header.DpiY / perInch;
				break;
			}

			case EmfDeviceContext.MapModeIsotropic:
			case EmfDeviceContext.MapModeAnisotropic:
			{
				sx = d.ViewportExt.X / d.WindowExt.X;
				sy = d.ViewportExt.Y / d.WindowExt.Y;
				if (d.MapMode == EmfDeviceContext.MapModeIsotropic)
				{
					float s = MathF.Min(MathF.Abs(sx), MathF.Abs(sy));
					sx = MathF.CopySign(s, sx);
					sy = MathF.CopySign(s, sy);
				}

				break;
			}

			default:
				sx = sy = 1;
				break;
		}

		return Matrix3x2.CreateTranslation(-d.WindowOrg) * Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateTranslation(d.ViewportOrg);
	}

	private WmfObject? GetObject(uint index)
	{
		if ((index & 0x80000000) != 0)
		{
			return this.stock.Get(index & 0x7FFFFFFF);
		}

		return index < (uint)this.objects.Count ? this.objects[(int)index] : null;
	}

	private WmfRecordStatus CreateObject(uint index, WmfObject? created)
	{
		created ??= new WmfPlaceholderObject(0);
		if (index == 0 || index >= EmfLimits.MaxObjects)
		{
			created.Dispose();
			this.report.Warn("An object index is outside of the object table.");
			return WmfRecordStatus.Ignored;
		}

		while (this.objects.Count <= index)
		{
			this.objects.Add(null);
		}

		WmfObject? previous = this.objects[(int)index];
		this.objects[(int)index] = created;
		if (previous is not null)
		{
			this.Release(previous);
		}

		if (created is WmfPlaceholderObject)
		{
			this.report.Warn("An object could not be decoded; a placeholder keeps its slot.");
			return WmfRecordStatus.Ignored;
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus SelectObject(uint index)
	{
		switch (this.GetObject(index))
		{
			case EmfPen pen:
				this.dc.Pen = pen;
				return WmfRecordStatus.Played;
			case WmfBrush brush:
				this.dc.Brush = brush;
				return WmfRecordStatus.Played;
			case WmfFont font:
				this.dc.Font = font;
				return WmfRecordStatus.Played;
			case WmfPalette palette:
				this.dc.Palette = palette;
				return WmfRecordStatus.Played;
			default:
				if (index == 0x8000000F)
				{
					// DEFAULT_PALETTE.
					this.dc.Palette = null;
					return WmfRecordStatus.Played;
				}

				return WmfRecordStatus.Ignored;
		}
	}

	private WmfRecordStatus DeleteObject(uint index)
	{
		if ((index & 0x80000000) != 0 || index >= (uint)this.objects.Count || this.objects[(int)index] is not WmfObject o)
		{
			return WmfRecordStatus.Ignored;
		}

		this.objects[(int)index] = null;
		this.Release(o);
		return WmfRecordStatus.Played;
	}

	/// <summary>Disposes an object removed from the table unless a device context still selects it, as in GDI.</summary>
	private void Release(WmfObject o)
	{
		bool inUse = IsSelected(this.dc, o);
		foreach (EmfDeviceContext state in this.savedStates)
		{
			inUse |= IsSelected(state, o);
		}

		if (!inUse && !this.stock.IsStock(o))
		{
			o.Dispose();
		}

		static bool IsSelected(EmfDeviceContext state, WmfObject o)
			=> ReferenceEquals(state.Pen, o) || ReferenceEquals(state.Brush, o) || ReferenceEquals(state.Font, o) || ReferenceEquals(state.Palette, o);
	}

	private static WmfBrush ReadLogBrush(in EmfRecord r)
	{
		// LogBrush32 ([MS-EMF] 2.2.12): BrushStyle, Color, BrushHatch.
		int style = (int)r.U32(12);
		uint color = r.U32(16);
		int hatch = (int)r.U32(20);
		return style switch
		{
			1 => new WmfBrush(1, 0, 0, null),
			2 when hatch is >= 0 and <= 5 => new WmfBrush(2, color, hatch, null),
			_ => new WmfBrush(0, color, 0, null),
		};
	}

	private WmfObject? ReadPatternBrush(in EmfRecord r)
	{
		// EMR_CREATEMONOBRUSH / EMR_CREATEDIBPATTERNBRUSHPT: ihBrush, Usage, offBmi, cbBmi, offBits, cbBits.
		uint usage = r.U32(12);
		byte[] dib = PackDib(r, r.U32(16), r.U32(20), r.U32(24), r.U32(28));
		bool mono = r.Type == (uint)EmfRecordType.CreateMonoBrush;
		WmfRaster? raster = WmfDib.Decode(dib, mono ? WmfDib.DibRgbColors : (int)Math.Min(usage, 2u), this.dc.Palette, out _);
		if (raster is null)
		{
			return null;
		}

		if (mono)
		{
			// A monochrome pattern takes the text colour (0 bits) and the background colour (1 bits) when used.
			int[] bits = new int[raster.Pixels.Length];
			for (int i = 0; i < bits.Length; i++)
			{
				bits[i] = (raster.Pixels[i] & 0xFFFFFF) == 0 ? 0 : 1;
			}

			raster = new WmfRaster(raster.Width, raster.Height, bits, isMonochrome: true);
		}

		return new WmfBrush(5, 0, 0, raster);
	}

	private WmfObject ReadExtPen(in EmfRecord r)
	{
		// EMR_EXTCREATEPEN: ihPen, offBmi, cbBmi, offBits, cbBits, LogPenEx ([MS-EMF] 2.2.20): PenStyle, Width,
		// BrushStyle, ColorRef, BrushHatch, NumStyleEntries, StyleEntry[].
		int style = (int)r.U32(28);
		uint width = r.U32(32);
		int brushStyle = (int)r.U32(36);
		uint color = r.U32(40);
		int hatch = (int)r.U32(44);
		uint entries = r.U32(48);
		float[]? user = null;
		if ((style & 0x0F) == 7 && entries > 0)
		{
			if (entries > EmfLimits.MaxPatternEntries)
			{
				throw new EmfFormatException("Too many style entries.");
			}

			user = new float[entries];
			for (int i = 0; i < entries; i++)
			{
				user[i] = r.U32(52 + (i * 4));
			}
		}

		WmfRaster? pattern = null;
		if (brushStyle is 3 or 5 or 6 && r.U32(16) > 0)
		{
			pattern = WmfDib.Decode(PackDib(r, r.U32(12), r.U32(16), r.U32(20), r.U32(24)), brushStyle == 6 ? (int)Math.Min((uint)hatch, 2u) : 0, this.dc.Palette, out _);
		}

		return new EmfPen
		{
			Style = style,
			Width = Math.Min(width, 1u << 24),
			Color = color,
			BrushStyle = brushStyle,
			Hatch = hatch,
			UserStyle = user,
			Pattern = pattern,
		};
	}

	private static WmfFont ReadFont(in EmfRecord r)
	{
		// LogFont ([MS-EMF] 2.2.13) at offset 12: Height, Width, Escapement, Orientation, Weight, Italic, Underline,
		// StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily, FaceName (32 UTF-16 characters).
		ReadOnlySpan<byte> name = r.Slice(40, 64);
		string face = System.Text.Encoding.Unicode.GetString(name);
		int end = face.IndexOf('\0', StringComparison.Ordinal);
		if (end >= 0)
		{
			face = face[..end];
		}

		ReadOnlySpan<byte> flags = r.Slice(32, 8);
		return new WmfFont
		{
			Height = r.I32(12),
			Width = r.I32(16),
			Escapement = r.I32(20),
			Orientation = r.I32(24),
			Weight = r.I32(28),
			Italic = flags[0] != 0,
			Underline = flags[1] != 0,
			StrikeOut = flags[2] != 0,
			CharSet = flags[3],
			PitchAndFamily = flags[7],
			Face = face.Trim(),
		};
	}

	private static WmfPalette ReadPalette(in EmfRecord r, int offset, int count)
	{
		// LogPaletteEntry: Reserved, Blue, Green, Red ([MS-EMF] 2.2.18).
		count = Math.Min(count, WmfLimits.MaxPaletteEntries);
		count = Math.Max(0, Math.Min(count, (r.Length - offset) / 4));
		uint[] entries = new uint[count];
		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> e = r.Slice(offset + (i * 4), 4);
			entries[i] = e[3] | ((uint)e[2] << 8) | ((uint)e[1] << 16);
		}

		return new WmfPalette(entries);
	}

	private WmfRecordStatus SetPaletteEntries(in EmfRecord r)
	{
		if (this.GetObject(r.U32(8)) is not WmfPalette palette)
		{
			return WmfRecordStatus.Ignored;
		}

		uint start = r.U32(12);
		WmfPalette entries = ReadPalette(r, 20, (int)Math.Min(r.U32(16), (uint)WmfLimits.MaxPaletteEntries));
		for (int i = 0; i < entries.Entries.Length && start + i < palette.Entries.Length; i++)
		{
			palette.Entries[start + i] = entries.Entries[i];
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus ResizePalette(uint index, uint count)
	{
		if (this.GetObject(index) is not WmfPalette palette || count > WmfLimits.MaxPaletteEntries)
		{
			return WmfRecordStatus.Ignored;
		}

		uint[] entries = palette.Entries;
		Array.Resize(ref entries, (int)count);
		palette.Entries = entries;
		return WmfRecordStatus.Played;
	}

	/// <summary>Builds a packed DIB (header and colour table, then bits) from the offset and size fields of a record.</summary>
	private static byte[] PackDib(in EmfRecord r, uint offBmi, uint cbBmi, uint offBits, uint cbBits)
	{
		ReadOnlySpan<byte> bmi = r.Range(offBmi, cbBmi);
		ReadOnlySpan<byte> bits = r.Range(offBits, cbBits);
		byte[] dib = new byte[bmi.Length + bits.Length];
		bmi.CopyTo(dib);
		bits.CopyTo(dib.AsSpan(bmi.Length));
		return dib;
	}

	private static RectangleF Ltrb((int Left, int Top, int Right, int Bottom) r)
		=> RectangleF.FromLTRB(Math.Min(r.Left, r.Right), Math.Min(r.Top, r.Bottom), Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));

	private static PointF[] ReadPoints(in EmfRecord r, int offset, uint count, bool small)
	{
		int size = small ? 4 : 8;
		if (count > EmfLimits.MaxPoints || offset + ((long)count * size) > r.Length)
		{
			throw new EmfFormatException("Invalid point count.");
		}

		PointF[] points = new PointF[count];
		for (int i = 0; i < points.Length; i++)
		{
			int o = offset + (i * size);
			points[i] = small ? new PointF(r.I16(o), r.I16(o + 2)) : new PointF(r.I32(o), r.I32(o + 4));
		}

		return points;
	}
}
