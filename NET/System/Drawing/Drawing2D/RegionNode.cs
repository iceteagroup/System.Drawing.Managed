// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Numerics;
using EngineCombineMode = System.Drawing.Engine.Raster.CombineMode;

namespace System.Drawing.Drawing2D;

/// <summary>
/// A node of the geometry of a <see cref="Region"/>, kept like GDI+ as a tree: leaves are rectangles, paths, the empty
/// and the infinite region, inner nodes combine two subtrees. The tree is transformed exactly (curves included) and
/// converted to scans (<see cref="ScanRegion"/>) only when the region is queried or used as a clip, so a region
/// transformed to the device is rasterized at device resolution.
/// </summary>
internal abstract class RegionNode
{
	/// <summary>The node type values of the GDI+ region data format ([MS-EMFPLUS] 2.1.1.27 RegionNodeDataType).</summary>
	internal const uint TypeAnd = 1;

	/// <summary>Union node type.</summary>
	internal const uint TypeOr = 2;

	/// <summary>Xor node type.</summary>
	internal const uint TypeXor = 3;

	/// <summary>Exclude node type.</summary>
	internal const uint TypeExclude = 4;

	/// <summary>Complement node type.</summary>
	internal const uint TypeComplement = 5;

	/// <summary>Rectangle leaf type.</summary>
	internal const uint TypeRect = 0x10000000;

	/// <summary>Path leaf type.</summary>
	internal const uint TypePath = 0x10000001;

	/// <summary>Empty leaf type.</summary>
	internal const uint TypeEmpty = 0x10000002;

	/// <summary>Infinite leaf type.</summary>
	internal const uint TypeInfinite = 0x10000003;

	/// <summary>Gets the GDI+ node type.</summary>
	public abstract uint Type { get; }

	/// <summary>Returns a node for another region: the node itself, as nodes never change.</summary>
	/// <returns>The copy.</returns>
	public abstract RegionNode Clone();

	/// <summary>The scans a node last produced. A node never changes, so they stay valid; regions that share the node
	/// (clones, the clips made from one another) share them. Replaced as a whole: reading it needs no lock.</summary>
	private protected sealed class ScanCache(float pixelCenter, Rectangle? bounds, ScanRegion scans)
	{
		public ScanRegion Scans { get; } = scans;

		public bool Matches(float center, Rectangle? limit) => pixelCenter == center && bounds == limit;
	}

	/// <summary>Returns this node transformed by <paramref name="matrix"/> (this node may be reused).</summary>
	/// <param name="matrix">The matrix.</param>
	/// <returns>The transformed node.</returns>
	public abstract RegionNode Transform(in Matrix3x2 matrix);

	/// <summary>Converts the node to scans with the aliased GDI+ pixel inclusion rule.</summary>
	/// <param name="pixelCenter">The pixel centre offset (0 for region queries, the drawing's offset for clips).</param>
	/// <param name="bounds">The device rectangle of interest, or null for the whole (infinite) plane.</param>
	/// <param name="rasterizer">The rasterizer whose buffers to reuse.</param>
	/// <returns>The scans.</returns>
	public abstract ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer);

	/// <summary>Returns the number of nodes of the tree.</summary>
	/// <returns>The count.</returns>
	public virtual int CountNodes() => 1;
}

/// <summary>The empty region.</summary>
internal sealed class EmptyRegionNode : RegionNode
{
	/// <summary>The shared instance (the node is immutable).</summary>
	public static readonly EmptyRegionNode Instance = new();

	/// <inheritdoc/>
	public override uint Type => TypeEmpty;

	/// <inheritdoc/>
	public override RegionNode Clone() => this;

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix) => this;

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer) => ScanRegion.Empty;
}

/// <summary>The infinite region (GDI+ does not transform it).</summary>
internal sealed class InfiniteRegionNode : RegionNode
{
	/// <summary>The shared instance (the node is immutable).</summary>
	public static readonly InfiniteRegionNode Instance = new();

	/// <inheritdoc/>
	public override uint Type => TypeInfinite;

	/// <inheritdoc/>
	public override RegionNode Clone() => this;

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix) => this;

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
		=> bounds.HasValue ? ScanRegion.FromRectangle(bounds.Value) : ScanRegion.Infinite;
}

/// <summary>A rectangle.</summary>
internal sealed class RectRegionNode : RegionNode
{
	/// <summary>Initializes a new instance of the <see cref="RectRegionNode"/> class.</summary>
	/// <param name="rect">The rectangle.</param>
	public RectRegionNode(RectangleF rect) => this.Rect = rect;

	/// <summary>Gets the rectangle.</summary>
	public RectangleF Rect { get; }

	/// <inheritdoc/>
	public override uint Type => TypeRect;

	/// <inheritdoc/>
	public override RegionNode Clone() => this;

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix)
	{
		if (matrix.IsIdentity)
		{
			return this;
		}

		if (matrix.M12 == 0 && matrix.M21 == 0)
		{
			// Scales and translations keep a rectangle a rectangle.
			float x0 = (this.Rect.Left * matrix.M11) + matrix.M31, x1 = (this.Rect.Right * matrix.M11) + matrix.M31;
			float y0 = (this.Rect.Top * matrix.M22) + matrix.M32, y1 = (this.Rect.Bottom * matrix.M22) + matrix.M32;
			return new RectRegionNode(RectangleF.FromLTRB(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1)));
		}

		var path = new PathGeometry(FillRule.EvenOdd);
		path.AddRectangle(this.Rect);
		path.Transform(matrix);
		return new PathRegionNode(path);
	}

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
	{
		ScanRegion scans = ScanRegion.FromRectangle(this.Rect, pixelCenter);
		return bounds.HasValue ? scans.Intersect(bounds.Value) : scans;
	}
}

/// <summary>A path (filled with its fill mode).</summary>
internal sealed class PathRegionNode : RegionNode
{
	private ScanCache? scanCache;

	/// <summary>Initializes a new instance of the <see cref="PathRegionNode"/> class.</summary>
	/// <param name="path">The path, owned by the node (never changed afterwards).</param>
	public PathRegionNode(PathGeometry path) => this.Path = path;

	/// <summary>Gets the path.</summary>
	public PathGeometry Path { get; }

	/// <inheritdoc/>
	public override uint Type => TypePath;

	/// <inheritdoc/>
	public override RegionNode Clone() => this;

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix)
	{
		if (matrix.IsIdentity)
		{
			return this;
		}

		PathGeometry path = this.Path.Clone();
		path.Transform(matrix);
		return new PathRegionNode(path);
	}

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
	{
		ScanCache? cache = this.scanCache;
		if (cache != null && cache.Matches(pixelCenter, bounds))
		{
			return cache.Scans;
		}

		Polygon polygon = PathFlattener.ToPolygon(this.Path, Matrix3x2.Identity);
		ScanRegion scans = ScanRegion.FromPolygon(polygon, pixelCenter, rasterizer, bounds);
		this.scanCache = new ScanCache(pixelCenter, bounds, scans);
		return scans;
	}
}

/// <summary>Two regions combined.</summary>
internal sealed class CombineRegionNode : RegionNode
{
	private ScanCache? scanCache;

	/// <summary>Initializes a new instance of the <see cref="CombineRegionNode"/> class.</summary>
	/// <param name="mode">The combine mode (Intersect, Union, Xor, Exclude or Complement).</param>
	/// <param name="left">The left operand.</param>
	/// <param name="right">The right operand.</param>
	public CombineRegionNode(EngineCombineMode mode, RegionNode left, RegionNode right)
	{
		this.Mode = mode;
		this.Left = left;
		this.Right = right;
	}

	/// <summary>Gets the combine mode.</summary>
	public EngineCombineMode Mode { get; }

	/// <summary>Gets the left operand.</summary>
	public RegionNode Left { get; }

	/// <summary>Gets the right operand.</summary>
	public RegionNode Right { get; }

	/// <inheritdoc/>
	public override uint Type => (uint)this.Mode;

	/// <inheritdoc/>
	public override RegionNode Clone() => this;

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix)
	{
		RegionNode left = this.Left.Transform(matrix), right = this.Right.Transform(matrix);
		return ReferenceEquals(left, this.Left) && ReferenceEquals(right, this.Right) ? this : new CombineRegionNode(this.Mode, left, right);
	}

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
	{
		// A clip is the clip before it combined with one more operand: the scans of that earlier clip are still here.
		ScanCache? cache = this.scanCache;
		if (cache != null && cache.Matches(pixelCenter, bounds))
		{
			return cache.Scans;
		}

		ScanRegion scans = this.ComputeScans(pixelCenter, bounds, rasterizer);
		this.scanCache = new ScanCache(pixelCenter, bounds, scans);
		return scans;
	}

	private ScanRegion ComputeScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
	{
		// The left operand is usually the clip this one was made from, whose scans are known: one combination then,
		// not the whole chain again. (The result is the same set, and a region has one representation.)
		if (this.Left is CombineRegionNode known && known.scanCache is { } left && left.Matches(pixelCenter, bounds))
		{
			return left.Scans.Combine(this.Right.ToScans(pixelCenter, bounds, rasterizer), this.Mode);
		}

		// A region built by combining one operand after the other with the same mode (the usual way: a rectangle
		// minus many rectangles, a union of many) is a chain down the left side. Combining it in that order costs
		// the size of the growing result at every step; the operands are combined pairwise instead, which is the
		// same set (a - b - c = a - (b | c); union, intersection and xor are associative).
		if (this.Mode is EngineCombineMode.Exclude or EngineCombineMode.Union or EngineCombineMode.Intersect or EngineCombineMode.Xor
			&& this.Left is CombineRegionNode next && next.Mode == this.Mode)
		{
			var operands = new List<ScanRegion>();
			RegionNode node = this;
			while (node is CombineRegionNode combine && combine.Mode == this.Mode)
			{
				operands.Add(combine.Right.ToScans(pixelCenter, bounds, rasterizer));
				node = combine.Left;
			}

			ScanRegion first = node.ToScans(pixelCenter, bounds, rasterizer);
			if (this.Mode == EngineCombineMode.Exclude)
			{
				return first.Exclude(CombineAll(operands, 0, operands.Count, EngineCombineMode.Union));
			}

			operands.Add(first);
			return CombineAll(operands, 0, operands.Count, this.Mode);
		}

		return this.Left.ToScans(pixelCenter, bounds, rasterizer).Combine(this.Right.ToScans(pixelCenter, bounds, rasterizer), this.Mode);
	}

	private static ScanRegion CombineAll(List<ScanRegion> list, int start, int count, EngineCombineMode mode)
	{
		if (count == 1)
		{
			return list[start];
		}

		int half = count / 2;
		return CombineAll(list, start, half, mode).Combine(CombineAll(list, start + half, count - half, mode), mode);
	}

	/// <inheritdoc/>
	public override int CountNodes() => 1 + this.Left.CountNodes() + this.Right.CountNodes();
}
