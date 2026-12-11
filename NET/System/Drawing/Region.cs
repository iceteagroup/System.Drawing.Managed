// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Numerics;
using EngineCombineMode = System.Drawing.Engine.Raster.CombineMode;

namespace System.Drawing;

/// <summary>
/// Describes the interior of a graphics shape composed of rectangles and paths.
/// This class cannot be inherited.
/// </summary>
/// <remarks>
/// <para>Like GDI+, a region keeps its geometry (rectangles and paths combined by the region operations) and is
/// transformed exactly; it is converted to scans, the rows of pixels whose centres are inside (centres at integer
/// coordinates, left and top edges inclusive, right and bottom edges exclusive), when it is queried
/// (<see cref="IsVisible(PointF)"/>, <see cref="GetRegionScans"/>, <see cref="IsEmpty(Graphics)"/>, ...) or used to clip.</para>
/// <para>The bounds of a region made of one rectangle or one path are those of the geometry; the bounds of a combined
/// region are those of its scans, as in GDI+.</para>
/// </remarks>
public sealed partial class Region : MarshalByRefObject, IDisposable
{
	private const uint RegionDataVersion = 0xDBC01002;
	private const int MaxRegionDataNodes = 1 << 16;
	private const int MaxRegionDataPoints = 1 << 24;

	/// <summary>The most memory the per-thread rasterizer of the region queries keeps between calls.</summary>
	private const long MaxCachedRasterizerBytes = 256 * 1024;

	[ThreadStatic]
	private static Rasterizer? sharedRasterizer;

	private bool isDisposed;
	private RegionNode node;

	// The scans of the last query: pixel centre, bounds and the result.
	private ScanRegion? cachedScans;
	private float cachedCenter;
	private Rectangle? cachedBounds;

	/// <summary>
	/// Initializes a new instance of the <see cref="Region"/> class.
	/// </summary>
	/// <remarks>
	/// This constructor initializes a new <see cref="Region"/> with an infinite interior.
	/// </remarks>
	public Region()
		=> this.node = InfiniteRegionNode.Instance;

	/// <summary>
	/// Initializes a new instance of the <see cref="Region"/> class.
	/// </summary>
	/// <param name="path">A <see cref="GraphicsPath"/> that defines the new <see cref="Region"/>.</param>
	public Region(GraphicsPath path)
	{
		Arguments.ThrowIfNull(path);
		this.node = new PathRegionNode(path.ToGeometry());
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Region"/> class.
	/// </summary>
	/// <param name="rect">
	/// A <see cref="Rectangle"/> structure that defines the interior of the new <see cref="Region"/>.
	/// </param>
	public Region(Rectangle rect)
		: this(RectangleF.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Region"/> class.
	/// </summary>
	/// <param name="rect">
	/// A <see cref="RectangleF"/> structure that defines the interior of the new <see cref="Region"/>.
	/// </param>
	public Region(RectangleF rect)
		=> this.node = new RectRegionNode(rect);

	/// <summary>
	/// Initializes a new instance of the <see cref="Region"/> class from the specified data.
	/// </summary>
	/// <param name="rgnData">A <see cref="RegionData"/> that defines the interior of the new <see cref="Region"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="rgnData"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The data is not valid region data.</exception>
	public Region(RegionData rgnData)
	{
		Arguments.ThrowIfNull(rgnData);
		this.node = ReadRegionData(rgnData.Data);
	}

	private Region(RegionNode node) => this.node = node;


	/// <summary>Gets the root of the region geometry.</summary>
	internal RegionNode Node => this.node;

	/// <summary>Gets a value indicating whether the region is the infinite region (and nothing else).</summary>
	internal bool IsInfiniteNode => this.node is InfiniteRegionNode;

	private static Rasterizer Rasterizer => sharedRasterizer ??= new Rasterizer();

	/// <summary>
	/// Drops this thread's rasterizer when a large region grew its buffers (the cache is per thread and a server can
	/// run hundreds of threads), and passes <paramref name="scans"/> through.
	/// </summary>
	private static ScanRegion ReleaseRasterizer(ScanRegion scans)
	{
		if (sharedRasterizer is { } rasterizer && rasterizer.RetainedBytes > MaxCachedRasterizerBytes)
		{
			sharedRasterizer = null;
		}

		return scans;
	}

	/// <summary>
	/// Creates an exact copy of this <see cref="Region" />.
	/// </summary>
	/// <returns>The <see cref="Region" /> that this method creates.</returns>
	public Region Clone()
	{
		this.ThrowIfDisposed();
		return new Region(this.node.Clone())
		{
			cachedScans = this.cachedScans,
			cachedCenter = this.cachedCenter,
			cachedBounds = this.cachedBounds,
		};
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to contain the portion of the specified <see cref="Region" /> that does
	/// not intersect with this <see cref="Region" />.
	/// </summary>
	/// <param name="region">The <see cref="Region" /> object to complement this <see cref="Region" /> object.</param>
	/// <exception cref="ArgumentNullException"><paramref name="region" /> is <see langword="null" />.</exception>
	public void Complement(Region region)
	{
		Arguments.ThrowIfNull(region);
		this.Combine(region.CloneNode(), EngineCombineMode.Complement);
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to contain the portion of the specified <see cref="RectangleF" />
	/// structure that does not intersect with this <see cref="Region" />.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to complement this <see cref="Region" />.</param>
	public void Complement(RectangleF rect)
		=> this.Combine(new RectRegionNode(rect), EngineCombineMode.Complement);

	/// <summary>
	/// Updates this <see cref="Region" /> to contain the portion of the specified <see cref="GraphicsPath" /> that
	/// does not intersect with this <see cref="Region" />.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> to complement this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path" /> is <see langword="null" />.</exception>
	public void Complement(GraphicsPath path)
		=> this.Combine(PathNode(path), EngineCombineMode.Complement);

	/// <summary>
	/// Updates this <see cref="Region" /> to contain the portion of the specified <see cref="Rectangle" /> structure
	/// that does not intersect with this <see cref="Region" />.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to complement this <see cref="Region" />.</param>
	public void Complement(Rectangle rect)
		=> this.Complement((RectangleF)rect);

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Tests whether the specified <see cref="Region" /> is identical to this <see cref="Region" /> on the specified
	/// drawing surface.
	/// </summary>
	/// <param name="region">The <see cref="Region" /> to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a drawing surface.</param>
	/// <returns>
	/// <see langword="true" /> if the interior of region is identical to the interior of this region
	/// when the transformation associated with the <paramref name="g" /> parameter is applied;
	/// otherwise, <see langword="false" />.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="g" /> or <paramref name="region" /> is <see langword="null" />.
	/// </exception>
	public bool Equals(Region region, Graphics g)
	{
		Arguments.ThrowIfNull(region);
		Arguments.ThrowIfNull(g);
		return this.GetScans().Equals(region.GetScans());
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to contain only the portion of its interior that does not intersect
	/// with the specified <see cref="Region" />.
	/// </summary>
	/// <param name="region">The <see cref="Region" /> to exclude from this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="region" /> is <see langword="null" />.</exception>
	public void Exclude(Region region)
	{
		Arguments.ThrowIfNull(region);
		this.Combine(region.CloneNode(), EngineCombineMode.Exclude);
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to contain only the portion of its interior that does not intersect with
	/// the specified <see cref="GraphicsPath" />.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> to exclude from this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path" /> is <see langword="null" />.</exception>
	public void Exclude(GraphicsPath path)
		=> this.Combine(PathNode(path), EngineCombineMode.Exclude);

	/// <summary>
	/// Updates this <see cref="Region" /> to contain only the portion of its interior that does not intersect with
	/// the specified <see cref="RectangleF" /> structure.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to exclude from this <see cref="Region" />.</param>
	public void Exclude(RectangleF rect)
		=> this.Combine(new RectRegionNode(rect), EngineCombineMode.Exclude);

	/// <summary>
	/// Updates this <see cref="Region" /> to contain only the portion of its interior that does not intersect with
	/// the specified <see cref="Rectangle" /> structure.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to exclude from this <see cref="Region" />.</param>
	public void Exclude(Rectangle rect)
		=> this.Exclude((RectangleF)rect);

	/// <summary>
	/// Gets a <see cref="RectangleF" /> structure that represents a rectangle that bounds this <see cref="Region" />
	/// on the drawing surface of a <see cref="Graphics" /> object.
	/// </summary>
	/// <param name="g">The <see cref="Graphics" /> on which this <see cref="Region" /> is drawn.</param>
	/// <returns>
	/// A <see cref="RectangleF" /> structure that represents the bounding rectangle for this <see cref="Region" />
	/// on the specified drawing surface.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="g" /> is <see langword="null" />.</exception>
	public RectangleF GetBounds(Graphics g)
	{
		Arguments.ThrowIfNull(g);

		// like GDI+, the bounds are returned in the coordinate space of the region:
		// the world transformation of the graphics is not applied.
		return this.GetBounds();
	}

	/// <summary>
	/// Returns a <see cref="RegionData" /> that represents the information that describes this <see cref="Region" />.
	/// </summary>
	/// <returns>The data, in the GDI+ region data format ([MS-EMFPLUS] EmfPlusRegion, after a size and a checksum).</returns>
	public RegionData? GetRegionData()
	{
		this.ThrowIfDisposed();
		return new RegionData(WriteRegionData(this.node));
	}

	/// <summary>
	/// Returns an array of <see cref="RectangleF" /> structures that approximate this <see cref="Region" /> after
	/// the specified matrix transformation is applied.
	/// </summary>
	/// <param name="matrix">A <see cref="Matrix" /> that represents a geometric transformation to apply to the region.</param>
	/// <returns>An array of <see cref="RectangleF" /> structures that approximate this <see cref="Region" /> after the specified matrix transformation is applied.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="matrix" /> is <see langword="null" />.</exception>
	public RectangleF[] GetRegionScans(Matrix? matrix)
	{
		Arguments.ThrowIfNull(matrix);
		this.ThrowIfDisposed();
		Matrix3x2 m = matrix.MatrixElements;
		ScanRegion scans = m.IsIdentity
			? this.GetScans()
			: ReleaseRasterizer(this.node.Clone().Transform(m).ToScans(0F, null, Rasterizer));
		Rectangle[] rects = scans.GetRegionScans();
		RectangleF[] result = new RectangleF[rects.Length];
		for (int i = 0; i < rects.Length; i++)
		{
			result[i] = rects[i];
		}

		return result;
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to the intersection of itself with the specified
	/// <see cref="GraphicsPath" />.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> to intersect with this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path" /> is <see langword="null" />.</exception>
	public void Intersect(GraphicsPath path)
		=> this.Combine(PathNode(path), EngineCombineMode.Intersect);

	/// <summary>
	/// Updates this <see cref="Region" /> to the intersection of itself with the specified <see cref="Rectangle" />
	/// structure.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to intersect with this <see cref="Region" />.</param>
	public void Intersect(Rectangle rect)
		=> this.Intersect((RectangleF)rect);

	/// <summary>
	/// Updates this <see cref="Region" /> to the intersection of itself with the specified <see cref="RectangleF" />
	/// structure.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to intersect with this <see cref="Region" />.</param>
	public void Intersect(RectangleF rect)
		=> this.Combine(new RectRegionNode(rect), EngineCombineMode.Intersect);

	/// <summary>
	/// Updates this <see cref="Region" /> to the intersection of itself with the specified <see cref="Region" />.
	/// </summary>
	/// <param name="region">The <see cref="Region" /> to intersect with this <see cref="Region" />.</param>
	public void Intersect(Region region)
	{
		Arguments.ThrowIfNull(region);
		this.Combine(region.CloneNode(), EngineCombineMode.Intersect);
	}

	/// <summary>
	/// Tests whether this <see cref="Region" /> has an empty interior on the specified drawing surface.
	/// </summary>
	/// <param name="g">A <see cref="Graphics" /> that represents a drawing surface.</param>
	/// <returns>
	/// <see langword="true" /> if the interior of this <see cref="Region" /> is empty when the transformation
	/// associated with <paramref name="g" /> is applied; otherwise, <see langword="false" />.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="g" /> is <see langword="null" />.</exception>
	public bool IsEmpty(Graphics g)
	{
		Arguments.ThrowIfNull(g);
		return this.IsEmpty();
	}

	/// <summary>
	/// Tests whether this <see cref="Region" /> has an infinite interior on the specified drawing surface.
	/// </summary>
	/// <param name="g">A <see cref="Graphics" /> that represents a drawing surface.</param>
	/// <returns>
	/// <see langword="true" /> if the interior of this <see cref="Region" /> is infinite when the transformation
	/// associated with <paramref name="g" /> is applied; otherwise, <see langword="false" />.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="g" /> is <see langword="null" />.</exception>
	public bool IsInfinite(Graphics g)
	{
		Arguments.ThrowIfNull(g);
		return this.IsInfinite();
	}

	/// <summary>
	/// Tests whether the specified point is contained within this <see cref="Region" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <returns>
	/// <see langword="true" /> when the specified point is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(float x, float y)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Tests whether the specified <see cref="PointF" /> structure is contained within this <see cref="Region" />.
	/// </summary>
	/// <param name="point">The <see cref="PointF" /> structure to test.</param>
	/// <returns>
	/// <see langword="true" /> when the specified point is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	/// <remarks>As in GDI+, the point is tested against the scans: it is inside when the pixel nearest to it is.</remarks>
	public bool IsVisible(PointF point)
	{
		double x = Math.Floor((double)point.X + 0.5), y = Math.Floor((double)point.Y + 0.5);
		if (!(Math.Abs(x) < ScanRegion.InfiniteExtent) || !(Math.Abs(y) < ScanRegion.InfiniteExtent))
		{
			return false;
		}

		return this.GetScans().IsVisible((int)x, (int)y);
	}

	/// <summary>
	/// Tests whether the specified point is contained within this <see cref="Region" /> when drawn using the
	/// specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when the specified point is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(float x, float y, Graphics g)
		=> this.IsVisible(new PointF(x, y), g);

	/// <summary>
	/// Tests whether the specified <see cref="PointF" /> structure is contained within this <see cref="Region" />
	/// when drawn using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="point">The <see cref="PointF" /> structure to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when the specified point is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(PointF point, Graphics g)
	{
		Arguments.ThrowIfNull(g);

		// the region and the point are in the same (world) coordinate space.
		return this.IsVisible(point);
	}

	/// <summary>
	/// Tests whether any portion of the specified rectangle is contained within this <see cref="Region" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="width">The width of the rectangle to test.</param>
	/// <param name="height">The height of the rectangle to test.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of the specified rectangle is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(float x, float y, float width, float height)
		=> this.IsVisible(new RectangleF(x, y, width, height));

	/// <summary>
	/// Tests whether any portion of the specified <see cref="RectangleF" /> structure is contained within this
	/// <see cref="Region" />.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to test.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of <paramref name="rect" /> is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(RectangleF rect)
	{
		ScanRegion test = ScanRegion.FromRectangle(rect, 0F);
		return !test.IsEmpty && !test.Intersect(this.GetScans()).IsEmpty;
	}

	/// <summary>
	/// Tests whether any portion of the specified rectangle is contained within this <see cref="Region" /> when drawn
	/// using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="width">The width of the rectangle to test.</param>
	/// <param name="height">The height of the rectangle to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of the specified rectangle is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(float x, float y, float width, float height, Graphics g)
		=> this.IsVisible(new RectangleF(x, y, width, height), g);

	/// <summary>
	/// Tests whether any portion of the specified <see cref="RectangleF" /> structure is contained within this
	/// <see cref="Region" /> when drawn using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of <paramref name="rect" /> is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(RectangleF rect, Graphics g)
	{
		Arguments.ThrowIfNull(g);

		// the region and the rectangle are in the same (world) coordinate space.
		return this.IsVisible(rect);
	}

	/// <summary>
	/// Tests whether the specified point is contained within this <see cref="Region" /> when drawn using the
	/// specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when the specified point is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(int x, int y, Graphics g)
		=> this.IsVisible(new PointF(x, y), g);

	/// <summary>
	/// Tests whether the specified <see cref="Point" /> structure is contained within this <see cref="Region" />.
	/// </summary>
	/// <param name="point">The <see cref="Point" /> structure to test.</param>
	/// <returns>
	/// <see langword="true" /> when <paramref name="point" /> is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(Point point)
		=> this.IsVisible(new PointF(point.X, point.Y));

	/// <summary>
	/// Tests whether the specified <see cref="Point" /> structure is contained within this <see cref="Region" /> when
	/// drawn using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="point">The <see cref="Point" /> structure to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when <paramref name="point" /> is contained within this <see cref="Region" />;
	/// otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(Point point, Graphics g)
		=> this.IsVisible(new PointF(point.X, point.Y), g);

	/// <summary>
	/// Tests whether any portion of the specified rectangle is contained within this <see cref="Region" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="width">The width of the rectangle to test.</param>
	/// <param name="height">The height of the rectangle to test.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of the specified rectangle is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(int x, int y, int width, int height)
		=> this.IsVisible(new RectangleF(x, y, width, height));

	/// <summary>
	/// Tests whether any portion of the specified <see cref="Rectangle" /> structure is contained within this
	/// <see cref="Region" />.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to test.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of <paramref name="rect" /> is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(Rectangle rect)
		=> this.IsVisible((RectangleF)rect);

	/// <summary>
	/// Tests whether any portion of the specified rectangle is contained within this <see cref="Region" /> when drawn
	/// using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test.</param>
	/// <param name="width">The width of the rectangle to test.</param>
	/// <param name="height">The height of the rectangle to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of the specified rectangle is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(int x, int y, int width, int height, Graphics g)
		=> this.IsVisible(new RectangleF(x, y, width, height), g);

	/// <summary>
	/// Tests whether any portion of the specified <see cref="Rectangle" /> structure is contained within this
	/// <see cref="Region" /> when drawn using the specified <see cref="Graphics" />.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to test.</param>
	/// <param name="g">A <see cref="Graphics" /> that represents a graphics context.</param>
	/// <returns>
	/// <see langword="true" /> when any portion of the <paramref name="rect" /> is contained within this
	/// <see cref="Region" />; otherwise, <see langword="false" />.
	/// </returns>
	public bool IsVisible(Rectangle rect, Graphics g)
		=> this.IsVisible((RectangleF)rect, g);

	/// <summary>
	/// Initializes this <see cref="Region" /> to an empty interior.
	/// </summary>
	public void MakeEmpty()
		=> this.SetNode(EmptyRegionNode.Instance);

	/// <summary>
	/// Initializes this <see cref="Region" /> object to an infinite interior.
	/// </summary>
	public void MakeInfinite()
		=> this.SetNode(InfiniteRegionNode.Instance);

	/// <summary>
	/// Transforms this <see cref="Region" /> by the specified <see cref="Matrix" />.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> by which to transform this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="matrix" /> is <see langword="null" />.</exception>
	public void Transform(Matrix? matrix)
	{
		Arguments.ThrowIfNull(matrix);
		this.Transform(matrix.MatrixElements);
	}

	/// <summary>
	/// Offsets the coordinates of this <see cref="Region" /> by the specified amount.
	/// </summary>
	/// <param name="dx">The amount to offset this <see cref="Region" /> horizontally.</param>
	/// <param name="dy">The amount to offset this <see cref="Region" /> vertically.</param>
	public void Translate(int dx, int dy)
		=> this.Translate((float)dx, (float)dy);

	/// <summary>
	/// Offsets the coordinates of this <see cref="Region" /> by the specified amount.
	/// </summary>
	/// <param name="dx">The amount to offset this <see cref="Region" /> horizontally.</param>
	/// <param name="dy">The amount to offset this <see cref="Region" /> vertically.</param>
	public void Translate(float dx, float dy)
		=> this.Transform(Matrix3x2.CreateTranslation(dx, dy));

	/// <summary>
	/// Updates this <see cref="Region" /> to the union of itself and the specified <see cref="GraphicsPath" />.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> to unite with this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path" /> is <see langword="null" />.</exception>
	public void Union(GraphicsPath path)
		=> this.Combine(PathNode(path), EngineCombineMode.Union);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union of itself and the specified <see cref="Rectangle" /> structure.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to unite with this <see cref="Region" />.</param>
	public void Union(Rectangle rect)
		=> this.Union((RectangleF)rect);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union of itself and the specified <see cref="RectangleF" /> structure.
	/// </summary>
	/// <param name="rect">The <see cref="RectangleF" /> structure to unite with this <see cref="Region" />.</param>
	public void Union(RectangleF rect)
		=> this.Combine(new RectRegionNode(rect), EngineCombineMode.Union);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union of itself and the specified <see cref="Region" />.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="region" /> is <see langword="null" />.</exception>
	/// <param name="region">The <see cref="Region" /> to unite with this <see cref="Region" />.</param>
	public void Union(Region region)
	{
		Arguments.ThrowIfNull(region);
		this.Combine(region.CloneNode(), EngineCombineMode.Union);
	}

	/// <summary>
	/// Updates this <see cref="Region" /> to the union minus the intersection of itself with the specified
	/// <see cref="GraphicsPath" />.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> to xor with this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path" /> is <see langword="null" />.</exception>
	public void Xor(GraphicsPath path)
		=> this.Combine(PathNode(path), EngineCombineMode.Xor);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union minus the intersection of itself with the specified
	/// <see cref="Rectangle" /> structure.
	/// </summary>
	/// <param name="rect">The <see cref="Rectangle" /> structure to xor with this <see cref="Region" />.</param>
	public void Xor(Rectangle rect)
		=> this.Xor((RectangleF)rect);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union minus the intersection of itself with the specified
	/// <see cref="RectangleF" /> structure.
	/// </summary>
	/// <param name="rect">
	/// The <see cref="RectangleF" /> structure to <see cref="Xor(GraphicsPath)" /> with this <see cref="Region" />.
	/// </param>
	public void Xor(RectangleF rect)
		=> this.Combine(new RectRegionNode(rect), EngineCombineMode.Xor);

	/// <summary>
	/// Updates this <see cref="Region" /> to the union minus the intersection of itself with the specified
	/// <see cref="Region" />.
	/// </summary>
	/// <param name="region">The <see cref="Region" /> to xor with this <see cref="Region" />.</param>
	/// <exception cref="ArgumentNullException"><paramref name="region" /> is <see langword="null" />.</exception>
	public void Xor(Region region)
	{
		Arguments.ThrowIfNull(region);
		this.Combine(region.CloneNode(), EngineCombineMode.Xor);
	}

	/// <summary>
	/// Returns the bounds of this <see cref="Region"/> in its own coordinate space: the bounds of the geometry for a
	/// rectangle or a path, the bounds of the scans for a combined region.
	/// </summary>
	/// <returns>The bounds.</returns>
	internal RectangleF GetBounds()
	{
		this.ThrowIfDisposed();
		switch (this.node)
		{
			case EmptyRegionNode:
				return RectangleF.Empty;
			case InfiniteRegionNode:
				return ScanRegion.InfiniteBounds;
			case RectRegionNode rect:
				// GDI+ returns the rectangle as given, even when it is empty (regions/empty-infinite: a region made
				// from (5, 5, -10, 10) has those bounds; misc/get-context-info: an empty clip is a 0 x 0 rectangle).
				return rect.Rect;
			case PathRegionNode path:
				return path.Path.Count == 0 ? RectangleF.Empty : path.Path.GetBounds();
			default:
				return this.GetScans().GetBounds();
		}
	}

	/// <summary>Returns whether the interior is empty (no pixel centre inside).</summary>
	/// <returns><see langword="true"/> when empty.</returns>
	internal bool IsEmpty() => this.node is EmptyRegionNode || this.GetScans().IsEmpty;

	/// <summary>Returns whether the region is infinite.</summary>
	/// <returns><see langword="true"/> when infinite.</returns>
	internal bool IsInfinite() => this.node is InfiniteRegionNode || this.GetScans().IsInfinite;

	/// <summary>Returns the scans of the region with pixel centres at integer coordinates (region queries).</summary>
	/// <returns>The scans.</returns>
	internal ScanRegion GetScans() => this.GetScans(0F, null);

	/// <summary>
	/// Returns the scans of the region with the given pixel centre offset, limited to <paramref name="bounds"/> (the
	/// last result is cached until the region changes).
	/// </summary>
	/// <param name="pixelCenter">0 or 0.5.</param>
	/// <param name="bounds">The device rectangle of interest, or null.</param>
	/// <returns>The scans.</returns>
	internal ScanRegion GetScans(float pixelCenter, Rectangle? bounds)
	{
		this.ThrowIfDisposed();
		if (this.cachedScans != null && this.cachedCenter == pixelCenter && this.cachedBounds == bounds)
		{
			return this.cachedScans;
		}

		ScanRegion scans = ReleaseRasterizer(this.node.ToScans(pixelCenter, bounds, Rasterizer));
		this.cachedScans = scans;
		this.cachedCenter = pixelCenter;
		this.cachedBounds = bounds;
		return scans;
	}

	/// <summary>
	/// Transforms this <see cref="Region"/> by the specified matrix elements.
	/// The infinite region is not affected by any transformation, as in GDI+.
	/// </summary>
	/// <param name="matrix">The matrix.</param>
	internal void Transform(Matrix3x2 matrix)
	{
		this.ThrowIfDisposed();
		if (!matrix.IsIdentity)
		{
			this.SetNode(this.node.Transform(matrix));
		}
	}

	/// <summary>
	/// Returns <see langword="true"/> when the interior of this <see cref="Region"/> contains every pixel of the
	/// device rectangle <paramref name="rect"/>.
	/// </summary>
	/// <param name="rect">The device rectangle.</param>
	/// <param name="pixelCenter">The pixel centre offset of the drawing.</param>
	/// <returns>Whether the region contains the rectangle.</returns>
	internal bool Contains(Rectangle rect, float pixelCenter)
	{
		if (this.node is InfiniteRegionNode)
		{
			return true;
		}

		if (this.node is RectRegionNode r)
		{
			ScanRegion scans = ScanRegion.FromRectangle(r.Rect, pixelCenter);
			Rectangle b = scans.GetBounds();
			return b.Contains(rect);
		}

		return ScanRegion.FromRectangle(rect).Exclude(this.GetScans(pixelCenter, rect)).IsEmpty;
	}

	/// <summary>
	/// Combines this region (a clip, in device coordinates) with <paramref name="other"/> transformed by
	/// <paramref name="matrix"/>, without the intermediate regions: what cloning <paramref name="other"/>, transforming
	/// the clone and combining with it gives. Any mode but the five combinations replaces this region.
	/// </summary>
	internal void CombineTransformed(Region other, in Matrix3x2 matrix, Drawing2D.CombineMode mode)
		=> this.CombineTransformed(other.CloneNode(), matrix, mode);

	/// <summary>Combines this region with a rectangle transformed by <paramref name="matrix"/>, see
	/// <see cref="CombineTransformed(Region, in Matrix3x2, Drawing2D.CombineMode)"/>.</summary>
	internal void CombineTransformed(RectangleF rect, in Matrix3x2 matrix, Drawing2D.CombineMode mode)
		=> this.CombineTransformed(new RectRegionNode(rect), matrix, mode);

	private void CombineTransformed(RegionNode other, in Matrix3x2 matrix, Drawing2D.CombineMode mode)
	{
		this.ThrowIfDisposed();
		if (!matrix.IsIdentity)
		{
			other = other.Transform(matrix);
		}

		switch (mode)
		{
			case Drawing2D.CombineMode.Intersect:
				this.Combine(other, EngineCombineMode.Intersect);
				break;
			case Drawing2D.CombineMode.Union:
				this.Combine(other, EngineCombineMode.Union);
				break;
			case Drawing2D.CombineMode.Exclude:
				this.Combine(other, EngineCombineMode.Exclude);
				break;
			case Drawing2D.CombineMode.Xor:
				this.Combine(other, EngineCombineMode.Xor);
				break;
			case Drawing2D.CombineMode.Complement:
				this.Combine(other, EngineCombineMode.Complement);
				break;
			default:
				this.SetNode(other);
				break;
		}
	}

	private static RegionNode PathNode(GraphicsPath path)
	{
		Arguments.ThrowIfNull(path);
		return new PathRegionNode(path.ToGeometry());
	}

	private static byte[] WriteRegionData(RegionNode root)
	{
		using MemoryStream stream = new();
		using (BinaryWriter writer = new(stream))
		{
			writer.Write(0U);
			writer.Write(0U);
			writer.Write(RegionDataVersion);
			writer.Write((uint)(root.CountNodes() - 1));
			WriteNode(writer, root);
		}

		byte[] data = stream.ToArray();
		BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)(data.Length - 8));
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), Crc32(data.AsSpan(8)));
		return data;
	}

	private static void WriteNode(BinaryWriter writer, RegionNode node)
	{
		writer.Write(node.Type);
		switch (node)
		{
			case RectRegionNode rect:
				writer.Write(rect.Rect.X);
				writer.Write(rect.Rect.Y);
				writer.Write(rect.Rect.Width);
				writer.Write(rect.Rect.Height);
				break;
			case PathRegionNode path:
			{
				// RegionNodePath: the size of the EmfPlusPath that follows, then the path (uncompressed points).
				int count = path.Path.Count;
				int typesSize = (count + 3) & ~3;
				writer.Write(12 + (count * 8) + typesSize);
				writer.Write(RegionDataVersion);
				writer.Write(count);
				writer.Write(0);
				foreach (PointF p in path.Path.Points)
				{
					writer.Write(p.X);
					writer.Write(p.Y);
				}

				writer.Write(path.Path.Types);
				for (int i = count; i < typesSize; i++)
				{
					writer.Write((byte)0);
				}

				break;
			}

			case CombineRegionNode combine:
				WriteNode(writer, combine.Left);
				WriteNode(writer, combine.Right);
				break;
		}
	}

	private static RegionNode ReadRegionData(byte[]? data)
	{
		if (data == null || data.Length < 20)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		// Size and checksum, then the EmfPlusRegion: version, node count, nodes.
		int offset = 12;
		uint childCount = Read(data, ref offset);
		if (childCount > MaxRegionDataNodes)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		int budget = (int)childCount + 1;
		return ReadNode(data, ref offset, ref budget, 0);
	}

	private static RegionNode ReadNode(byte[] data, ref int offset, ref int budget, int depth)
	{
		if (--budget < 0 || depth > 512)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		uint type = Read(data, ref offset);
		switch (type)
		{
			case RegionNode.TypeEmpty:
				return EmptyRegionNode.Instance;
			case RegionNode.TypeInfinite:
				return InfiniteRegionNode.Instance;
			case RegionNode.TypeRect:
				return new RectRegionNode(new RectangleF(ReadFloat(data, ref offset), ReadFloat(data, ref offset), ReadFloat(data, ref offset), ReadFloat(data, ref offset)));
			case RegionNode.TypePath:
				return new PathRegionNode(ReadPath(data, ref offset));
			case >= RegionNode.TypeAnd and <= RegionNode.TypeComplement:
			{
				RegionNode left = ReadNode(data, ref offset, ref budget, depth + 1);
				RegionNode right = ReadNode(data, ref offset, ref budget, depth + 1);
				return new CombineRegionNode((EngineCombineMode)type, left, right);
			}

			default:
				throw new ArgumentException("Parameter is not valid.");
		}
	}

	private static PathGeometry ReadPath(byte[] data, ref int offset)
	{
		int size = (int)Read(data, ref offset);
		if (size < 12 || size > data.Length - offset)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		int end = offset + size;
		Read(data, ref offset); // version
		uint count = Read(data, ref offset);
		uint flags = Read(data, ref offset);
		if (count > MaxRegionDataPoints || (flags & 0x1800) != 0)
		{
			// Relative (P) and run-length encoded (R) point data are not written by GDI+ for regions.
			throw new ArgumentException("Parameter is not valid.");
		}

		bool compressed = (flags & 0x4000) != 0;
		long needed = checked(((long)count * (compressed ? 4 : 8)) + count);
		if (needed > end - offset)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		PointF[] points = new PointF[count];
		for (int i = 0; i < count; i++)
		{
			if (compressed)
			{
				short x = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset));
				short y = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset + 2));
				points[i] = new PointF(x, y);
				offset += 4;
			}
			else
			{
				points[i] = new PointF(ReadFloat(data, ref offset), ReadFloat(data, ref offset));
			}
		}

		byte[] types = data.AsSpan(offset, (int)count).ToArray();
		offset = end;
		return new PathGeometry(points, types, FillRule.EvenOdd);
	}

	private static uint Read(byte[] data, ref int offset)
	{
		if (offset < 0 || offset > data.Length - 4)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		uint value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
		offset += 4;
		return value;
	}

	private static float ReadFloat(byte[] data, ref int offset) => MathCompat.Int32BitsToSingle((int)Read(data, ref offset));

	/// <summary>CRC-32 (ISO 3309 polynomial 0xEDB88320, reflected), the checksum of GDI+ region data.</summary>
	private static uint Crc32(ReadOnlySpan<byte> bytes)
	{
		uint crc = 0xFFFFFFFFu;
		foreach (byte b in bytes)
		{
			crc ^= b;
			for (int k = 0; k < 8; k++)
			{
				crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
			}
		}

		return ~crc;
	}

	private void Combine(RegionNode other, EngineCombineMode mode)
	{
		this.ThrowIfDisposed();
		RegionNode current = this.node;
		RegionNode result = mode switch
		{
			// The identities GDI+ applies keep simple regions simple (and their exact bounds).
			EngineCombineMode.Intersect when current is InfiniteRegionNode => other,
			EngineCombineMode.Intersect when other is InfiniteRegionNode => current,
			EngineCombineMode.Intersect when current is EmptyRegionNode || other is EmptyRegionNode => EmptyRegionNode.Instance,
			EngineCombineMode.Union when current is EmptyRegionNode => other,
			EngineCombineMode.Union when other is EmptyRegionNode => current,
			EngineCombineMode.Union when current is InfiniteRegionNode || other is InfiniteRegionNode => InfiniteRegionNode.Instance,
			EngineCombineMode.Xor when current is EmptyRegionNode => other,
			EngineCombineMode.Xor when other is EmptyRegionNode => current,
			EngineCombineMode.Exclude when current is EmptyRegionNode => EmptyRegionNode.Instance,
			EngineCombineMode.Exclude when other is EmptyRegionNode => current,
			EngineCombineMode.Complement when current is EmptyRegionNode => other,
			EngineCombineMode.Complement when other is EmptyRegionNode => EmptyRegionNode.Instance,
			_ => new CombineRegionNode(mode, current, other),
		};

		this.SetNode(result);
	}

	/// <summary>
	/// Returns a copy of the geometry of this region, which another region combines with (the argument of Union, Xor
	/// and the like). A disposed region is invalid there, as in GDI+, and not an empty one.
	/// </summary>
	/// <returns>The copy of the root node.</returns>
	/// <exception cref="ArgumentException">This region is disposed.</exception>
	private RegionNode CloneNode()
	{
		this.ThrowIfDisposed();
		return this.node.Clone();
	}

	private void SetNode(RegionNode node)
	{
		this.ThrowIfDisposed();
		this.node = node;
		this.cachedScans = null;
	}

	private void ThrowIfDisposed()
	{
		if (this.isDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}
	}

	private void Dispose(bool disposing)
	{
		if (!this.isDisposed)
		{
			this.node = EmptyRegionNode.Instance;
			this.cachedScans = null;
			this.isDisposed = true;
		}
	}
}
