// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Engine.Paint;
using System.Numerics;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a <see cref="Brush" /> object that fills the interior of a <see cref="GraphicsPath" /> object with a gradient.
/// This class cannot be inherited.
/// </summary>
public partial class PathGradientBrush : Brush
{
	private readonly PointF[] points;
	private Color[] surroundColors = [Color.White];
	private int surroundLimit;
	private Blend blend;
	private ColorBlend? interpolationColors;
	private Matrix3x2 transform;
	private WrapMode wrapMode;
	private GraphicsPath? sourcePath;
	private ColorTable? colorTable;

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush" /> class with the specified points.
	/// </summary>
	/// <param name="points">An array of <see cref="PointF"/> structures that represents the points that make up the vertices of the path.</param>
	public PathGradientBrush(PointF[] points)
		: this(points, WrapMode.Clamp)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush" /> class with the specified points.
	/// </summary>
	/// <param name="points">An array of <see cref="Point"/> structures that represents the points that make up the vertices of the path.</param>
	public PathGradientBrush(Point[] points)
		: this(points, WrapMode.Clamp)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush" /> class with the specified wrap mode.
	/// </summary>
	/// <param name="points">An array of <see cref="PointF"/> structures that represents the points that make up the vertices of the path.</param>
	/// <param name="wrapMode">A <see cref="WrapMode"/> that specifies how fills drawn with this <see cref="PathGradientBrush"/> are tiled.</param>
	public PathGradientBrush(PointF[] points, WrapMode wrapMode)
		: base(BrushType.PathGradient, false)
	{
		Arguments.ThrowIfNull(points);

		if (points.Length < 3)
		{
			throw new ArgumentException("At least 3 points are required to create a path gradient brush.");
		}

		this.points = [.. points];
		this.WrapMode = wrapMode;
		this.Rectangle = GetBounds(this.points);
		this.blend = new(1)
		{
			Factors = [1F],
			Positions = [0F]
		};
		this.transform = Matrix3x2.Identity;
		this.surroundLimit = this.points.Length;
		this.SurroundColors = [Color.White];
		this.CenterPoint = GetCenter(this.points);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush" /> class with the specified wrap mode.
	/// </summary>
	/// <param name="points">An array of <see cref="Point"/> structures that represents the points that make up the vertices of the path.</param>
	/// <param name="wrapMode">A <see cref="WrapMode"/> that specifies how fills drawn with this <see cref="PathGradientBrush"/> are tiled.</param>
	public PathGradientBrush(Point[] points, WrapMode wrapMode)
		: this(ToPointF(points), wrapMode)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush" /> class with the specified path.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath" /> that defines the area filled by this <see cref="PathGradientBrush" />.</param>
	public PathGradientBrush(GraphicsPath path)
		: this(GetFlattenedPoints(path), WrapMode.Clamp)
	{
		// GDI+ goldens (brushes/pathgradient-ellipse): the centre is the mean of the points of the path itself (curve
		// control points and the repeated closing point included), and the surround colours are counted against them.
		PointF[] points = path.PointsView;
		Vector2 sum = Vector2.Zero;
		foreach (PointF p in points)
		{
			sum += p.ToVector2();
		}

		Vector2 center = sum / Math.Max(1, points.Length);
		this.CenterPoint = new PointF(center.X, center.Y);
		this.surroundLimit = Math.Max(1, points.Length);
		this.sourcePath = (GraphicsPath)path.Clone();
	}

	/// <summary>
	/// Gets or sets the color at the center of the path gradient.
	/// </summary>
	/// <returns>A <see cref="Color" /> that represents the color at the center of the path gradient.</returns>
	public Color CenterColor { get; set; } = Color.White;

	/// <summary>
	/// Gets or sets an array of colors that correspond to the points in the path this <see cref="PathGradientBrush" /> fills.
	/// </summary>
	/// <returns>An array of <see cref="Color" /> structures that represents the colors associated with each point in the path this <see cref="PathGradientBrush" /> fills.</returns>
	/// <remarks>As in GDI+, the getter returns a copy and the setter copies the array.</remarks>
	/// <exception cref="ArgumentException">There are more colors than points in the path.</exception>
	public Color[] SurroundColors
	{
		get => (Color[])this.surroundColors.Clone();
		set
		{
			Arguments.ThrowIfNull(value);
			if (value.Length == 0 || value.Length > this.surroundLimit)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.surroundColors = (Color[])value.Clone();
		}
	}

	/// <summary>
	/// Gets or sets the center point of the path gradient.
	/// </summary>
	/// <returns>A <see cref="PointF" /> that represents the center point of the path gradient.</returns>
	public PointF CenterPoint { get; set; }

	/// <summary>
	/// Gets a bounding rectangle for this <see cref="PathGradientBrush" />.
	/// </summary>
	/// <returns>A <see cref="RectangleF" /> that represents a rectangular region that bounds the path this <see cref="PathGradientBrush" /> fills.</returns>
	public RectangleF Rectangle { get; }

	/// <summary>
	/// Gets or sets a <see cref="Drawing2D.Blend" /> that specifies positions and factors that define a custom falloff for the gradient.
	/// </summary>
	/// <returns>A <see cref="Drawing2D.Blend" /> that represents a custom falloff for the gradient.</returns>
	/// <remarks>
	/// As in GDI+, the positions are measured along each line from the boundary (0) to the <see cref="CenterPoint" /> (1),
	/// and each factor is the proportion of <see cref="CenterColor" /> at that position.
	/// The getter returns a copy and the setter copies the blend and its arrays.
	/// </remarks>
	public Blend Blend
	{
		get => this.blend.Copy();
		set
		{
			Arguments.ThrowIfNull(value);
			this.blend = value.Copy();
			this.interpolationColors = null;
		}
	}

	/// <summary>
	/// Gets or sets a <see cref="ColorBlend" /> that defines a multicolor linear gradient.
	/// </summary>
	/// <returns>A <see cref="ColorBlend" /> that defines a multicolor linear gradient.</returns>
	/// <remarks>
	/// As in GDI+, the positions are measured along each line from the boundary (0) to the <see cref="CenterPoint" /> (1),
	/// and the colors replace <see cref="CenterColor" /> and <see cref="SurroundColors" /> while they are set.
	/// The getter returns a copy and the setter copies the blend and its arrays.
	/// </remarks>
	public ColorBlend? InterpolationColors
	{
		get => this.interpolationColors?.Copy();
		set => this.interpolationColors = value?.Copy();
	}

	/// <summary>
	/// Gets or sets a copy <see cref="Matrix" /> that defines a local geometric transform for this <see cref="PathGradientBrush" />.
	/// </summary>
	/// <returns>A copy of the <see cref="Matrix" /> that defines a geometric transform that applies only to fills drawn with this <see cref="PathGradientBrush" />.</returns>
	public Matrix Transform
	{
		get => new(this.transform);
		set
		{
			Arguments.ThrowIfNull(value);
			this.transform = value.MatrixElements;
		}
	}

	/// <summary>
	/// Gets or sets the focus point for the gradient falloff.
	/// </summary>
	/// <returns>A <see cref="PointF" /> that represents the focus point for the gradient falloff.</returns>
	/// <remarks>
	/// The x and y scales shrink the boundary about the <see cref="CenterPoint" /> to an inner path that is filled
	/// with the center color; the gradient runs from the boundary to that inner path.
	/// </remarks>
	public PointF FocusScales { get; set; }

	/// <summary>Gets the boundary points of the brush (not a copy: they must not be changed).</summary>
	internal PointF[] BoundaryPoints => this.points;

	/// <summary>Gets the path the brush was created from (not a copy), or <see langword="null"/> when it was created from points.</summary>
	internal GraphicsPath? SourcePath => this.sourcePath;

	/// <summary>
	/// Gets or sets a <see cref="Drawing2D.WrapMode" /> enumeration that indicates the wrap mode for this <see cref="PathGradientBrush" />.
	/// </summary>
	/// <returns>A <see cref="Drawing2D.WrapMode" /> that specifies how fills drawn with this <see cref="PathGradientBrush" /> are tiled.</returns>
	/// <exception cref="InvalidEnumArgumentException">The value is not a valid <see cref="Drawing2D.WrapMode" />.</exception>
	public WrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			if (value is < WrapMode.Tile or > WrapMode.Clamp)
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(WrapMode));
			}

			this.wrapMode = value;
		}
	}

	/// <summary>
	/// Creates an exact copy of this <see cref="PathGradientBrush" />.
	/// </summary>
	/// <returns>The <see cref="PathGradientBrush" /> this method creates, cast as an object.</returns>
	public override object Clone()
	{
		return new PathGradientBrush(this.points, this.WrapMode)
		{
			CenterColor = this.CenterColor,
			surroundColors = [.. this.surroundColors],
			CenterPoint = this.CenterPoint,
			blend = new(this.blend.Factors.Length)
			{
				Factors = [.. this.blend.Factors],
				Positions = [.. this.blend.Positions]
			},
			interpolationColors = this.interpolationColors is null
				? null
				: new(this.interpolationColors.Colors.Length)
				{
					Colors = [.. this.interpolationColors.Colors],
					Positions = [.. this.interpolationColors.Positions]
				},
			transform = this.transform,
			FocusScales = this.FocusScales,
			sourcePath = this.sourcePath,
		};
	}

	/// <summary>
	/// Creates a gradient falloff based on a bell-shaped curve.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the starting color and ending color are blended equally).</param>
	public void SetSigmaBellShape(float focus)
		=> this.SetSigmaBellShape(focus, 1F);

	/// <summary>
	/// Creates a gradient falloff based on a bell-shaped curve.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	/// <param name="scale">A value from 0 through 1 that specifies how fast the colors falloff from the <paramref name="focus" />.</param>
	public void SetSigmaBellShape(float focus, float scale)
		=> this.Blend = GeometryUtilities.CreateSigmaBellShape(focus, scale);

	/// <summary>
	/// Creates a linear gradient with a center color and a linear falloff to a single color on both ends.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	public void SetBlendTriangularShape(float focus)
		=> this.SetBlendTriangularShape(focus, 1F);

	/// <summary>
	/// Creates a linear gradient with a center color and a linear falloff to a single color on both ends.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	/// <param name="scale">A value from 0 through1 that specifies how fast the colors falloff from the starting color to <paramref name="focus" /> (ending color)</param>
	public void SetBlendTriangularShape(float focus, float scale)
		=> this.Blend = GeometryUtilities.CreateTriangularShape(focus, scale);

	/// <summary>
	/// Resets the <see cref="Transform" /> property to identity.
	/// </summary>
	public void ResetTransform()
		=> this.transform = Matrix3x2.Identity;

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> that represents the local geometric transform of this <see cref="PathGradientBrush" /> by the specified <see cref="Matrix" /> by prepending the specified <see cref="Matrix" />.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> by which to multiply the geometric transform.</param>
	public void MultiplyTransform(Matrix matrix)
		=> this.UpdateTransform(m => m.Multiply(matrix));

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> that represents the local geometric transform of this <see cref="PathGradientBrush" /> by the specified <see cref="Matrix" /> in the specified order.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> by which to multiply the geometric transform.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies in which order to multiply the two matrices.</param>
	public void MultiplyTransform(Matrix matrix, MatrixOrder order)
		=> this.UpdateTransform(m => m.Multiply(matrix, order));

	/// <summary>
	/// Translates the local geometric transform of this <see cref="PathGradientBrush" /> by the specified dimensions. This method prepends the translation to the transform.
	/// </summary>
	/// <param name="dx">The dimension by which to translate the transformation in the x direction.</param>
	/// <param name="dy">The dimension by which to translate the transformation in the y direction.</param>
	public void TranslateTransform(float dx, float dy)
		=> this.UpdateTransform(m => m.Translate(dx, dy));

	/// <summary>
	/// Translates the local geometric transform by the specified dimensions in the specified order.
	/// </summary>
	/// <param name="dx">The value of the translation in x.</param>
	/// <param name="dy">The value of the translation in y.</param>
	/// <param name="order">The order (prepend or append) in which to apply the translation.</param>
	public void TranslateTransform(float dx, float dy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Translate(dx, dy, order));

	/// <summary>
	/// Scales the local geometric transform by the specified amounts. This method prepends the scaling matrix to the transform.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transform in the x-axis direction.</param>
	/// <param name="sy">The amount by which to scale the transform in the y-axis direction.</param>
	public void ScaleTransform(float sx, float sy)
		=> this.UpdateTransform(m => m.Scale(sx, sy));

	/// <summary>
	/// Scales the local geometric transform by the specified amounts in the specified order.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transform in the x-axis direction.</param>
	/// <param name="sy">The amount by which to scale the transform in the y-axis direction.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies whether to append or prepend the scaling matrix.</param>
	public void ScaleTransform(float sx, float sy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Scale(sx, sy, order));

	/// <summary>
	/// Rotates the local geometric transform by the specified amount. This method prepends the rotation to the transform.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	public void RotateTransform(float angle)
		=> this.UpdateTransform(m => m.Rotate(angle));

	/// <summary>
	/// Rotates the local geometric transform by the specified amount in the specified order.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies whether to append or prepend the rotation matrix.</param>
	public void RotateTransform(float angle, MatrixOrder order)
		=> this.UpdateTransform(m => m.Rotate(angle, order));

	/// <inheritdoc/>
	internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
	{
		solidArgb = 0;
		PathGradientDescription description = new(this.points)
		{
			CenterColor = (uint)this.CenterColor.ToArgb(),
			WrapMode = (PaintWrapMode)this.wrapMode,
		};

		if (MathCompat.IsFinite(this.CenterPoint.X) && MathCompat.IsFinite(this.CenterPoint.Y))
		{
			description.CenterPoint = this.CenterPoint;
		}

		Color[] surround = this.surroundColors;
		if (surround is { Length: > 0 })
		{
			uint[] argb = new uint[Math.Min(surround.Length, this.points.Length)];
			for (int i = 0; i < argb.Length; i++)
			{
				argb[i] = (uint)surround[i].ToArgb();
			}

			description.SurroundColors = argb;
		}

		if (MathCompat.IsFinite(this.FocusScales.X) && MathCompat.IsFinite(this.FocusScales.Y))
		{
			description.FocusScales = this.FocusScales;
		}

		GradientColorBlend? colorBlend = ToGradientColorBlend(this.interpolationColors);
		if (colorBlend != null)
		{
			description.InterpolationColors = colorBlend;
		}
		else
		{
			description.Blend = ToGradientBlend(this.blend);
		}

		if (!Matrix3x2.Invert(this.transform, out _))
		{
			return new SolidPaint(0);
		}

		description.Transform = this.transform;
		ColorTable? known = this.colorTable;
		bool same = known is not null && known.Center == description.CenterColor && ReferenceEquals(known.Surround, surround)
			&& ReferenceEquals(known.Blend, this.blend) && ReferenceEquals(known.Interpolation, this.interpolationColors);
		description.ColorTable = same ? known!.Colors : null;
		PathGradientPaint paint = description.CreatePaint(worldToDevice, pixelOffset);
		if (!same && description.ColorTable is { } colors)
		{
			this.colorTable = new ColorTable(description.CenterColor, surround, this.blend, this.interpolationColors, colors);
		}

		return paint;
	}

	private static PointF[] ToPointF(Point[] points)
	{
		Arguments.ThrowIfNull(points);
		return [.. points.Select(p => new PointF(p.X, p.Y))];
	}

	private static PointF[] GetFlattenedPoints(GraphicsPath path)
	{
		Arguments.ThrowIfNull(path);

		// Curves are filled as the polygon of their flattened outline, not of their control points.
		using GraphicsPath flat = (GraphicsPath)path.Clone();
		flat.Flatten();
		return flat.PointsView;
	}

	private static PointF GetCenter(PointF[] points)
	{
		// The average of the points; closing points that repeat the first one are counted once.
		int count = points.Length;
		while (count > 3 && points[count - 1] == points[0])
		{
			count--;
		}

		Vector2 sum = Vector2.Zero;
		for (int i = 0; i < count; i++)
		{
			sum += points[i].ToVector2();
		}

		Vector2 center = sum / count;
		return new PointF(center.X, center.Y);
	}

	private static RectangleF GetBounds(PointF[] points)
	{
		RectangleF bounds = RectangleF.Empty;
		if (points.Length < 1)
		{
			return bounds;
		}

		float l = float.MaxValue;
		float t = float.MaxValue;
		float r = float.MinValue;
		float b = float.MinValue;

		foreach (PointF point in points)
		{
			l = MathF.Min(l, point.X);
			t = MathF.Min(t, point.Y);
			r = MathF.Max(r, point.X);
			b = MathF.Max(b, point.Y);
		}

		return RectangleF.FromLTRB(l, t, r, b);
	}

	private void UpdateTransform(Action<Matrix> update)
	{
		using Matrix matrix = new(this.transform);
		update(matrix);
		this.transform = matrix.MatrixElements;
	}

	/// <summary>The table of the last paint and what it was made of: the setters replace these objects.</summary>
	private sealed class ColorTable(uint center, Color[]? surround, Blend blend, ColorBlend? interpolation, uint[] colors)
	{
		public uint Center => center;

		public Color[]? Surround => surround;

		public Blend Blend => blend;

		public ColorBlend? Interpolation => interpolation;

		public uint[] Colors => colors;
	}
}
