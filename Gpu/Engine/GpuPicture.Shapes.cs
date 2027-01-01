// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>Records the shapes whose coverage the GPU calculates.</summary>
internal sealed unsafe partial class GpuPicture
{
	private const int CircleSteps = 256;
	private const int MaxCircles = 1024;
	private static readonly ConcurrentDictionary<int, float[]> Circles = new();

	/// <inheritdoc/>
	public override void BeginShape(in CanvasShape shape)
	{
		this.blurred = shape.Deviation > 0;
		var box = new GpuShape
		{
			Center = shape.Center,
			Axis = shape.Axis,
			Half = shape.Half,
			Radii = shape.Radii,
			HoleRadii = shape.HoleRadii,
			Line = shape.Line,
			Deviation = shape.Deviation,
		};
		if (shape.Deviation > 0 && shape.Line <= 0 && shape.Half.X == shape.Half.Y && shape.Radii == shape.Half)
		{
			// The blur relative to the radius, in steps too small to see.
			const int Steps = 64;
			int blur = (int)Math.Min(Math.Max((shape.Deviation / shape.Half.X * Steps) + 0.5F, 1F), 1 << 20);
			float[] table = Circles.TryGetValue(blur, out float[]? known) ? known : AddCircle(blur, blur / (float)Steps);
			if (!this.recording.Tables.TryGetValue(table, out box.Table))
			{
				box.Table = this.recording.AddColors(table.Length, out Span<uint> to);
				MemoryMarshal.Cast<float, uint>(table).CopyTo(to);
				this.recording.Tables.Add(table, box.Table);
			}

			box.Kind = GpuShapeKind.Circle;
			box.Scale = (CircleSteps - 1) / (shape.Half.X * CircleReach(blur / (float)Steps));
		}

		this.AddShape(box);
	}

	/// <inheritdoc/>
	public override bool BeginBlur(Rectangle area, ReadOnlySpan<byte> coverage, int stride, float deviation)
	{
		this.blurred = true;

		// A wide blur has no details: texels of several pixels are enough.
		int k = 1;
		while (deviation >= 4 * k)
		{
			k *= 2;
		}

		int reach = (int)Math.Ceiling(3 * deviation) + k;
		Rectangle region = Rectangle.Inflate(area, reach, reach);
		int width = (region.Width + k - 1) / k, height = (region.Height + k - 1) / k;
		int size = this.gpu.BlurTextureSize;
		if (width + 2 > size || height + 2 > size)
		{
			this.blurred = false;
			return false;
		}

		GpuRecording now = this.recording;
		Point at = Place(now, width + 2, size);
		if (at.Y + height + 2 > size || now.Data.Count + ((long)area.Width * area.Height) > int.MaxValue / 2)
		{
			// The texture is full. Nothing of this shape is recorded yet.
			this.EndText();
			this.Flush();
			this.first = 0;
			now = this.recording;
			at = Point.Empty;
		}

		now.NextBlur = new Point(at.X + width + 2, at.Y);
		now.BlurColumns = Math.Max(now.BlurColumns, at.X + width + 2);
		now.BlurRows = Math.Max(now.BlurRows, at.Y + height + 2);
		int offset = now.AddData(checked(area.Width * area.Height));
		Span<byte> to = now.Data.Items.AsSpan(offset, area.Width * area.Height);
		for (int y = 0; y < area.Height; y++)
		{
			coverage.Slice(y * stride, area.Width).CopyTo(to.Slice(y * area.Width));
		}

		// The mean of the pixels of a texel and the interpolation between texels blur as well.
		double rest = (deviation * (double)deviation) - (((k * k) - 1) / 12.0) - (k == 1 ? 0 : k * k / 6.0);
		now.Blurs.Add(new GpuBlur
		{
			X = (uint)at.X + 1,
			Y = (uint)at.Y + 1,
			Width = (uint)width,
			Height = (uint)height,
			Offset = (uint)offset,
			SourceWidth = area.Width,
			SourceHeight = area.Height,
			Reduction = k,
			OriginX = -reach,
			OriginY = -reach,
			Deviation = (float)Math.Sqrt(rest) / k,
		});
		this.AddShape(new GpuShape
		{
			Kind = GpuShapeKind.Blurred,
			Center = new Vector2(at.X + 1 - (region.X / (float)k), at.Y + 1 - (region.Y / (float)k)),
			Scale = 1F / k,
		});
		return true;
	}

	/// <inheritdoc/>
	public override void EndShape()
	{
		this.shape = 0;
		this.blurred = false;
	}

	/// <summary>Returns where a blur goes: next to the last one, or below all when there is no room.</summary>
	private static Point Place(GpuRecording recording, int width, int size)
		=> recording.NextBlur.X + width <= size ? recording.NextBlur : new Point(0, recording.BlurRows);

	// How far the blurred circle reaches, in radii.
	private static float CircleReach(float deviation) => 1 + (3 * deviation);

	/// <summary>
	/// Returns the coverage of a circle of radius 1 after a Gaussian blur, from the centre outwards: the circle has a formula
	/// along one axis, the other one is summed up.
	/// </summary>
	private static float[] AddCircle(int key, float deviation)
	{
		const int Rows = 48;
		float[] table = new float[CircleSteps];
		double low = Math.Max(-1, -4 * deviation), step = -2 * low / Rows;
		for (int i = 0; i < table.Length; i++)
		{
			double x = i / (double)(CircleSteps - 1) * CircleReach(deviation), sum = 0;
			for (int k = 0; k < Rows; k++)
			{
				double y = low + ((k + 0.5) * step), half = Math.Sqrt(Math.Max(0, 1 - (y * y))), d = y / deviation;
				sum += Math.Exp(-0.5 * d * d) * 0.5 * (Erf((x + half) / deviation) - Erf((x - half) / deviation));
			}

			table[i] = (float)Math.Max(0, Math.Min(1, sum * step * 0.3989422804 / deviation));
		}

		if (Circles.Count >= MaxCircles)
		{
			Circles.Clear();
		}

		Circles[key] = table;
		return table;

		// The error function of v / sqrt(2), to 5e-4 (Abramowitz and Stegun, 7.1.27).
		static double Erf(double v)
		{
			double a = Math.Abs(v) * 0.7071067812, t = 1 + ((0.278393 + ((0.230389 + ((0.000972 + (0.078108 * a)) * a)) * a)) * a);
			t *= t;
			return Math.Sign(v) * (1 - (1 / (t * t)));
		}
	}

	private void AddShape(in GpuShape shape)
	{
		uint offset = this.recording.AddColors(sizeof(GpuShape) / 4, out Span<uint> to);
		MemoryMarshal.Cast<uint, GpuShape>(to)[0] = shape;
		this.shape = GpuInstance.Shape | offset;
	}
}
