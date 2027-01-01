// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Geometry;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// The coverage of filled and stroked paths that were drawn more than once: a map or a chart that is drawn again for every frame has
/// the same ones each time, and rasterizing them takes longer than comparing their points. Every thread may use it.
/// </summary>
internal static class KnownShapes
{
	/// <summary>The points from which a path is worth the comparison.</summary>
	public const int MinimumPoints = 16;

	private const int MaximumShapes = 4096;
	private const long MaximumBytes = 32L << 20;
	private static readonly Dictionary<ulong, LinkedListNode<Shape>> Shapes = new();

	// The one drawn last is the first.
	private static readonly LinkedList<Shape> ByUse = new();
	private static long bytes;

	/// <summary>Gets the memory of the coverage and the points.</summary>
	public static long Bytes
	{
		get
		{
			lock (ByUse)
			{
				return bytes;
			}
		}
	}

	/// <summary>Looks a path up.</summary>
	/// <param name="geometry">The path.</param>
	/// <param name="view">What else the coverage depends on.</param>
	/// <param name="key">What <see cref="Keep"/> takes.</param>
	/// <param name="again">Whether it was drawn before: then its coverage is worth keeping.</param>
	/// <returns>The coverage, or <see langword="null"/>.</returns>
	public static object? Find(PathGeometry geometry, in View view, out ulong key, out bool again)
	{
		key = Hash(geometry, view);
		lock (ByUse)
		{
			again = Shapes.TryGetValue(key, out LinkedListNode<Shape>? node);
			if (node is null)
			{
				// Only that it was drawn: most paths of an animation never come back.
				Shapes.Add(key, ByUse.AddFirst(new Shape { Key = key }));
				Trim();
				return null;
			}

			ByUse.Remove(node);
			ByUse.AddFirst(node);
			Shape shape = node.Value;
			return shape.Coverage is not null && shape.View.Equals(view) && shape.Types.AsSpan().SequenceEqual(geometry.Types)
				&& MemoryMarshal.AsBytes(shape.Points.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(geometry.Points)) ? shape.Coverage : null;
		}
	}

	/// <summary>Keeps the coverage of a path that <see cref="Find"/> did not have.</summary>
	/// <param name="key">The key from <see cref="Find"/>.</param>
	/// <param name="geometry">The path.</param>
	/// <param name="view">What else the coverage depends on.</param>
	/// <param name="coverage">The coverage, which nobody changes any more.</param>
	/// <param name="size">Its bytes.</param>
	public static void Keep(ulong key, PathGeometry geometry, in View view, object coverage, long size)
	{
		// One shape must not push all others out.
		size += geometry.Count * 9L;
		if (size > MaximumBytes / 4)
		{
			return;
		}

		Shape shape = new() { Key = key, View = view, Points = geometry.Points.ToArray(), Types = geometry.Types.ToArray(), Coverage = coverage, Bytes = size };
		lock (ByUse)
		{
			if (Shapes.TryGetValue(key, out LinkedListNode<Shape>? node))
			{
				Remove(node);
			}

			Shapes.Add(key, ByUse.AddFirst(shape));
			bytes += size;
			Trim();
		}
	}

	/// <summary>Forgets everything.</summary>
	public static void Clear()
	{
		lock (ByUse)
		{
			Shapes.Clear();
			ByUse.Clear();
			bytes = 0;
		}
	}

	private static void Trim()
	{
		while (ByUse.Count > MaximumShapes || bytes > MaximumBytes)
		{
			Remove(ByUse.Last!);
		}
	}

	private static void Remove(LinkedListNode<Shape> node)
	{
		bytes -= node.Value.Bytes;
		Shapes.Remove(node.Value.Key);
		ByUse.Remove(node);
	}

	private static ulong Hash(PathGeometry geometry, in View view)
	{
		const ulong Prime = 0x9E3779B97F4A7C15;
		ulong hash = ((ulong)(uint)view.GetHashCode() * Prime) ^ (ulong)geometry.Count;
		foreach (ulong point in MemoryMarshal.Cast<PointF, ulong>(geometry.Points))
		{
			hash = (hash ^ point) * Prime;
			hash ^= hash >> 32;
		}

		return hash;
	}

	/// <summary>What the coverage of a path depends on, apart from the path.</summary>
	/// <param name="ToDevice">The transformation.</param>
	/// <param name="Rule">The fill rule.</param>
	/// <param name="Antialias">Whether the edges are smooth.</param>
	/// <param name="BoxFilter">Whether their coverage is that of GDI+.</param>
	/// <param name="PixelCenter">The place of the centre of a pixel.</param>
	/// <param name="Limit">The pixels that may change.</param>
	/// <param name="Whole">All pixels.</param>
	/// <param name="Pen">The pen of a stroke.</param>
	internal readonly record struct View(Matrix3x2 ToDevice, FillRule Rule, bool Antialias, bool BoxFilter, float PixelCenter, Rectangle Limit, Rectangle Whole, Pen? Pen = null);

	/// <summary>The pen of a stroke, when it has no arrays and no caps of its own.</summary>
	internal readonly record struct Pen(float Width, JoinStyle Join, float MiterLimit, CapStyle StartCap, CapStyle EndCap, DashCapStyle DashCap, DashPatternStyle Dash, float DashOffset, PenAlign Alignment, Matrix3x2 Transform, bool Dots)
	{
		/// <summary>Returns the pen of a description.</summary>
		/// <param name="pen">The description.</param>
		/// <returns><see langword="null"/> for a pen whose strokes are not kept.</returns>
		public static Pen? Of(PenDescription pen)
			=> pen.CustomStartCap is not null || pen.CustomEndCap is not null || pen.DashStyle == DashPatternStyle.Custom || pen.CompoundArray is { Length: > 0 } ? null
				: new Pen(pen.Width, pen.LineJoin, pen.MiterLimit, pen.StartCap, pen.EndCap, pen.DashCap, pen.DashStyle, pen.DashOffset, pen.Alignment, pen.Transform, pen.ZeroLengthCapsDrawDot);
	}

	private sealed class Shape
	{
		public ulong Key { get; init; }

		public View View { get; init; }

		public PointF[] Points { get; init; } = Array.Empty<PointF>();

		public byte[] Types { get; init; } = Array.Empty<byte>();

		public object? Coverage { get; init; }

		public long Bytes { get; init; }
	}
}
