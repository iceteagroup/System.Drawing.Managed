// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>
/// The pixels of one bitmap on the GPU. Its shapes are recorded (GpuPicture.Record.cs) and drawn together when something
/// needs the pixels or the recording is long.
/// </summary>
/// <remarks>
/// One thread at a time draws into a bitmap, but any number may read it: everything that touches the texture or the
/// device holds the lock of <see cref="GpuEngine"/>. A drawing that reads another picture keeps a reference to its texture;
/// that picture draws into a new texture afterwards (<see cref="GpuTexture"/>).
/// </remarks>
internal sealed unsafe partial class GpuPicture : PictureCanvas
{
	private readonly GpuEngine engine;
	private readonly GpuDevice gpu;
	private readonly PixelBuffer buffer;
	private readonly Rectangle whole;
	private readonly bool noAlpha;
	private GpuRecording recording = null!;
	private GpuTexture? texture;

	// The pixels of the texture that are right; those outside are in the memory of the buffer.
	private Rectangle resident;

	// The pixels that may differ from the memory of the buffer.
	private Rectangle dirty;

	// Whether all pixels were zero when they moved out: there is nothing to upload.
	private bool blank;
	private volatile bool closed = true;
	private long painted;
	private bool blurred;

	/// <summary>Initializes a new instance of the <see cref="GpuPicture"/> class, and takes the pixels.</summary>
	public GpuPicture(GpuEngine engine, GpuDevice gpu, PixelBuffer buffer)
	{
		this.engine = engine;
		this.gpu = gpu;
		this.buffer = buffer;
		this.whole = new Rectangle(0, 0, buffer.Width, buffer.Height);
		this.noAlpha = buffer.Layout == PixelLayout.Format32bppRgb;
		this.Open();
	}

	/// <summary>Gets the device.</summary>
	public GpuDevice Device => this.gpu;

	/// <summary>
	/// Gets or sets a value indicating whether only the results of single operations are here (<see cref="GpuMode.Auto"/>).
	/// </summary>
	public bool IsKept { get; set; }

	/// <inheritdoc/>
	public override Rectangle Bounds => this.whole;

	/// <inheritdoc/>
	public override long PaintedPixels => this.painted;

	/// <inheritdoc/>
	public override void Fetch()
	{
		bool usable = this.engine.Take(this.gpu);
		try
		{
			if (this.closed)
			{
				return;
			}

			// Without the device the memory keeps the pixels from before.
			bool changed = !this.dirty.IsEmpty || !this.recording.IsEmpty;
			if (!(usable && this.engine.Run(this.FetchPixels)) && changed)
			{
				this.buffer.PixelsLost = true;
			}

			if (this.IsKept)
			{
				this.buffer.KeptReads++;
			}

			this.Close();
			this.buffer.MoveIn();
		}
		finally
		{
			if (usable)
			{
				this.engine.Exit();
			}
		}
	}

	/// <inheritdoc/>
	public override void Drop()
	{
		bool usable = this.engine.Take(this.gpu);
		try
		{
			if (!this.closed)
			{
				this.Close();
			}
		}
		finally
		{
			if (usable)
			{
				this.engine.Exit();
			}
		}
	}

	/// <inheritdoc/>
	public override bool TryMove(Rectangle area, int dx, int dy)
	{
		area = Rectangle.Intersect(area, this.whole);
		Rectangle target = Rectangle.Intersect(area, new Rectangle(area.X + dx, area.Y + dy, area.Width, area.Height));
		if (!this.engine.Take(this.gpu))
		{
			return false;
		}

		try
		{
			return !this.closed && (target.Width <= 0 || target.Height <= 0 || this.engine.Run(() =>
			{
				this.Draw(area);
				this.Own();
				GpuTexture copy = this.gpu.Rent(this.whole.Width, this.whole.Height);
				this.gpu.Begin();
				this.gpu.Copy(this.texture!, copy, area);
				this.gpu.Copy(copy, this.texture!, new Rectangle(target.X - dx, target.Y - dy, target.Width, target.Height), target.Location);
				this.gpu.Submit();
				this.gpu.Return(copy);
				this.dirty = Union(this.dirty, target);
			}));
		}
		finally
		{
			this.engine.Exit();
		}
	}

	/// <summary>Shows the picture in a window.</summary>
	/// <returns><see cref="SurfaceResult.Unavailable"/> when the window cannot have it.</returns>
	public SurfaceResult Show(GpuSurface surface, Rectangle area)
	{
		if (!this.engine.Take(this.gpu))
		{
			// The device is gone: the bitmap then says what it lost.
			this.Fetch();
			return SurfaceResult.Unavailable;
		}

		SurfaceResult shown = SurfaceResult.Unavailable;
		bool works;
		try
		{
			works = this.closed || this.engine.Run(() =>
			{
				this.Draw(this.whole);
				shown = surface.Show(this.gpu, this.texture!, area);
			});
		}
		finally
		{
			this.engine.Exit();
		}

		if (!works)
		{
			this.Fetch();
		}

		return shown;
	}

	/// <summary>Blurs the pixels of an area.</summary>
	/// <returns><see langword="false"/> when nothing changed.</returns>
	public bool Blur(Rectangle area, float deviation, BlurEdge edge, uint? tint)
	{
		if (area.Width <= 0 || area.Height <= 0 || !this.gpu.Fits((long)area.Width * area.Height * 8) || !this.engine.Take(this.gpu))
		{
			return false;
		}

		try
		{
			return !this.closed && this.engine.Run(() =>
			{
				this.Draw(area);
				this.Own();
				this.gpu.Begin();
				this.gpu.Load(this.texture!, area, "source");
				GpuOperations.BlurLoaded(this.gpu, area.Size, deviation, edge);
				GpuRecording result = GpuRecording.Rent();
				result.Instances.Add(new GpuInstance(area.X, area.Y, area.Width, area.Height, 0, GpuInstance.Constant | 255));
				result.Paints.Add(new GpuPaint
				{
					Kind = tint is null ? GpuPaintKind.Copy : GpuPaintKind.Tint,
					Color = tint ?? 0,
					Stride = (uint)area.Width,
					AnchorX = area.X,
					AnchorY = area.Y,
				});
				result.Draws.Add(new GpuDraw { Count = 1, Program = GpuProgram.Replace });
				this.gpu.Draw(this.texture!, result, this.noAlpha, "result");
				this.gpu.Submit();
				result.Reset(this.gpu);
				result.Return();
				this.dirty = Union(this.dirty, area);
				this.engine.Count();
			});
		}
		finally
		{
			this.engine.Exit();
		}
	}

	/// <summary>Returns the texture with all pixels, and a reference to it, for a drawing that reads them.</summary>
	/// <returns><see langword="null"/> when the device failed.</returns>
	private GpuTexture? Share()
	{
		if (!this.engine.Take(this.gpu))
		{
			return null;
		}

		try
		{
			GpuTexture? shared = null;
			if (!this.closed)
			{
				this.engine.Run(() =>
				{
					this.Draw(this.whole);
					shared = this.texture!.Share();
				});
			}

			return shared;
		}
		finally
		{
			this.engine.Exit();
		}
	}

	/// <summary>Draws the recording, so that the GPU works while the next shapes are recorded.</summary>
	private void Flush()
	{
		if (this.engine.Take(this.gpu))
		{
			try
			{
				this.engine.Run(() => this.Draw(Rectangle.Empty));
			}
			finally
			{
				this.engine.Exit();
			}
		}
	}

	private static Rectangle Union(Rectangle a, Rectangle b) => a.IsEmpty ? b : b.IsEmpty ? a : Rectangle.Union(a, b);

	private void Open()
	{
		this.blank = this.buffer.IsBlank;
		this.resident = Rectangle.Empty;
		this.dirty = Rectangle.Empty;
		this.recording = GpuRecording.Rent();
		this.ResetLevels();
		this.closed = false;
		this.buffer.MoveOut(this);
	}

	private void Close()
	{
		this.closed = true;
		this.recording.Reset(this.gpu);
		this.recording.Return();
		this.recording = null!;
		if (this.texture is { } last)
		{
			this.texture = null;
			this.gpu.Return(last);
		}
	}

	/// <summary>Draws the recording into the texture and completes the pixels of <paramref name="needed"/>.</summary>
	private void Draw(Rectangle needed)
	{
		this.EndText();
		GpuRecording now = this.recording;
		if (now.Clear is not null || (this.blank && this.texture is null))
		{
			// Every pixel is new.
			if (now.Clear is not null)
			{
				this.dirty = this.whole;
			}

			now.Clear ??= 0;
			this.resident = this.whole;
			if (this.texture is { IsShared: true } old)
			{
				this.texture = null;
				this.gpu.Return(old);
			}
		}

		this.texture ??= this.gpu.Rent(this.whole.Width, this.whole.Height);
		this.Upload(Union(needed, now.Bounds));
		if (!now.IsEmpty)
		{
			this.Own();
			this.gpu.Begin();
			this.gpu.Draw(this.texture, now, this.noAlpha);
			this.gpu.Submit();
			this.dirty = Union(this.dirty, now.Bounds);
			this.engine.Count();
		}

		now.Reset(this.gpu);
		this.ResetLevels();
	}

	/// <summary>Makes sure no other drawing reads the texture before it changes.</summary>
	private void Own()
	{
		if (this.texture is { IsShared: true } old)
		{
			GpuTexture copy = this.gpu.Rent(old.Width, old.Height);
			this.gpu.Begin();
			this.gpu.Copy(old, copy, this.whole);
			this.gpu.Submit();
			this.texture = copy;
			this.gpu.Return(old);
		}
	}

	/// <summary>Uploads what is missing of an area: the texture then holds a larger rectangle.</summary>
	private void Upload(Rectangle area)
	{
		if (area.IsEmpty || this.resident.Contains(area))
		{
			return;
		}

		Rectangle old = this.resident, all = Union(old, area);
		if (old.IsEmpty)
		{
			this.UploadPart(all);
		}
		else
		{
			this.UploadPart(Rectangle.FromLTRB(all.Left, all.Top, all.Right, old.Top));
			this.UploadPart(Rectangle.FromLTRB(all.Left, old.Bottom, all.Right, all.Bottom));
			this.UploadPart(Rectangle.FromLTRB(all.Left, old.Top, old.Left, old.Bottom));
			this.UploadPart(Rectangle.FromLTRB(old.Right, old.Top, all.Right, old.Bottom));
		}

		this.resident = all;
	}

	private void UploadPart(Rectangle part)
	{
		if (part.Width <= 0 || part.Height <= 0)
		{
			return;
		}

		Span<byte> home = this.buffer.HomeSpan;
		int stride = this.buffer.Stride;
		if (this.buffer.Layout == PixelLayout.Format32bppPArgb)
		{
			fixed (byte* p = home)
			{
				this.gpu.Write(this.texture!, part, p + ((long)part.Y * stride) + (part.X * 4L), stride);
			}

			return;
		}

		byte[] converted = ArrayBuffers<byte>.Rent(checked(part.Width * part.Height * 4));
		try
		{
			for (int y = 0; y < part.Height; y++)
			{
				PixelConverter.ToPArgb(
					this.buffer.Layout,
					this.HomeRow(home, part.Y + y),
					part.X,
					default,
					MemoryMarshal.Cast<byte, uint>(converted.AsSpan(y * part.Width * 4, part.Width * 4)));
			}

			fixed (byte* p = converted)
			{
				this.gpu.Write(this.texture!, part, p, part.Width * 4);
			}
		}
		finally
		{
			ArrayBuffers<byte>.Return(converted);
		}
	}

	private void FetchPixels()
	{
		this.Draw(Rectangle.Empty);
		Rectangle area = this.dirty;
		if (area.IsEmpty)
		{
			return;
		}

		// The copy of a large picture is worth several threads.
		const int BandRows = 64;
		nint pixels = (nint)this.gpu.Map(this.texture!, area, out int pitch);
		fixed (byte* p = this.buffer.HomeSpan)
		{
			nint home = (nint)p;
			int length = this.buffer.HomeSpan.Length;
			ParallelRows.For(
				0,
				(area.Height + BandRows - 1) / BandRows,
				(long)area.Width * BandRows / 2,
				band => this.CopyHome(pixels, pitch, new Span<byte>((void*)home, length), area, band * BandRows, Math.Min((band + 1) * BandRows, area.Height)));
		}

		this.gpu.Unmap();
	}

	/// <summary>Copies rows of the changed area into the memory of the buffer.</summary>
	private void CopyHome(nint pixels, int pitch, Span<byte> home, Rectangle area, int from, int end)
	{
		for (int y = from; y < end; y++)
		{
			ReadOnlySpan<uint> row = new((byte*)pixels + ((long)y * pitch), area.Width);
			Span<uint> to = MemoryMarshal.Cast<byte, uint>(this.HomeRow(home, area.Y + y).Slice(area.X * 4, area.Width * 4));
			switch (this.buffer.Layout)
			{
				case PixelLayout.Format32bppPArgb:
					row.CopyTo(to);
					break;
				case PixelLayout.Format32bppRgb:
					for (int x = 0; x < to.Length; x++)
					{
						// The unused byte of the pixels nothing changed stays.
						uint c = row[x] | 0xFF000000u;
						if (c != (to[x] | 0xFF000000u))
						{
							to[x] = c;
						}
					}

					break;
				default:
					for (int x = 0; x < to.Length; x++)
					{
						// The colours of transparent pixels have more bits in memory: those nothing changed stay.
						uint c = row[x];
						if (c != to[x] && c != PixelMath.Premultiply(to[x]))
						{
							to[x] = PixelMath.Unpremultiply(c);
						}
					}

					break;
			}
		}
	}

	private Span<byte> HomeRow(Span<byte> home, int y) => home.Slice(y * this.buffer.Stride, this.buffer.Width * 4);
}
