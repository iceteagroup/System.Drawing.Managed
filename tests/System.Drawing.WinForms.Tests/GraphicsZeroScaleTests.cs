// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The states and containers saved while the world transformation is not invertible (an animation that grows from
/// zero). GDI+ throws at the ScaleTransform call; System.Drawing.Managed accepts it, so restoring must work too.
/// </summary>
public class GraphicsZeroScaleTests
{
	[Theory]
	[InlineData(0f, 0f)]
	[InlineData(0f, 1f)]
	[InlineData(1f, 0f)]
	[InlineData(1e-23f, 1e-23f)]
	public void Restore_AfterZeroScale_RestoresTheWholeState(float sx, float sy)
	{
		using Bitmap bitmap = new(40, 40);
		using Graphics graphics = Graphics.FromImage(bitmap);
		GraphicsState outer = graphics.Save();
		graphics.SetClip(new Rectangle(5, 5, 20, 20));
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.TranslateTransform(5, 5);
		graphics.ScaleTransform(sx, sy);
		Matrix3x2 saved = graphics.TransformElements;

		GraphicsState inner = graphics.Save();
		graphics.ResetTransform();
		graphics.TranslateTransform(3, 3);
		graphics.ResetClip();
		graphics.SmoothingMode = SmoothingMode.None;
		graphics.Restore(inner);

		Assert.Equal(saved, graphics.TransformElements);
		Assert.Equal(SmoothingMode.AntiAlias, graphics.SmoothingMode);
		graphics.ResetTransform();
		Assert.Equal(new RectangleF(5, 5, 20, 20), graphics.ClipBounds);

		graphics.Restore(outer);
		Assert.Equal(Matrix3x2.Identity, graphics.TransformElements);
		graphics.FillRectangle(Brushes.Red, 0, 0, 40, 40);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(35, 35).ToArgb());
	}

	[Fact]
	public void EndContainer_AfterZeroScale_RestoresTheWholeState()
	{
		using Bitmap bitmap = new(40, 40);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.TranslateTransform(5, 5);
		graphics.ScaleTransform(0, 0);
		Matrix3x2 saved = graphics.TransformElements;

		GraphicsContainer container = graphics.BeginContainer();
		graphics.TranslateTransform(3, 3);
		graphics.SmoothingMode = SmoothingMode.None;
		graphics.EndContainer(container);

		Assert.Equal(saved, graphics.TransformElements);
		Assert.Equal(SmoothingMode.AntiAlias, graphics.SmoothingMode);
	}

	[Fact]
	public void Transform_StillRejectsAMatrixThatIsNotInvertible()
	{
		using Bitmap bitmap = new(4, 4);
		using Graphics graphics = Graphics.FromImage(bitmap);
		using Matrix zero = new(0, 0, 0, 0, 0, 0);

		Assert.Throws<ArgumentException>(() => graphics.Transform = zero);
	}
}
