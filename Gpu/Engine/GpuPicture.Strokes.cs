// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>Records the segments of stroked lines.</summary>
internal sealed unsafe partial class GpuPicture
{
	private int strokePaint;

	/// <inheritdoc/>
	public override void Stroke(Polylines lines, in CanvasStroke style, Rectangle limit)
	{
		GpuRecording now = this.recording;
		var paint = new GpuPaint { Color = this.solid, M11 = style.Half, M12 = style.Cap, M21 = style.RoundCaps ? 1 : 0, M22 = style.Miter ? 1 : 0 };
		uint index = this.StrokePaint(paint);
		int first = now.Instances.Count;

		// One pixel more: the edges of the pixels.
		var reach = new Vector2((style.Half * style.Reach) + 1);
		Vector2 low = new(limit.Left, limit.Top), high = new(limit.Right, limit.Bottom), least = high, most = low;
		float area = 0;
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> points = lines.GetFigure(f);
			bool closed = lines.IsClosed(f);

			// The points between the one before the first segment and the one after the last.
			int start = (int)now.AddColors(2 * (points.Length + 3), out Span<uint> words);
			Span<Vector2> to = MemoryMarshal.Cast<uint, Vector2>(words);
			int count = 1;
			Vector2 last = points[0].ToVector2();
			to[1] = last + style.Offset;
			for (int i = 1; i < points.Length; i++)
			{
				Vector2 point = points[i].ToVector2();
				if (Vector2.DistanceSquared(point, last) >= CanvasStroke.Shortest)
				{
					last = point;
					to[++count] = point + style.Offset;
				}
			}

			int segments = count - 1;
			if (closed)
			{
				// A closed line that ends where it began has that segment already.
				if (Vector2.DistanceSquared(to[count], to[1]) < CanvasStroke.Shortest)
				{
					count--;
				}

				segments = count;
				to[0] = to[count];
				to[count + 1] = to[1];
				to[count + 2] = to[2];
			}
			else
			{
				to[0] = to[1];
				to[count + 1] = to[count];
			}

			int next = now.Instances.Extend(segments), used = next;
			Span<GpuInstance> items = now.Instances.Items;
			for (int i = 0; i < segments; i++)
			{
				Vector2 a = to[i + 1], b = to[i + 2];
				Vector2 from = Vector2.Max(Vector2.Min(a, b) - reach, low), end = Vector2.Min(Vector2.Max(a, b) + reach, high);
				if (!(end.X > from.X && end.Y > from.Y))
				{
					continue;
				}

				least = Vector2.Min(least, from);
				most = Vector2.Max(most, end);
				area += Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y) + 1;
				int x = (int)from.X, y = (int)from.Y;
				uint flags = GpuInstance.Shape & ~(GpuInstance.First | GpuInstance.Last);
				flags |= closed && i == 0 ? GpuInstance.First : closed && i == segments - 1 ? GpuInstance.Last : 0;
				items[used++] = new GpuInstance(x, y, (int)MathF.Ceiling(end.X) - x, (int)MathF.Ceiling(end.Y) - y, index, flags | (uint)(start + (2 * i)));
			}

			now.Instances.Count = used;
		}

		int total = now.Instances.Count - first;
		if (total > 0)
		{
			this.EndText(first);
			now.Bounds = Union(now.Bounds, Rectangle.FromLTRB((int)least.X, (int)least.Y, (int)MathF.Ceiling(most.X), (int)MathF.Ceiling(most.Y)));
			this.painted += (long)(area * ((2 * style.Half) + 1));
			int draws = now.Draws.Count;
			this.AddDraw(new GpuDraw { First = first, Count = total, Program = GpuProgram.Stroke }, null);
			this.Level(draws);
		}

		this.first = now.Instances.Count;
	}

	/// <summary>Adds a paint, unless the last stroke had the same.</summary>
	private uint StrokePaint(in GpuPaint paint)
	{
		GpuList<GpuPaint> paints = this.recording.Paints;
		if (this.strokePaint < paints.Count)
		{
			ref readonly GpuPaint known = ref paints.Items[this.strokePaint];
			if (known.Color == paint.Color && known.M11 == paint.M11 && known.M12 == paint.M12 && known.M21 == paint.M21 && known.M22 == paint.M22
				&& known.Kind == GpuPaintKind.Solid && known.Read == GpuReadMode.None)
			{
				return (uint)this.strokePaint;
			}
		}

		this.strokePaint = paints.Count;
		paints.Add(paint);
		return (uint)this.strokePaint;
	}
}
