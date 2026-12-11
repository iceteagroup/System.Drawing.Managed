// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// Plays the records of a Windows Metafile ([MS-WMF]) onto an SDM <see cref="Graphics"/>: the record loop, the
/// object table (3.1.4.1), the device context state and the mapping of logical coordinates to the destination
/// (3.1.3). The drawing, text, bitmap and region records are in the other parts of this class.
/// </summary>
/// <remarks>
/// <para>
/// Coordinates go through three mappings: the window/viewport mapping of the device context (logical units to
/// "frame" units, the units of <see cref="WmfHeader.Bounds"/>), the frame to the destination rectangle, and the
/// caller's world transform. Their product is set as the world transform of the graphics while records draw.
/// </para>
/// <para>
/// GDI concepts that are defined in device pixels (cosmetic pens, hatch and pattern brushes, raster operations)
/// use the pixels of the target. Text stays upright in frame space, as GDI keeps it upright on the device.
/// </para>
/// </remarks>
internal sealed partial class WmfPlayback : IDisposable
{
	private readonly Graphics graphics;
	private readonly WmfPlaybackReport report;
	private readonly EmfPlaybackReport? sharedBudget;
	private readonly RectangleF frame;
	private readonly int unitsPerInch;
	private readonly Matrix3x2 frameToDevice;
	private readonly Region baseClip;
	private readonly List<WmfObject?> objects = new();
	private readonly Stack<WmfDeviceContext> savedStates = new();
	private readonly MetafileFontResolver fonts = new();
	private WmfDeviceContext dc = new();
	private int firstFree;
	private bool transformDirty = true;
	private bool degenerate;
	private Matrix3x2 logicalToDevice;
	private WmfEmbeddedEmfAssembler? embeddedEmf;

	/// <summary>
	/// Initializes a new instance of the <see cref="WmfPlayback"/> class: maps <paramref name="frame"/> onto
	/// <paramref name="destination"/> and clips the graphics to it. The caller saves and restores the graphics state.
	/// </summary>
	/// <param name="graphics">The target.</param>
	/// <param name="frame">The frame of the metafile (see <see cref="TryGetFrame"/>).</param>
	/// <param name="unitsPerInch">The logical units per inch of the metafile.</param>
	/// <param name="destination">The destination of the frame, in the world coordinates of <paramref name="graphics"/>.</param>
	/// <param name="report">The diagnostics.</param>
	/// <param name="sharedBudget">
	/// The report of the EMF/EMF+ playback this metafile is nested in, whose record budget its records are charged
	/// to, or <see langword="null"/> for a metafile that is not nested.
	/// </param>
	internal WmfPlayback(Graphics graphics, RectangleF frame, int unitsPerInch, RectangleF destination, WmfPlaybackReport report, EmfPlaybackReport? sharedBudget = null)
	{
		this.graphics = graphics;
		this.report = report;
		this.sharedBudget = sharedBudget;
		this.frame = frame;
		this.unitsPerInch = unitsPerInch > 0 ? unitsPerInch : 1440;
		this.frameToDevice = Matrix3x2.CreateTranslation(-frame.X, -frame.Y)
			* Matrix3x2.CreateScale(destination.Width / frame.Width, destination.Height / frame.Height)
			* Matrix3x2.CreateTranslation(destination.X, destination.Y)
			* graphics.TransformElementsCore;

		// Metafile drawing is clipped to the destination, under the caller's clip.
		graphics.IntersectClip(destination);
		this.baseClip = graphics.GetDeviceClip();

		// By default the window and the viewport are the frame (the identity mapping).
		Vector2 origin = new(frame.X, frame.Y), size = new(frame.Width, frame.Height);
		this.dc.WindowOrg = this.dc.ViewportOrg = origin;
		this.dc.WindowExt = this.dc.ViewportExt = size;
	}

	/// <summary>Gets the scale of logical units to device pixels along the x and y axes.</summary>
	private Vector2 DeviceScale
		=> new(new Vector2(this.logicalToDevice.M11, this.logicalToDevice.M12).Length(), new Vector2(this.logicalToDevice.M21, this.logicalToDevice.M22).Length());

	private FillMode CurrentFillMode => this.dc.PolyFillMode == 2 ? FillMode.Winding : FillMode.Alternate;

	/// <summary>
	/// Plays a metafile. Never throws for malformed data: a malformed record stops playback and keeps what was drawn.
	/// The graphics state is restored afterwards.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame, in the world coordinates of <paramref name="graphics"/>.</param>
	/// <param name="sharedBudget">The report of the EMF/EMF+ playback the metafile is nested in, or <see langword="null"/>.</param>
	/// <returns>The diagnostics of the playback.</returns>
	public static WmfPlaybackReport Play(ReadOnlySpan<byte> data, WmfHeader header, Graphics graphics, RectangleF destination, EmfPlaybackReport? sharedBudget = null)
	{
		WmfPlaybackReport report = new();
		if (!TryGetFrame(data, header, destination, out RectangleF frame))
		{
			report.StopReason = "Empty frame or destination.";
			return report;
		}

		GraphicsState state = graphics.Save();
		try
		{
			using WmfPlayback playback = new(graphics, frame, header.UnitsPerInch, destination, report, sharedBudget);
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

		foreach (WmfDeviceContext state in this.savedStates.Append(this.dc))
		{
			all.Add(state.Pen);
			all.Add(state.Brush);
			all.Add(state.Font);
			state.Clip?.Dispose();
		}

		foreach (WmfObject o in all)
		{
			if (o != WmfPen.Default && o != WmfBrush.Default)
			{
				o.Dispose();
			}
		}

		this.baseClip.Dispose();
		this.typographicFormat?.Dispose();
	}

	/// <summary>
	/// Returns the frame a metafile is played with (its bounds, or the inferred ones for a metafile without bounds), or
	/// <see langword="false"/> when the frame or the destination is empty and nothing is drawn.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="frame">The frame, in logical units.</param>
	/// <returns><see langword="true"/> when the metafile can be played.</returns>
	internal static bool TryGetFrame(ReadOnlySpan<byte> data, WmfHeader header, RectangleF destination, out RectangleF frame)
	{
		frame = header.Bounds;
		if (frame.Width <= 0 || frame.Height <= 0)
		{
			frame = WmfFrameInference.InferBounds(data, header.RecordsOffset);
		}

		return MathCompat.IsFinite(destination.X) && MathCompat.IsFinite(destination.Y) && MathCompat.IsFinite(destination.Width) && MathCompat.IsFinite(destination.Height)
			&& destination.Width != 0 && destination.Height != 0 && frame.Width > 0 && frame.Height > 0;
	}

	/// <summary>
	/// Plays one record (not META_EOF). A record that fails stops the playback, as in <see cref="Play"/>: the reason
	/// is reported and <see langword="false"/> is returned.
	/// </summary>
	/// <param name="function">The record function.</param>
	/// <param name="parameters">The parameter bytes (after RecordSize and RecordFunction).</param>
	/// <param name="offset">The offset of the record in the metafile, for the diagnostics.</param>
	/// <returns><see langword="false"/> when the record failed and playback stops.</returns>
	internal bool PlaySingle(ushort function, ReadOnlySpan<byte> parameters, int offset)
	{
		WmfRecordType type = (WmfRecordType)function;
		WmfRecordStatus status;
		try
		{
			status = this.PlayRecord(new WmfRecord(function, parameters));
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			this.report.StopReason = $"{type} at offset {offset}: {e.GetType().Name}: {e.Message}";
			return false;
		}

		this.report.Add(type, status);
		return true;
	}

	private void Run(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length)
		{
			this.report.StopReason = "Invalid records offset.";
			return;
		}

		int position = offset;
		while (position <= data.Length - 6)
		{
			if (this.report.RecordCount >= WmfLimits.MaxRecords || this.sharedBudget?.RecordBudgetExhausted == true)
			{
				this.report.StopReason = "Too many records.";
				return;
			}

			uint words = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
			ushort function = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 4)..]);
			if (words < 3 || words > (uint)(data.Length - position) / 2)
			{
				this.report.StopReason = $"Malformed record size at offset {position}.";
				return;
			}

			this.report.RecordCount++;
			this.sharedBudget?.CountNestedWmfRecord();
			int start = position;
			position += (int)words * 2;
			if ((WmfRecordType)function == WmfRecordType.Eof)
			{
				this.report.Add(WmfRecordType.Eof, WmfRecordStatus.Played);
				break;
			}

			if (!this.PlaySingle(function, data.Slice(start + 6, ((int)words * 2) - 6), start))
			{
				return;
			}
		}

		if (this.embeddedEmf is not null)
		{
			this.report.EmbeddedEmf = this.embeddedEmf.GetResult();
			if (this.report.EmbeddedEmf is not null)
			{
				this.report.Warn("The metafile embeds an EMF (META_ESCAPE_ENHANCED_METAFILE); the WMF records were played (Metafile plays the EMF instead when it is valid).");
			}
		}
	}

	private WmfRecordStatus PlayRecord(in WmfRecord r)
	{
		switch ((WmfRecordType)r.Function)
		{
			// State records ([MS-WMF] 2.3.5).
			case WmfRecordType.SetBkMode:
			{
				int mode = r.U16(0);
				if (mode is not (1 or 2))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.BkMode = mode;
				return WmfRecordStatus.Played;
			}

			case WmfRecordType.SetBkColor:
				this.dc.BkColor = r.ColorRef(0);
				return WmfRecordStatus.Played;
			case WmfRecordType.SetTextColor:
				this.dc.TextColor = r.ColorRef(0);
				return WmfRecordStatus.Played;
			case WmfRecordType.SetTextAlign:
				this.dc.TextAlign = r.U16(0);
				return WmfRecordStatus.Played;
			case WmfRecordType.SetPolyFillMode:
			{
				int mode = r.U16(0);
				if (mode is not (1 or 2))
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.PolyFillMode = mode;
				return WmfRecordStatus.Played;
			}

			case WmfRecordType.SetRop2:
			{
				int rop2 = r.U16(0);
				if (rop2 is < 1 or > 16)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.Rop2 = rop2;
				return WmfRecordStatus.Played;
			}

			case WmfRecordType.SetStretchBltMode:
			{
				int mode = r.U16(0);
				if (mode is < 1 or > 4)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.StretchMode = mode;
				return WmfRecordStatus.Played;
			}

			case WmfRecordType.SetTextCharExtra:
				this.dc.CharExtra = r.I16(0);
				return WmfRecordStatus.Played;
			case WmfRecordType.SetTextJustification:
				this.dc.BreakCount = r.U16(0);
				this.dc.BreakExtra = r.I16(1);
				return WmfRecordStatus.Played;
			case WmfRecordType.SetRelAbs:
			case WmfRecordType.SetMapperFlags:
				return WmfRecordStatus.Ignored;
			case WmfRecordType.SetLayout:
				if ((r.U16(0) & 1) != 0)
				{
					this.report.Warn("SETLAYOUT LAYOUT_RTL (mirrored drawing) is not supported.");
				}

				return WmfRecordStatus.Ignored;
			case WmfRecordType.SaveDC:
				return this.SaveDC();
			case WmfRecordType.RestoreDC:
				return this.RestoreDC(r.I16(0));
			case WmfRecordType.MoveTo:
				this.dc.Position = new Vector2(r.I16(1), r.I16(0));
				return WmfRecordStatus.Played;

			// Mapping ([MS-WMF] 3.1.3).
			case WmfRecordType.SetMapMode:
			{
				int mode = r.U16(0);
				if (mode is < 1 or > 8)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.MapMode = mode;
				return this.MappingChanged();
			}

			case WmfRecordType.SetWindowOrg:
				this.dc.WindowOrg = new Vector2(r.I16(1), r.I16(0));
				return this.MappingChanged();
			case WmfRecordType.SetWindowExt:
				if (r.I16(0) == 0 || r.I16(1) == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.WindowExt = new Vector2(r.I16(1), r.I16(0));
				this.dc.WindowExtSet = true;
				return this.MappingChanged();
			case WmfRecordType.SetViewportOrg:
				this.dc.ViewportOrg = new Vector2(r.I16(1), r.I16(0));
				return this.MappingChanged();
			case WmfRecordType.SetViewportExt:
				if (r.I16(0) == 0 || r.I16(1) == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				this.dc.ViewportExt = new Vector2(r.I16(1), r.I16(0));
				return this.MappingChanged();
			case WmfRecordType.OffsetWindowOrg:
				this.dc.WindowOrg += new Vector2(r.I16(1), r.I16(0));
				return this.MappingChanged();
			case WmfRecordType.OffsetViewportOrg:
				this.dc.ViewportOrg += new Vector2(r.I16(1), r.I16(0));
				return this.MappingChanged();
			case WmfRecordType.ScaleWindowExt:
			case WmfRecordType.ScaleViewportExt:
			{
				// Parameters: yDenom, yNum, xDenom, xNum.
				int yDenom = r.I16(0), yNum = r.I16(1), xDenom = r.I16(2), xNum = r.I16(3);
				if (yDenom == 0 || yNum == 0 || xDenom == 0 || xNum == 0)
				{
					return WmfRecordStatus.Ignored;
				}

				Vector2 scale = new((float)xNum / xDenom, (float)yNum / yDenom);
				if (r.Function == (ushort)WmfRecordType.ScaleWindowExt)
				{
					this.dc.WindowExt *= scale;
				}
				else
				{
					this.dc.ViewportExt *= scale;
				}

				return this.MappingChanged();
			}

			// Object records ([MS-WMF] 2.3.4).
			case WmfRecordType.CreatePenIndirect:
			case WmfRecordType.CreateBrushIndirect:
			case WmfRecordType.CreateFontIndirect:
			case WmfRecordType.CreatePalette:
			case WmfRecordType.CreateRegion:
			case WmfRecordType.CreatePatternBrush:
			case WmfRecordType.DibCreatePatternBrush:
				return this.CreateObject(r);
			case WmfRecordType.SelectObject:
				return this.SelectObject(r.U16(0));
			case WmfRecordType.DeleteObject:
				return this.DeleteObject(r.U16(0));
			case WmfRecordType.SelectPalette:
				if (this.GetObject(r.U16(0)) is WmfPalette palette)
				{
					this.dc.Palette = palette;
					return WmfRecordStatus.Played;
				}

				return WmfRecordStatus.Ignored;
			case WmfRecordType.RealizePalette:
				return WmfRecordStatus.Played;
			case WmfRecordType.SetPalEntries:
			case WmfRecordType.AnimatePalette:
				return this.SetPaletteEntries(r);
			case WmfRecordType.ResizePalette:
				return this.ResizePalette(r.U16(0));

			// Clipping and regions.
			case WmfRecordType.IntersectClipRect:
				return this.ClipRect(Ltrb(r.I16(3), r.I16(2), r.I16(1), r.I16(0)), exclude: false);
			case WmfRecordType.ExcludeClipRect:
				return this.ClipRect(Ltrb(r.I16(3), r.I16(2), r.I16(1), r.I16(0)), exclude: true);
			case WmfRecordType.OffsetClipRgn:
				return this.OffsetClip(r.I16(1), r.I16(0));
			case WmfRecordType.SelectClipRegion:
				return this.SelectClipRegion(this.GetObject(r.U16(0)) as WmfRegion);
			case WmfRecordType.FillRegion:
				return this.FillRegion(r.U16(0), r.U16(1));
			case WmfRecordType.FrameRegion:
				return this.FrameRegion(r.U16(0), r.U16(1), r.I16(3), r.I16(2));
			case WmfRecordType.InvertRegion:
				return this.InvertRegion(r.U16(0));
			case WmfRecordType.PaintRegion:
				return this.PaintRegion(r.U16(0));

			// Drawing records ([MS-WMF] 2.3.3).
			case WmfRecordType.LineTo:
				return this.LineTo(new Vector2(r.I16(1), r.I16(0)));
			case WmfRecordType.Rectangle:
				return this.Rectangle(Ltrb(r.I16(3), r.I16(2), r.I16(1), r.I16(0)));
			case WmfRecordType.Ellipse:
				return this.Ellipse(Ltrb(r.I16(3), r.I16(2), r.I16(1), r.I16(0)));
			case WmfRecordType.RoundRect:
				return this.RoundRect(Ltrb(r.I16(5), r.I16(4), r.I16(3), r.I16(2)), r.I16(1), r.I16(0));
			case WmfRecordType.Arc:
			case WmfRecordType.Chord:
			case WmfRecordType.Pie:
				return this.ArcLike((WmfRecordType)r.Function, Ltrb(r.I16(7), r.I16(6), r.I16(5), r.I16(4)), new Vector2(r.I16(3), r.I16(2)), new Vector2(r.I16(1), r.I16(0)));
			case WmfRecordType.Polyline:
				return this.Poly(r, closed: false);
			case WmfRecordType.Polygon:
				return this.Poly(r, closed: true);
			case WmfRecordType.PolyPolygon:
				return this.PolyPolygon(r);
			case WmfRecordType.SetPixel:
				return this.SetPixel(new Vector2(r.I16(3), r.I16(2)), r.ColorRef(0));
			case WmfRecordType.FloodFill:
				return this.FloodFill(new Vector2(r.I16(3), r.I16(2)), r.ColorRef(0), surface: false);
			case WmfRecordType.ExtFloodFill:
				return this.FloodFill(new Vector2(r.I16(4), r.I16(3)), r.ColorRef(1), surface: r.U16(0) == 1);
			case WmfRecordType.TextOut:
				return this.TextOut(r);
			case WmfRecordType.ExtTextOut:
				return this.ExtTextOut(r);

			// Bitmap records ([MS-WMF] 2.3.1).
			case WmfRecordType.PatBlt:
				return this.PatBlt(r);
			case WmfRecordType.BitBlt:
			case WmfRecordType.StretchBlt:
			case WmfRecordType.DibBitBlt:
			case WmfRecordType.DibStretchBlt:
				return this.BlitRecord(r);
			case WmfRecordType.StretchDib:
				return this.StretchDib(r);
			case WmfRecordType.SetDibToDev:
				return this.SetDibToDev(r);

			// Escapes ([MS-WMF] 2.3.6).
			case WmfRecordType.Escape:
				return this.Escape(r);

			default:
				this.report.Warn($"Unknown record 0x{r.Function:X4}.");
				return WmfRecordStatus.Ignored;
		}
	}

	private WmfRecordStatus MappingChanged()
	{
		this.transformDirty = true;
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus SaveDC()
	{
		if (this.savedStates.Count >= WmfLimits.MaxSavedStates)
		{
			this.report.Warn("Too many nested SAVEDC records.");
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

		WmfDeviceContext restored = this.dc;
		for (int i = 0; i < pops; i++)
		{
			if (!ReferenceEquals(restored, this.dc))
			{
				restored.Clip?.Dispose();
			}

			restored = this.savedStates.Pop();
		}

		this.dc.Clip?.Dispose();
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
			this.logicalToDevice = this.LogicalToFrame() * this.frameToDevice;
			Matrix3x2 m = this.logicalToDevice;
			float det = m.GetDeterminant();
			this.degenerate = !(MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
				&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32) && MathCompat.IsFinite(det)) || MathF.Abs(det) < 1e-12f;
			this.transformDirty = false;
		}

		if (!this.degenerate)
		{
			this.graphics.TransformElementsCore = this.logicalToDevice;
		}

		return !this.degenerate;
	}

	private Matrix3x2 LogicalToFrame()
	{
		WmfDeviceContext d = this.dc;
		float sx, sy;
		switch (d.MapMode)
		{
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
			{
				// The metric modes: fixed units, y axis up; the frame units are header units per inch.
				float perInch = d.MapMode switch { 2 => 254f, 3 => 2540f, 4 => 100f, 5 => 1000f, _ => 1440f };
				sx = this.unitsPerInch / perInch;
				sy = -sx;
				break;
			}

			case WmfDeviceContext.MapModeText when !d.WindowExtSet:
				sx = sy = 1;
				break;
			default:
			{
				// MM_ISOTROPIC and MM_ANISOTROPIC. MM_TEXT with a window extent is treated as MM_ANISOTROPIC: players map
				// the window of a placeable metafile onto its frame whatever the mapping mode.
				sx = d.ViewportExt.X / d.WindowExt.X;
				sy = d.ViewportExt.Y / d.WindowExt.Y;
				if (d.MapMode == WmfDeviceContext.MapModeIsotropic)
				{
					float s = MathF.Min(MathF.Abs(sx), MathF.Abs(sy));
					sx = MathF.CopySign(s, sx);
					sy = MathF.CopySign(s, sy);
				}

				break;
			}
		}

		return Matrix3x2.CreateTranslation(-d.WindowOrg) * Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateTranslation(d.ViewportOrg);
	}

	private WmfObject? GetObject(int index) => index < this.objects.Count ? this.objects[index] : null;

	private WmfRecordStatus CreateObject(in WmfRecord r)
	{
		WmfObject created;
		WmfRecordStatus status = WmfRecordStatus.Played;
		try
		{
			created = (WmfRecordType)r.Function switch
			{
				WmfRecordType.CreatePenIndirect => new WmfPen(r.U16(0), r.I16(1), r.ColorRef(3)),
				WmfRecordType.CreateBrushIndirect => new WmfBrush(r.U16(0), r.ColorRef(1), r.U16(3), null),
				WmfRecordType.CreateFontIndirect => ReadFont(r),
				WmfRecordType.CreatePalette => new WmfPalette(ReadPaletteEntries(r, out _)),
				WmfRecordType.CreateRegion => ReadRegion(r),
				WmfRecordType.CreatePatternBrush => CreatePatternBrush(r),
				_ => this.CreateDibPatternBrush(r),
			};
		}
		catch (WmfFormatException)
		{
			// A malformed object still takes its slot, so later indexes stay right.
			created = new WmfPlaceholderObject(r.Function);
		}

		if (created is WmfPlaceholderObject)
		{
			status = WmfRecordStatus.Ignored;
			this.report.Warn($"{(WmfRecordType)r.Function}: the object could not be decoded; a placeholder keeps its slot.");
		}

		while (this.firstFree < this.objects.Count && this.objects[this.firstFree] is not null)
		{
			this.firstFree++;
		}

		if (this.firstFree == this.objects.Count)
		{
			if (this.objects.Count >= WmfLimits.MaxObjects)
			{
				created.Dispose();
				throw new WmfFormatException("Object table overflow.");
			}

			this.objects.Add(created);
		}
		else
		{
			this.objects[this.firstFree] = created;
		}

		this.firstFree++;
		return status;
	}

	private WmfRecordStatus SelectObject(int index)
	{
		switch (this.GetObject(index))
		{
			case WmfPen pen:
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
			case WmfRegion region:
				return this.SelectClipRegion(region);
			default:
				return WmfRecordStatus.Ignored;
		}
	}

	private WmfRecordStatus DeleteObject(int index)
	{
		WmfObject? o = this.GetObject(index);
		if (o is null)
		{
			return WmfRecordStatus.Ignored;
		}

		this.objects[index] = null;
		this.firstFree = Math.Min(this.firstFree, index);

		// A selected object stays in use until it is replaced, as in GDI.
		bool inUse = this.IsSelected(this.dc, o);
		foreach (WmfDeviceContext state in this.savedStates)
		{
			inUse |= this.IsSelected(state, o);
		}

		if (!inUse)
		{
			o.Dispose();
		}

		return WmfRecordStatus.Played;
	}

	private bool IsSelected(WmfDeviceContext state, WmfObject o)
		=> ReferenceEquals(state.Pen, o) || ReferenceEquals(state.Brush, o) || ReferenceEquals(state.Font, o) || ReferenceEquals(state.Palette, o);

	private static WmfFont ReadFont(in WmfRecord r)
	{
		// [MS-WMF] 2.2.1.2 Font Object: 18 bytes of fields, then up to 32 bytes of face name.
		ReadOnlySpan<byte> p = r.Slice(0, 18);
		int charSet = p[13];
		ReadOnlySpan<byte> name = r.From(18);
		if (name.Length > 32)
		{
			name = name[..32];
		}

		int end = name.IndexOf((byte)0);
		if (end >= 0)
		{
			name = name[..end];
		}

		string face = (charSet == 2 ? RuntimeCompat.Latin1 : WmfFonts.GetEncoding(charSet)).GetString(name).Trim();
		return new WmfFont
		{
			Height = r.I16(0),
			Width = r.I16(1),
			Escapement = r.I16(2),
			Orientation = r.I16(3),
			Weight = r.I16(4),
			Italic = p[10] != 0,
			Underline = p[11] != 0,
			StrikeOut = p[12] != 0,
			CharSet = charSet,
			PitchAndFamily = p[17],
			Face = face,
		};
	}

	private static uint[] ReadPaletteEntries(in WmfRecord r, out int start)
	{
		// [MS-WMF] 2.2.1.3 Palette Object: Start, NumberOfEntries, PaletteEntry[] (Red, Green, Blue, Values).
		start = r.U16(0);
		int count = Math.Min((int)r.U16(1), WmfLimits.MaxPaletteEntries);
		count = Math.Min(count, (r.Parameters.Length - 4) / 4);
		uint[] entries = new uint[count];
		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> e = r.Slice(4 + (i * 4), 4);
			entries[i] = e[0] | ((uint)e[1] << 8) | ((uint)e[2] << 16);
		}

		return entries;
	}

	private WmfRecordStatus SetPaletteEntries(in WmfRecord r)
	{
		WmfPalette? palette = this.dc.Palette;
		if (palette is null)
		{
			return WmfRecordStatus.Ignored;
		}

		uint[] entries = ReadPaletteEntries(r, out int start);
		for (int i = 0; i < entries.Length && start + i < palette.Entries.Length; i++)
		{
			palette.Entries[start + i] = entries[i];
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus ResizePalette(int count)
	{
		if (this.dc.Palette is not WmfPalette palette || count > WmfLimits.MaxPaletteEntries)
		{
			return WmfRecordStatus.Ignored;
		}

		uint[] entries = palette.Entries;
		Array.Resize(ref entries, count);
		palette.Entries = entries;
		return WmfRecordStatus.Played;
	}

	private static WmfRegion ReadRegion(in WmfRecord r)
	{
		// [MS-WMF] 2.2.1.5 Region Object: nextInChain, ObjectType, ObjectCount (4), RegionSize, ScanCount, maxScan,
		// BoundingRectangle (8), then ScanCount Scan objects (2.2.2.21): Count, Top, Bottom, Count/2 (Left, Right)
		// pairs, Count2.
		int scanCount = r.I16(5);
		if (scanCount < 0)
		{
			throw new WmfFormatException("Invalid region.");
		}

		List<Rectangle> rectangles = new();
		int offset = 22;
		for (int s = 0; s < scanCount; s++)
		{
			int count = BinaryPrimitives.ReadUInt16LittleEndian(r.Slice(offset, 2));
			int top = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(offset + 2, 2));
			int bottom = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(offset + 4, 2));
			offset += 6;
			for (int i = 0; i + 1 < count; i += 2)
			{
				int left = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(offset, 2));
				int right = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(offset + 2, 2));
				offset += 4;
				if (right > left && bottom > top)
				{
					if (rectangles.Count >= WmfLimits.MaxRegionRectangles)
					{
						throw new WmfFormatException("Region too complex.");
					}

					rectangles.Add(new Rectangle(left, top, right - left, bottom - top));
				}
			}

			offset += 2; // Count2
		}

		if (scanCount == 0)
		{
			// No scans: the bounding rectangle (some writers only store it).
			Rectangle bounds = new Rectangle(r.I16(7), r.I16(8), r.I16(9) - r.I16(7), r.I16(10) - r.I16(8));
			if (bounds.Width > 0 && bounds.Height > 0)
			{
				rectangles.Add(bounds);
			}
		}

		return new WmfRegion(rectangles.ToArray());
	}

	private static RectangleF Ltrb(float left, float top, float right, float bottom)
		=> RectangleF.FromLTRB(MathF.Min(left, right), MathF.Min(top, bottom), MathF.Max(left, right), MathF.Max(top, bottom));

	private WmfRecordStatus Escape(in WmfRecord r)
	{
		int function = r.U16(0);
		int count = r.U16(1);
		ReadOnlySpan<byte> payload = r.From(4);
		if (count < payload.Length)
		{
			payload = payload[..count];
		}

		// MFCOMMENT carrying a chunk of an embedded EMF ([MS-WMF] 2.3.6.25 META_ESCAPE_ENHANCED_METAFILE).
		if (function == 0x000F && WmfEmbeddedEmfAssembler.IsChunk(payload))
		{
			this.embeddedEmf ??= new WmfEmbeddedEmfAssembler();
			if (!this.embeddedEmf.Add(payload))
			{
				this.report.Warn("Malformed META_ESCAPE_ENHANCED_METAFILE chunk.");
			}

			return WmfRecordStatus.Played;
		}

		// Every other escape is a printer or driver escape with no effect on the picture.
		return WmfRecordStatus.Ignored;
	}
}
