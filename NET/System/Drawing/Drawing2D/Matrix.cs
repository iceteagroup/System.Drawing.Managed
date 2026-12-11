// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a 3-by-3 affine matrix that represents a geometric transform. This class cannot be inherited.
/// </summary>
public sealed partial class Matrix : MarshalByRefObject, IDisposable
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Matrix"/> class as the identity matrix.
	/// </summary>
	public Matrix() => this.MatrixElements = Matrix3x2.Identity;

	/// <summary>
	/// Initializes a new instance of the <see cref="Matrix"/> class utilizing the specified matrix.
	/// </summary>
	/// <param name="matrix">Matrix data to construct from.</param>
	public Matrix(Matrix3x2 matrix) => this.MatrixElements = matrix;

	/// <summary>
	/// Initializes a new instance of the <see cref="Matrix"/> class to the geometric transform defined by the
	/// specified rectangle and array of points.
	/// </summary>
	/// <param name="rect">A <see cref="Rectangle"/> structure that represents the rectangle to be transformed.</param>
	/// <param name="plgpts">
	/// An array of three <see cref="Point"/> structures that represents the points of a parallelogram to which the
	/// upper-left, upper-right, and lower-left corners of the rectangle is to be transformed.
	/// The lower-right corner of the parallelogram is implied by the first three corners.
	/// </param>
	/// <remarks>
	/// This method initializes the new Matrix such that it represents the geometric transform that maps the rectangle
	/// specified by the <paramref name="rect"/> parameter to the parallelogram defined by the three points in the
	/// <paramref name="plgpts"/> parameter.
	/// The upper-left corner of the rectangle is mapped to the first point in the <paramref name="plgpts"/> array,
	/// the upper-right corner is mapped to the second point, and the lower-left corner is mapped to the third point.
	/// The lower-right point of the parallelogram is implied by the first three.
	/// </remarks>
	public Matrix(Rectangle rect, Point[] plgpts)
	{
		Arguments.ThrowIfNull(plgpts);

		if (plgpts.Length != 3)
		{
			throw new ArgumentException("Points length must be 3.");
		}

		if (rect.Width == 0 || rect.Height == 0)
		{
			// GdipCreateMatrix3 fails with OutOfMemory (System.Drawing.Common: OutOfMemoryException up to .NET 9,
			// ExternalException from .NET 10) when the rectangle has no area to map.
			throw GdiPlusStatus.OutOfMemory(null);
		}

		Point p0 = plgpts[0];
		Point p1 = plgpts[1];
		Point p2 = plgpts[2];

		float m11 = (p1.X - p0.X) / (float)rect.Width;
		float m12 = (p1.Y - p0.Y) / (float)rect.Width;
		float m21 = (p2.X - p0.X) / (float)rect.Height;
		float m22 = (p2.Y - p0.Y) / (float)rect.Height;

		this.MatrixElements = Matrix3x2.CreateTranslation(-rect.X, -rect.Y);
		this.MatrixElements = Matrix3x2.Multiply(this.MatrixElements, new Matrix3x2(m11, m12, m21, m22, p0.X, p0.Y));
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Matrix"/> class to the geometric transform defined by the
	/// specified rectangle and array of points.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF"/> structure that represents the rectangle to be transformed.</param>
	/// <param name="plgpts">
	/// An array of three <see cref="PointF"/> structures that represents the points of a parallelogram to which the
	/// upper-left, upper-right, and lower-left corners of the rectangle is to be transformed.
	/// The lower-right corner of the parallelogram is implied by the first three corners.
	/// </param>
	/// <remarks>
	/// This method initializes the new Matrix such that it represents the geometric transform that maps the rectangle
	/// specified by the <paramref name="rect"/> parameter to the parallelogram defined by the three points in the
	/// <paramref name="plgpts"/> parameter.
	/// The upper-left corner of the rectangle is mapped to the first point in the <paramref name="plgpts"/> array,
	/// the upper-right corner is mapped to the second point, and the lower-left corner is mapped to the third point.
	/// The lower-right point of the parallelogram is implied by the first three.
	/// </remarks>
	public Matrix(RectangleF rect, PointF[] plgpts)
	{
		Arguments.ThrowIfNull(plgpts);

		if (plgpts.Length != 3)
		{
			throw new ArgumentException("Points length must be 3.");
		}

		if (rect.Width == 0 || rect.Height == 0)
		{
			// GdipCreateMatrix3 fails with OutOfMemory (System.Drawing.Common: OutOfMemoryException up to .NET 9,
			// ExternalException from .NET 10) when the rectangle has no area to map.
			throw GdiPlusStatus.OutOfMemory(null);
		}

		PointF p0 = plgpts[0];
		PointF p1 = plgpts[1];
		PointF p2 = plgpts[2];

		float m11 = (p1.X - p0.X) / rect.Width;
		float m12 = (p1.Y - p0.Y) / rect.Width;
		float m21 = (p2.X - p0.X) / rect.Height;
		float m22 = (p2.Y - p0.Y) / rect.Height;

		this.MatrixElements = Matrix3x2.CreateTranslation(-rect.X, -rect.Y);
		this.MatrixElements = Matrix3x2.Multiply(this.MatrixElements, new Matrix3x2(m11, m12, m21, m22, p0.X, p0.Y));
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Matrix"/> class with the specified elements.
	/// </summary>
	/// <param name="m11">The value in the first row and first column of the new <see cref="Matrix"/>.</param>
	/// <param name="m12">The value in the first row and second column of the new <see cref="Matrix"/>.</param>
	/// <param name="m21">The value in the second row and first column of the new <see cref="Matrix"/>.</param>
	/// <param name="m22">The value in the second row and second column of the new <see cref="Matrix"/>.</param>
	/// <param name="dx">The value in the third row and first column of the new <see cref="Matrix"/>.</param>
	/// <param name="dy">The value in the third row and second column of the new <see cref="Matrix"/>.</param>
	public Matrix(float m11, float m12, float m21, float m22, float dx, float dy)
		=> this.MatrixElements = new(m11, m12, m21, m22, dx, dy);

	/// <summary>
	/// Gets an array of floating-point values that represents the elements of this <see cref="Matrix"/>.
	/// </summary>
	public float[] Elements =>
	[
		this.MatrixElements.M11,
		this.MatrixElements.M12,
		this.MatrixElements.M21,
		this.MatrixElements.M22,
		this.MatrixElements.M31,
		this.MatrixElements.M32
	];

	/// <summary>
	/// Gets a value indicating whether this <see cref="Matrix"/> is the identity matrix.
	/// </summary>
	public bool IsIdentity => this.MatrixElements.IsIdentity;

	/// <summary>
	/// Gets a value indicating whether this <see cref="Matrix"/> is invertible.
	/// </summary>
	public bool IsInvertible
	{
		get
		{
			// System.Drawing has an issue where the matrix elements property
			// is invertible even if it contains NaN, PositiveInfinity, or NegativeInfinity.
			if (IsNaN(this.MatrixElements) || IsPositiveInfinity(this.MatrixElements) || IsNegativeInfinity(this.MatrixElements))
			{
				return false;
			}

			float det = (this.MatrixElements.M11 * this.MatrixElements.M22) - (this.MatrixElements.M21 * this.MatrixElements.M12);
			return MathF.Abs(det) >= float.Epsilon;
		}
	}

	/// <summary>
	/// Gets or sets the elements for the matrix.
	/// </summary>
	public Matrix3x2 MatrixElements { get; set; }

	/// <summary>
	/// Gets the x translation value (the dx value, or the element in the third row and first column) of this <see cref="Matrix"/>.
	/// </summary>
	public float OffsetX => this.MatrixElements.M31;

	/// <summary>
	/// Gets the y translation value (the dy value, or the element in the third row and second column) of this <see cref="Matrix"/>.
	/// </summary>
	public float OffsetY => this.MatrixElements.M32;

	/// <summary>
	/// Creates an exact copy of this <see cref="Matrix"/>.
	/// </summary>
	/// <returns>The <see cref="Matrix"/> that this method creates.</returns>
	public Matrix Clone() => new(this.MatrixElements);

	/// <summary>
	/// Releases this <see cref="Matrix"/>: its elements are reset to the identity.
	/// </summary>
	/// <remarks>
	/// A matrix holds no unmanaged resource, so it has no finalizer. Unlike GDI+, a disposed matrix stays usable
	/// (code such as <see cref="Graphics.Transform"/> relies on it: the caller may dispose a matrix right after it
	/// assigned it).
	/// </remarks>
	public void Dispose() => this.MatrixElements = Matrix3x2.Identity;

	/// <inheritdoc/>
	public override bool Equals([AllowNull] object obj)
	{
		if (obj is Matrix matrix)
		{
			return this.MatrixElements == matrix.MatrixElements;
		}

		return false;
	}

	/// <inheritdoc/>
	public override int GetHashCode() => this.MatrixElements.GetHashCode();

	/// <summary>
	/// Inverts this Matrix, if it is invertible.
	/// </summary>
	public void Invert()
	{
		// GDI+ fails with InvalidParameter (ArgumentException) for a singular matrix.
		if (!Matrix3x2.Invert(this.MatrixElements, out Matrix3x2 inverted))
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		this.MatrixElements = inverted;
	}

	/// <summary>
	/// Multiplies this <see cref="Matrix"/> by the matrix specified in the matrix parameter, by prepending the specified <see cref="Matrix"/>.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix"/> by which this <see cref="Matrix"/> is to be multiplied.</param>
	public void Multiply(Matrix matrix) => this.Multiply(matrix, MatrixOrder.Prepend);

	/// <summary>
	/// Multiplies this <see cref="Matrix"/> by the matrix specified in the matrix parameter, and in the order specified in the order parameter.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix"/> by which this <see cref="Matrix"/> is to be multiplied.</param>
	/// <param name="order">The <see cref="MatrixOrder"/> that represents the order of the multiplication.</param>
	public void Multiply(Matrix matrix, MatrixOrder order)
	{
		Arguments.ThrowIfNull(matrix);

		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = Matrix3x2.Multiply(matrix.MatrixElements, this.MatrixElements);
		}
		else
		{
			this.MatrixElements = Matrix3x2.Multiply(this.MatrixElements, matrix.MatrixElements);
		}
	}

	/// <summary>
	/// Resets this <see cref="Matrix"/> to have the elements of the identity matrix.
	/// </summary>
	public void Reset() => this.MatrixElements = Matrix3x2.Identity;

	/// <summary>
	/// Prepend to this <see cref="Matrix"/> a clockwise rotation, around the origin and by the specified angle.
	/// </summary>
	/// <param name="angle">The angle of the rotation, in degrees.</param>
	public void Rotate(float angle) => this.Rotate(angle, MatrixOrder.Prepend);

	/// <summary>
	/// Applies a clockwise rotation of an amount specified in the angle parameter,
	/// around the origin (zero x and y coordinates) for this <see cref="Matrix"/>.
	/// </summary>
	/// <param name="angle">The angle of the rotation, in degrees.</param>
	/// <param name="order">
	/// A <see cref="MatrixOrder"/> that specifies the order (append or prepend) in which the rotation is applied to this <see cref="Matrix"/>.
	/// </param>
	public void Rotate(float angle, MatrixOrder order)
	{
		float radians = DegreeToRadian(angle);
		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = Matrix3x2.CreateRotation(radians) * this.MatrixElements;
		}
		else
		{
			this.MatrixElements *= Matrix3x2.CreateRotation(radians);
		}
	}

	/// <summary>
	/// Applies a clockwise rotation to this <see cref="Matrix"/> around the point specified in the point parameter,
	/// and by prepending the rotation.
	/// </summary>
	/// <param name="angle">The angle (extent) of the rotation, in degrees.</param>
	/// <param name="point">A <see cref="PointF"/> that represents the center of the rotation.</param>
	public void RotateAt(float angle, PointF point) => this.RotateAt(angle, point, MatrixOrder.Prepend);

	/// <summary>
	/// Applies a clockwise rotation about the specified point to this <see cref="Matrix"/> in the specified order.
	/// </summary>
	/// <param name="angle">The angle of the rotation, in degrees.</param>
	/// <param name="point">A <see cref="PointF"/> that represents the center of the rotation.</param>
	/// <param name="order">A <see cref="MatrixOrder"/> that specifies the order (append or prepend) in which the rotation is applied.</param>
	public void RotateAt(float angle, PointF point, MatrixOrder order)
	{
		float radians = DegreeToRadian(angle);
		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = Matrix3x2.CreateRotation(radians, new Vector2(point.X, point.Y)) * this.MatrixElements;
		}
		else
		{
			this.MatrixElements *= Matrix3x2.CreateRotation(radians, new Vector2(point.X, point.Y));
		}
	}

	/// <summary>
	/// Applies the specified scale vector to this <see cref="Matrix"/> by prepending the scale vector.
	/// </summary>
	/// <param name="scaleX">The value by which to scale this <see cref="Matrix"/> in the x-axis direction.</param>
	/// <param name="scaleY">The value by which to scale this <see cref="Matrix"/> in the y-axis direction.</param>
	public void Scale(float scaleX, float scaleY) => this.Scale(scaleX, scaleY, MatrixOrder.Prepend);

	/// <summary>
	/// Applies the specified scale vector (scaleX and scaleY) to this <see cref="Matrix"/> using the specified order.
	/// </summary>
	/// <param name="scaleX">The value by which to scale this <see cref="Matrix"/> in the x-axis direction.</param>
	/// <param name="scaleY">The value by which to scale this <see cref="Matrix"/> in the y-axis direction.</param>
	/// <param name="order">
	/// A <see cref="MatrixOrder"/> that specifies the order (append or prepend) in which the scale vector
	/// is applied to this <see cref="Matrix"/>.
	/// </param>
	public void Scale(float scaleX, float scaleY, MatrixOrder order)
	{
		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = Matrix3x2.CreateScale(scaleX, scaleY) * this.MatrixElements;
		}
		else
		{
			this.MatrixElements *= Matrix3x2.CreateScale(scaleX, scaleY);
		}
	}

	/// <summary>
	/// Applies the specified shear vector to this <see cref="Matrix"/> by prepending the shear vector.
	/// </summary>
	/// <param name="shearX">The horizontal shear factor.</param>
	/// <param name="shearY">The vertical shear factor.</param>
	public void Shear(float shearX, float shearY) => this.Shear(shearX, shearY, MatrixOrder.Prepend);

	/// <summary>
	/// Applies the specified shear vector to this <see cref="Matrix"/> in the specified order.
	/// </summary>
	/// <param name="shearX">The horizontal shear factor.</param>
	/// <param name="shearY">The vertical shear factor.</param>
	/// <param name="order">A <see cref="MatrixOrder"/> that specifies the order (append or prepend) in which the shear is applied.</param>
	public void Shear(float shearX, float shearY, MatrixOrder order)
	{
		// GDI+: the shear factors are the off-diagonal elements (x' = x + shearX * y, y' = y + shearY * x), not angles.
		Matrix3x2 shear = new(1F, shearY, shearX, 1F, 0F, 0F);
		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = shear * this.MatrixElements;
		}
		else
		{
			this.MatrixElements *= shear;
		}
	}

	/// <summary>
	/// Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="Point"/> structures that represents the points to transform.</param>
	public void TransformPoints(Point[] pts)
	{
		Arguments.ThrowIfNull(pts);
		for (int i = 0; i < pts.Length; i++)
		{
			ref Point pt = ref pts[i];
			Vector2 v = new(pt.X, pt.Y);
			v = Vector2.Transform(v, this.MatrixElements);
			pt = RoundPoint(v);
		}
	}

	/// <summary>
	/// Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="PointF"/> structures that represents the points to transform.</param>
	public void TransformPoints(PointF[] pts)
	{
		Arguments.ThrowIfNull(pts);
		this.TransformPoints(pts.AsSpan());
	}

	/// <summary>
	/// Applies the geometric transform represented by this <see cref="Matrix"/> to a specified span of points.
	/// </summary>
	/// <param name="pts">A span of <see cref="PointF"/> structures that represents the points to transform.</param>
	internal void TransformPoints(Span<PointF> pts)
	{
		for (int i = 0; i < pts.Length; i++)
		{
			ref PointF pt = ref pts[i];
			Vector2 v = Vector2.Transform(new Vector2(pt.X, pt.Y), this.MatrixElements);
			pt = new(v.X, v.Y);
		}
	}

	/// <summary>
	/// Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="PointF"/> structures that represents the points to transform.</param>
	internal void TransformPoints(List<PointF> pts)
	{
		Arguments.ThrowIfNull(pts);
		Span<PointF> ptsSpan = CollectionsMarshal.AsSpan(pts);

		for (int i = 0; i < ptsSpan.Length; i++)
		{
			ref PointF pt = ref ptsSpan[i];
			Vector2 v = Vector2.Transform(new Vector2(pt.X, pt.Y), this.MatrixElements);
			pt = new(v.X, v.Y);
		}
	}

	/// <summary>
	/// Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="Vector2"/> structures that represents the points to transform.</param>
	internal void TransformVectors(List<Vector2> pts)
	{
		Arguments.ThrowIfNull(pts);
		Span<Vector2> ptsSpan = CollectionsMarshal.AsSpan(pts);

		for (int i = 0; i < ptsSpan.Length; i++)
		{
			ref Vector2 pt = ref ptsSpan[i];
			pt = Vector2.Transform(pt, this.MatrixElements);
		}
	}

	/// <summary>
	/// Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="Point"/> structures that represents the points to transform.</param>
	public void TransformVectors(Point[] pts)
	{
		Arguments.ThrowIfNull(pts);
		for (int i = 0; i < pts.Length; i++)
		{
			ref Point pt = ref pts[i];
			Vector2 v = new(pt.X, pt.Y);
			v = Vector2.TransformNormal(v, this.MatrixElements);
			pt = RoundPoint(v);
		}
	}

	/// <summary>
	/// Multiplies each vector in an array by the matrix. The translation elements of this matrix (third row) are ignored.
	/// </summary>
	/// <param name="pts">An array of <see cref="PointF"/> structures that represents the points to transform.</param>
	public void TransformVectors(PointF[] pts)
	{
		Arguments.ThrowIfNull(pts);
		for (int i = 0; i < pts.Length; i++)
		{
			ref PointF pt = ref pts[i];
			Vector2 v = Vector2.TransformNormal(new Vector2(pt.X, pt.Y), this.MatrixElements);
			pt = new(v.X, v.Y);
		}
	}

	/// <summary>
	/// Applies the specified translation vector (offsetX and offsetY) to this <see cref="Matrix"/> by prepending the translation vector.
	/// </summary>
	/// <param name="offsetX">The x value by which to translate this <see cref="Matrix"/>.</param>
	/// <param name="offsetY">The y value by which to translate this <see cref="Matrix"/>.</param>
	public void Translate(float offsetX, float offsetY)
		=> this.Translate(offsetX, offsetY, MatrixOrder.Prepend);

	/// <summary>
	/// Applies the specified translation vector to this <see cref="Matrix"/> in the specified order.
	/// </summary>
	/// <param name="offsetX">The x value by which to translate this <see cref="Matrix"/>.</param>
	/// <param name="offsetY">The y value by which to translate this <see cref="Matrix"/>.</param>
	/// <param name="order">
	/// A <see cref="MatrixOrder"/> that specifies the order (append or prepend) in which the translation is applied to this <see cref="Matrix"/>.
	/// </param>
	public void Translate(float offsetX, float offsetY, MatrixOrder order)
	{
		if (order == MatrixOrder.Prepend)
		{
			this.MatrixElements = Matrix3x2.CreateTranslation(offsetX, offsetY) * this.MatrixElements;
		}
		else
		{
			this.MatrixElements *= Matrix3x2.CreateTranslation(offsetX, offsetY);
		}
	}

	/// <summary>
	/// Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified array of points.
	/// </summary>
	/// <param name="pts">An array of <see cref="Point"/> structures that represents the points to transform.</param>
	public void VectorTransformPoints(Point[] pts)
		=> this.TransformVectors(pts);

	/// <summary>
	/// Modifies the <see cref="Graphics"/> transformation matrix's properties to adjust how world coordinates
	/// are transformed to device coordinates, ensuring that scaling, rotation, and translation behave in an
	/// intuitive and mathematically consistent manner.
	/// </summary>
	/// <param name="graphics">The <see cref="Graphics"/> containing original transformation matrix.</param>
	/// <returns>A new matrix with inverted properties.</returns>
	internal static Matrix ToDeviceTransform(Graphics graphics)
	{
		if (!graphics.TransformElementsCore.IsIdentity &&
			Matrix3x2.Invert(graphics.TransformElementsCore, out Matrix3x2 invertedMatrix))
		{
			return new(invertedMatrix);
		}

		return new Matrix();
	}

	/// <summary>
	/// Rounds a transformed point to integers as GDI+ does for the integer overloads: halves round up, toward
	/// positive infinity (floor(x + 0.5): 4.5 becomes 5, -2.5 becomes -2), not to even as
	/// <see cref="Point.Round(PointF)"/> does (corpus misc/span-overloads-transform-in-place).
	/// </summary>
	/// <param name="v">The transformed point.</param>
	/// <returns>The rounded point.</returns>
	internal static Point RoundPoint(Vector2 v)
		=> new((int)MathF.Floor(v.X + 0.5F), (int)MathF.Floor(v.Y + 0.5F));

	private static bool IsNaN(Matrix3x2 matrix)
	{
		return float.IsNaN(matrix.M11) || float.IsNaN(matrix.M12)
			|| float.IsNaN(matrix.M21) || float.IsNaN(matrix.M22)
			|| float.IsNaN(matrix.M31) || float.IsNaN(matrix.M32);
	}

	private static bool IsPositiveInfinity(Matrix3x2 matrix)
	{
		return float.IsPositiveInfinity(matrix.M11) || float.IsPositiveInfinity(matrix.M12)
			|| float.IsPositiveInfinity(matrix.M21) || float.IsPositiveInfinity(matrix.M22)
			|| float.IsPositiveInfinity(matrix.M31) || float.IsPositiveInfinity(matrix.M32);
	}

	private static bool IsNegativeInfinity(Matrix3x2 matrix)
	{
		return float.IsNegativeInfinity(matrix.M11) || float.IsNegativeInfinity(matrix.M12)
			|| float.IsNegativeInfinity(matrix.M21) || float.IsNegativeInfinity(matrix.M22)
			|| float.IsNegativeInfinity(matrix.M31) || float.IsNegativeInfinity(matrix.M32);
	}

	/// <summary>Converts degrees to radians.</summary>
	private static float DegreeToRadian(float degrees) => degrees * (MathF.PI / 180F);
}
