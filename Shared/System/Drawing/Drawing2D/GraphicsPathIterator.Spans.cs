// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Provides the ability to iterate through subpaths in a <see cref="GraphicsPath"/> and test the types of shapes
/// contained in each subpath. This class cannot be inherited.
/// </summary>
/// <remarks>The <see cref="Span{T}"/> overloads of System.Drawing.Common 9, forwarding to the array overloads.</remarks>
public sealed partial class GraphicsPathIterator
{
	/// <summary>
	/// Copies the points and types of the path from <paramref name="startIndex"/> to <paramref name="endIndex"/> into
	/// the spans.
	/// </summary>
	/// <param name="points">The span that receives the points.</param>
	/// <param name="types">The span that receives the types (as long as <paramref name="points"/>).</param>
	/// <param name="startIndex">The index of the first point to copy.</param>
	/// <param name="endIndex">The index of the last point to copy.</param>
	/// <returns>The number of points copied.</returns>
	public int CopyData(Span<PointF> points, Span<byte> types, int startIndex, int endIndex)
	{
		PointF[] pointArray = new PointF[points.Length];
		byte[] typeArray = new byte[types.Length];
		int count = this.CopyData(ref pointArray, ref typeArray, startIndex, endIndex);
		pointArray.AsSpan(0, count).CopyTo(points);
		typeArray.AsSpan(0, count).CopyTo(types);
		return count;
	}

	/// <summary>Copies the points and types of the path into the spans.</summary>
	/// <param name="points">The span that receives the points.</param>
	/// <param name="types">The span that receives the types (as long as <paramref name="points"/>).</param>
	/// <returns>The number of points copied.</returns>
	public int Enumerate(Span<PointF> points, Span<byte> types)
	{
		PointF[] pointArray = new PointF[points.Length];
		byte[] typeArray = new byte[types.Length];
		int count = this.Enumerate(ref pointArray, ref typeArray);
		pointArray.AsSpan(0, count).CopyTo(points);
		typeArray.AsSpan(0, count).CopyTo(types);
		return count;
	}
}
