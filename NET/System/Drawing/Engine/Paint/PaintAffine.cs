// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A 2D affine transform in double precision with the GDI+ (and <see cref="Matrix3x2"/>) row-vector convention:
/// <c>x' = x * M11 + y * M21 + Dx</c>, <c>y' = x * M12 + y * M22 + Dy</c>. <c>a.Then(b)</c> applies a first.
/// </summary>
internal readonly struct PaintAffine
{
	/// <summary>The identity transform.</summary>
	public static readonly PaintAffine Identity = new(1, 0, 0, 1, 0, 0);

	/// <summary>Initializes a new instance of the <see cref="PaintAffine"/> struct.</summary>
	public PaintAffine(double m11, double m12, double m21, double m22, double dx, double dy)
	{
		this.M11 = m11;
		this.M12 = m12;
		this.M21 = m21;
		this.M22 = m22;
		this.Dx = dx;
		this.Dy = dy;
	}

	/// <summary>Gets the x scale / rotation element.</summary>
	public double M11 { get; }

	/// <summary>Gets the y shear / rotation element of the x row.</summary>
	public double M12 { get; }

	/// <summary>Gets the x shear / rotation element of the y row.</summary>
	public double M21 { get; }

	/// <summary>Gets the y scale / rotation element.</summary>
	public double M22 { get; }

	/// <summary>Gets the x translation.</summary>
	public double Dx { get; }

	/// <summary>Gets the y translation.</summary>
	public double Dy { get; }

	/// <summary>Gets the determinant of the linear part.</summary>
	public double Determinant => (this.M11 * this.M22) - (this.M12 * this.M21);

	/// <summary>Gets a value indicating whether every element is finite.</summary>
	public bool IsFinite
		=> MathCompat.IsFinite(this.M11) && MathCompat.IsFinite(this.M12) && MathCompat.IsFinite(this.M21)
		&& MathCompat.IsFinite(this.M22) && MathCompat.IsFinite(this.Dx) && MathCompat.IsFinite(this.Dy);

	/// <summary>Converts a single precision matrix.</summary>
	public static PaintAffine From(Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

	/// <summary>Gets the transform that applies this one and then <paramref name="next"/>.</summary>
	public PaintAffine Then(PaintAffine next)
		=> new(
			(this.M11 * next.M11) + (this.M12 * next.M21),
			(this.M11 * next.M12) + (this.M12 * next.M22),
			(this.M21 * next.M11) + (this.M22 * next.M21),
			(this.M21 * next.M12) + (this.M22 * next.M22),
			(this.Dx * next.M11) + (this.Dy * next.M21) + next.Dx,
			(this.Dx * next.M12) + (this.Dy * next.M22) + next.Dy);

	/// <summary>Inverts the transform; returns <c>false</c> when it is singular or not finite.</summary>
	public bool TryInvert(out PaintAffine inverse)
	{
		double det = this.Determinant;
		if (!this.IsFinite || det == 0 || !MathCompat.IsFinite(1 / det))
		{
			inverse = default;
			return false;
		}

		double r = 1 / det;
		inverse = new(
			this.M22 * r,
			-this.M12 * r,
			-this.M21 * r,
			this.M11 * r,
			((this.M21 * this.Dy) - (this.M22 * this.Dx)) * r,
			((this.M12 * this.Dx) - (this.M11 * this.Dy)) * r);
		return inverse.IsFinite;
	}

	/// <summary>Transforms the x coordinate of a point.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public double X(double x, double y) => (x * this.M11) + (y * this.M21) + this.Dx;

	/// <summary>Transforms the y coordinate of a point.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public double Y(double x, double y) => (x * this.M12) + (y * this.M22) + this.Dy;
}
