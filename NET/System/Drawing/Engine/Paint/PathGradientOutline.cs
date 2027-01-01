// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Threading;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// The boundary of a path gradient, with what is worked out from its points. Programs often make the same brush again for
/// every frame: the last outlines of curves are kept.
/// </summary>
internal sealed class PathGradientOutline
{
	private const int Kept = 8;
	private const int MaxCurvePoints = 32;

	[ThreadStatic]
	private static PathGradientOutline?[]? last;

	[ThreadStatic]
	private static int next;

	private PointF[]? curvePoints;
	private byte[]? curveTypes;
	private PathGradientFan? fan;

	/// <summary>Initializes a new instance of the <see cref="PathGradientOutline"/> class.</summary>
	/// <param name="points">The points, which nobody changes any more.</param>
	public PathGradientOutline(PointF[] points)
	{
		this.Points = points;
		float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
		bool finite = true;
		foreach (PointF p in points)
		{
			finite &= MathCompat.IsFinite(p.X) && MathCompat.IsFinite(p.Y);
			left = MathF.Min(left, p.X);
			top = MathF.Min(top, p.Y);
			right = MathF.Max(right, p.X);
			bottom = MathF.Max(bottom, p.Y);
		}

		this.IsFinite = finite;
		this.Bounds = points.Length == 0 ? RectangleF.Empty : RectangleF.FromLTRB(left, top, right, bottom);
	}

	/// <summary>Gets the points. They must not be changed.</summary>
	public PointF[] Points { get; }

	/// <summary>Gets a value indicating whether all coordinates are numbers.</summary>
	public bool IsFinite { get; }

	/// <summary>Gets the smallest rectangle around the points.</summary>
	public RectangleF Bounds { get; }

	/// <summary>Returns the outline of a path with few points, if it is one of the last ones of this thread.</summary>
	/// <param name="points">The points of the path, with those that control its curves.</param>
	/// <param name="types">The types of the points.</param>
	public static PathGradientOutline? Find(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types)
	{
		if (last is { } known && points.Length <= MaxCurvePoints)
		{
			ReadOnlySpan<float> wanted = MemoryMarshal.Cast<PointF, float>(points);
			foreach (PathGradientOutline? outline in known)
			{
				if (outline is not null && wanted.SequenceEqual(MemoryMarshal.Cast<PointF, float>(outline.curvePoints)) && types.SequenceEqual(outline.curveTypes))
				{
					return outline;
				}
			}
		}

		return null;
	}

	/// <summary>Keeps this outline for <see cref="Find"/>.</summary>
	/// <param name="points">The points of the path, with those that control its curves.</param>
	/// <param name="types">The types of the points.</param>
	public void Keep(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types)
	{
		if (points.Length <= MaxCurvePoints)
		{
			this.curvePoints = points.ToArray();
			this.curveTypes = types.ToArray();
			(last ??= new PathGradientOutline?[Kept])[next] = this;
			next = (next + 1) % Kept;
		}
	}

	/// <summary>Returns the triangles around a centre point.</summary>
	public PathGradientFan FanAround(PointF center)
	{
		// Threads that need another one at the same time each get their own.
		PathGradientFan? known = Volatile.Read(ref this.fan);
		if (known is null || known.Center != center)
		{
			known = new PathGradientFan(this.Points, center);
			Volatile.Write(ref this.fan, known);
		}

		return known;
	}
}
