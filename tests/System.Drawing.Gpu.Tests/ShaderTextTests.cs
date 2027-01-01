// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>The programs in both forms: with what an instance has in common from its vertices, and read by every pixel.</summary>
public class ShaderTextTests : GpuTest
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void EveryKindOfProgram(bool inFragments)
	{
		GpuDevice.ReadsInFragmentsForTests = inFragments;
		GpuEngine.Instance.ResetForTests();
		try
		{
			using Bitmap photo = Picture(300, 260), large = Picture(700, 600);
			for (int kind = 0; kind < 12; kind++)
			{
				AssertSame(12, others: 1500, draw: () =>
				{
					Bitmap bitmap = new(360, 320, PixelFormat.Format32bppPArgb);
					using Graphics g = Graphics.FromImage(bitmap);
					g.SmoothingMode = SmoothingMode.AntiAlias;
					g.FillRectangle(Brushes.DarkSlateBlue, 0, 0, 250, 320);
					Draw(g, kind, photo, large);
					return bitmap;
				});
			}
		}
		finally
		{
			GpuDevice.ReadsInFragmentsForTests = null;
			GpuEngine.Instance.ResetForTests();
		}
	}

	/// <summary>Shapes that are added to the pixels are drawn by program: none of them is lost, whatever its number.</summary>
	[Fact]
	public void AddedShapesOfEveryProgram() => AssertSame(12, others: 1500, draw: () =>
	{
		Bitmap bitmap = new(360, 320, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.Black);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.AdditiveBlending = true;
		using SolidBrush even = new(Color.FromArgb(60, 200, 40, 90));
		for (int i = 0; i < 4; i++)
		{
			Rectangle place = new(10 + (80 * i), 10 + (20 * i), 90, 200);
			using GraphicsPath round = new();
			round.AddEllipse(place);
			using PathGradientBrush glow = new(round) { CenterPoint = new PointF(place.X + 45, place.Y + 100), CenterColor = Color.FromArgb(140, Color.Gold), SurroundColors = [Color.FromArgb(0, Color.Gold)] };
			using LinearGradientBrush line = new(place, Color.FromArgb(90, Color.Navy), Color.FromArgb(90, Color.Green), 30F);
			g.FillEllipse(glow, place);
			g.FillEllipse(line, place);
			g.FillEllipse(even, place);
			g.FillRectangle(glow, place);
			g.FillRectangle(line, place);
			g.FillRectangle(even, place);
		}

		return bitmap;
	});

	[Fact]
	public void WhatIsInterpolatedStaysSo()
	{
		string text = GpuShaderText.ReadInFragments("""
			struct A {
				@builtin(position) position: vec4<f32>,
				@location(0) at: vec2<f32>,
				@location(1) @interpolate(flat) color: vec4<f32>,
			}
			struct B {
				@builtin(position) position: vec4<f32>,
			}
			@vertex
			fn vsA(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> A { return a(corner, index); }
			@vertex
			fn vsB(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> B { return b(corner, index); }
			@fragment
			fn fsA(v: A) -> @location(0) vec4<f32> { return v.color * v.at.x; }
			@fragment
			fn fsB(v: B) -> @location(0) vec4<f32> { return v.position; }
			""", keep: "B");
		Assert.Contains("@location(1) at: vec2<f32>,", text);
		Assert.Contains("i.at = v.at;", text);
		Assert.Contains("v.at = i.at;", text);
		Assert.DoesNotContain("fsBAll", text);
	}

	private static void Draw(Graphics g, int kind, Bitmap photo, Bitmap large)
	{
		Rectangle all = new(0, 0, 360, 320);
		using GraphicsPath round = new();
		round.AddEllipse(-60, -60, 480, 440);
		switch (kind)
		{
			case 0:
				using (LinearGradientBrush b = new(all, Color.FromArgb(120, Color.Red), Color.Gold, 30F)) { g.FillRectangle(b, all); g.FillEllipse(b, 30, 20, 200, 90); }
				break;
			case 1:
				using (PathGradientBrush b = new(round) { CenterPoint = new PointF(180, 160), CenterColor = Color.FromArgb(200, Color.Gold), SurroundColors = [Color.Navy] }) { g.FillRectangle(b, all); g.FillEllipse(b, 30, 20, 200, 90); }
				break;
			case 2:
				using (PathGradientBrush b = new(round) { CenterPoint = new PointF(200, 190), CenterColor = Color.Gold, SurroundColors = [Color.Navy] }) { g.FillRectangle(b, all); }
				break;
			case 3:
				using (HatchBrush b = new(HatchStyle.DiagonalCross, Color.Gold, Color.FromArgb(90, Color.Navy))) { g.FillEllipse(b, all); }
				break;
			case 4: g.DrawImageUnscaled(photo, 20, 10); break;
			case 5: g.InterpolationMode = InterpolationMode.Bilinear; g.RotateTransform(5); g.DrawImage(photo, 20, 10, 330, 290); break;
			case 6: g.InterpolationMode = InterpolationMode.Bicubic; g.RotateTransform(5); g.DrawImage(photo, 20, 10, 330, 290); break;
			case 7: g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(large, 20, 10, 330, 290); break;
			case 8:
				using (Pen pen = new(Color.FromArgb(255, 200, 40, 90), 5)) { g.DrawBezier(pen, 10, 10, 300, 20, 20, 250, 340, 300); g.DrawEllipse(pen, 50, 40, 200, 180); }
				break;
			case 9:
				using (SolidBrush b = new(Color.FromArgb(150, Color.Gold))) { g.BlurRadius = 6; g.FillEllipse(b, 50, 40, 200, 180); g.FillPie(b, 50, 40, 200, 180, 30, 200); }
				break;
			case 10:
				using (TextureBrush b = new(photo)) { g.FillRectangle(b, all); }
				break;
			default:
				g.CompositingQuality = CompositingQuality.GammaCorrected;
				using (SolidBrush b = new(Color.FromArgb(150, Color.Gold))) { g.FillPie(b, 50, 40, 200, 180, 30, 200); g.DrawString("Read", SystemFonts.DefaultFont, b, 20, 250); }
				break;
		}
	}
}
