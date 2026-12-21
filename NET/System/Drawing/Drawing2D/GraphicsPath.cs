// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents a series of connected lines and curves. This class cannot be inherited.
/// </summary>
public sealed partial class GraphicsPath : MarshalByRefObject, ICloneable, IDisposable
{
	// The smallest flatness used to flatten curves, and the maximum number of times a curve is halved (2^16 segments).
	private const float MinimumFlatness = 1E-3F;
	private const int MaximumFlattenDepth = 16;

	private readonly object syncLock = new();
	private List<PointF> pathPointsBuilder = [];
	private List<byte> pathTypesBuilder = [];
	private PointF[] pathPoints = [];
	private byte[] pathTypes = [];
	private FillMode fillMode;
	private bool isDisposed;
	private bool isPathPointsDirty = true;
	private bool isPathTypesDirty = true;
	private bool startNewFigure = true;
	private PathGeometry? hitTestSource;
	private Polygon? hitTestPolygon;

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath" /> class
	/// with a <see cref="FillMode"/> value of <see cref="FillMode.Alternate"/>.
	/// </summary>
	public GraphicsPath()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="FillMode"/> enumeration.
	/// </summary>
	/// <param name="fillMode">
	/// The <see cref="FillMode"/> enumeration that determines how the interior of this <see cref="GraphicsPath"/> is filled.
	/// </param>
	public GraphicsPath(FillMode fillMode) => this.fillMode = fillMode;

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="Point"/> array and <see cref="byte"/> arrays.
	/// </summary>
	/// <param name="pts">
	/// An array of <see cref="Point"/> structures that defines the coordinates of the points that make up this <see cref="GraphicsPath"/>.
	/// </param>
	/// <param name="types">
	/// An array of <see cref="PathPointType"/> enumeration elements that specifies the type of each corresponding point in the <paramref name="pts"/> array.
	/// </param>
	public GraphicsPath(PointF[] pts, byte[] types)
		: this(pts, types, FillMode.Alternate)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="PointF"/> array and <see cref="byte"/> arrays.
	/// </summary>
	/// <param name="pts">
	/// An array of <see cref="PointF"/> structures that defines the coordinates of the points that make up this <see cref="GraphicsPath"/>.
	/// </param>
	/// <param name="types">
	/// An array of <see cref="PathPointType"/> enumeration elements that specifies the type of each corresponding point in the <paramref name="pts"/> array.
	/// </param>
	/// <param name="fillMode">
	/// The <see cref="FillMode"/> enumeration that determines how the interior of this <see cref="GraphicsPath"/> is filled.
	/// </param>
	public GraphicsPath(PointF[] pts, byte[] types, FillMode fillMode)
	{
		this.pathPointsBuilder.AddRange(pts);
		this.pathTypesBuilder.AddRange(types);
		this.fillMode = fillMode;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="PathPointType"/>
	/// and <see cref="Point"/> arrays and with the specified <see cref="FillMode"/> enumeration element.
	/// </summary>
	/// <param name="pts">
	/// An array of <see cref="Point"/> structures that defines the coordinates of the points that make up this <see cref="GraphicsPath"/>.
	/// </param>
	/// <param name="types">
	/// An array of <see cref="PathPointType"/> enumeration elements that specifies the type of each corresponding point
	/// in the <paramref name="pts"/> array.
	/// </param>
	public GraphicsPath(Point[] pts, byte[] types)
		: this(pts, types, FillMode.Alternate)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified <see cref="PathPointType"/>
	/// and <see cref="PointF"/> arrays and with the specified <see cref="FillMode"/> enumeration element.
	/// </summary>
	/// <param name="pts">
	/// An array of <see cref="PointF"/> structures that defines the coordinates of the points that make up this <see cref="GraphicsPath"/>.
	/// </param>
	/// <param name="types">
	/// An array of <see cref="PathPointType"/> enumeration elements that specifies the type of each corresponding point
	/// in the <paramref name="pts"/> array.
	/// </param>
	/// <param name="fillMode">
	/// The <see cref="FillMode"/> enumeration that determines how the interior of this <see cref="GraphicsPath"/> is filled.
	/// </param>
	public GraphicsPath(Point[] pts, byte[] types, FillMode fillMode)
	{
		this.pathPointsBuilder.AddRange(pts.Select(x => new PointF(x.X, x.Y)));
		this.pathTypesBuilder.AddRange(types);
		this.fillMode = fillMode;
	}

	/// <summary>
	/// Gets or sets a <see cref="FillMode"/> enumeration that determines how the interiors of shapes
	/// in this <see cref="GraphicsPath"/> are filled.
	/// </summary>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public FillMode FillMode
	{
		get
		{
			this.ThrowIfDisposed();
			return this.fillMode;
		}

		set
		{
			this.ThrowIfDisposed();
			this.fillMode = value;
		}
	}

	/// <summary>
	/// Gets a <see cref="PathData"/> that encapsulates arrays of points (points) and types (types) for
	/// this GraphicsPath.
	/// </summary>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public PathData PathData => new() { Points = this.PathPoints, Types = this.PathTypes };

	/// <summary>
	/// Gets the points in the path.
	/// </summary>
	/// <remarks>Like GDI+, every call returns a new array: changing it does not change this path.</remarks>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public PointF[] PathPoints => (PointF[])this.PointsView.Clone();

	/// <summary>
	/// Gets the types of the corresponding points in the <see cref="PathPoints"/> array.
	/// </summary>
	/// <remarks>Like GDI+, every call returns a new array: changing it does not change this path.</remarks>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public byte[] PathTypes => (byte[])this.TypesView.Clone();

	/// <summary>
	/// Gets the number of elements in the <see cref="PathPoints"/> or the <see cref="PathTypes"/> array.
	/// </summary>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public int PointCount => this.PointsView.Length;

	/// <summary>
	/// Gets the cached points of this path, which the caller must not change (<see cref="PathPoints"/> without the
	/// copy, for the code of this assembly that only reads them).
	/// </summary>
	internal PointF[] PointsView
	{
		get
		{
			lock (this.syncLock)
			{
				this.ThrowIfDisposed();
				if (this.isPathPointsDirty)
				{
					this.pathPoints = [.. this.pathPointsBuilder];
					this.isPathPointsDirty = false;
				}

				return this.pathPoints;
			}
		}
	}

	/// <summary>
	/// Gets the cached point types of this path, which the caller must not change (<see cref="PathTypes"/> without
	/// the copy, for the code of this assembly that only reads them).
	/// </summary>
	internal byte[] TypesView
	{
		get
		{
			lock (this.syncLock)
			{
				this.ThrowIfDisposed();
				if (this.isPathTypesDirty)
				{
					this.pathTypes = [.. this.pathTypesBuilder];
					this.isPathTypesDirty = false;
				}

				return this.pathTypes;
			}
		}
	}

	/// <summary>
	/// Appends an elliptical arc to the current figure.
	/// </summary>
	/// <remarks>
	/// If there are previous lines or curves in the figure, a line is added to connect the endpoint of the previous
	/// segment to the beginning of the arc.
	/// <br/>
	/// The arc is traced along the perimeter of the ellipse bounded by the specified rectangle.The starting point
	/// of the arc is determined by measuring clockwise from the x-axis of the ellipse (at the 0-degree angle) by
	/// the number of degrees in the start angle.The endpoint is similarly located by measuring clockwise from the
	/// starting point by the number of degrees in the sweep angle.If the sweep angle is greater than 360 degrees
	/// or less than -360 degrees, the arc is swept by exactly 360 degrees or -360 degrees, respectively.
	/// </remarks>
	/// <param name="rect">A <see cref="RectangleF"/> that represents the rectangular bounds of the ellipse from which the arc is taken.</param>
	/// <param name="startAngle">The starting angle of the arc, measured in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between <paramref name="startAngle"/> and the end of the arc.</param>
	public void AddArc(RectangleF rect, float startAngle, float sweepAngle)
		=> this.AddArc(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Appends an elliptical arc to the current figure.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="width">The width of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="height">The height of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="startAngle">The starting angle of the arc, measured in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between <paramref name="startAngle"/> and the end of the arc.</param>
	public void AddArc(float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.AppendArcs(x, y, width, height, startAngle, sweepAngle);
	}

	/// <summary>
	/// Appends an elliptical arc to the current figure.
	/// </summary>
	/// <remarks>
	/// If there are previous lines or curves in the figure, a line is added to connect the endpoint of the previous
	/// segment to the beginning of the arc.
	/// <br/>
	/// The arc is traced along the perimeter of the ellipse bounded by the specified rectangle.The starting point
	/// of the arc is determined by measuring clockwise from the x-axis of the ellipse (at the 0-degree angle) by
	/// the number of degrees in the start angle.The endpoint is similarly located by measuring clockwise from the
	/// starting point by the number of degrees in the sweep angle.If the sweep angle is greater than 360 degrees
	/// or less than -360 degrees, the arc is swept by exactly 360 degrees or -360 degrees, respectively.
	/// </remarks>
	/// <param name="rect">A <see cref="RectangleF"/> that represents the rectangular bounds of the ellipse from which the arc is taken.</param>
	/// <param name="startAngle">The starting angle of the arc, measured in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between <paramref name="startAngle"/> and the end of the arc.</param>
	public void AddArc(Rectangle rect, float startAngle, float sweepAngle)
		=> this.AddArc(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Appends an elliptical arc to the current figure.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="width">The width of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="height">The height of the rectangular region that defines the ellipse from which the arc is drawn.</param>
	/// <param name="startAngle">The starting angle of the arc, measured in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between <paramref name="startAngle"/> and the end of the arc.</param>
	public void AddArc(int x, int y, int width, int height, float startAngle, float sweepAngle)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.AppendArcs(x, y, width, height, startAngle, sweepAngle);
	}

	/// <summary>
	/// Adds a cubic Bézier curve to the current figure.
	/// </summary>
	/// <param name="pt1">A <see cref="Point"/> that represents the starting point of the curve.</param>
	/// <param name="pt2">A <see cref="Point"/> that represents the first control point for the curve.</param>
	/// <param name="pt3">A <see cref="Point"/> that represents the second control point for the curve.</param>
	/// <param name="pt4">A <see cref="Point"/> that represents the endpoint of the curve.</param>
	/// <remarks>
	/// The cubic curve is constructed from the first point to the fourth point by using the second and third
	/// points as control points.
	/// <br/>
	/// If there is a previous line or curve segment in the figure, a line is added to connect the endpoint of
	/// the previous segment to the starting point of the cubic curve.
	/// </remarks>
	public void AddBezier(Point pt1, Point pt2, Point pt3, Point pt4)
		=> this.AddBezier(pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

	/// <summary>
	/// Adds a cubic Bézier curve to the current figure.
	/// </summary>
	/// <param name="x1">The x-coordinate of the starting point of the curve.</param>
	/// <param name="y1">The y-coordinate of the starting point of the curve.</param>
	/// <param name="x2">The x-coordinate of the first control point for the curve.</param>
	/// <param name="y2">The y-coordinate of the first control point for the curve.</param>
	/// <param name="x3">The x-coordinate of the second control point for the curve.</param>
	/// <param name="y3">The y-coordinate of the second control point for the curve.</param>
	/// <param name="x4">The x-coordinate of the endpoint of the curve.</param>
	/// <param name="y4">The y-coordinate of the endpoint of the curve.</param>
	/// <remarks>
	/// The cubic curve is constructed from the first point to the fourth point by using the second and third
	/// points as control points.
	/// <br/>
	/// If there is a previous line or curve segment in the figure, a line is added to connect the endpoint of
	/// the previous segment to the starting point of the cubic curve.
	/// </remarks>
	public void AddBezier(int x1, int y1, int x2, int y2, int x3, int y3, int x4, int y4)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.Append(x1, y1, PathPointType.Line, true);
		this.AppendBezier(x2, y2, x3, y3, x4, y4);
	}

	/// <summary>
	/// Adds a cubic Bézier curve to the current figure.
	/// </summary>
	/// <param name="pt1">A <see cref="PointF"/> that represents the starting point of the curve.</param>
	/// <param name="pt2">A <see cref="PointF"/> that represents the first control point for the curve.</param>
	/// <param name="pt3">A <see cref="PointF"/> that represents the second control point for the curve.</param>
	/// <param name="pt4">A <see cref="PointF"/> that represents the endpoint of the curve.</param>
	/// <remarks>
	/// The cubic curve is constructed from the first point to the fourth point by using the second and third
	/// points as control points.
	/// <br/>
	/// If there is a previous line or curve segment in the figure, a line is added to connect the endpoint of
	/// the previous segment to the starting point of the cubic curve.
	/// </remarks>
	public void AddBezier(PointF pt1, PointF pt2, PointF pt3, PointF pt4)
		=> this.AddBezier(pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

	/// <summary>
	/// Adds a cubic Bézier curve to the current figure.
	/// </summary>
	/// <param name="x1">The x-coordinate of the starting point of the curve.</param>
	/// <param name="y1">The y-coordinate of the starting point of the curve.</param>
	/// <param name="x2">The x-coordinate of the first control point for the curve.</param>
	/// <param name="y2">The y-coordinate of the first control point for the curve.</param>
	/// <param name="x3">The x-coordinate of the second control point for the curve.</param>
	/// <param name="y3">The y-coordinate of the second control point for the curve.</param>
	/// <param name="x4">The x-coordinate of the endpoint of the curve.</param>
	/// <param name="y4">The y-coordinate of the endpoint of the curve.</param>
	/// <remarks>
	/// The cubic curve is constructed from the first point to the fourth point by using the second and third
	/// points as control points.
	/// <br/>
	/// If there is a previous line or curve segment in the figure, a line is added to connect the endpoint of
	/// the previous segment to the starting point of the cubic curve.
	/// </remarks>
	public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.Append(x1, y1, PathPointType.Line, true);
		this.AppendBezier(x2, y2, x3, y3, x4, y4);
	}

	/// <summary>
	/// Adds a sequence of connected cubic Bézier curves to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curves.
	/// </param>
	public void AddBeziers(params Point[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();

		int count = points.Length;

		// The first Bézier requires 4 points, other 3 more points.
		if ((count < 4) || ((count % 3) != 1))
		{
			throw new ArgumentException("Incorrect number of points");
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		this.AppendPoint(points[0], PathPointType.Line, true);

		for (int i = 1; i < count; i++)
		{
			this.AppendPoint(points[i], PathPointType.Bezier3, false);
		}
	}

	/// <summary>
	/// Adds a sequence of connected cubic Bézier curves to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curves.
	/// </param>
	public void AddBeziers(params PointF[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();

		int count = points.Length;

		// The first Bézier requires 4 points, other 3 more points.
		if ((count < 4) || ((count % 3) != 1))
		{
			throw new ArgumentException("Incorrect number of points");
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		this.AppendPoint(points[0], PathPointType.Line, true);

		for (int i = 1; i < count; i++)
		{
			this.AppendPoint(points[i], PathPointType.Bezier3, false);
		}
	}

	/// <summary>
	/// Adds a closed curve to this path. A cardinal spline curve is used because the curve travels
	/// through each of the points in the array.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	public void AddClosedCurve(params Point[] points)
		=> this.AddClosedCurve(points, .5F);

	/// <summary>
	/// Adds a closed curve to this path. A cardinal spline curve is used because the curve travels
	/// through each of the points in the array.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value between from 0 through 1 that specifies the amount that the curve bends between points,
	/// with 0 being the smallest curve (sharpest corner) and 1 being the smoothest curve.
	/// </param>
	public void AddClosedCurve(Point[] points, float tension)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		this.AddClosedCurve(points.Select(x => new PointF(x.X, x.Y)).ToArray(), tension);
	}

	/// <summary>
	/// Adds a closed curve to this path. A cardinal spline curve is used because the curve travels
	/// through each of the points in the array.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	public void AddClosedCurve(params PointF[] points)
		=> this.AddClosedCurve(points, .5F);

	/// <summary>
	/// Adds a closed curve to this path. A cardinal spline curve is used because the curve travels
	/// through each of the points in the array.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value between from 0 through 1 that specifies the amount that the curve bends between points,
	/// with 0 being the smallest curve (sharpest corner) and 1 being the smoothest curve.
	/// </param>
	public void AddClosedCurve(PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();

		int numberOfSegments = points.Length - 1;
		if (numberOfSegments <= 1)
		{
			throw new ArgumentException("Incorrect number of segments.");
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		PointF[] tangents = GeometryUtilities.GetCurveTangents(points, points.Length, tension, CurveType.Close);
		this.AppendCurve(points, tangents, 0, points.Length - 1, CurveType.Close);
	}

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	public void AddCurve(Point[] points)
		=> this.AddCurve(points, 0.5F);

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	public void AddCurve(PointF[] points)
		=> this.AddCurve(points, 0.5F);

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void AddCurve(Point[] points, float tension)
		=> this.AddCurve(points, 0, points?.Length - 1 ?? 0, tension);

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void AddCurve(PointF[] points, float tension)
		=> this.AddCurve(points, 0, points?.Length - 1 ?? 0, tension);

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void AddCurve(Point[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		this.AddCurve(points.Select(x => new PointF(x.X, x.Y)).ToArray(), offset, numberOfSegments, tension);
	}

	/// <summary>
	/// Adds a spline curve to the current figure.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void AddCurve(PointF[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();

		if (numberOfSegments < 1)
		{
			throw new ArgumentException("Incorrect number of segments.", nameof(numberOfSegments));
		}

		// GDI+ (InvalidParameter): the offset is inside the array and leaves room for the segments (a negative
		// offset would otherwise index the array out of range).
		int count = points.Length;
		if (offset < 0 || numberOfSegments >= points.Length - offset)
		{
			throw new ArgumentException("Invalid offset", nameof(offset));
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		PointF[] tangents = GeometryUtilities.GetCurveTangents(points, count, tension, CurveType.Open);
		this.AppendCurve(points, tangents, offset, numberOfSegments, CurveType.Open);
	}

	/// <summary>
	/// Adds an ellipse to the current path.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">The width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">The height of the bounding rectangle that defines the ellipse.</param>
	public void AddEllipse(float x, float y, float width, float height)
		=> this.AddEllipse(new RectangleF(x, y, width, height));

	/// <summary>
	/// Adds an ellipse to the current path.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">The width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">The height of the bounding rectangle that defines the ellipse.</param>
	public void AddEllipse(int x, int y, int width, int height)
		=> this.AddEllipse(new RectangleF(x, y, width, height));

	/// <summary>
	/// Adds an ellipse to the current path.
	/// </summary>
	/// <param name="rect">A <see cref="Rectangle"/> that represents the bounding rectangle that defines the ellipse.</param>
	public void AddEllipse(Rectangle rect)
		=> this.AddEllipse(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height));

	/// <summary>
	/// Adds an ellipse to the current path.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF"/> that represents the bounding rectangle that defines the ellipse.</param>
	public void AddEllipse(RectangleF rect)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.AppendEllipse(rect);
	}

	/// <summary>
	/// Appends a line segment to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x1">The x-coordinate of the starting point of the line.</param>
	/// <param name="y1">The y-coordinate of the starting point of the line.</param>
	/// <param name="x2">The x-coordinate of the endpoint of the line.</param>
	/// <param name="y2">The y-coordinate of the endpoint of the line.</param>
	public void AddLine(int x1, int y1, int x2, int y2)
		=> this.AddLine((float)x1, (float)y1, (float)x2, (float)y2);

	/// <summary>
	/// Appends a line segment to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x1">The x-coordinate of the starting point of the line.</param>
	/// <param name="y1">The y-coordinate of the starting point of the line.</param>
	/// <param name="x2">The x-coordinate of the endpoint of the line.</param>
	/// <param name="y2">The y-coordinate of the endpoint of the line.</param>
	public void AddLine(float x1, float y1, float x2, float y2)
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.Append(x1, y1, PathPointType.Line, true);
		this.Append(x2, y2, PathPointType.Line, false);
	}

	/// <summary>
	/// Appends a line segment to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="pt1">A <see cref="Point"/> that represents the starting point of the line.</param>
	/// <param name="pt2">A <see cref="Point"/> that represents the endpoint of the line.</param>
	public void AddLine(Point pt1, Point pt2)
		=> this.AddLine(pt1.X, pt1.Y, pt2.X, pt2.Y);

	/// <summary>
	/// Appends a line segment to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="pt1">A <see cref="PointF"/> that represents the starting point of the line.</param>
	/// <param name="pt2">A <see cref="PointF"/> that represents the endpoint of the line.</param>
	public void AddLine(PointF pt1, PointF pt2)
		=> this.AddLine(pt1.X, pt1.Y, pt2.X, pt2.Y);

	/// <summary>
	/// Appends a series of connected line segments to the end of this GraphicsPath.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the line segments to add.
	/// </param>
	public void AddLines(Point[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		if (points.Length == 0)
		{
			throw new ArgumentException("Not enough points.", nameof(points));
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		for (int i = 0, count = points.Length; i < count; i++)
		{
			// Only the first point can be compressed (i.e. removed if identical to previous)
			this.Append(points[i].X, points[i].Y, PathPointType.Line, i == 0);
		}
	}

	/// <summary>
	/// Appends a series of connected line segments to the end of this GraphicsPath.
	/// </summary>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the line segments to add.
	/// </param>
	public void AddLines(PointF[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		if (points.Length == 0)
		{
			throw new ArgumentException("Not enough points.", nameof(points));
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		for (int i = 0, count = points.Length; i < count; i++)
		{
			// Only the first point can be compressed (i.e. removed if identical to previous)
			this.Append(points[i].X, points[i].Y, PathPointType.Line, i == 0);
		}
	}

	/// <summary>
	/// Appends the specified <see cref="GraphicsPath"/> to this path.
	/// </summary>
	/// <param name="addingPath">The <see cref="GraphicsPath"/> to add.</param>
	/// <param name="connect">
	/// A Boolean value that specifies whether the first figure in the added path is part of the last figure
	/// in this path. A value of <c>true</c> specifies that (if possible) the first figure in
	/// the added path is part of the last figure in this path. A value of <c>false</c> specifies
	/// that the first figure in the added path is separate from the last figure in this path.
	/// </param>
	public void AddPath(GraphicsPath addingPath, bool connect)
	{
		Arguments.ThrowIfNull(addingPath);
		this.ThrowIfDisposed();

		int length = addingPath.PointCount;

		if (length < 1)
		{
			return;
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		PointF[] pts = addingPath.PointsView;
		byte[] types = addingPath.TypesView;

		// We can connect only open figures.
		// If first figure is closed it can't be connected.
		PathPointType first = connect ? this.GetFirstPointType() : PathPointType.Start;

		this.AppendPoint(pts[0], first, false);

		for (int i = 1; i < length; i++)
		{
			this.AppendPoint(pts[i], (PathPointType)types[i], false);
		}
	}

	/// <summary>
	/// Adds the outline of a pie shape to this path.
	/// </summary>
	/// <param name="rect">
	/// A <see cref="Rectangle"/> that represents the bounding rectangle that defines the ellipse
	/// from which the pie is drawn.
	/// </param>
	/// <param name="startAngle">
	/// The starting angle for the pie section, measured in degrees clockwise from the x-axis.
	/// </param>
	/// <param name="sweepAngle">
	/// The angle between <paramref name="startAngle"/> and the end of the pie section, measured in degrees
	/// clockwise from <paramref name="startAngle"/>.
	/// </param>
	public void AddPie(Rectangle rect, float startAngle, float sweepAngle)
		=> this.AddPie((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Adds the outline of a pie shape to this path.
	/// </summary>
	/// <param name="x">
	/// The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from
	/// which the pie is drawn.
	/// </param>
	/// <param name="y">
	/// The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from
	/// which the pie is drawn.
	/// </param>
	/// <param name="width">The width of the bounding rectangle that defines the ellipse from which the pie is drawn.</param>
	/// <param name="height">The height of the bounding rectangle that defines the ellipse from which the pie is drawn.</param>
	/// <param name="startAngle">
	/// The starting angle for the pie section, measured in degrees clockwise from the x-axis.
	/// </param>
	/// <param name="sweepAngle">
	/// The angle between <paramref name="startAngle"/> and the end of the pie section, measured in degrees
	/// clockwise from <paramref name="startAngle"/>.
	/// </param>
	public void AddPie(int x, int y, int width, int height, float startAngle, float sweepAngle)
		=> this.AddPie((float)x, (float)y, (float)width, (float)height, startAngle, sweepAngle);

	/// <summary>
	/// Adds the outline of a pie shape to this path.
	/// </summary>
	/// <param name="x">
	/// The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from
	/// which the pie is drawn.
	/// </param>
	/// <param name="y">
	/// The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from
	/// which the pie is drawn.
	/// </param>
	/// <param name="width">The width of the bounding rectangle that defines the ellipse from which the pie is drawn.</param>
	/// <param name="height">The height of the bounding rectangle that defines the ellipse from which the pie is drawn.</param>
	/// <param name="startAngle">
	/// The starting angle for the pie section, measured in degrees clockwise from the x-axis.
	/// </param>
	/// <param name="sweepAngle">
	/// The angle between <paramref name="startAngle"/> and the end of the pie section, measured in degrees
	/// clockwise from <paramref name="startAngle"/>.
	/// </param>
	public void AddPie(float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		this.ThrowIfDisposed();
		ValidateArcSize(width, height);

		float rx = width / 2;
		float ry = height / 2;

		// Find the center
		float cx = x + rx;
		float cy = y + ry;

		// Move to center
		this.Append(cx, cy, PathPointType.Start, false);

		// Draw the arcs
		this.AppendArcs(x, y, width, height, startAngle, sweepAngle);

		// Close ensures that the start/end lines are joined and marks dirty.
		this.CloseFigure();
	}

	/// <summary>
	/// Adds a polygon to this path.
	/// </summary>
	/// <param name="points">An array of <see cref="Point"/> structures that defines the polygon to add.</param>
	public void AddPolygon(Point[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		if (points.Length < 3)
		{
			throw new ArgumentException("not enough points for polygon", nameof(points));
		}

		this.AppendPoint(points[0], PathPointType.Start, false);
		for (int i = 1; i < points.Length; i++)
		{
			this.AppendPoint(points[i], PathPointType.Line, false);
		}

		// Close marks dirty.
		this.CloseFigure();
	}

	/// <summary>
	/// Adds a polygon to this path.
	/// </summary>
	/// <param name="points">An array of <see cref="PointF"/> structures that defines the polygon to add.</param>
	public void AddPolygon(PointF[] points)
	{
		Arguments.ThrowIfNull(points);
		this.ThrowIfDisposed();
		if (points.Length < 3)
		{
			throw new ArgumentException("not enough points for polygon", nameof(points));
		}

		this.AppendPoint(points[0], PathPointType.Start, false);
		for (int i = 1; i < points.Length; i++)
		{
			this.AppendPoint(points[i], PathPointType.Line, false);
		}

		// Close marks dirty.
		this.CloseFigure();
	}

	/// <summary>
	/// Adds a rectangle to this path.
	/// </summary>
	/// <param name="rect">A <see cref="Rectangle"/> that represents the rectangle to add.</param>
	public void AddRectangle(Rectangle rect)
		=> this.AddRectangle(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height));

	/// <summary>
	/// Adds a rectangle to this path.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF"/> that represents the rectangle to add.</param>
	public void AddRectangle(RectangleF rect)
	{
		this.ThrowIfDisposed();
		if (rect.Width == 0 || rect.Height == 0)
		{
			return;
		}

		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;

		this.Append(rect.X, rect.Y, PathPointType.Start, false);
		this.Append(rect.Right, rect.Y, PathPointType.Line, false);
		this.Append(rect.Right, rect.Bottom, PathPointType.Line, false);
		this.Append(rect.X, rect.Bottom, PathPointType.Line | PathPointType.CloseSubpath, false);
	}

	/// <summary>
	/// Adds a rounded rectangle to this path (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">
	/// The size of the ellipse used to round the corners of the rectangle (as documented for System.Drawing, the
	/// corner ellipse's width and height, not its radii).
	/// </param>
	public void AddRoundedRectangle(Rectangle rect, Size radius)
		=> this.AddRoundedRectangle((RectangleF)rect, (SizeF)radius);

	/// <summary>
	/// Adds a rounded rectangle to this path (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">
	/// The size of the ellipse used to round the corners of the rectangle (as documented for System.Drawing, the
	/// corner ellipse's width and height, not its radii).
	/// </param>
	/// <remarks>
	/// Like System.Drawing.Common 9, the rectangle is a new figure of four 90-degree arcs added with
	/// <see cref="AddArc(float, float, float, float, float, float)"/> (so joined by lines), then closed: top-right (from
	/// -90 degrees, starting on the top edge), bottom-right (from 0), bottom-left (from 90) and top-left (from 180). The
	/// corner size is not clamped (a corner larger than the rectangle makes the arcs reach outside it) and the
	/// rectangle is not normalized; a corner with a zero or negative width or height throws
	/// <see cref="ArgumentException"/> from <c>AddArc</c>.
	/// </remarks>
	// GDI+ parity: verified by the paths/rounded-rectangle-points-* goldens (System.Drawing.Common 9.0.23).
	public void AddRoundedRectangle(RectangleF rect, SizeF radius)
	{
		this.ThrowIfDisposed();
		this.StartFigure();
		this.AddArc(rect.Right - radius.Width, rect.Top, radius.Width, radius.Height, -90F, 90F);
		this.AddArc(rect.Right - radius.Width, rect.Bottom - radius.Height, radius.Width, radius.Height, 0F, 90F);
		this.AddArc(rect.Left, rect.Bottom - radius.Height, radius.Width, radius.Height, 90F, 90F);
		this.AddArc(rect.Left, rect.Top, radius.Width, radius.Height, 180F, 90F);
		this.CloseFigure();
	}

	/// <summary>
	/// Adds a series of rectangles to this path.
	/// </summary>
	/// <param name="rects">An array of <see cref="Rectangle"/> structures that represents the rectangles to add.</param>
	public void AddRectangles(Rectangle[] rects)
	{
		Arguments.ThrowIfNull(rects);
		this.ThrowIfDisposed();
		foreach (Rectangle rect in rects)
		{
			this.AddRectangle(rect);
		}
	}

	/// <summary>
	/// Adds a series of rectangles to this path.
	/// </summary>
	/// <param name="rects">An array of <see cref="RectangleF"/> structures that represents the rectangles to add.</param>
	public void AddRectangles(RectangleF[] rects)
	{
		Arguments.ThrowIfNull(rects);
		this.ThrowIfDisposed();
		foreach (RectangleF rect in rects)
		{
			this.AddRectangle(rect);
		}
	}

	/// <summary>
	/// Adds a text string to this path.
	/// </summary>
	/// <param name="s">The <see cref="string"/> to add.</param>
	/// <param name="family">A <see cref="FontFamily"/> that represents the name of the font with which the test is drawn.</param>
	/// <param name="style">
	/// A <see cref="FontStyle"/> enumeration that represents style information about the text (bold, italic, and so on).
	/// This must be cast as an integer.
	/// </param>
	/// <param name="emSize">The height of the em square box that bounds the character.</param>
	/// <param name="origin">A <see cref="Point"/> that represents the point where the text starts.</param>
	/// <param name="format">
	/// A <see cref="StringFormat"/> that specifies text formatting information, such as line spacing and alignment.
	/// </param>
	public void AddString(
		string s,
		FontFamily family,
		int style,
		float emSize,
		Point origin,
		StringFormat? format)
		=> this.AddString(s, family, style, emSize, (PointF)origin, format);

	/// <summary>
	/// Adds a text string to this path.
	/// </summary>
	/// <param name="s">The <see cref="string"/> to add.</param>
	/// <param name="family">A <see cref="FontFamily"/> that represents the name of the font with which the test is drawn.</param>
	/// <param name="style">
	/// A <see cref="FontStyle"/> enumeration that represents style information about the text (bold, italic, and so on).
	/// This must be cast as an integer.
	/// </param>
	/// <param name="emSize">The height of the em square box that bounds the character.</param>
	/// <param name="origin">A <see cref="PointF"/> that represents the point where the text starts.</param>
	/// <param name="format">
	/// A <see cref="StringFormat"/> that specifies text formatting information, such as line spacing and alignment.
	/// </param>
	public void AddString(
		string s,
		FontFamily family,
		int style,
		float emSize,
		PointF origin,
		StringFormat? format)
		=> this.AddString(s, family, style, emSize, new RectangleF(origin, Size.Empty), format);

	/// <summary>
	/// Adds a text string to this path.
	/// </summary>
	/// <param name="s">The <see cref="string"/> to add.</param>
	/// <param name="family">A <see cref="FontFamily"/> that represents the name of the font with which the test is drawn.</param>
	/// <param name="style">
	/// A <see cref="FontStyle"/> enumeration that represents style information about the text (bold, italic, and so on).
	/// This must be cast as an integer.
	/// </param>
	/// <param name="emSize">The height of the em square box that bounds the character.</param>
	/// <param name="layoutRect">A <see cref="Rectangle"/> that represents the rectangle that bounds the text.</param>
	/// <param name="format">
	/// A <see cref="StringFormat"/> that specifies text formatting information, such as line spacing and alignment.
	/// </param>
	public void AddString(
		string s,
		FontFamily family,
		int style,
		float emSize,
		Rectangle layoutRect,
		StringFormat? format)
		=> this.AddString(s, family, style, emSize, (RectangleF)layoutRect, format);

	/// <summary>
	/// Adds a text string to this path.
	/// </summary>
	/// <param name="s">The <see cref="string"/> to add.</param>
	/// <param name="family">A <see cref="FontFamily"/> that represents the name of the font with which the test is drawn.</param>
	/// <param name="style">
	/// A <see cref="FontStyle"/> enumeration that represents style information about the text (bold, italic, and so on).
	/// This must be cast as an integer.
	/// </param>
	/// <param name="emSize">The height of the em square box that bounds the character.</param>
	/// <param name="layoutRect">A <see cref="RectangleF"/> that represents the rectangle that bounds the text.</param>
	/// <param name="format">
	/// A <see cref="StringFormat"/> that specifies text formatting information, such as line spacing and alignment.
	/// </param>
	public void AddString(
		string s,
		FontFamily family,
		int style,
		float emSize,
		RectangleF layoutRect,
		StringFormat? format)
	{
		Arguments.ThrowIfNull(s);
		Arguments.ThrowIfNull(family);
		this.ThrowIfDisposed();

		if (s.Length == 0 || emSize == 0)
		{
			return;
		}

		// Fonts cannot have negative size but this method converts the value to positive.
		emSize = Math.Abs(emSize);
		if (!MathCompat.IsFinite(emSize))
		{
			return;
		}

		// Like GDI+, emSize is in world units and the text is laid out like DrawString in the layout rectangle. With the
		// process-wide CSS layout (System.Drawing.Managed.TextLayoutMode=Css) a world unit is a CSS pixel.
		this.AddText(s, family, style, emSize, layoutRect, TextLayoutBridge.ToLayoutFormat(format, TextLayoutBridge.DefaultTextLayoutMode, 1F));
	}

	/// <summary>Adds the outlines of a text laid out with any format.</summary>
	/// <param name="s">The text.</param>
	/// <param name="family">The font family.</param>
	/// <param name="style">The <see cref="FontStyle"/>.</param>
	/// <param name="emSize">The size of the em square, in world units.</param>
	/// <param name="layoutRect">The layout rectangle.</param>
	/// <param name="format">The layout format.</param>
	internal void AddText(string s, FontFamily family, int style, float emSize, RectangleF layoutRect, TextLayoutFormat format)
	{
		TextLayout layout = TextLayout.Rent();
		TextGeometry geometry = TextGeometry.Rent();
		try
		{
			layout.Run(
				s,
				TextLayoutBridge.CreateLayoutFont(family, (FontStyle)style, emSize),
				layoutRect,
				format);
			geometry.BuildOutlines(layout, new GraphicsPathSink(this));
		}
		finally
		{
			TextGeometry.Return(geometry);
			TextLayout.Return(layout);
		}
	}

	/// <summary>
	/// Clears all markers from this path.
	/// </summary>
	public void ClearMarkers()
	{
		this.ThrowIfDisposed();
		if (this.pathTypesBuilder.Count == 0)
		{
			return;
		}

		Span<byte> pathTypeSpan = CollectionsMarshal.AsSpan(this.pathTypesBuilder);
		for (int i = 0; i < pathTypeSpan.Length; i++)
		{
			ref byte type = ref pathTypeSpan[i];

			// Take out the marker if there is one
			if ((type & (byte)PathPointType.PathMarker) != 0)
			{
				type &= (byte)PathPointType.PathMarker ^ 0xFF;
				this.isPathTypesDirty = true;
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">This path is disposed.</exception>
	public object Clone() => new GraphicsPath(this.PointsView, this.TypesView, this.fillMode);

	/// <summary>
	/// Closes all open figures in this path and starts a new figure. It closes each open figure by connecting a line
	/// from its endpoint to its starting point.
	/// </summary>
	public void CloseAllFigures()
	{
		this.ThrowIfDisposed();

		// First point is not closed
		if (this.pathPointsBuilder.Count <= 1)
		{
			return;
		}

		byte[] oldTypes = [.. this.pathTypesBuilder];
		this.pathTypesBuilder.Clear();

		int index = 0;
		byte lastType = oldTypes[index];
		byte currentType;
		for (index = 1; index < this.pathPointsBuilder.Count; index++)
		{
			currentType = oldTypes[index];

			// We don't close on the first point
			if ((currentType == (byte)PathPointType.Start) && (index > 1))
			{
				lastType |= (byte)PathPointType.CloseSubpath;
				this.pathTypesBuilder.Add(lastType);
			}
			else
			{
				this.pathTypesBuilder.Add(lastType);
			}

			lastType = currentType;
		}

		// Close at the end
		lastType |= (byte)PathPointType.CloseSubpath;
		this.pathTypesBuilder.Add(lastType);

		this.startNewFigure = true;
		this.isPathTypesDirty = true;
	}

	/// <summary>
	/// Closes the current figure and starts a new figure. If the current figure contains a sequence of connected lines
	/// and curves, the method closes the loop by connecting a line from the endpoint to the starting point.
	/// </summary>
	public void CloseFigure()
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		if (this.pathPointsBuilder.Count > 0)
		{
			this.pathTypesBuilder[^1] = (byte)(this.pathTypesBuilder[^1] | (byte)PathPointType.CloseSubpath);
		}

		this.startNewFigure = true;
	}

	/// <summary>
	/// Releases the resources of this <see cref="GraphicsPath"/>. Its members throw <see cref="ArgumentException"/> afterwards.
	/// </summary>
	/// <remarks>
	/// The path holds no unmanaged resource (so it has no finalizer): disposing releases its point and type lists.
	/// Disposing twice is harmless.
	/// </remarks>
	public void Dispose()
	{
		lock (this.syncLock)
		{
			if (this.isDisposed)
			{
				return;
			}

			this.isDisposed = true;
			this.pathPointsBuilder = [];
			this.pathTypesBuilder = [];
			this.pathPoints = [];
			this.pathTypes = [];
			this.isPathPointsDirty = false;
			this.isPathTypesDirty = false;
		}
	}

	/// <summary>
	/// Converts each curve in this <see cref="GraphicsPath"/> into a sequence of connected line segments.
	/// </summary>
	public void Flatten() => this.Flatten(null, .25F);

	/// <summary>
	/// Converts each curve in this <see cref="GraphicsPath"/> into a sequence of connected line segments.
	/// </summary>
	/// <param name="matrix">A <see cref="Matrix"/> by which to transform this <see cref="GraphicsPath"/> before flattening.</param>
	public void Flatten(Matrix? matrix) => this.Flatten(matrix, .25F);

	/// <summary>
	/// Converts each curve in this <see cref="GraphicsPath"/> into a sequence of connected line segments.
	/// </summary>
	/// <param name="matrix">A <see cref="Matrix"/> by which to transform this <see cref="GraphicsPath"/> before flattening.</param>
	/// <param name="flatness">
	/// Specifies the maximum permitted error between the curve and its flattened approximation. A value of 0.25 is
	/// the default. Reducing the flatness value will increase the number of line segments in the approximation.
	/// </param>
	public void Flatten(Matrix? matrix, float flatness)
	{
		this.ThrowIfDisposed();
		FlattenPath(this, matrix, flatness);
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
	}

	/// <summary>
	/// Returns a rectangle that bounds this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <returns><see cref="RectangleF"/>.</returns>
	public RectangleF GetBounds()
		=> this.GetBounds(null);

	/// <summary>
	/// Returns a rectangle that bounds this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="matrix">
	/// The <see cref="Matrix"/> that specifies a transformation to be applied to this path before the
	/// bounding rectangle is calculated. This path is not permanently transformed; the transformation
	/// is used only during the process of calculating the bounding rectangle.
	/// </param>
	/// <returns><see cref="RectangleF"/>.</returns>
	public RectangleF GetBounds(Matrix? matrix)
		=> this.GetBounds(matrix, null);

	/// <summary>
	/// Returns a rectangle that bounds this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="matrix">
	/// The <see cref="Matrix"/> that specifies a transformation to be applied to this path before the
	/// bounding rectangle is calculated. This path is not permanently transformed; the transformation
	/// is used only during the process of calculating the bounding rectangle.
	/// </param>
	/// <param name="pen">The <see cref="Pen"/> with which to draw the <see cref="GraphicsPath"/>.</param>
	/// <returns><see cref="RectangleF"/>.</returns>
	/// <remarks>
	/// Like GDI+, the bounds use the control points of curves and, with a <paramref name="pen"/>, are a loose fit
	/// that allows for the pen's miter limit at corners and for anchor caps. Use <see cref="Widen(Pen)"/> and
	/// <see cref="GetBounds()"/> for the exact bounds of the stroked path.
	/// </remarks>
	public RectangleF GetBounds(Matrix? matrix, Pen? pen)
	{
		this.ThrowIfDisposed();
		if (this.pathPointsBuilder.Count < 1)
		{
			return RectangleF.Empty;
		}

		// Like GDI+, the bounds with a pen are a loose fit: they are inflated by half the pen width,
		// or by the miter length allowed by the miter limit when the path can have corners,
		// and by more for anchor caps.
		float halfPenWidth = 0F;
		if (pen != null)
		{
			float penWidth = pen.Width;
			halfPenWidth = penWidth / 2F;

			if (this.pathPointsBuilder.Count > 2)
			{
				halfPenWidth = MathF.Max(halfPenWidth, penWidth * pen.MiterLimit / 2F);
			}

			if (((int)pen.EndCap & (int)LineCap.NoAnchor) != 0)
			{
				halfPenWidth = MathF.Max(halfPenWidth, penWidth * 2.2F);
			}
		}

		float l = float.MaxValue;
		float t = float.MaxValue;
		float r = float.MinValue;
		float b = float.MinValue;
		foreach (PointF point in CollectionsMarshal.AsSpan(this.pathPointsBuilder))
		{
			l = MathF.Min(l, point.X - halfPenWidth);
			t = MathF.Min(t, point.Y - halfPenWidth);
			r = MathF.Max(r, point.X + halfPenWidth);
			b = MathF.Max(b, point.Y + halfPenWidth);
		}

		if (matrix == null || matrix.IsIdentity)
		{
			return RectangleF.FromLTRB(l, t, r, b);
		}

		// GDI+ transforms the corners of the bounds (not the points): the result is the bounding box of the
		// transformed bounding box.
		Matrix3x2 m = matrix.MatrixElements;
		Span<Vector2> corners = stackalloc Vector2[4];
		corners[0] = Vector2.Transform(new Vector2(l, t), m);
		corners[1] = Vector2.Transform(new Vector2(r, t), m);
		corners[2] = Vector2.Transform(new Vector2(r, b), m);
		corners[3] = Vector2.Transform(new Vector2(l, b), m);
		float minX = corners[0].X, minY = corners[0].Y, maxX = minX, maxY = minY;
		for (int i = 1; i < 4; i++)
		{
			minX = MathF.Min(minX, corners[i].X);
			minY = MathF.Min(minY, corners[i].Y);
			maxX = MathF.Max(maxX, corners[i].X);
			maxY = MathF.Max(maxY, corners[i].Y);
		}

		return RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	/// <summary>
	/// Gets the last point in the <see cref="PathPoints"/> array of this GraphicsPath.
	/// </summary>
	/// <returns><see cref="PointF"/>.</returns>
	/// <exception cref="ArgumentException">The path is empty (.NET 8 only, as System.Drawing.Common 8.0).</exception>
	public PointF GetLastPoint()
	{
		this.ThrowIfDisposed();
		if (this.pathPointsBuilder.Count > 0)
		{
			return this.pathPointsBuilder[^1];
		}

		// An empty path: System.Drawing.Common 8.0 throws (GDI+ InvalidParameter), 9.0 does not (goldens
		// paths/zero-size-exceptions); the point 9.0 returns is taken to be (0, 0), the case paths/lastpoint-empty-value
		// records it.
#if NET9_0_OR_GREATER
		return PointF.Empty;
#else
		throw new ArgumentException("Not enough points.");
#endif
	}

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(float x, float y)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(int x, int y)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="point">A <see cref="Point"/> that represents the point to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(Point point)
		=> this.IsVisible(new PointF(point.X, point.Y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="point">A <see cref="PointF"/> that represents the point to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	/// <remarks>
	/// The interior is defined by <see cref="FillMode"/> (<see cref="FillMode.Alternate"/> is even-odd,
	/// <see cref="FillMode.Winding"/> is non-zero) on the flattened path, with open figures closed implicitly.
	/// </remarks>
	public bool IsVisible(PointF point)
	{
		this.ThrowIfDisposed();
		if (this.pathPointsBuilder.Count == 0)
		{
			return false;
		}

		// Hit tests come in series on a path that does not change (a point per mouse move, a point per item): the
		// flattened path is kept with the points and types it was made from, and made again when they differ.
		Polygon polygon;
		lock (this.syncLock)
		{
			ReadOnlySpan<PointF> points = CollectionsMarshal.AsSpan(this.pathPointsBuilder);
			ReadOnlySpan<byte> types = CollectionsMarshal.AsSpan(this.pathTypesBuilder);
			PathGeometry? source = this.hitTestSource;
			if (source == null
				|| this.hitTestPolygon == null
				|| source.FillRule != (FillRule)this.FillMode
				|| !MemoryMarshal.AsBytes(source.Points).SequenceEqual(MemoryMarshal.AsBytes(points))
				|| !source.Types.SequenceEqual(types))
			{
				source = new PathGeometry(points, types, (FillRule)this.FillMode);
				this.hitTestPolygon = PathFlattener.ToPolygon(source, Matrix3x2.Identity);
				this.hitTestSource = source;
			}

			polygon = this.hitTestPolygon;
		}

		return PolygonHitTest.Contains(polygon, GeometryMath.Transform(Matrix3x2.Identity, point));
	}

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(float x, float y, Graphics? graphics)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(int x, int y, Graphics? graphics)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="pt">A <see cref="Point"/> that represents the point to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(Point pt, Graphics? graphics)
		=> this.IsVisible(new PointF(pt.X, pt.Y));

	/// <summary>
	/// Indicates whether the specified point is contained within this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="pt">A <see cref="PointF"/> that represents the point to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within
	/// this <see cref="GraphicsPath"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsVisible(PointF pt, Graphics? graphics)
		=> this.IsVisible(pt);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(float x, float y, Pen pen)
		=> this.IsOutlineVisible(new PointF(x, y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(int x, int y, Pen pen)
		=> this.IsOutlineVisible(new PointF(x, y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="point">A <see cref="Point"/> that specifies the location to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(Point point, Pen pen)
		=> this.IsOutlineVisible(new PointF(point.X, point.Y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="point">A <see cref="PointF"/> that specifies the location to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	/// <remarks>
	/// The outline is the area that <see cref="Widen(Pen)"/> produces, with the pen's width, joins, caps and
	/// dash pattern. Pens thinner than one unit are tested as one unit wide, like the line they draw.
	/// </remarks>
	public bool IsOutlineVisible(PointF point, Pen pen)
	{
		Arguments.ThrowIfNull(pen);
		this.ThrowIfDisposed();
		if (this.pathPointsBuilder.Count == 0)
		{
			return false;
		}

		PenDescription description = new();
		pen.FillDescription(description);
		return this.ToGeometry().IsOutlineVisible(point, description);
	}

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(float x, float y, Pen pen, Graphics? graphics)
		=> this.IsOutlineVisible(new PointF(x, y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test.</param>
	/// <param name="y">The y-coordinate of the point to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(int x, int y, Pen pen, Graphics? graphics)
		=> this.IsOutlineVisible(new PointF(x, y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="pt">A <see cref="Point"/> that specifies the location to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(Point pt, Pen pen, Graphics? graphics)
		=> this.IsOutlineVisible(new PointF(pt.X, pt.Y), pen);

	/// <summary>
	/// Indicates whether the specified point is contained within (under) the outline of this
	/// <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>.
	/// </summary>
	/// <param name="pt">A <see cref="PointF"/> that specifies the location to test.</param>
	/// <param name="pen">The <see cref="Pen"/> to test.</param>
	/// <param name="graphics">The <see cref="Graphics"/> for which to test visibility; the point is in world coordinates.</param>
	/// <returns>
	/// Returns <c>true</c> if the specified point is contained within the outline of
	/// this <see cref="GraphicsPath"/> when drawn with the specified <see cref="Pen"/>; otherwise, <c>false</c>.
	/// </returns>
	public bool IsOutlineVisible(PointF pt, Pen pen, Graphics? graphics)
		=> this.IsOutlineVisible(pt, pen);

	/// <summary>
	/// Empties the <see cref="PathPoints"/> and <see cref="PathTypes"/> arrays and
	/// sets the <see cref="FillMode"/> to <see cref="FillMode.Alternate"/>.
	/// </summary>
	public void Reset()
	{
		this.ThrowIfDisposed();
		this.pathPointsBuilder.Clear();
		this.pathTypesBuilder.Clear();
		this.fillMode = FillMode.Alternate;
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.startNewFigure = true;
	}

	/// <summary>
	/// Reverses the order of the points in this <see cref="GraphicsPath"/>.
	/// </summary>
	public void Reverse()
	{
		this.ThrowIfDisposed();
		int length = this.pathPointsBuilder.Count;
		if (length <= 1)
		{
			return;
		}

		// Use GraphicsPathIterator to identify subpaths and adjust path types
		using GraphicsPathIterator iterator = new(this);
		int markerCount = 0;
		while (iterator.NextMarker(out int start, out int end) > 0)
		{
			this.AdjustSubpathTypes(start, end, markerCount > 0);
			markerCount++;
		}

		// Reverse entire path types and points.
		this.pathTypesBuilder.Reverse();
		this.pathPointsBuilder.Reverse();

		this.isPathTypesDirty = true;
		this.isPathPointsDirty = true;
	}

	/// <summary>
	/// Sets a marker on this <see cref="GraphicsPath"/>.
	/// </summary>
	public void SetMarkers()
	{
		this.ThrowIfDisposed();
		this.isPathTypesDirty = true;
		if (this.pathTypesBuilder.Count > 0)
		{
			this.pathTypesBuilder[^1] |= (byte)PathPointType.PathMarker;
		}
	}

	/// <summary>
	/// Starts a new figure without closing the current figure.
	/// All subsequent points added to the path are added to this new figure.
	/// </summary>
	public void StartFigure()
	{
		this.ThrowIfDisposed();
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.startNewFigure = true;
	}

	/// <summary>
	/// Applies a transform matrix to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="matrix">A <see cref="Matrix"/> that represents the transformation to apply.</param>
	public void Transform(Matrix matrix)
	{
		Arguments.ThrowIfNull(matrix);
		this.ThrowIfDisposed();

		if (matrix.IsIdentity)
		{
			return;
		}

		matrix.TransformPoints(this.pathPointsBuilder);
		this.isPathPointsDirty = true;
	}

	/// <summary>
	/// Replaces this <see cref="GraphicsPath"/> with curves that enclose the area that is filled
	/// when this path is drawn by the specified pen.
	/// </summary>
	/// <param name="pen">
	/// A <see cref="Pen"/> that specifies the width between the original outline of the path and the new
	/// outline this method creates.
	/// </param>
	public void Widen(Pen pen) => this.Widen(pen, null);

	/// <summary>
	/// Replaces this <see cref="GraphicsPath"/> with curves that enclose the area that is filled
	/// when this path is drawn by the specified pen.
	/// </summary>
	/// <param name="pen">
	/// A <see cref="Pen"/> that specifies the width between the original outline of the path and the new
	/// outline this method creates.
	/// </param>
	/// <param name="matrix">
	/// A <see cref="Matrix"/> that specifies a transform to apply to the path before widening.
	/// </param>
	public void Widen(Pen pen, Matrix? matrix) => this.Widen(pen, matrix, .25F);

	/// <summary>
	/// Replaces this <see cref="GraphicsPath"/> with curves that enclose the area that is filled when this path is
	/// drawn by the specified pen.
	/// </summary>
	/// <param name="pen">A <see cref="Pen"/> that specifies the width between the original outline of the path and
	/// the new outline this method creates.</param>
	/// <param name="matrix">A <see cref="Matrix"/> that specifies a transform to apply to the path before
	/// widening.</param>
	/// <param name="flatness">A value that specifies the flatness for curves.</param>
	public void Widen(Pen pen, Matrix? matrix, float flatness)
	{
		Arguments.ThrowIfNull(pen);
		this.ThrowIfDisposed();

		if (this.pathPointsBuilder.Count == 0)
		{
			return;
		}

		PenDescription description = new();
		pen.FillDescription(description);
		PathGeometry geometry = this.ToGeometry();
		geometry.Widen(description, matrix?.MatrixElements ?? Matrix3x2.Identity, flatness);
		this.SetGeometry(geometry);
	}

	/// <summary>
	/// Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="destPoints">
	/// The parallelogram (three points: upper-left, upper-right, lower-left) or quadrilateral (four points) to which the
	/// rectangle defined by <paramref name="srcRect"/> is transformed.
	/// </param>
	/// <param name="srcRect">The rectangle that is transformed to the shape defined by <paramref name="destPoints"/>.</param>
	public void Warp(PointF[] destPoints, RectangleF srcRect)
		=> this.Warp(destPoints, srcRect, null, WarpMode.Perspective, .25F);

	/// <summary>
	/// Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="destPoints">The destination parallelogram or quadrilateral.</param>
	/// <param name="srcRect">The source rectangle.</param>
	/// <param name="matrix">A <see cref="Matrix"/> that specifies a geometric transform to apply to the path.</param>
	public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix)
		=> this.Warp(destPoints, srcRect, matrix, WarpMode.Perspective, .25F);

	/// <summary>
	/// Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="destPoints">The destination parallelogram or quadrilateral.</param>
	/// <param name="srcRect">The source rectangle.</param>
	/// <param name="matrix">A <see cref="Matrix"/> that specifies a geometric transform to apply to the path.</param>
	/// <param name="warpMode">Whether the warp is perspective or bilinear.</param>
	public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode)
		=> this.Warp(destPoints, srcRect, matrix, warpMode, .25F);

	/// <summary>
	/// Applies a warp transform, defined by a rectangle and a parallelogram, to this <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="destPoints">The destination parallelogram or quadrilateral.</param>
	/// <param name="srcRect">The source rectangle.</param>
	/// <param name="matrix">A <see cref="Matrix"/> that specifies a geometric transform to apply to the path.</param>
	/// <param name="warpMode">Whether the warp is perspective or bilinear.</param>
	/// <param name="flatness">The flatness used to convert curves to lines before the warp.</param>
	/// <exception cref="ArgumentNullException"><paramref name="destPoints"/> is <see langword="null"/>.</exception>
	public void Warp(PointF[] destPoints, RectangleF srcRect, Matrix? matrix, WarpMode warpMode, float flatness)
	{
		Arguments.ThrowIfNull(destPoints);
		this.ThrowIfDisposed();
		if (this.pathPointsBuilder.Count == 0)
		{
			return;
		}

		PathGeometry geometry = this.ToGeometry();
		geometry.Warp(destPoints, srcRect, matrix?.MatrixElements ?? Matrix3x2.Identity, (WarpKind)warpMode, flatness);
		this.SetGeometry(geometry);
	}

	/// <summary>
	/// Returns a copy of this path as engine geometry (points, types and fill rule).
	/// </summary>
	/// <returns>The geometry, owned by the caller.</returns>
	internal PathGeometry ToGeometry()
	{
		lock (this.syncLock)
		{
			this.ThrowIfDisposed();
			return new PathGeometry(
				CollectionsMarshal.AsSpan(this.pathPointsBuilder),
				CollectionsMarshal.AsSpan(this.pathTypesBuilder),
				(FillRule)this.fillMode);
		}
	}

	/// <summary>
	/// Copies this path into <paramref name="geometry"/> (reused by the drawing code to avoid allocations).
	/// </summary>
	/// <param name="geometry">The geometry to overwrite.</param>
	internal void CopyTo(PathGeometry geometry)
	{
		lock (this.syncLock)
		{
			this.ThrowIfDisposed();
			geometry.SetData(CollectionsMarshal.AsSpan(this.pathPointsBuilder), CollectionsMarshal.AsSpan(this.pathTypesBuilder));
			geometry.FillRule = (FillRule)this.fillMode;
		}
	}

	/// <summary>
	/// Replaces the points and types of this path with those of <paramref name="geometry"/>; the next point starts a
	/// new figure.
	/// </summary>
	/// <param name="geometry">The geometry.</param>
	private void SetGeometry(PathGeometry geometry)
	{
		this.pathPointsBuilder = [.. geometry.Points];
		this.pathTypesBuilder = [.. geometry.Types];
		this.isPathPointsDirty = true;
		this.isPathTypesDirty = true;
		this.startNewFigure = true;
	}

	/// <summary>
	/// Throws the <see cref="ArgumentException"/> System.Drawing.Common reports for a disposed path (GDI+ status
	/// InvalidParameter: the native handle is null).
	/// </summary>
	private void ThrowIfDisposed()
	{
		if (this.isDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}
	}

	private static void ValidateArcSize(float width, float height)
	{
		if (width <= 0)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		if (height <= 0)
		{
			throw new ArgumentException("Parameter is not valid.");
		}
	}

	/// <summary>
	/// Appends an elliptical arc as cubic Béziers, like GDI+: the angles are converted to parameters of the ellipse
	/// and the arc is split into pieces of at most 90 degrees of parameter, starting at the start angle (so a
	/// 300-degree arc from 30 degrees has three 90-degree pieces and a short last one). A sweep of 360 degrees or more
	/// draws the whole ellipse from the start angle and closes the figure.
	/// </summary>
	private void AppendArcs(float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		ValidateArcSize(width, height);

		double rx = width / 2.0;
		double ry = height / 2.0;
		double cx = x + rx;
		double cy = y + ry;

		bool full = Math.Abs(sweepAngle) >= 360F;
		double sweep = full ? MathCompat.CopySign(360.0, sweepAngle) : sweepAngle;
		double a0 = ArcParameter(startAngle, rx, ry);
		double a1 = full ? a0 + (sweep * Math.PI / 180.0) : ArcParameter(startAngle + sweep, rx, ry);

		// keep the parameter sweep on the side and within the turn of the angle sweep.
		double total = a1 - a0;
		if (!full)
		{
			while (sweep > 0 && total < 0)
			{
				total += 2 * Math.PI;
			}

			while (sweep < 0 && total > 0)
			{
				total -= 2 * Math.PI;
			}
		}

		double current = a0;
		if (full)
		{
			for (int piece = 0; piece < 4; piece++)
			{
				double step = MathCompat.CopySign(Math.PI / 2, total);
				this.AppendArc(piece == 0, cx, cy, rx, ry, current, current + step);
				current += step;
			}
		}
		else
		{
			// GDI+ decides the number of pieces in single precision (see ArcPieces): an arc of exactly 90 degrees can
			// come out a hair longer and get a second, degenerate piece, which then also ends a hair past the angle.
			int pieces = ArcPieces(width, height, startAngle, sweepAngle, out float last);
			for (int piece = 0; piece < pieces; piece++)
			{
				double step;
				if (piece < pieces - 1)
				{
					step = Math.Abs(total) > Math.PI / 2 ? MathCompat.CopySign(Math.PI / 2, total) : total;
				}
				else
				{
					step = pieces > 1 && Math.Abs(total) < 1E-6 ? MathCompat.CopySign(last, total == 0 ? sweep : total) : total;
				}

				this.AppendArc(piece == 0, cx, cy, rx, ry, current, current + step);
				current += step;
				total -= step;
			}
		}

		if (full)
		{
			this.CloseFigure();
		}
	}

	/// <summary>
	/// Returns the number of Bézier pieces GDI+ splits an arc of less than a full turn into, and the parameter sweep
	/// (radians, magnitude) of the last piece. The decision is made in single precision: the start angle is reduced to
	/// [0, 360) and the end angle is the reduced start plus the sweep; both are converted to radians and, for an
	/// ellipse that is not a circle, to the ellipse parameter; the parameter sweep is wrapped to the side of the
	/// angle sweep and cut into pieces of at most π/2 (single precision).
	/// </summary>
	/// <remarks>
	/// Derived from the GDI+ goldens: <c>paths/build-lines-then-arc</c> (270 + 90 on a circle: two pieces) and the
	/// <c>paths/rounded-rectangle-points-*</c> cases (-90 + 90 always two pieces; 90 + 90 two pieces on an ellipse but
	/// one on a circle; 0 + 90 and 180 + 90 one piece), with <c>paths/build-arc-*</c> and <c>paths/build-pie</c>.
	/// </remarks>
	private static int ArcPieces(float width, float height, float startAngle, float sweepAngle, out float last)
	{
		float start = startAngle % 360F;
		if (start < 0)
		{
			start += 360F;
		}

		float end = start + sweepAngle;
		float total = ArcParameterSingle(end, width, height) - ArcParameterSingle(start, width, height);
		const float FullTurn = 2 * MathF.PI;
		const float Quarter = MathF.PI / 2;
		while (sweepAngle > 0 && total < 0)
		{
			total += FullTurn;
		}

		while (sweepAngle < 0 && total > 0)
		{
			total -= FullTurn;
		}

		float remaining = Math.Abs(total);
		int pieces = 1;
		while (remaining > Quarter && pieces < 4)
		{
			remaining -= Quarter;
			pieces++;
		}

		last = remaining;
		return pieces;
	}

	/// <summary>
	/// Converts an angle (degrees) to the parameter (radians) of the ellipse point in that direction, in single
	/// precision like GDI+; a circle keeps the angle.
	/// </summary>
	private static float ArcParameterSingle(float degrees, float width, float height)
	{
		float a = degrees * (MathF.PI / 180F);
		if (width == height)
		{
			return a;
		}

		return MathF.Atan2(width / 2 * MathF.Sin(a), height / 2 * MathF.Cos(a));
	}

	/// <summary>
	/// Converts an angle (degrees, measured on the device as for GDI+ arcs) to the parameter (radians) of the point
	/// of the ellipse in that direction, on the same turn as the angle.
	/// </summary>
	private static double ArcParameter(double degrees, double rx, double ry)
	{
		double a = degrees * Math.PI / 180.0;
		double t = Math.Atan2(rx * Math.Sin(a), ry * Math.Cos(a));
		return t + (2 * Math.PI * Math.Round((a - t) / (2 * Math.PI)));
	}

	private void AppendEllipse(RectangleF rect)
	{
		// C1 is an approximation constant for a quarter circle using a cubic Bézier curve.
		// It is calculated as: C1 ≈ 4/3 * (sqrt(2) - 1)
		const float C1 = 0.552285f;

		float rx = rect.Width / 2;
		float ry = rect.Height / 2;
		float cx = rect.X + rx;
		float cy = rect.Y + ry;

		// Like GDI+, the ellipse starts at the 0-degree point and is traced clockwise (in device space).
		// origin
		this.Append(cx + rx, cy, PathPointType.Start, false);

		// bottom-right quadrant
		this.AppendBezier(cx + rx, cy + (C1 * ry), cx + (C1 * rx), cy + ry, cx, cy + ry);

		// bottom-left quadrant
		this.AppendBezier(cx - (C1 * rx), cy + ry, cx - rx, cy + (C1 * ry), cx - rx, cy);

		// top-left quadrant
		this.AppendBezier(cx - rx, cy - (C1 * ry), cx - (C1 * rx), cy - ry, cx, cy - ry);

		// top-right quadrant
		this.AppendBezier(cx + (C1 * rx), cy - ry, cx + rx, cy - (C1 * ry), cx + rx, cy);

		this.CloseFigure();
	}

	/// <summary>
	/// Appends one piece (at most 90 degrees of parameter) of an elliptical arc as a cubic Bézier.
	/// </summary>
	private void AppendArc(bool start, double cx, double cy, double rx, double ry, double alpha, double beta)
	{
		double delta = beta - alpha;

		// the standard control point distance of a Bézier approximating a circular arc of delta radians.
		double bcp = 4.0 / 3.0 * Math.Tan(delta / 4.0);

		double sinAlpha = Math.Sin(alpha);
		double cosAlpha = Math.Cos(alpha);
		double sinBeta = Math.Sin(beta);
		double cosBeta = Math.Cos(beta);

		// move to the starting point if we're not continuing a curve
		if (start)
		{
			this.Append((float)(cx + (rx * cosAlpha)), (float)(cy + (ry * sinAlpha)), PathPointType.Line, false);
		}

		this.AppendBezier(
			(float)(cx + (rx * (cosAlpha - (bcp * sinAlpha)))),
			(float)(cy + (ry * (sinAlpha + (bcp * cosAlpha)))),
			(float)(cx + (rx * (cosBeta + (bcp * sinBeta)))),
			(float)(cy + (ry * (sinBeta - (bcp * cosBeta)))),
			(float)(cx + (rx * cosBeta)),
			(float)(cy + (ry * sinBeta)));
	}

	private void AppendBezier(float x1, float y1, float x2, float y2, float x3, float y3)
	{
		this.Append(x1, y1, PathPointType.Bezier3, false);
		this.Append(x2, y2, PathPointType.Bezier3, false);
		this.Append(x3, y3, PathPointType.Bezier3, false);
	}

	private void AppendPoint(PointF point, PathPointType type, bool compress)
		=> this.Append(point.X, point.Y, type, compress);

	private void AppendCurve(
		ReadOnlySpan<PointF> points,
		ReadOnlySpan<PointF> tangents,
		int offset,
		int length,
		CurveType type)
	{
		PathPointType pathPointType = ((type == CurveType.Close) || (points.Length == 0)) ? PathPointType.Start : PathPointType.Line;
		int i;

		this.AppendPoint(points[offset], pathPointType, true);
		for (i = offset; i < offset + length; i++)
		{
			int j = i + 1;

			float x1 = points[i].X + tangents[i].X;
			float y1 = points[i].Y + tangents[i].Y;

			float x2 = points[j].X - tangents[j].X;
			float y2 = points[j].Y - tangents[j].Y;

			float x3 = points[j].X;
			float y3 = points[j].Y;

			this.AppendBezier(x1, y1, x2, y2, x3, y3);
		}

		// Complete (close) the curve using the first point
		if (type == CurveType.Close)
		{
			float x1 = points[i].X + tangents[i].X;
			float y1 = points[i].Y + tangents[i].Y;

			float x2 = points[0].X - tangents[0].X;
			float y2 = points[0].Y - tangents[0].Y;

			float x3 = points[0].X;
			float y3 = points[0].Y;

			this.AppendBezier(x1, y1, x2, y2, x3, y3);
			this.CloseFigure();
		}
	}

	internal void Append(float x, float y, PathPointType type, bool compress)
	{
		byte t = (byte)type;
		PointF pt = PointF.Empty;

		// In some case we're allowed to compress identical points.
		// The first point of a new figure is never compressed: like GDI+, it starts the figure
		// even when it is the same as the last point of the previous figure.
		if (compress && !this.startNewFigure && (this.pathPointsBuilder.Count > 0))
		{
			// points (X, Y) must be identical.
			PointF lastPoint = this.pathPointsBuilder[^1];
			if ((lastPoint.X == x) && (lastPoint.Y == y))
			{
				// Types need not be identical but must handle closed sub paths.
				PathPointType lastType = (PathPointType)this.pathTypesBuilder[^1];
				if ((lastType & PathPointType.CloseSubpath) != PathPointType.CloseSubpath)
				{
					return;
				}
			}
		}

		if (this.startNewFigure)
		{
			t = (byte)PathPointType.Start;
		}
		else if (this.pathPointsBuilder.Count > 0)
		{
			// If we closed a sub path, then start new figure and append.
			type = (PathPointType)this.pathTypesBuilder[^1];
			if ((type & PathPointType.CloseSubpath) != 0)
			{
				t = (byte)PathPointType.Start;
			}
		}

		pt.X = x;
		pt.Y = y;

		this.pathPointsBuilder.Add(pt);
		this.pathTypesBuilder.Add(t);
		this.startNewFigure = false;
	}

	/// <summary>
	/// Returns <see langword="false"/> when one of the points is NaN or infinite.
	/// </summary>
	private static bool IsFinite(PointF[] points, int startIndex, int count)
	{
		for (int i = startIndex; i < startIndex + count; i++)
		{
			if (!MathCompat.IsFinite(points[i].X) || !MathCompat.IsFinite(points[i].Y))
			{
				return false;
			}
		}

		return true;
	}

	private PathPointType GetFirstPointType()
	{
		// Check for a new figure flag or an empty path
		if (this.startNewFigure || (this.pathPointsBuilder.Count == 0))
		{
			return PathPointType.Start;
		}

		// Check if the previous point is a closure
		byte type = this.pathTypesBuilder[^1];
		if ((type & (byte)PathPointType.CloseSubpath) != 0)
		{
			return PathPointType.Start;
		}
		else
		{
			return PathPointType.Line;
		}
	}

	private static void FlattenPath(GraphicsPath path, Matrix? matrix, float flatness)
	{
		// Apply the matrix before flattening, so the flatness is measured in the transformed coordinates (GDI+).
		if (matrix != null)
		{
			path.Transform(matrix);
		}

		FlattenCurves(path, Matrix3x2.Identity, flatness);
	}

	/// <summary>
	/// Replaces the Bézier curves of <paramref name="path"/> with line segments that are at most
	/// <paramref name="flatness"/> away from the curves, measured after <paramref name="measure"/>.
	/// </summary>
	/// <remarks>
	/// The points stay in the coordinates of the path: <paramref name="measure"/> only selects the coordinates in which
	/// the flatness is measured, e.g. the world-to-device transformation, so curves are flattened to device pixels
	/// whatever the scale of the path.
	/// </remarks>
	/// <param name="path">The path to flatten.</param>
	/// <param name="measure">The transformation to the coordinates in which the flatness is measured.</param>
	/// <param name="flatness">The maximum distance between the curves and the line segments.</param>
	private static void FlattenCurves(GraphicsPath path, Matrix3x2 measure, float flatness)
	{
		// If no Bezier are present then the path doesn't need to be flattened
		if (!GeometryUtilities.PathHasCurve(path))
		{
			return;
		}

		List<PointF> points = new(path.pathPointsBuilder.Count * 4);
		List<byte> types = new(path.pathTypesBuilder.Count * 4);
		float tolerance = ClampFlatness(flatness);

		// Iterate the current path and replace each bezier with multiple lines
		for (int i = 0; i < path.pathPointsBuilder.Count; i++)
		{
			PointF point = path.pathPointsBuilder[i];
			byte type = path.pathTypesBuilder[i];

			// PathPointTypeBezier3 has the same value as PathPointTypeBezier.
			// A Bezier needs the previous point and two more points: incomplete data is kept as lines.
			if ((type & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Bezier
				&& i > 0
				&& i + 2 < path.pathPointsBuilder.Count)
			{
				FlattenBezier(
					path.pathPointsBuilder[i - 1],
					point,
					path.pathPointsBuilder[i + 1],
					path.pathPointsBuilder[i + 2],
					tolerance,
					measure,
					points);

				// Like GDI+, the close and marker flags of the last Bezier point move to the last line point.
				i += 2;
				while (types.Count < points.Count)
				{
					types.Add((byte)PathPointType.Line);
				}

				types[^1] |= (byte)(path.pathTypesBuilder[i] & (byte)(PathPointType.CloseSubpath | PathPointType.PathMarker));
			}
			else
			{
				// No change required, just copy the point (an incomplete Bezier becomes a line).
				points.Add(point);
				types.Add((type & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Bezier
					? (byte)((type & ~(byte)PathPointType.PathTypeMask) | (byte)PathPointType.Line)
					: type);
			}
		}

		// Transfer new path information
		path.pathPointsBuilder = points;
		path.pathTypesBuilder = types;
		path.isPathPointsDirty = true;
		path.isPathTypesDirty = true;
	}

	/// <summary>
	/// Returns a usable flatness: its absolute value, not smaller than <see cref="MinimumFlatness"/>.
	/// </summary>
	/// <param name="flatness">The requested flatness.</param>
	/// <returns>The maximum distance between a curve and its flattened approximation.</returns>
	private static float ClampFlatness(float flatness)
	{
		flatness = MathF.Abs(flatness);
		return float.IsNaN(flatness) || flatness < MinimumFlatness ? MinimumFlatness : flatness;
	}

	/// <summary>
	/// Flattens a cubic Bézier curve into line segments and adds their end points (not the start point of the curve)
	/// to <paramref name="points"/>, in the coordinates of the curve.
	/// </summary>
	/// <remarks>
	/// The curve is cut into pieces of equal parameter length. Their number is the larger of Wang's bound, which
	/// keeps every piece within <paramref name="tolerance"/> of the curve (measured after <paramref name="measure"/>),
	/// and one piece per 11.2·sqrt(tolerance) units of the estimated curve length (5.6 units at the default flatness):
	/// GDI+ also cuts nearly straight curves into pieces of a few units (Flatten golden counts).
	/// </remarks>
	/// <param name="p0">The start point.</param>
	/// <param name="p1">The first control point.</param>
	/// <param name="p2">The second control point.</param>
	/// <param name="p3">The end point.</param>
	/// <param name="tolerance">The maximum distance between the curve and the line segments, after <paramref name="measure"/>.</param>
	/// <param name="measure">The transformation to the coordinates in which the distance is measured.</param>
	/// <param name="points">The list that receives the points.</param>
	private static void FlattenBezier(PointF p0, PointF p1, PointF p2, PointF p3, float tolerance, Matrix3x2 measure, List<PointF> points)
	{
		Vector2 q0 = Vector2.Transform(new Vector2(p0.X, p0.Y), measure);
		Vector2 q1 = Vector2.Transform(new Vector2(p1.X, p1.Y), measure);
		Vector2 q2 = Vector2.Transform(new Vector2(p2.X, p2.Y), measure);
		Vector2 q3 = Vector2.Transform(new Vector2(p3.X, p3.Y), measure);

		// Wang's formula: n uniform pieces are within the tolerance when n >= sqrt(3 * max(|q0 - 2q1 + q2|, |q1 - 2q2 + q3|) / (4 * tolerance)).
		float dd = MathF.Max((q0 - (2 * q1) + q2).Length(), (q1 - (2 * q2) + q3).Length());
		float wang = MathF.Sqrt(3F * dd / (4F * tolerance));

		// The curve length lies between the chord and the control polygon.
		float length = ((q3 - q0).Length() + (q1 - q0).Length() + (q2 - q1).Length() + (q3 - q2).Length()) / 2F;
		float byLength = length / (11.2F * MathF.Sqrt(tolerance));
		float n = MathF.Ceiling(MathF.Max(wang, byLength));
		if (!MathCompat.IsFinite(n) || !MathCompat.IsFinite(q0.X + q0.Y + q3.X + q3.Y))
		{
			points.Add(p3);
			return;
		}

		int count = (int)MathCompat.Clamp(n, 1F, 1 << MaximumFlattenDepth);
		for (int i = 1; i < count; i++)
		{
			float t = (float)i / count;
			float u = 1F - t;
			float a = u * u * u, b = 3F * u * u * t, c = 3F * u * t * t, d = t * t * t;
			points.Add(new PointF(
				(a * p0.X) + (b * p1.X) + (c * p2.X) + (d * p3.X),
				(a * p0.Y) + (b * p1.Y) + (c * p2.Y) + (d * p3.Y)));
		}

		points.Add(p3);
	}

	/// <summary>
	/// Adjusts the path types within a subpath to ensure correct flags, processing individual figures within the subpath.
	/// </summary>
	/// <param name="start">The start index of the subpath.</param>
	/// <param name="end">The end index of the subpath.</param>
	/// <param name="hasPreviousMarker">Whether there was a previous marker in the path.</param>
	private void AdjustSubpathTypes(int start, int end, bool hasPreviousMarker)
	{
		Span<byte> typesSpan = CollectionsMarshal.AsSpan(this.pathTypesBuilder).Slice(start, end - start + 1);

		int figureStart = 0;
		for (int i = 0; i <= typesSpan.Length; i++)
		{
			// Check if we have reached the end of a figure
			if (i == typesSpan.Length || (typesSpan[i] & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Start)
			{
				if (figureStart < i)
				{
					// System.Drawing removes the last PathMarker flag on reversal.
					AdjustFigureTypes(typesSpan[figureStart..i], hasPreviousMarker);
				}

				figureStart = i;
			}
		}
	}

	/// <summary>
	/// Adjusts the path types within a figure to ensure correct flags.
	/// </summary>
	/// <param name="typesSpan">The span of path types to adjust.</param>
	/// <param name="hasPreviousMarker">Whether the path contains a previous path marker.</param>
	private static void AdjustFigureTypes(Span<byte> typesSpan, bool hasPreviousMarker)
	{
		// Store the original start and end types
		byte originalStart = typesSpan[0];
		byte originalEnd = typesSpan[^1];

		// Shift elements to the left and trim metadata markers other than DashMode
		for (int i = 0; i < typesSpan.Length - 1; i++)
		{
			byte next = typesSpan[i + 1];
			byte current = (byte)(next & (byte)PathPointType.PathTypeMask);

			if ((next & (byte)PathPointType.DashMode) != 0)
			{
				current |= (byte)PathPointType.DashMode;
			}

			typesSpan[i] = current;
		}

		// Set the new end type to the original start type
		typesSpan[^1] = originalStart;

		// Reapply metadata tags
		byte newStart = (byte)(typesSpan[0] & (byte)PathPointType.PathTypeMask);

		// Preserve PathMarker, CloseSubpath, and DashMode markers from the original end type
		if (hasPreviousMarker)
		{
			newStart |= (byte)PathPointType.PathMarker;
		}

		if ((originalEnd & (byte)PathPointType.CloseSubpath) != 0)
		{
			newStart |= (byte)PathPointType.CloseSubpath;
		}

		if ((originalEnd & (byte)PathPointType.DashMode) != 0)
		{
			newStart |= (byte)PathPointType.DashMode;
		}

		// Ensure the new start type is marked as Start
		newStart |= (byte)PathPointType.Start;

		// Strip PathMarker and CloseSubpath from the new end type and keep the base type
		byte newEnd = (byte)(typesSpan[^1] & ~(byte)(PathPointType.PathMarker | PathPointType.CloseSubpath));

		// Assign the new types to the start and end points
		typesSpan[0] = newStart;
		typesSpan[^1] = newEnd;
	}
}
