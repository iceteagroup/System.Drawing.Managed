// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>Records the shapes of a picture.</summary>
internal sealed unsafe partial class GpuPicture
{
	// Shapes from this many on are drawn while the next ones are recorded. The data of one shape is at most that of a
	// picture (GpuEngine.MaxPixels) more.
	private const int MaxInstances = 1 << 16;

	/// <summary>The shapes after which the first part is drawn.</summary>
	private const int FirstInstances = 1 << 10;

	/// <summary>The shapes of every further part: few enough that little is left to draw after the last one is recorded.</summary>
	private const int NextInstances = 1 << 12;

	/// <summary>The shapes of every part on a GPU that draws in tiles.</summary>
	private const int TileInstances = 1 << 14;
	private const int MaxDataBytes = 1 << 24;

	/// <summary>The size from which a rectangle is worth another pipeline.</summary>
	private const int PlainPixels = 1 << 12;

	/// <summary>The width up to which a row of coverage is searched for one that is the same everywhere.</summary>
	private const int UniformSpan = 64;

	/// <summary>The shapes before that a new rectangle may continue: most of a row.</summary>
	private const int RowSpans = 8;

	/// <summary>The width from which it is always worth looking at all of them.</summary>
	private const int WideRow = 32;

	/// <summary>The narrow rectangles that look at all of them: at least, in a new shape, and after one that continued another.</summary>
	private const int MinTries = 12;
	private const int MaxTries = 32;

	/// <summary>The glyphs that are searched for one that overlaps.</summary>
	private const int MaxTextRun = 256;

	// The columns of a cell of the levels: glyphs are a few pixels wide.
	private const int CellShift = 3;

	// A GPU that draws in tiles loads and stores all of them for every part: there only large ones save time.
	private static readonly int FirstPart = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? TileInstances : FirstInstances;

	private int partInstances = FirstPart;
	private IPaintSource? paint;
	private uint solid;
	private bool opaque;
	private bool copy;
	private bool gamma;
	private bool additive;

	// What the rectangles get instead of a coverage: the offset of a shape in the data, with its flags, or 0.
	private uint shape;
	private int first;

	// The narrow rectangles that still look at all of the row before: those of slanted and round sides find nothing.
	private int tries;
	private GpuTexture? snapshot;

	// The solid colour of the last paint, if it had one.
	private uint lastSolid;
	private int lastSolidPaint = -1;

	// The glyphs of one colour that are not yet a draw.
	private int textFirst = -1;
	private int textRight;
	private uint textColor;
	private TextGammaTable? textGamma;

	// For every cell the level of the last pass that writes it, plus one: only when a shape reads the pixels before.
	private ushort[]? levels;
	private int levelsPitch;
	private bool hasLevels;

	/// <inheritdoc/>
	public override void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma, bool additive)
	{
		if (this.closed)
		{
			// Something has read the pixels since the canvas was opened.
			this.Open();
		}

		// While other threads use the GPU, it has enough to do: more submissions would only take time.
		int most = this.partInstances < MaxInstances && this.engine.IsShared ? MaxInstances : this.partInstances;
		if (this.recording.Instances.Count >= most || this.recording.Data.Count >= MaxDataBytes)
		{
			this.partInstances = Math.Max(this.partInstances, NextInstances);
			this.EndText();
			this.Flush();
		}

		this.paint = paint;
		this.solid = solid;
		this.opaque = opaque;
		this.copy = copy;
		this.gamma = gamma;
		this.additive = additive;
		this.shape = 0;
		if (paint is ICopyPaintSource pixels && pixels.TryGetSource(out PixelBuffer source, out _, out _) && ReferenceEquals(source, this.buffer))
		{
			// The bitmap is drawn into itself: from the pixels before.
			this.EndText();
			this.snapshot = this.Share();
		}

		this.first = this.recording.Instances.Count;
		this.tries = Math.Max(this.tries, MinTries);
		this.known = false;
		this.keptData = this.keeps ? this.AlignData() : 0;
		this.BeginTiles();
	}

	/// <inheritdoc/>
	public override void Fill(int x, int y, int width, int height, byte coverage)
	{
		GpuList<GpuInstance> all = this.recording.Instances;
		uint value = this.shape != 0 ? this.shape : GpuInstance.Constant | coverage;
		int oldest = Math.Max(this.first, all.Count - (width < WideRow && this.tries <= 0 ? 1 : RowSpans));
		for (int i = all.Count - 1; i >= oldest; i--)
		{
			// The edges on both sides of the row before came after its middle.
			ref GpuInstance last = ref all.Items[i];
			if (last.Coverage == value && (last.Size & 0xFFFF) == (uint)width
				&& last.Position + (last.Size & 0xFFFF0000u) == ((uint)x | ((uint)y << 16)))
			{
				last.Size += (uint)height << 16;
				this.tries = MaxTries;
				return;
			}
		}

		if (height == 1 && width <= TileSize && this.tries <= 0 && this.tiled && this.shape == 0)
		{
			this.AddToTiles(x, y, width, coverage);
			return;
		}

		this.tries--;
		all.Add(new GpuInstance(x, y, width, height, 0, value));
	}

	/// <inheritdoc/>
	public override void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride)
	{
		if (height == 1 && width <= UniformSpan && coverage.Slice(0, width).IndexOfAnyExcept(coverage[0]) < 0)
		{
			// The rows of an upright line, for example, become one rectangle.
			this.Fill(x, y, width, 1, coverage[0]);
			return;
		}

		if (height == 1 && width <= TileSize && this.tiled)
		{
			this.AddToTiles(x, y, coverage.Slice(0, width));
			return;
		}

		GpuList<byte> data = this.recording.Data;
		int offset = data.Extend(checked(width * height));
		Span<byte> to = data.Items.AsSpan(offset, width * height);
		if (stride == width)
		{
			coverage.Slice(0, to.Length).CopyTo(to);
		}
		else
		{
			for (int row = 0; row < height; row++)
			{
				coverage.Slice(row * stride, width).CopyTo(to.Slice(row * width));
			}
		}

		this.recording.Instances.Add(new GpuInstance(x, y, width, height, 0, (uint)offset));
	}

	/// <inheritdoc/>
	public override void Text(in TextMask glyph)
	{
		if (this.textFirst >= 0 && (this.textColor != glyph.Color || !ReferenceEquals(this.textGamma, glyph.Gamma)
			|| this.recording.Instances.Count - this.textFirst >= MaxTextRun))
		{
			this.EndText();
		}

		// The glyphs of a run are blended at once: where two overlap, one gets the coverage of both. Two coverages of a
		// translucent colour together can be more than one of it.
		Rectangle area = glyph.Area;
		bool overlaps = this.textFirst >= 0 && area.X < this.textRight && this.Overlaps(area);
		if (overlaps && glyph.Color < 0xFF000000u)
		{
			this.EndText();
			overlaps = false;
		}

		if (this.textFirst < 0)
		{
			this.textFirst = this.recording.Instances.Count;
			this.textColor = glyph.Color;
			this.textGamma = glyph.Gamma;
			this.textRight = 0;
		}

		int w = area.Width, h = area.Height;
		uint offset = this.recording.AddColors(w * h, out Span<uint> to);
		byte[]? contrast = glyph.Contrast;
		for (int row = 0; row < h; row++)
		{
			ReadOnlySpan<byte> gray = glyph.Gray.Slice(row * glyph.Stride, w);
			Span<uint> line = to.Slice(row * w, w);
			if (glyph.Channels == 1)
			{
				ReadOnlySpan<byte> c = glyph.Coverage.Slice(row * glyph.Stride, w);
				for (int x = 0; x < line.Length; x++)
				{
					line[x] = (contrast is null ? c[x] : contrast[c[x]]) * 0x01010101u;
				}

				continue;
			}

			ReadOnlySpan<byte> subpixels = glyph.Coverage.Slice(row * glyph.Stride * 3, w * 3);
			for (int x = 0; x < line.Length; x++)
			{
				uint r = subpixels[3 * x], g = subpixels[(3 * x) + 1], b = subpixels[(3 * x) + 2], a = gray[x];
				if (contrast is not null)
				{
					r = contrast[r];
					g = contrast[g];
					b = contrast[b];
					a = contrast[a];
				}

				line[x] = glyph.Bgr ? (a << 24) | (b << 16) | (g << 8) | r : (a << 24) | (r << 16) | (g << 8) | b;
			}
		}

		if (overlaps)
		{
			GpuInstance[] known = this.recording.Instances.Items;
			for (int i = this.textFirst; i < this.recording.Instances.Count; i++)
			{
				Rectangle other = known[i].Bounds, both = Rectangle.Intersect(other, area);
				if (both.Width > 0 && both.Height > 0)
				{
					Span<uint> words = MemoryMarshal.Cast<byte, uint>(this.recording.Data.Items.AsSpan(0, this.recording.Data.Count & ~3));
					Merge(words.Slice((int)known[i].Coverage), other, words.Slice((int)offset), area, both);
				}
			}
		}

		this.textRight = Math.Max(this.textRight, area.Right);
		this.recording.Instances.Add(new GpuInstance(area.X, area.Y, w, h, 0, offset));
		this.first = this.recording.Instances.Count;
	}

	/// <inheritdoc/>
	public override void End()
	{
		GpuRecording now = this.recording;
		this.EndTiles();
		int count = now.Instances.Count - this.first;
		if (count > 0)
		{
			this.EndText(this.first);
			this.EndShape(count);
		}

		this.paint = null;
		if (this.snapshot is { } last)
		{
			this.snapshot = null;
			this.gpu.Return(last);
		}
	}

	/// <summary>Moves the coverage of the pixels two glyphs share to the second one.</summary>
	private static void Merge(Span<uint> a, Rectangle areaA, Span<uint> b, Rectangle areaB, Rectangle both)
	{
		for (int y = both.Top; y < both.Bottom; y++)
		{
			for (int x = both.Left; x < both.Right; x++)
			{
				ref uint before = ref a[((y - areaA.Y) * areaA.Width) + x - areaA.X];
				if (before == 0)
				{
					continue;
				}

				ref uint after = ref b[((y - areaB.Y) * areaB.Width) + x - areaB.X];
				uint sum = 0;
				for (int shift = 0; shift < 32; shift += 8)
				{
					// 1 - (1 - c) × (1 - d)
					uint c = (before >> shift) & 0xFF, d = (after >> shift) & 0xFF;
					sum |= (c + d - (((c * d) + 127) / 255)) << shift;
				}

				after = sum;
				before = 0;
			}
		}
	}

	private bool Overlaps(Rectangle area)
	{
		GpuInstance[] known = this.recording.Instances.Items;
		for (int i = this.recording.Instances.Count - 1; i >= this.textFirst; i--)
		{
			if (known[i].Bounds.IntersectsWith(area))
			{
				return true;
			}
		}

		return false;
	}

	private static uint Phase(double periods) => (uint)(ulong)(long)Math.Round((periods - Math.Floor(periods)) * 4294967296.0);

	private void EndShape(int count)
	{
		GpuRecording now = this.recording;
		GpuInstance[] items = now.Instances.Items;
		if (count == 1 && items[this.first].Coverage == (GpuInstance.Constant | 255) && (this.opaque || this.copy)
			&& items[this.first].Bounds == this.whole)
		{
			// It covers everything before.
			GpuInstance only = items[this.first];
			now.Reset(this.gpu);
			this.ResetLevels();
			now.Clear = this.paint is null ? this.solid : 0;
			if (this.noAlpha)
			{
				now.Clear |= 0xFF000000u;
			}

			if (this.paint is null)
			{
				return;
			}

			now.Instances.Add(only);
			this.first = 0;
			items = now.Instances.Items;
		}

		uint left = uint.MaxValue, top = uint.MaxValue, right = 0, bottom = 0;
		long area = 0, filled = 0;
		int fills = 0;
		foreach (ref readonly GpuInstance one in items.AsSpan(this.first, count))
		{
			uint x = one.Position & 0xFFFF, y = one.Position >> 16, w = one.Size & 0xFFFF, h = one.Size >> 16;
			left = Math.Min(left, x);
			top = Math.Min(top, y);
			right = Math.Max(right, x + w);
			bottom = Math.Max(bottom, y + h);
			area += w * h;
			if ((one.Coverage & GpuInstance.Shape) == GpuInstance.Constant)
			{
				filled += w * h;
				fills++;
			}
		}

		Rectangle bounds = Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom);

		now.Bounds = Union(now.Bounds, bounds);

		// The CPU needs many times as long for the pixels of a blur.
		const int BlurredPixels = 8;
		this.painted += this.blurred ? BlurredPixels * area : area + this.tilePixels;

		// What the coverage blends. An opaque colour replaces the pixels and is blended over them alike.
		GpuReadMode mode = this.gamma ? (this.copy ? GpuReadMode.GammaCopy : GpuReadMode.Gamma) : this.copy && !this.opaque ? GpuReadMode.Copy : GpuReadMode.None;
		GpuPaint description = new() { Read = mode };
		GpuTexture? image = null;
		bool perInstance = false;
		if (this.paint is null)
		{
			description.Color = this.solid;
		}
		else if (!this.Describe(ref description, out image))
		{
			// A paint without a shader: its colours come from the CPU, for the bounds or, when they are mostly empty, for
			// every rectangle.
			perInstance = (long)bounds.Width * bounds.Height > 4 * area;
			description.Kind = GpuPaintKind.Copy;
			if (!perInstance)
			{
				this.Colors(ref description, bounds);
			}
		}

		if (count == 1 && mode == GpuReadMode.None && description is { Kind: GpuPaintKind.Radial, Stride: 0, ScaleX: 0, ScaleY: 0 })
		{
			this.KeepInside(ref items[this.first], description);
		}

		bool hides = this.opaque || (!this.additive && description.Kind == GpuPaintKind.Radial && this.Hides(description, bounds));
		if (hides && bounds == this.whole && count == 1 && items[this.first].Coverage == (GpuInstance.Constant | 255))
		{
			// Nothing before it is seen: the GPU need not read it.
			now.Clear = this.noAlpha ? 0xFF000000u : 0;
		}

		uint index = 0;
		if (!perInstance)
		{
			index = this.AddPaint(description);
			if (!this.known && fills >= MinJoined && filled >= fills * (long)(description.Kind == GpuPaintKind.Solid ? SolidJoined : PaintJoined))
			{
				count = this.JoinRows(count);
				items = now.Instances.Items;
			}
		}

		if (this.keeps && this.paint is null)
		{
			this.KeepShape(count);
		}

		bool simple = description.Kind is not (GpuPaintKind.Sample or GpuPaintKind.SamplePicture or GpuPaintKind.Circle or GpuPaintKind.Tile or GpuPaintKind.Fan);
		bool solid = description.Kind == GpuPaintKind.Solid;

		// The filters of the GPU do not reduce: the slack is that of a rotation.
		const float Same = 1.0005F;
		GpuProgram? sampled = description.Kind != GpuPaintKind.SamplePicture || description.A2 == (int)CanvasFilter.Nearest || description.ScaleX >= Same || description.ScaleY >= Same ? null
			: description.A2 == (int)CanvasFilter.Cubic ? GpuProgram.Cubic : GpuProgram.Linear;
		GpuProgram? ramp = description.Kind switch
		{
			GpuPaintKind.Gradient => GpuProgram.Gradient,
			GpuPaintKind.Radial when description is { Stride: 0, ScaleX: 0, ScaleY: 0 } => GpuProgram.Radial,
			_ => null,
		};

		// Shapes are small: they look their colours up.
		GpuProgram? wide = ramp == GpuProgram.Radial && description.A2 == 1 ? GpuProgram.RadialSlope
			: description.Kind is GpuPaintKind.CopyPicture or GpuPaintKind.ScalePicture ? GpuProgram.Picture : ramp;
		GpuDraw draw = new() { First = this.first };
		int firstDraw = now.Draws.Count;
		for (int i = this.first; i < this.first + count; i++)
		{
			ref GpuInstance instance = ref items[i];
			if (perInstance)
			{
				GpuPaint own = description;
				this.Colors(ref own, instance.Bounds);
				index = this.AddPaint(own);
			}

			instance.Paint = index;
			bool large = (instance.Coverage & GpuInstance.Constant) != 0 && instance.Area >= PlainPixels;
			bool full = (instance.Coverage & ~GpuInstance.Corners) == (GpuInstance.Constant | 255);
			GpuProgram program = mode switch
			{
				_ when (instance.Coverage & GpuInstance.Shape) == GpuInstance.Shape => (this.additive, solid) switch
				{
					(true, true) => GpuProgram.AddSolidShape,
					(true, false) => ramp is { } gradient ? ShapeOf(gradient) + 1 : GpuProgram.AddShape,
					(false, true) => GpuProgram.SolidShape,
					_ => ramp is { } gradient ? ShapeOf(gradient) : GpuProgram.Shape,
				},
				_ when this.additive => large && wide is { } gradient ? gradient + 2 : GpuProgram.AddBlend,
				_ when full && hides && simple && large => solid ? GpuProgram.Flat : wide is { } gradient ? gradient + 1 : GpuProgram.Cover,
				_ when full && this.copy && !this.opaque => sampled is { } filter ? filter + 1 : GpuProgram.Replace,
				GpuReadMode.None => Blended(instance),
				_ when full && this.opaque => Blended(instance),
				_ => GpuProgram.Read,
			};
			if (program != draw.Program && draw.Count > 0)
			{
				this.AddDraw(draw, image);
				draw = new GpuDraw { First = i };
			}

			draw.Program = program;
			draw.Count++;
		}

		this.AddDraw(draw, image);
		this.Level(firstDraw);
		if (image is not null)
		{
			this.gpu.Return(image);
		}

		static GpuProgram ShapeOf(GpuProgram gradient) => gradient == GpuProgram.Gradient ? GpuProgram.GradientShape : GpuProgram.RadialShape;

		GpuProgram Blended(in GpuInstance instance)
		{
			if (solid)
			{
				return GpuProgram.Solid;
			}

			if ((instance.Coverage & GpuInstance.Constant) == 0)
			{
				return GpuProgram.Blend;
			}

			return sampled ?? (!simple || instance.Area < PlainPixels ? GpuProgram.Blend : wide ?? GpuProgram.Plain);
		}
	}

	private uint Table(uint[] colors) => this.Table(colors, colors);

	private uint Table(float[] numbers) => this.Table(numbers, MemoryMarshal.Cast<float, uint>(numbers));

	private uint Table(object key, ReadOnlySpan<uint> words)
	{
		if (!this.recording.Tables.TryGetValue(key, out uint table))
		{
			table = this.recording.AddColors(words.Length, out Span<uint> to);
			words.CopyTo(to);
			this.recording.Tables.Add(key, table);
		}

		return table;
	}

	/// <summary>
	/// Cuts a rectangle to the part where a gradient around a point has a colour: a glow in front of a large picture is
	/// often transparent in most of it.
	/// </summary>
	private void KeepInside(ref GpuInstance instance, in GpuPaint gradient)
	{
		float det = (gradient.M11 * gradient.M22) - (gradient.M12 * gradient.M21);
		if ((instance.Coverage & ~0xFFu) != GpuInstance.Constant || instance.Area < PlainPixels || det == 0)
		{
			return;
		}

		// The colours from the edge inwards: 1024 steps.
		const int Steps = 1024;
		ReadOnlySpan<uint> colors = MemoryMarshal.Cast<byte, uint>(this.recording.Data.Items.AsSpan((int)gradient.Offset * 4, (Steps + 1) * 4));
		int empty = 0;
		while (empty < Steps && colors[empty] == 0)
		{
			empty++;
		}

		// The box of the ellipse that is a circle of this radius in its own coordinates.
		float radius = Math.Min(1F, 1F - ((empty - 2F) / Steps)) / Math.Abs(det);
		float dx = (radius * MathF.Sqrt((gradient.M22 * gradient.M22) + (gradient.M21 * gradient.M21))) + 1, dy = (radius * MathF.Sqrt((gradient.M11 * gradient.M11) + (gradient.M12 * gradient.M12))) + 1;
		float x = gradient.AnchorX + gradient.FractionX, y = gradient.AnchorY + gradient.FractionY;
		Rectangle bounds = instance.Bounds;
		if (!(dx < 1 << 20) || !(dy < 1 << 20) || !(Math.Abs(x) < 1 << 20) || !(Math.Abs(y) < 1 << 20))
		{
			return;
		}

		bounds.Intersect(Rectangle.FromLTRB((int)MathF.Floor(x - dx), (int)MathF.Floor(y - dy), (int)MathF.Ceiling(x + dx), (int)MathF.Ceiling(y + dy)));
		if (bounds.Width > 0 && bounds.Height > 0)
		{
			instance = new GpuInstance(bounds.X, bounds.Y, bounds.Width, bounds.Height, instance.Paint, instance.Coverage);
		}
	}

	/// <summary>Returns whether a gradient around a point has only opaque colours, and has them everywhere in an area.</summary>
	private bool Hides(in GpuPaint gradient, Rectangle area)
	{
		const int Colors = 1025;
		if (area.Width * (long)area.Height < PlainPixels)
		{
			return false;
		}

		// The ellipse is a circle of radius 1 in its own coordinates: with the corners all of the area is inside.
		foreach ((int x, int y) in new[] { (area.Left, area.Top), (area.Right - 1, area.Top), (area.Left, area.Bottom - 1), (area.Right - 1, area.Bottom - 1) })
		{
			float dx = x - gradient.AnchorX + 0.5F - gradient.FractionX, dy = y - gradient.AnchorY + 0.5F - gradient.FractionY;
			float u = (dx * gradient.M11) + (dy * gradient.M21) + gradient.ScaleX, v = (dx * gradient.M12) + (dy * gradient.M22) + gradient.ScaleY;
			if (!((u * u) + (v * v) < 0.998F))
			{
				return false;
			}
		}

		uint all = uint.MaxValue;
		foreach (uint color in MemoryMarshal.Cast<byte, uint>(this.recording.Data.Items.AsSpan((int)gradient.Offset * 4, Colors * 4)))
		{
			all &= color;
		}

		return all >= 0xFF000000u;
	}

	/// <summary>Describes a paint that has a shader.</summary>
	/// <param name="description">Receives the paint.</param>
	/// <param name="image">Receives a reference to the picture it reads.</param>
	private bool Describe(ref GpuPaint description, out GpuTexture? image)
	{
		image = null;
		switch (this.paint)
		{
			case LinearGradientPaint gradient when gradient.TryDescribe(out uint[] colors, out int shift, out double stepX, out double stepY):
				description.Kind = GpuPaintKind.Gradient;
				description.Offset = this.Table(colors);
				description.Stride = (uint)shift;
				description.A0 = (int)Phase(gradient.PositionAt(0, 0));
				description.A1 = (int)Phase(stepX);
				description.A2 = (int)Phase(stepY);
				return true;

			case PathGradientPaint gradient when gradient.TryDescribeRadial(out uint[] colors, out bool byDirection, out System.Numerics.Matrix3x2 toCircle, out double centerX, out double centerY, out System.Numerics.Vector2 focus):
				description.Kind = GpuPaintKind.Radial;
				description.Offset = this.Table(colors);
				description.Stride = byDirection ? 1U : 0U;
				description.M11 = toCircle.M11;
				description.M12 = toCircle.M12;
				description.M21 = toCircle.M21;
				description.M22 = toCircle.M22;

				Anchor(ref description, centerX, centerY);
				description.ScaleX = focus.X;
				description.ScaleY = focus.Y;
				if (!byDirection && gradient.Slope is { } slope)
				{
					// The part of the second colour is the distance from the centre times A0, plus A1.
					float steep = 1F / (slope.End - slope.Start);
					description.Color = slope.From;
					description.WholeX = (int)slope.To;
					description.A0 = MathCompat.SingleToInt32Bits(-steep);
					description.A1 = MathCompat.SingleToInt32Bits((1F - slope.Start) * steep);
					description.A2 = 1;
				}

				return true;

			case PathGradientPaint gradient when gradient.TryDescribeFan(out float[] triangles, out uint[]? colors, out float[]? factors, out double centerX, out double centerY, out float focus):
				description.Kind = GpuPaintKind.Fan;
				description.Offset = colors is null ? this.Table(factors!) : this.Table(colors);
				description.Stride = this.Table(triangles);
				description.A0 = triangles.Length / 8;
				description.A1 = colors is null ? 0 : 1;
				Anchor(ref description, centerX, centerY);
				description.ScaleX = focus;
				return true;

			case HatchPaint hatch:
				// The eight by eight pixels that repeat.
				description.Kind = GpuPaintKind.Hatch;
				description.Offset = this.Table(hatch.Cells);
				description.AnchorX = hatch.Origin.X;
				description.AnchorY = hatch.Origin.Y;
				return true;

			case ICopyPaintSource pixels when pixels.TryGetSource(out PixelBuffer source, out int dx, out int dy):
				bool self = ReferenceEquals(source, this.buffer);
				image = self ? this.snapshot?.Share() : this.Picture(source);
				if (image is null && (self || source.IsBlank))
				{
					// Transparent pixels (or a device that failed just now).
					return true;
				}

				description.Kind = GpuPaintKind.CopyPicture;
				description.AnchorX = dx;
				description.AnchorY = dy;
				return image is not null;

			case ICopyPaintSource pixels when pixels.TryGetScaled(out PixelBuffer source, out int dx, out int dy, out System.Numerics.Vector4 factors, out bool ofAlpha):
				image = this.Picture(source);
				description.Kind = GpuPaintKind.ScalePicture;
				description.AnchorX = dx;
				description.AnchorY = dy;
				description.Stride = ofAlpha ? 1U : 0U;
				description.M11 = factors.X;
				description.M12 = factors.Y;
				description.M21 = factors.Z;
				description.M22 = factors.W;
				return image is not null;

			case ICanvasPaintSource source when source.TryDescribe(out CanvasPaint shape):
				return this.Describe(shape, ref description, out image);

			case ImageSampler sampler:
				return this.Describe(sampler, ref description, out image);

			default:
				return false;
		}

		// The shader calculates with small numbers.
		static void Anchor(ref GpuPaint description, double x, double y)
		{
			description.AnchorX = (int)Math.Max(-1e9, Math.Min(1e9, Math.Floor(x)));
			description.AnchorY = (int)Math.Max(-1e9, Math.Min(1e9, Math.Floor(y)));
			description.FractionX = (float)(x - description.AnchorX);
			description.FractionY = (float)(y - description.AnchorY);
		}
	}

	private bool Describe(in CanvasPaint shape, ref GpuPaint description, out GpuTexture? image)
	{
		image = null;

		// The first pixel anchors the mapping: the shader calculates with small numbers.
		Point anchor = this.recording.Instances.Items[this.first].Bounds.Location;
		double px = anchor.X + 0.5, py = anchor.Y + 0.5;
		double x = (shape.XX * px) + (shape.YX * py) + shape.X0, y = (shape.XY * px) + (shape.YY * py) + shape.Y0;
		if (shape.Kind != CanvasPaintKind.Circle)
		{
			x = shape.SpreadX == CanvasSpread.Pad ? x : x - (2 * Math.Floor(x / 2));
			y = shape.SpreadY == CanvasSpread.Pad ? y : y - (2 * Math.Floor(y / 2));
		}

		description.AnchorX = anchor.X;
		description.AnchorY = anchor.Y;
		description.FractionX = (float)x;
		description.FractionY = (float)y;
		description.M11 = (float)shape.XX;
		description.M12 = (float)shape.XY;
		description.M21 = (float)shape.YX;
		description.M22 = (float)shape.YY;
		description.Stride = (uint)shape.SpreadX;
		if (shape.Kind != CanvasPaintKind.Image)
		{
			description.Kind = shape.Kind == CanvasPaintKind.Line ? GpuPaintKind.Line : GpuPaintKind.Circle;
			description.Offset = this.Table(shape.Colors!);
			description.A0 = shape.Colors!.Length - 1;
			description.ScaleX = shape.Focus.X;
			description.ScaleY = shape.Focus.Y;
			return true;
		}

		// A large image stays on the GPU for the next pictures; the texels of a small one come with the shapes.
		const int Small = 1 << 14, Words = 6;
		PixelBuffer texels = shape.Image!;
		image = this.Picture(texels);
		if (image is null && (long)texels.Width * texels.Height > Small)
		{
			image = this.engine.TryOpen(texels, new Rectangle(0, 0, texels.Width, texels.Height), AcceleratorMode.Full) is null ? null : this.Picture(texels);
			if (image is null && (long)texels.Width * texels.Height > GpuEngine.MaxPixels)
			{
				return false;
			}
		}

		uint pixels = uint.MaxValue;
		if (image is null && !this.recording.Tables.TryGetValue(texels, out pixels))
		{
			pixels = this.recording.AddColors(checked(texels.Width * texels.Height), out Span<uint> to);
			for (int row = 0; row < texels.Height; row++)
			{
				MemoryMarshal.Cast<byte, uint>(texels.Row(row)).CopyTo(to.Slice(row * texels.Width));
			}

			this.recording.Tables.Add(texels, pixels);
		}

		description.Kind = GpuPaintKind.Tile;
		description.Offset = this.recording.AddColors(Words, out Span<uint> words);
		Span<float> numbers = MemoryMarshal.Cast<uint, float>(words);
		numbers[0] = shape.Size.X;
		numbers[1] = shape.Size.Y;
		numbers[2] = shape.Origin.X;
		numbers[3] = shape.Origin.Y;
		numbers[4] = shape.Opacity;
		words[5] = pixels;
		description.A0 = texels.Width;
		description.A1 = texels.Height;
		description.A2 = (int)shape.SpreadX | ((int)shape.SpreadY << 2) | (shape.Transparent ? 16 : 0) | (shape.Wraps ? 32 : 0) | (shape.Nearest ? 64 : 0);
		return true;
	}

	/// <inheritdoc/>
	public override bool TryKeepInside(PixelBuffer mask)
	{
		if (this.closed)
		{
			return false;
		}

		GpuTexture? image = null;
		if (mask.Width != this.whole.Width || mask.Height != this.whole.Height || (!mask.IsBlank && (image = this.Picture(mask)) is null))
		{
			return false;
		}

		this.EndText();
		GpuRecording now = this.recording;
		int draws = now.Draws.Count;
		uint paint = this.AddPaint(new GpuPaint { Kind = image is null ? GpuPaintKind.Solid : GpuPaintKind.CopyPicture });
		now.Instances.Add(new GpuInstance(0, 0, this.whole.Width, this.whole.Height, paint, GpuInstance.Constant | 255));
		now.Bounds = this.whole;
		this.AddDraw(new GpuDraw { First = now.Instances.Count - 1, Count = 1, Program = GpuProgram.Keep }, image);
		this.Level(draws);
		if (image is not null)
		{
			this.gpu.Return(image);
		}

		return true;
	}

	private bool Describe(ImageSampler sampler, ref GpuPaint description, out GpuTexture? image)
	{
		image = null;
		if (!sampler.TryDescribeCanvas(out CanvasSampling shape) || shape.Source.Width == 0 || shape.Source.Height == 0)
		{
			return false;
		}

		Rectangle bounds = this.recording.Instances.Items[this.first].Bounds;
		for (int i = this.first + 1; i < this.recording.Instances.Count; i++)
		{
			bounds = Rectangle.Union(bounds, this.recording.Instances.Items[i].Bounds);
		}

		int reach = shape.Filter switch
		{
			CanvasFilter.Tent => (int)Math.Ceiling(Math.Max(shape.ScaleX, shape.ScaleY)),
			CanvasFilter.Cubic => (int)Math.Ceiling(2 * Math.Max(shape.ScaleX, shape.ScaleY)),
			_ => 1,
		};
		Rectangle part = GpuOperations.Texels(sampler, shape.Source, reach + 1, bounds);
		if (part.IsEmpty)
		{
			part = new Rectangle(0, 0, 1, 1);
		}

		if (sampler.RemoteSource is { } remote && (image = this.Picture(remote)) is not null)
		{
			if ((shape.ScaleX > 1 || shape.ScaleY > 1) && this.TryReduce(sampler, bounds, ref description, ref image))
			{
				return true;
			}

			description.Kind = GpuPaintKind.SamplePicture;
			description.Color = (uint)image!.Width | ((uint)image.Height << 16);
			description.Offset = (uint)sampler.Origin.X;
			description.Stride = (uint)sampler.Origin.Y;
			part = new Rectangle(Point.Empty, shape.Source);
		}
		else
		{
			if ((long)part.Width * part.Height > GpuEngine.MaxPixels && sampler.RemoteSource is null)
			{
				return false;
			}

			description.Kind = GpuPaintKind.Sample;
			description.Stride = (uint)part.Width;
			description.Offset = this.recording.AddColors(checked(part.Width * part.Height), out Span<uint> to);
			CopyTexels(sampler, part, to);
		}

		// The bounds of the shape anchor the mapping: the shader calculates with small numbers.
		Point anchor = bounds.Location;
		(double u, double v) = sampler.TexelAt(anchor.X, anchor.Y);
		double wholeU = Math.Floor(u), wholeV = Math.Floor(v);
		description.WholeX = (int)Clamp(wholeU - part.X);
		description.WholeY = (int)Clamp(wholeV - part.Y);
		description.FractionX = (float)(u - wholeU);
		description.FractionY = (float)(v - wholeV);
		description.A0 = part.Width;
		description.A1 = part.Height;
		description.A2 = (int)shape.Filter;
		description.M11 = shape.DeviceToSource.M11;
		description.M12 = shape.DeviceToSource.M12;
		description.M21 = shape.DeviceToSource.M21;
		description.M22 = shape.DeviceToSource.M22;
		description.AnchorX = anchor.X;
		description.AnchorY = anchor.Y;
		description.ScaleX = shape.ScaleX;
		description.ScaleY = shape.ScaleY;
		return true;

		static double Clamp(double value) => Math.Max(-1e9, Math.Min(1e9, value));
	}

	/// <summary>
	/// Makes the paint of a reduced image a copy of its result, which passes over the columns and the rows calculate first:
	/// together they read far fewer texels.
	/// </summary>
	private bool TryReduce(ImageSampler sampler, Rectangle region, ref GpuPaint description, ref GpuTexture? image)
	{
		if (!sampler.TryDescribe(out SamplerKernel kernel) || !kernel.AxisAligned)
		{
			return false;
		}

		int reach = (int)Math.Ceiling(2 * Math.Max(kernel.ScaleX, kernel.ScaleY));
		Rectangle part = GpuOperations.Texels(sampler, kernel.Source, reach + 1, region);
		if (part.IsEmpty)
		{
			return false;
		}

		if (this.Rent(region.Size) is not { } target)
		{
			return false;
		}

		(double u, double v) = sampler.TexelAt(region.X, region.Y);
		GpuRecording now = this.recording;
		int step = now.Steps.Extend(2);
		now.Steps.Items[step] = new GpuStep
		{
			Area = new Rectangle(sampler.Origin.X + part.X, sampler.Origin.Y + part.Y, part.Width, part.Height),
			Place = new Rectangle(0, 0, part.Width, region.Height),
		};
		AddTaps(ref now.Steps.Items[step], v - part.Y, kernel.DeviceToSource.M22, region.Height, part.Height, kernel.ScaleY);
		now.Steps.Items[step + 1] = new GpuStep { Area = new Rectangle(0, 0, part.Width, region.Height), Place = new Rectangle(Point.Empty, region.Size) };
		AddTaps(ref now.Steps.Items[step + 1], u - part.X, kernel.DeviceToSource.M11, region.Width, part.Width, kernel.ScaleX);
		now.Reduced.Add(new GpuReduced { Source = image!, Target = target, Step = step });
		image = target.Share();
		description.Kind = GpuPaintKind.CopyPicture;
		description.AnchorX = region.X;
		description.AnchorY = region.Y;
		return true;

		void AddTaps(ref GpuStep pass, double origin, double move, int count, int size, float scale)
		{
			(int[] first, float[] weights, int taps) = GpuOperations.Taps(origin, move, count, size, kernel, scale);
			int reads = 0;
			for (int i = 0; i < first.Length; i++)
			{
				reads = Math.Max(reads, Pair(weights.AsSpan(i * taps, taps), default));
			}

			pass.Count = reads;
			int start = now.Numbers.Extend(first.Length * 2 * reads);
			pass.First = start / 2;
			for (int i = 0; i < first.Length; i++)
			{
				Span<float> own = now.Numbers.Items.AsSpan(start + (i * 2 * reads), 2 * reads);
				own.Clear();
				Pair(weights.AsSpan(i * taps, taps), own);
				for (int k = 0; k < own.Length; k += 2)
				{
					own[k] += first[i];
				}
			}
		}
	}

	/// <summary>
	/// Makes one read between two texels of two weights with the same sign: the distance from the first texel, and the weight.
	/// </summary>
	/// <returns>The number of reads.</returns>
	private static int Pair(ReadOnlySpan<float> weights, Span<float> reads)
	{
		int count = 0;
		for (int i = 0; i < weights.Length; i++)
		{
			float weight = weights[i], distance = i;
			if (weight == 0)
			{
				continue;
			}

			if (i + 1 < weights.Length && weight * weights[i + 1] > 0)
			{
				weight += weights[++i];
				distance += weights[i] / weight;
			}

			if (!reads.IsEmpty)
			{
				reads[2 * count] = distance;
				reads[(2 * count) + 1] = weight;
			}

			count++;
		}

		return count;
	}

	private static void CopyTexels(ImageSampler sampler, Rectangle part, Span<uint> to)
	{
		if (sampler.RemoteSource is { } lost)
		{
			for (int y = 0; y < part.Height; y++)
			{
				PixelConverter.ToPArgb(lost.Layout, lost.Row(sampler.Origin.Y + part.Y + y), sampler.Origin.X + part.X, lost.Palette, to.Slice(y * part.Width, part.Width));
			}

			return;
		}

		ReadOnlySpan<uint> texels = sampler.Texels(out int origin, out int pitch, out byte[]? rented);
		for (int y = 0; y < part.Height; y++)
		{
			texels.Slice(origin + ((part.Y + y) * pitch) + part.X, part.Width).CopyTo(to.Slice(y * part.Width));
		}

		if (rented != null)
		{
			ArrayBuffers<byte>.Return(rented);
		}
	}

	/// <summary>Returns a reference to the texture of another bitmap when its pixels are on this device.</summary>
	private GpuTexture? Picture(PixelBuffer source)
		=> source.Remote is GpuPicture other && other != this && ReferenceEquals(other.gpu, this.gpu) ? other.Share() : null;

	/// <summary>Adds the colours of the current paint for an area.</summary>
	private void Colors(ref GpuPaint description, Rectangle area)
	{
		uint offset = this.recording.AddColors(checked(area.Width * area.Height), out Span<uint> to);
		for (int y = 0; y < area.Height; y++)
		{
			this.paint!.GetSpan(area.X, area.Y + y, to.Slice(y * area.Width, area.Width));
		}

		description.Offset = offset;
		description.Stride = (uint)area.Width;
		description.AnchorX = area.X;
		description.AnchorY = area.Y;
	}

	private uint AddPaint(in GpuPaint description)
	{
		GpuList<GpuPaint> paints = this.recording.Paints;
		bool plain = description.Kind == GpuPaintKind.Solid && description.Read == GpuReadMode.None;
		if (plain && this.lastSolidPaint >= 0 && this.lastSolidPaint < paints.Count && this.lastSolid == description.Color)
		{
			return (uint)this.lastSolidPaint;
		}

		if (plain)
		{
			this.lastSolid = description.Color;
			this.lastSolidPaint = paints.Count;
		}

		paints.Add(description);
		return (uint)paints.Count - 1;
	}

	/// <summary>Adds a draw with its own reference to the image, without its level.</summary>
	private void AddDraw(GpuDraw draw, GpuTexture? image)
	{
		draw.Image = image?.Share();
		this.recording.Draws.Add(draw);
	}

	private void EndText() => this.EndText(this.recording.Instances.Count);

	/// <summary>Makes the glyphs before the instance <paramref name="end"/> a draw.</summary>
	private void EndText(int end)
	{
		if (this.textFirst < 0)
		{
			return;
		}

		GpuRecording now = this.recording;
		uint table = 0;
		if (this.textGamma is { } tables && !now.Tables.TryGetValue(tables, out table))
		{
			// Encode as 16-bit values, then Decode as bytes: 128 + 1024 words. They come after the glyphs: an offset of zero means no tables.
			table = now.AddColors(128 + 1024, out Span<uint> to);
			tables.Encode.AsSpan().CopyTo(MemoryMarshal.Cast<uint, ushort>(to));
			tables.Decode.AsSpan().CopyTo(MemoryMarshal.AsBytes(to.Slice(128)));
			now.Tables.Add(tables, table);
		}

		uint index = this.AddPaint(new GpuPaint { Color = this.textColor, Offset = table, Read = GpuReadMode.Text });
		GpuInstance[] items = now.Instances.Items;
		for (int i = this.textFirst; i < end; i++)
		{
			items[i].Paint = index;
			now.Bounds = Union(now.Bounds, items[i].Bounds);
		}

		int draws = now.Draws.Count;
		now.Draws.Add(new GpuDraw { First = this.textFirst, Count = end - this.textFirst, Program = GpuProgram.Read });
		this.textFirst = -1;
		this.Level(draws);
	}

	private void ResetLevels()
	{
		this.hasLevels = false;
		this.lastSolidPaint = -1;
		this.textFirst = -1;
	}

	/// <summary>
	/// Puts the draws of a shape into a pass. A shape that reads the pixels before needs those of the earlier shapes under
	/// it from an earlier pass; all others only have to come after them. Shapes apart from each other share the passes.
	/// </summary>
	private void Level(int firstDraw)
	{
		GpuRecording now = this.recording;
		bool reads = false;
		for (int i = firstDraw; i < now.Draws.Count; i++)
		{
			reads |= now.Draws.Items[i].Program == GpuProgram.Read;
		}

		if (!this.hasLevels)
		{
			if (!reads)
			{
				return;
			}

			this.levelsPitch = (this.whole.Width >> CellShift) + 1;
			int cells = this.levelsPitch * this.whole.Height;
			if (this.levels is null)
			{
				this.levels = new ushort[cells];
			}
			else
			{
				Array.Clear(this.levels, 0, cells);
			}

			this.hasLevels = true;
			this.Mark(0, firstDraw, 1);
		}

		int last = 0;
		for (int i = firstDraw; i < now.Draws.Count; i++)
		{
			ref GpuDraw draw = ref now.Draws.Items[i];
			for (int k = draw.First; k < draw.First + draw.Count; k++)
			{
				last = Math.Max(last, this.LastLevel(now.Instances.Items[k].Bounds));
			}
		}

		int level = reads ? last : Math.Max(last - 1, 0);
		for (int i = firstDraw; i < now.Draws.Count; i++)
		{
			now.Draws.Items[i].Level = level;
		}

		now.MaxLevel = Math.Max(now.MaxLevel, level);
		this.Mark(firstDraw, now.Draws.Count, (ushort)Math.Min(level + 1, ushort.MaxValue));
	}

	private int LastLevel(Rectangle area)
	{
		int last = 0, left = area.Left >> CellShift, count = ((area.Right - 1) >> CellShift) - left + 1;
		for (int y = area.Top; y < area.Bottom; y++)
		{
			foreach (ushort level in this.levels.AsSpan((y * this.levelsPitch) + left, count))
			{
				last = Math.Max(last, level);
			}
		}

		return last;
	}

	private void Mark(int firstDraw, int endDraw, ushort value)
	{
		GpuRecording now = this.recording;
		for (int i = firstDraw; i < endDraw; i++)
		{
			GpuDraw draw = now.Draws.Items[i];
			for (int k = draw.First; k < draw.First + draw.Count; k++)
			{
				Rectangle area = now.Instances.Items[k].Bounds;
				int left = area.Left >> CellShift, count = ((area.Right - 1) >> CellShift) - left + 1;
				for (int y = area.Top; y < area.Bottom; y++)
				{
					this.levels.AsSpan((y * this.levelsPitch) + left, count).Fill(value);
				}
			}
		}
	}
}
