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

	/// <summary>Returns a deep copy.</summary>
	/// <returns>The copy.</returns>
	public abstract RegionNode Clone();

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
		return bounds.HasValue ? scans.Intersect(ScanRegion.FromRectangle(bounds.Value)) : scans;
	}
}

/// <summary>A path (filled with its fill mode).</summary>
internal sealed class PathRegionNode : RegionNode
{
	/// <summary>Initializes a new instance of the <see cref="PathRegionNode"/> class.</summary>
	/// <param name="path">The path, owned by the node.</param>
	public PathRegionNode(PathGeometry path) => this.Path = path;

	/// <summary>Gets the path.</summary>
	public PathGeometry Path { get; }

	/// <inheritdoc/>
	public override uint Type => TypePath;

	/// <inheritdoc/>
	public override RegionNode Clone() => new PathRegionNode(this.Path.Clone());

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix)
	{
		this.Path.Transform(matrix);
		return this;
	}

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
	{
		Polygon polygon = PathFlattener.ToPolygon(this.Path, Matrix3x2.Identity);
		return ScanRegion.FromPolygon(polygon, pixelCenter, rasterizer, bounds);
	}
}

/// <summary>Two regions combined.</summary>
internal sealed class CombineRegionNode : RegionNode
{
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
	public RegionNode Left { get; private set; }

	/// <summary>Gets the right operand.</summary>
	public RegionNode Right { get; private set; }

	/// <inheritdoc/>
	public override uint Type => (uint)this.Mode;

	/// <inheritdoc/>
	public override RegionNode Clone() => new CombineRegionNode(this.Mode, this.Left.Clone(), this.Right.Clone());

	/// <inheritdoc/>
	public override RegionNode Transform(in Matrix3x2 matrix)
	{
		this.Left = this.Left.Transform(matrix);
		this.Right = this.Right.Transform(matrix);
		return this;
	}

	/// <inheritdoc/>
	public override ScanRegion ToScans(float pixelCenter, Rectangle? bounds, Rasterizer rasterizer)
		=> this.Left.ToScans(pixelCenter, bounds, rasterizer).Combine(this.Right.ToScans(pixelCenter, bounds, rasterizer), this.Mode);

	/// <inheritdoc/>
	public override int CountNodes() => 1 + this.Left.CountNodes() + this.Right.CountNodes();
}
