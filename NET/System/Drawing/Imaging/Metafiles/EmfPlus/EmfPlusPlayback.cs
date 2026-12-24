// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>
/// Plays the EMF+ records ([MS-EMFPLUS]) that EMR_COMMENT records carry: the object table (64 entries, objects
/// continued over several records), the graphics state (world and page transforms, clip, rendering modes, Save/Restore
/// and containers) and the drawing records, mapped onto the public SDM <see cref="Graphics"/> API.
/// </summary>
/// <remarks>
/// EMF+ device units are the pixels of the reference device of the EMF header, so the mapping of the frame onto the
/// destination is the one of the EMF records. Page units convert to device pixels with the logical resolution of the
/// EmfPlusHeader.
/// </remarks>
internal sealed partial class EmfPlusPlayback : IDisposable
{
	private readonly Graphics graphics;
	private readonly EmfPlayback emf;
	private readonly EmfPlaybackReport report;
	private readonly object?[] objects = new object?[EmfLimits.MaxPlusObjects];
	private readonly List<Image> ownedImages = new();
	private readonly List<State> stack = new();
	private readonly EmfPlusObjectReader objectReader;
	private readonly float dpiX;
	private readonly float dpiY;
	private State state;
	private (int Id, int Type, uint Total, MemoryStream Data)? continuation;
	private bool ended;
	private StringFormat? typographicFormat;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlusPlayback"/> class.
	/// </summary>
	/// <param name="graphics">The target.</param>
	/// <param name="emf">The EMF playback that carries the records.</param>
	/// <param name="report">The diagnostics.</param>
	public EmfPlusPlayback(Graphics graphics, EmfPlayback emf, EmfPlaybackReport report)
	{
		this.graphics = graphics;
		this.emf = emf;
		this.report = report;
		this.objectReader = new EmfPlusObjectReader(this);
		EmfHeader header = emf.Header;
		this.dpiX = header.LogicalDpiX > 0 ? header.LogicalDpiX : header.DpiX;
		this.dpiY = header.LogicalDpiY > 0 ? header.LogicalDpiY : header.DpiY;
		this.state = new State
		{
			PageUnit = GraphicsUnit.Display,
			PageScale = 1,
			World = Matrix3x2.Identity,
			Outer = Matrix3x2.Identity,
			Smoothing = SmoothingMode.None,
			TextHint = TextRenderingHint.SystemDefault,
			Interpolation = InterpolationMode.Bilinear,
			PixelOffset = PixelOffsetMode.None,
			Compositing = CompositingMode.SourceOver,
			CompositingQuality = CompositingQuality.Default,
		};
	}

	/// <summary>Gets a value indicating whether the EMF records that follow are played (after EmfPlusGetDC).</summary>
	public bool GetDCActive { get; private set; }

	/// <summary>Gets a value indicating whether a malformed EMF+ record stopped playback.</summary>
	public bool Stopped { get; private set; }

	/// <summary>Gets the reason playback stopped, or <c>null</c>.</summary>
	public string? StopReason { get; private set; }

	/// <summary>Gets the diagnostics of the playback, whose record budget metafiles nested in it share.</summary>
	internal EmfPlaybackReport Report => this.report;

	/// <summary>Gets the nesting depth of the metafile.</summary>
	internal int NestingDepth => this.emf.NestingDepth;

	/// <summary>Gets the font substitution of the playback.</summary>
	internal MetafileFontResolver Fonts => this.emf.Fonts;

	/// <summary>Gets the page transform: page units to device pixels.</summary>
	private Matrix3x2 Page => Matrix3x2.CreateScale(
		this.UnitToDevice(this.state.PageUnit, false) * this.state.PageScale,
		this.UnitToDevice(this.state.PageUnit, true) * this.state.PageScale);

	/// <summary>Gets the mapping of world coordinates to target pixels.</summary>
	private Matrix3x2 WorldToTarget => this.state.World * this.Page * this.state.Outer * this.emf.RefToTarget;

	private StringFormat TypographicFormat => this.typographicFormat ??= CreateTypographicFormat();

	/// <summary>Adds a warning.</summary>
	/// <param name="message">The warning.</param>
	internal void Warn(string message) => this.report.Warn(message);

	/// <summary>Keeps an image alive until the end of the playback (texture brushes reference their image).</summary>
	/// <param name="image">The image.</param>
	internal void Own(Image image) => this.ownedImages.Add(image);

	/// <summary>Plays the EMF+ records of one EMR_COMMENT (the data after the "EMF+" identifier).</summary>
	/// <param name="data">The records.</param>
	public void Play(ReadOnlySpan<byte> data)
	{
		int position = 0;
		while (!this.Stopped && position <= data.Length - 12)
		{
			if (this.report.PlusRecordBudgetExhausted)
			{
				this.Stop("Too many EMF+ records.");
				return;
			}

			ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
			ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 2)..]);
			uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
			uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 8)..]);
			if (size < 12 || size > (uint)(data.Length - position) || dataSize > size - 12)
			{
				this.Stop($"Malformed EMF+ record size at offset {position}.");
				return;
			}

			ReadOnlySpan<byte> recordData = data.Slice(position + 12, (int)dataSize);
			position += (int)size;
			this.PlaySingle(type, flags, recordData);
		}
	}

	/// <summary>
	/// Plays one EMF+ record. A record that fails stops the playback (<see cref="Stopped"/>); records after
	/// EmfPlusEndOfFile are ignored.
	/// </summary>
	/// <param name="type">The record type.</param>
	/// <param name="flags">The record flags.</param>
	/// <param name="recordData">The record data (after the 12-byte record header).</param>
	public void PlaySingle(ushort type, ushort flags, ReadOnlySpan<byte> recordData)
	{
		if (this.Stopped)
		{
			return;
		}

		if (this.report.PlusRecordBudgetExhausted)
		{
			this.Stop("Too many EMF+ records.");
			return;
		}

		this.report.CountPlusRecord();
		EmfPlusRecordKind kind = (EmfPlusRecordKind)type;

		// Any EMF+ record ends the EMF records played after EmfPlusGetDC.
		this.GetDCActive = false;
		if (this.ended)
		{
			this.report.Add(kind, WmfRecordStatus.Ignored);
			return;
		}

		WmfRecordStatus status;
		try
		{
			status = this.PlayRecord(kind, flags, recordData);
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			this.report.Add(kind, WmfRecordStatus.Ignored);
			this.Stop($"{kind}: {e.GetType().Name}: {e.Message}");
			return;
		}

		this.report.Add(kind, status);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (object? o in this.objects)
		{
			(o as IDisposable)?.Dispose();
		}

		foreach (State s in this.stack)
		{
			s.Dispose();
		}

		this.state.Dispose();
		foreach (Image image in this.ownedImages)
		{
			image.Dispose();
		}

		this.continuation?.Data.Dispose();
		this.typographicFormat?.Dispose();
	}

	private void Stop(string reason)
	{
		this.Stopped = true;
		this.StopReason = reason;
	}

	private WmfRecordStatus PlayRecord(EmfPlusRecordKind kind, ushort flags, ReadOnlySpan<byte> data)
	{
		EmfPlusReader r = new(data);
		switch (kind)
		{
			case EmfPlusRecordKind.Comment:
				if (FontTextRecord.TryRead(data, out FontTextRecord fontText))
				{
					// It follows the comment of the CSS layout, if any.
					this.fontText = fontText;
					return WmfRecordStatus.Played;
				}

				this.isCssText = CssTextRecord.TryRead(data, out this.cssTextOptions);
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.Header:
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.EndOfFile:
				this.ended = true;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.GetDC:
				this.GetDCActive = true;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.MultiFormatStart:
			case EmfPlusRecordKind.MultiFormatSection:
			case EmfPlusRecordKind.MultiFormatEnd:
			case EmfPlusRecordKind.SerializableObject:
			case EmfPlusRecordKind.SetTSGraphics:
			case EmfPlusRecordKind.SetTSClip:
				// Multiple formats are reserved; image effects and terminal server records do not change the picture enough
				// to be emulated.
				return WmfRecordStatus.Ignored;
			case EmfPlusRecordKind.Object:
				return this.ObjectRecord(flags, data);

			// Rendering modes.
			case EmfPlusRecordKind.SetAntiAliasMode:
			{
				int mode = (flags >> 1) & 0x7F;
				this.state.Smoothing = mode is >= 0 and <= 5 ? (SmoothingMode)mode : (flags & 1) != 0 ? SmoothingMode.AntiAlias : SmoothingMode.None;
				return WmfRecordStatus.Played;
			}

			case EmfPlusRecordKind.SetTextRenderingHint:
				this.state.TextHint = (flags & 0xFF) <= 5 ? (TextRenderingHint)(flags & 0xFF) : TextRenderingHint.SystemDefault;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetTextContrast:
				this.state.TextContrast = Math.Min(flags & 0xFFF, 12);
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetInterpolationMode:
				this.state.Interpolation = (flags & 0xFF) <= 7 ? (InterpolationMode)(flags & 0xFF) : InterpolationMode.Bilinear;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetPixelOffsetMode:
				this.state.PixelOffset = (flags & 0xFF) <= 4 ? (PixelOffsetMode)(flags & 0xFF) : PixelOffsetMode.None;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetCompositingMode:
				this.state.Compositing = (flags & 0xFF) == 1 ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetCompositingQuality:
				this.state.CompositingQuality = (flags & 0xFF) <= 4 ? (CompositingQuality)(flags & 0xFF) : CompositingQuality.Default;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetRenderingOrigin:
				this.state.RenderingOrigin = new Point(r.I32(), r.I32());
				return WmfRecordStatus.Played;

			// State.
			case EmfPlusRecordKind.Save:
				return this.Push(r.U32(), container: false, null);
			case EmfPlusRecordKind.Restore:
				return this.Pop(r.U32(), container: false);
			case EmfPlusRecordKind.BeginContainer:
			{
				RectangleF dst = r.RectF(), src = r.RectF();
				uint index = r.U32();
				return this.Push(index, container: true, (dst, src, EmfPlusObjectReader.ToUnit((uint)(flags & 0xFF))));
			}

			case EmfPlusRecordKind.BeginContainerNoParams:
				return this.Push(r.U32(), container: true, null);
			case EmfPlusRecordKind.EndContainer:
				return this.Pop(r.U32(), container: true);

			// Transforms.
			case EmfPlusRecordKind.SetWorldTransform:
				return this.SetWorld(r.Matrix());
			case EmfPlusRecordKind.ResetWorldTransform:
				return this.SetWorld(Matrix3x2.Identity);
			case EmfPlusRecordKind.MultiplyWorldTransform:
				return this.MultiplyWorld(r.Matrix(), flags);
			case EmfPlusRecordKind.TranslateWorldTransform:
				return this.MultiplyWorld(Matrix3x2.CreateTranslation(r.F32(), r.F32()), flags);
			case EmfPlusRecordKind.ScaleWorldTransform:
				return this.MultiplyWorld(Matrix3x2.CreateScale(r.F32(), r.F32()), flags);
			case EmfPlusRecordKind.RotateWorldTransform:
				return this.MultiplyWorld(Matrix3x2.CreateRotation(r.F32() * MathF.PI / 180), flags);
			case EmfPlusRecordKind.SetPageTransform:
			{
				GraphicsUnit unit = EmfPlusObjectReader.ToUnit((uint)(flags & 0xFF));
				float scale = r.F32();
				if (!(scale > 0) || unit == GraphicsUnit.World)
				{
					return WmfRecordStatus.Ignored;
				}

				this.state.PageUnit = unit;
				this.state.PageScale = scale;
				return WmfRecordStatus.Played;
			}

			// Clipping.
			case EmfPlusRecordKind.ResetClip:
				this.state.Clip?.Dispose();
				this.state.Clip = null;
				return WmfRecordStatus.Played;
			case EmfPlusRecordKind.SetClipRect:
				return this.CombineClip(new Region(r.RectF()), (flags >> 8) & 0x0F);
			case EmfPlusRecordKind.SetClipPath:
				return this.GetObject(flags) is GraphicsPath clipPath ? this.CombineClip(new Region(clipPath), (flags >> 8) & 0x0F) : WmfRecordStatus.Ignored;
			case EmfPlusRecordKind.SetClipRegion:
				return this.GetObject(flags) is Region clipRegion ? this.CombineClip(clipRegion.Clone(), (flags >> 8) & 0x0F) : WmfRecordStatus.Ignored;
			case EmfPlusRecordKind.OffsetClip:
				return this.OffsetClip(r.F32(), r.F32());

			// Drawing.
			case EmfPlusRecordKind.Clear:
				return this.Clear(r.Argb());
			case EmfPlusRecordKind.FillRects:
				return this.FillRects(flags, ref r);
			case EmfPlusRecordKind.DrawRects:
				return this.DrawRects(flags, ref r);
			case EmfPlusRecordKind.FillPolygon:
				return this.FillPolygon(flags, ref r);
			case EmfPlusRecordKind.DrawLines:
				return this.DrawLines(flags, ref r);
			case EmfPlusRecordKind.FillEllipse:
			case EmfPlusRecordKind.DrawEllipse:
			case EmfPlusRecordKind.FillPie:
			case EmfPlusRecordKind.DrawPie:
			case EmfPlusRecordKind.DrawArc:
				return this.EllipseLike(kind, flags, ref r);
			case EmfPlusRecordKind.FillRegion:
				return this.FillRegion(flags, ref r);
			case EmfPlusRecordKind.FillPath:
				return this.FillPath(flags, ref r);
			case EmfPlusRecordKind.DrawPath:
				return this.DrawPath(flags, ref r);
			case EmfPlusRecordKind.StrokeFillPath:
				return this.StrokeFillPath(flags);
			case EmfPlusRecordKind.FillClosedCurve:
			case EmfPlusRecordKind.DrawClosedCurve:
			case EmfPlusRecordKind.DrawCurve:
				return this.Curve(kind, flags, ref r);
			case EmfPlusRecordKind.DrawBeziers:
				return this.DrawBeziers(flags, ref r);
			case EmfPlusRecordKind.DrawImage:
			case EmfPlusRecordKind.DrawImagePoints:
				return this.DrawImage(kind, flags, ref r);
			case EmfPlusRecordKind.DrawString:
				return this.DrawString(flags, ref r);
			case EmfPlusRecordKind.DrawDriverString:
				return this.DrawDriverString(flags, ref r);
			default:
				this.report.Warn($"Unknown EMF+ record 0x{(int)kind:X4}.");
				return WmfRecordStatus.Ignored;
		}
	}

	private object? GetObject(int flags) => this.objects[flags & 0x3F];

	private WmfRecordStatus ObjectRecord(ushort flags, ReadOnlySpan<byte> data)
	{
		// Flags: ObjectID (bits 0-7), ObjectType (bits 8-14), Continuable (bit 15, with TotalObjectSize first).
		int id = flags & 0xFF;
		int type = (flags >> 8) & 0x7F;
		if (id >= EmfLimits.MaxPlusObjects)
		{
			throw new EmfFormatException("Object ID outside of the object table.");
		}

		if ((flags & 0x8000) != 0)
		{
			if (data.Length < 4)
			{
				throw new EmfFormatException("Continued object without its total size.");
			}

			uint total = BinaryPrimitives.ReadUInt32LittleEndian(data);
			if (total > EmfLimits.MaxObjectBytes)
			{
				throw new EmfFormatException("Object too large.");
			}

			if (this.continuation is not { } c || c.Id != id || c.Type != type)
			{
				this.continuation?.Data.Dispose();
				this.continuation = (id, type, total, new MemoryStream());
			}

			MemoryStream buffer = this.continuation.Value.Data;
			if (buffer.Length + data.Length - 4 > total)
			{
				throw new EmfFormatException("Continued object larger than its total size.");
			}

			buffer.Write(data[4..]);
			return WmfRecordStatus.Played;
		}

		ReadOnlySpan<byte> objectData = data;
		byte[]? assembled = null;
		if (this.continuation is { } pending && pending.Id == id && pending.Type == type)
		{
			// The last record of a continued object holds the rest of the data.
			if (pending.Data.Length + data.Length > EmfLimits.MaxObjectBytes)
			{
				throw new EmfFormatException("Object too large.");
			}

			pending.Data.Write(data);
			assembled = pending.Data.ToArray();
			pending.Data.Dispose();
			this.continuation = null;
			objectData = assembled;
		}

		object? created;
		try
		{
			created = this.objectReader.Read(type, objectData);
		}
		catch (EmfFormatException e)
		{
			// A malformed object leaves its slot empty; drawing with it is skipped.
			this.report.Warn($"An EMF+ object of type {type} could not be read: {e.Message}");
			created = null;
		}

		(this.objects[id] as IDisposable)?.Dispose();
		this.objects[id] = created;
		return created is null ? WmfRecordStatus.Ignored : WmfRecordStatus.Played;
	}

	/// <summary>Returns the device pixels of one unit.</summary>
	private float UnitToDevice(GraphicsUnit unit, bool vertical)
	{
		float dpi = vertical ? this.dpiY : this.dpiX;
		return unit switch
		{
			GraphicsUnit.Display => this.emf.Header.IsVideoDisplay ? 1 : dpi / 100,
			GraphicsUnit.Point => dpi / 72,
			GraphicsUnit.Inch => dpi,
			GraphicsUnit.Document => dpi / 300,
			GraphicsUnit.Millimeter => dpi / 25.4f,
			_ => 1,
		};
	}

	/// <summary>Converts a length in a unit to world units (for pen widths and font sizes).</summary>
	private float ToWorld(float value, GraphicsUnit unit)
	{
		if (unit == GraphicsUnit.World)
		{
			return value;
		}

		float page = this.UnitToDevice(this.state.PageUnit, true) * this.state.PageScale;
		return page > 0 ? value * this.UnitToDevice(unit, true) / page : value;
	}

	/// <summary>Applies the transform, clip and rendering modes to the graphics; <c>false</c> when nothing can be drawn.</summary>
	private bool Prepare()
	{
		Matrix3x2 m = this.WorldToTarget;
		if (!(MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22) && MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32))
			|| MathF.Abs(m.GetDeterminant()) < 1e-12f)
		{
			return false;
		}

		this.graphics.TransformElementsCore = m;
		using (Region clip = this.emf.BaseClip.Clone())
		{
			if (this.state.ContainerClip is not null)
			{
				clip.Intersect(this.state.ContainerClip);
			}

			if (this.state.Clip is not null)
			{
				clip.Intersect(this.state.Clip);
			}

			this.graphics.SetDeviceClip(clip);
		}

		this.graphics.SmoothingMode = this.state.Smoothing;
		this.graphics.TextRenderingHint = this.state.TextHint;
		this.graphics.TextContrast = this.state.TextContrast;
		this.graphics.InterpolationMode = this.state.Interpolation;
		this.graphics.PixelOffsetMode = this.state.PixelOffset;
		this.graphics.CompositingMode = this.state.Compositing;
		this.graphics.CompositingQuality = this.state.CompositingQuality;
		Vector2 origin = Vector2.Transform(new Vector2(this.state.RenderingOrigin.X, this.state.RenderingOrigin.Y), this.emf.RefToTarget);
		this.graphics.RenderingOrigin = new Point((int)MathF.Round(MathCompat.Clamp(origin.X, -1e6f, 1e6f)), (int)MathF.Round(MathCompat.Clamp(origin.Y, -1e6f, 1e6f)));
		return true;
	}

	private WmfRecordStatus SetWorld(Matrix3x2 m)
	{
		if (!IsUsable(m))
		{
			return WmfRecordStatus.Ignored;
		}

		this.state.World = m;
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus MultiplyWorld(Matrix3x2 m, ushort flags)
	{
		// The A flag (0x2000) appends (post-multiplies); otherwise the matrix is prepended, as GDI+ MatrixOrder.Prepend.
		return this.SetWorld((flags & 0x2000) != 0 ? this.state.World * m : m * this.state.World);
	}

	private WmfRecordStatus Push(uint index, bool container, (RectangleF Dst, RectangleF Src, GraphicsUnit Unit)? rects)
	{
		if (this.stack.Count >= EmfLimits.MaxSavedStates)
		{
			this.report.Warn("Too many nested EMF+ Save/BeginContainer records.");
			return WmfRecordStatus.Ignored;
		}

		State saved = this.state.Clone();
		saved.Index = index;
		saved.IsContainer = container;
		this.stack.Add(saved);
		if (!container)
		{
			return WmfRecordStatus.Played;
		}

		// A container starts with an identity world transform relative to the parent's world and page transforms (and
		// the mapping of its source rectangle onto its destination), an infinite clip under the parent's clip and the
		// default rendering modes. As in GDI+, the source rectangle is converted from its unit to device pixels (not to
		// page units) and mapped onto the destination, which is in the world units of the parent: a file recorded by
		// GDI+ (and by SDM) with a page unit other than the pixel plays at the size GDI+ draws it (real GDI+
		// 10.0.26100: the container-mapping script of the metafile interop checker).
		Matrix3x2 page = this.Page;
		Matrix3x2.Invert(page, out Matrix3x2 inversePage);
		Matrix3x2 mapping = Matrix3x2.Identity;
		if (rects is var (dst, src, unit) && src.Width != 0 && src.Height != 0)
		{
			float kx = this.UnitToDevice(unit, false), ky = this.UnitToDevice(unit, true);
			src = new RectangleF(src.X * kx, src.Y * ky, src.Width * kx, src.Height * ky);
			mapping = Matrix3x2.CreateTranslation(-src.X, -src.Y) * Matrix3x2.CreateScale(dst.Width / src.Width, dst.Height / src.Height) * Matrix3x2.CreateTranslation(dst.X, dst.Y);
		}

		Matrix3x2 outer = inversePage * mapping * this.state.World * page * this.state.Outer;
		Region? containerClip = this.EffectiveClip();
		this.state.Clip?.Dispose();
		this.state.ContainerClip?.Dispose();
		this.state.Clip = null;
		this.state.ContainerClip = containerClip;
		this.state.Outer = outer;
		this.state.World = Matrix3x2.Identity;
		this.state.Smoothing = SmoothingMode.None;
		this.state.TextHint = TextRenderingHint.SystemDefault;
		this.state.Interpolation = InterpolationMode.Bilinear;
		this.state.PixelOffset = PixelOffsetMode.None;
		this.state.Compositing = CompositingMode.SourceOver;
		this.state.CompositingQuality = CompositingQuality.Default;
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Pop(uint index, bool container)
	{
		int at = this.stack.FindLastIndex(s => s.Index == index && s.IsContainer == container);
		if (at < 0)
		{
			return WmfRecordStatus.Ignored;
		}

		this.state.Dispose();
		this.state = this.stack[at];
		for (int i = this.stack.Count - 1; i > at; i--)
		{
			this.stack[i].Dispose();
		}

		this.stack.RemoveRange(at, this.stack.Count - at);
		return WmfRecordStatus.Played;
	}

	/// <summary>Returns the current clip of the container and the clip combined, or <c>null</c> when infinite.</summary>
	private Region? EffectiveClip()
	{
		if (this.state.ContainerClip is null)
		{
			return this.state.Clip?.Clone();
		}

		Region clip = this.state.ContainerClip.Clone();
		if (this.state.Clip is not null)
		{
			clip.Intersect(this.state.Clip);
		}

		return clip;
	}

	/// <summary>Combines a region in world coordinates (owned by this method) into the clip with a CombineMode.</summary>
	private WmfRecordStatus CombineClip(Region region, int mode)
	{
		using (region)
		{
			Matrix3x2 m = this.WorldToTarget;
			if (!IsUsable(m))
			{
				return WmfRecordStatus.Ignored;
			}

			using (Matrix matrix = new(m))
			{
				region.Transform(matrix);
			}

			Region? clip = this.state.Clip;
			switch (mode)
			{
				case 0: // Replace
					clip?.Dispose();
					this.state.Clip = region.Clone();
					break;
				case 1: // Intersect
					if (clip is null)
					{
						this.state.Clip = region.Clone();
					}
					else
					{
						clip.Intersect(region);
					}

					break;
				case 2: // Union: with an infinite clip, stays infinite.
					clip?.Union(region);
					break;
				case 3: // Xor
				case 4: // Exclude
				case 5: // Complement
					clip ??= this.state.Clip = new Region();
					if (mode == 3)
					{
						clip.Xor(region);
					}
					else if (mode == 4)
					{
						clip.Exclude(region);
					}
					else
					{
						clip.Complement(region);
					}

					break;
				default:
					return WmfRecordStatus.Ignored;
			}
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus OffsetClip(float dx, float dy)
	{
		if (this.state.Clip is not null)
		{
			Vector2 delta = Vector2.TransformNormal(new Vector2(dx, dy), this.WorldToTarget);
			if (MathCompat.IsFinite(delta.X) && MathCompat.IsFinite(delta.Y))
			{
				this.state.Clip.Translate(delta.X, delta.Y);
			}
		}

		return WmfRecordStatus.Played;
	}

	private static bool IsUsable(Matrix3x2 m)
		=> MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
			&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32) && MathF.Abs(m.GetDeterminant()) > 1e-20f;

	private static StringFormat CreateTypographicFormat()
	{
		StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
		format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
		return format;
	}

	/// <summary>The graphics state saved by Save and BeginContainer.</summary>
	private sealed class State : IDisposable
	{
		public uint Index { get; set; }

		public bool IsContainer { get; set; }

		public Matrix3x2 World { get; set; }

		public Matrix3x2 Outer { get; set; }

		public GraphicsUnit PageUnit { get; set; }

		public float PageScale { get; set; }

		public Region? Clip { get; set; }

		public Region? ContainerClip { get; set; }

		public SmoothingMode Smoothing { get; set; }

		public TextRenderingHint TextHint { get; set; }

		public int TextContrast { get; set; } = 4;

		public InterpolationMode Interpolation { get; set; }

		public PixelOffsetMode PixelOffset { get; set; }

		public CompositingMode Compositing { get; set; }

		public CompositingQuality CompositingQuality { get; set; }

		public Point RenderingOrigin { get; set; }

		public State Clone()
		{
			State copy = (State)this.MemberwiseClone();
			copy.Clip = this.Clip?.Clone();
			copy.ContainerClip = this.ContainerClip?.Clone();
			return copy;
		}

		public void Dispose()
		{
			this.Clip?.Dispose();
			this.ContainerClip?.Dispose();
			this.Clip = null;
			this.ContainerClip = null;
		}
	}
}
