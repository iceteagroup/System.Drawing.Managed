// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// What a piece of glass does to every pixel: where it reads the picture, and how much light or shade lies on it. It depends
/// only on the shape, so the last ones are kept.
/// </summary>
/// <remarks>
/// The surface is flat with a rounded edge, a quarter of the superellipse x⁴ + y⁴ = 1, and light goes straight down into it
/// (Snell's law). Only the corners and one pixel between them are stored: everything between two corners is the same.
/// </remarks>
internal sealed class GlassLens
{
	/// <summary>The steps of <see cref="ShiftX"/> in a pixel, as a power of two.</summary>
	public const int ShiftBits = 6;

	private const int MaxKept = 32;
	private const long MaxKeptPixels = 1 << 21;
	private static readonly LinkedList<(Key Key, GlassLens Lens)> Kept = new();

	private GlassLens(in Key key)
	{
		this.Width = key.Width;
		this.Height = key.Height;
		int count = key.Width * key.Height;
		this.ShiftX = new short[count];
		this.ShiftY = new short[count];
		this.Coverage = new byte[count];
		this.Light = new byte[count];
		this.Shade = new byte[count];
		this.Fill(key);
	}

	/// <summary>Gets the columns that are stored.</summary>
	public int Width { get; }

	/// <summary>Gets the rows that are stored.</summary>
	public int Height { get; }

	/// <summary>Gets how far to the right of a pixel the glass shows the picture.</summary>
	public short[] ShiftX { get; }

	/// <summary>Gets how far below.</summary>
	public short[] ShiftY { get; }

	/// <summary>Gets the coverage of the shape.</summary>
	public byte[] Coverage { get; }

	/// <summary>Gets the strength of the light.</summary>
	public byte[] Light { get; }

	/// <summary>Gets the strength of the shade.</summary>
	public byte[] Shade { get; }

	/// <summary>Returns the lens of a piece of glass.</summary>
	public static GlassLens Get(in GlassJob job)
	{
		// From here on, neither the edge nor the light reaches inwards.
		int reach = (int)MathF.Ceiling(Math.Max(Math.Max(job.Radius, job.Edge), 32F * job.Scale)) + 1;
		Key key = new(
			Math.Min(job.Bounds.Width, (2 * reach) + 1),
			Math.Min(job.Bounds.Height, (2 * reach) + 1),
			job.Radius,
			job.Edge,
			job.Depth,
			job.Highlight,
			job.Scale);
		lock (Kept)
		{
			for (LinkedListNode<(Key Key, GlassLens Lens)>? node = Kept.First; node != null; node = node.Next)
			{
				if (node.Value.Key == key)
				{
					Kept.Remove(node);
					Kept.AddFirst(node);
					return node.Value.Lens;
				}
			}
		}

		GlassLens lens = new(key);
		lock (Kept)
		{
			Kept.AddFirst((key, lens));
			long pixels = 0;
			int count = 0;
			for (LinkedListNode<(Key Key, GlassLens Lens)>? node = Kept.First; node != null;)
			{
				LinkedListNode<(Key Key, GlassLens Lens)>? next = node.Next;
				pixels += node.Value.Lens.Coverage.Length;
				if (++count > MaxKept || (count > 1 && pixels > MaxKeptPixels))
				{
					Kept.Remove(node);
				}

				node = next;
			}
		}

		return lens;
	}

	/// <summary>Returns the stored column (or row) of a pixel.</summary>
	public static int Stored(int at, int size, int stored)
	{
		int corner = stored / 2;
		return at < corner ? at : at >= size - (stored - corner - 1) ? at - size + stored : corner;
	}

	private void Fill(in Key key)
	{
		float[] bend = Bend(key.Edge, key.Depth);
		float centerX = key.Width / 2F, centerY = key.Height / 2F, flatX = centerX - key.Radius, flatY = centerY - key.Radius;
		for (int y = 0; y < key.Height; y++)
		{
			for (int x = 0; x < key.Width; x++)
			{
				float px = x + 0.5F - centerX, py = y + 0.5F - centerY;
				float qx = Math.Abs(px) - flatX, qy = Math.Abs(py) - flatY;
				float nx, ny, inside;
				if (qx > 0F && qy > 0F)
				{
					float length = MathF.Sqrt((qx * qx) + (qy * qy));
					inside = key.Radius - length;
					nx = qx / length;
					ny = qy / length;
				}
				else
				{
					inside = key.Radius - Math.Max(qx, qy);
					(nx, ny) = qx > qy ? (1F, 0F) : (0F, 1F);
				}

				nx = px < 0F ? -nx : nx;
				ny = py < 0F ? -ny : ny;
				int i = (y * key.Width) + x;
				this.Coverage[i] = Byte(inside + 0.5F);
				if (this.Coverage[i] == 0)
				{
					continue;
				}

				inside = Math.Max(inside, 0F);
				if (inside < key.Edge)
				{
					float shift = bend[(int)(inside / key.Edge * (bend.Length - 1))];
					this.ShiftX[i] = Shift(-nx * shift);
					this.ShiftY[i] = Shift(-ny * shift);
				}

				// The light comes from the upper left, and some of it leaves at the lower right.
				float lit = (nx * -0.55F) + (ny * -0.835F);
				lit = lit > 0F ? lit : lit * -0.6F;
				float line = (inside - (0.9F * key.Scale)) / (0.75F * key.Scale);
				float light = (float)Math.Exp(-line * line) + (0.28F * (float)Math.Exp(-inside / (5F * key.Scale)));
				this.Light[i] = Byte(key.Highlight * (0.22F + (0.78F * lit * lit)) * light);
				this.Shade[i] = Byte(key.Highlight * 0.19F * Math.Max(0F, ny) * (float)Math.Exp(-inside / (7F * key.Scale)));
			}
		}
	}

	/// <summary>Returns how far the edge bends the picture, from the rim inwards.</summary>
	private static float[] Bend(float edge, float depth)
	{
		float[] bend = new float[1025];
		if (depth > 0F)
		{
			for (int i = 0; i < bend.Length - 1; i++)
			{
				float u = 1F - Math.Max(i / (float)(bend.Length - 1), 0.012F);
				float height = MathF.Sqrt(MathF.Sqrt(1F - (u * u * u * u)));
				float slope = u * u * u / (height * height * height);
				float angle = MathF.Atan(slope);
				bend[i] = (float)Math.Tan(angle - (float)Math.Asin(MathF.Sin(angle) / GlassJob.Index)) * ((height * edge * 0.5F) + depth);
			}
		}

		return bend;
	}

	private static byte Byte(float value) => (byte)((Math.Min(Math.Max(value, 0F), 1F) * 255F) + 0.5F);

	private static short Shift(float pixels) => (short)MathF.Round(Math.Min(Math.Max(pixels, -500F), 500F) * (1 << ShiftBits));

	private readonly record struct Key(int Width, int Height, float Radius, float Edge, float Depth, float Highlight, float Scale);
}
