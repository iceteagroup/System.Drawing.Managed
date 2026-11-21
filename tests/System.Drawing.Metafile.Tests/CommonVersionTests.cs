// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using DrawingCorpus.Cases;
using Xunit;

namespace SdmMetafileTests;

/// <summary>
/// The behaviours in which System.Drawing.Common 9.0.23 differs from 8.0.0 on the same GDI+ (corpus goldens
/// gdiplus/v1 and gdiplus/v1-net9), and 10.0 from 9.0 (gdiplus/v1-net10): each SDM build follows the
/// System.Drawing.Common of its target framework. This project runs on net8.0, net9.0, net10.0 and net11.0.
/// </summary>
public class CommonVersionTests
{
	[Fact]
	public void BlendWithMismatchedLengths()
	{
		using LinearGradientBrush brush = new(new RectangleF(0, 0, 120, 40), Color.Black, Color.White, 0f);
		Blend blend = new() { Factors = new[] { 0f, 1f }, Positions = new[] { 0f } };
#if NET9_0_OR_GREATER
		Assert.IsType<ArgumentException>(Record.Exception(() => brush.Blend = blend));
#else
		Assert.Throws<ArgumentOutOfRangeException>(() => brush.Blend = blend);
#endif
	}

	[Fact]
	public void NullColorMatrix()
	{
		using ImageAttributes attributes = new();
#if NET9_0_OR_GREATER
		Assert.Throws<ArgumentNullException>(() => attributes.SetColorMatrix(null!));
#else
		Assert.IsType<ArgumentException>(Record.Exception(() => attributes.SetColorMatrix(null!)));
#endif
	}

	[Fact]
	public void LastPointOfAnEmptyPath()
	{
		using GraphicsPath path = new();
#if NET9_0_OR_GREATER
		Assert.Equal(PointF.Empty, path.GetLastPoint());
#else
		Assert.IsType<ArgumentException>(Record.Exception(() => path.GetLastPoint()));
#endif
		path.AddLine(1, 2, 3, 4);
		Assert.Equal(new PointF(3, 4), path.GetLastPoint());
	}

	[Fact]
	public void DashPatternOfASolidPen()
	{
		using Pen solid = new(Color.Black);
		using Pen reset = new(Color.Black) { DashStyle = DashStyle.Dash };
		reset.DashStyle = DashStyle.Solid;
		foreach (Pen pen in new[] { solid, reset })
		{
#if NET9_0_OR_GREATER
			Assert.Throws<InvalidOperationException>(() => pen.DashPattern);
#else
			Assert.Throws<OutOfMemoryException>(() => pen.DashPattern);
#endif
		}

		using Pen dashed = new(Color.Black) { DashStyle = DashStyle.Dash };
		Assert.Equal(new[] { 3f, 1f }, dashed.DashPattern);
	}

	[Fact]
	public void AdjustedPalette()
	{
		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix(new[] { new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0.5f, 0f, 0f, 0f, 1f } }));
		using Bitmap indexed = new(2, 2, PixelFormat.Format8bppIndexed);
		ColorPalette palette = indexed.Palette;
		palette.Entries[0] = Color.Black;
		attributes.GetAdjustedPalette(palette, ColorAdjustType.Bitmap);
#if NET9_0_OR_GREATER
		Assert.Equal(unchecked((int)0xFF000000), palette.Entries[0].ToArgb());
#else
		Assert.Equal(unchecked((int)0xFF800000), palette.Entries[0].ToArgb());
#endif
		Assert.Throws<ArgumentException>(() => attributes.GetAdjustedPalette(palette, ColorAdjustType.Count));
	}

	[Fact]
	public void SmoothingModeRecords()
	{
		(string Name, Action<Graphics> Draw) script = MetafileRecordingScripts.All.Single(s => s.Name == "antialias");
		using MemoryStream stream = MetafileRecordingScripts.Record(script.Draw);
		using Metafile metafile = new(stream);
		StringBuilder types = new();
		using Bitmap bitmap = new(MetafileRecordingScripts.Width, MetafileRecordingScripts.Height);
		using Graphics g = Graphics.FromImage(bitmap);
		g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
		{
			types.Append(((int)type).ToString("X", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
			return true;
		});
#if NET9_0_OR_GREATER
		Assert.Equal("1 4001 401E 400E 401E 400E 401E 400E 401E 400E 4022 400E 4022 401E 400E 4002 E", types.ToString().TrimEnd());
#else
		Assert.Equal("1 4001 401E 400E 401E 400E 400E 401E 400E 4022 400E 4022 401E 400E 4002 E", types.ToString().TrimEnd());
#endif
	}

	[Fact]
	public void StatusOutOfMemory()
	{
		// GDI+ reports these invalid inputs with the status OutOfMemory: System.Drawing.Common 10.0 throws
		// ExternalException (E_UNEXPECTED) for it, 8.0 and 9.0 OutOfMemoryException.
		using Bitmap bitmap = new(4, 4);
		using Bitmap gray = new(4, 4, PixelFormat.Format16bppGrayScale);
		string file = Path.GetTempFileName();
		try
		{
			File.WriteAllText(file, "not an image");
			Action[] actions =
			{
				() => new LinearGradientBrush(new PointF(1, 1), new PointF(1, 1), Color.Black, Color.White).Dispose(),
				() => new TextureBrush(bitmap, new Rectangle(10, 10, 2, 2)).Dispose(),
				() => bitmap.Clone(new Rectangle(2, 2, 4, 4), PixelFormat.Format32bppArgb).Dispose(),
				() => Graphics.FromImage(gray).Dispose(),
				() => Image.FromFile(file).Dispose(),
				() => bitmap.GetThumbnailImage(0, 5, null, IntPtr.Zero).Dispose(),
			};
			foreach (Action action in actions)
			{
				Exception? e = Record.Exception(action);
#if NET10_0_OR_GREATER
				System.Runtime.InteropServices.ExternalException external = Assert.IsType<System.Runtime.InteropServices.ExternalException>(e);
				Assert.Equal(unchecked((int)0x8000FFFF), external.ErrorCode);
#else
				Assert.IsType<OutOfMemoryException>(e);
#endif
			}
		}
		finally
		{
			File.Delete(file);
		}
	}
}
