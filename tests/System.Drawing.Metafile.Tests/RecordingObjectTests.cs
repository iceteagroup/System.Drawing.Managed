// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Recording;
using System.Drawing.Text;
using Xunit;

namespace SdmMetafileTests;

/// <summary>
/// Every object type serialized by <see cref="EmfPlusObjectWriter"/> and read back by the player's
/// <see cref="EmfPlusObjectReader"/>, field by field.
/// </summary>
public sealed class RecordingObjectTests : IDisposable
{
	private readonly Bitmap target = new(10, 10);
	private readonly Graphics graphics;
	private readonly EmfPlaybackReport report = new();
	private readonly EmfPlayback emf;
	private readonly EmfPlusPlayback plus;
	private readonly EmfPlusObjectReader reader;

	/// <summary>
	/// Initializes a new instance of the <see cref="RecordingObjectTests"/> class: a player context for the reader.
	/// </summary>
	public RecordingObjectTests()
	{
		this.graphics = Graphics.FromImage(this.target);
		byte[] empty = RecordingTestUtil.Record(_ => { });
		EmfHeader.TryRead(empty, out EmfHeader? header);
		this.emf = new EmfPlayback(this.graphics, header!, new RectangleF(0, 0, 10, 10), this.report, 0);
		this.plus = new EmfPlusPlayback(this.graphics, this.emf, this.report);
		this.reader = new EmfPlusObjectReader(this.plus);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		this.plus.Dispose();
		this.emf.Dispose();
		this.graphics.Dispose();
		this.target.Dispose();
	}

	[Fact]
	public void SolidAndHatchBrushes()
	{
		SolidBrush solid = Assert.IsType<SolidBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, new SolidBrush(Color.FromArgb(10, 20, 30, 40)))));
		Assert.Equal(Color.FromArgb(10, 20, 30, 40).ToArgb(), solid.Color.ToArgb());
		HatchBrush hatch = Assert.IsType<HatchBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, new HatchBrush(HatchStyle.Weave, Color.Red, Color.FromArgb(5, 6, 7, 8)))));
		Assert.Equal(HatchStyle.Weave, hatch.HatchStyle);
		Assert.Equal(Color.Red.ToArgb(), hatch.ForegroundColor.ToArgb());
		Assert.Equal(Color.FromArgb(5, 6, 7, 8).ToArgb(), hatch.BackgroundColor.ToArgb());
	}

	[Fact]
	public void LinearGradientBrush()
	{
		using LinearGradientBrush brush = new(new RectangleF(1, 2, 30, 40), Color.Red, Color.Blue, 33F)
		{
			WrapMode = WrapMode.TileFlipX,
			GammaCorrection = true,
			Blend = new Blend { Positions = new[] { 0F, 0.4F, 1F }, Factors = new[] { 0F, 0.7F, 1F } },
		};
		brush.LinearColors = new[] { Color.Yellow, Color.FromArgb(9, 1, 2, 3) };
		LinearGradientBrush read = Assert.IsType<LinearGradientBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, brush)));
		Assert.Equal(brush.Rectangle, read.Rectangle);
		Assert.Equal(brush.LinearColors.Select(c => c.ToArgb()), read.LinearColors.Select(c => c.ToArgb()));
		Assert.Equal(brush.Transform.Elements, read.Transform.Elements);
		Assert.Equal(WrapMode.TileFlipX, read.WrapMode);
		Assert.True(read.GammaCorrection);
		Assert.Equal(brush.Blend.Positions, read.Blend.Positions);
		Assert.Equal(brush.Blend.Factors, read.Blend.Factors);
		Assert.Null(read.InterpolationColors);

		brush.InterpolationColors = new ColorBlend { Positions = new[] { 0F, 0.5F, 1F }, Colors = new[] { Color.Red, Color.Green, Color.Blue } };
		read = Assert.IsType<LinearGradientBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, brush)));
		Assert.Equal(brush.InterpolationColors.Positions, read.InterpolationColors!.Positions);
		Assert.Equal(brush.InterpolationColors.Colors.Select(c => c.ToArgb()), read.InterpolationColors.Colors.Select(c => c.ToArgb()));
	}

	[Fact]
	public void PathGradientBrush_FromPointsAndFromAPath()
	{
		using PathGradientBrush points = new(new[] { new PointF(0, 0), new PointF(40, 5), new PointF(20, 30) })
		{
			CenterColor = Color.Pink,
			SurroundColors = new[] { Color.Red, Color.Green, Color.Blue },
			CenterPoint = new PointF(18, 11),
			FocusScales = new PointF(0.25F, 0.5F),
			WrapMode = WrapMode.TileFlipY,
			Blend = new Blend { Positions = new[] { 0F, 0.3F, 1F }, Factors = new[] { 0.1F, 0.6F, 1F } },
		};
		points.RotateTransform(10);
		PathGradientBrush read = Assert.IsType<PathGradientBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, points)));
		Assert.Equal(points.Rectangle, read.Rectangle);
		Assert.Equal(points.CenterColor.ToArgb(), read.CenterColor.ToArgb());
		Assert.Equal(points.SurroundColors.Select(c => c.ToArgb()), read.SurroundColors.Select(c => c.ToArgb()));
		Assert.Equal(points.CenterPoint, read.CenterPoint);
		Assert.Equal(points.FocusScales, read.FocusScales);
		Assert.Equal(WrapMode.TileFlipY, read.WrapMode);
		Assert.Equal(points.Transform.Elements, read.Transform.Elements);
		Assert.Equal(points.Blend.Factors, read.Blend.Factors);
		Assert.Equal(points.Blend.Positions, read.Blend.Positions);

		using GraphicsPath path = new();
		path.AddEllipse(0, 0, 50, 30);
		using PathGradientBrush fromPath = new(path) { CenterColor = Color.Black, SurroundColors = new[] { Color.White, Color.Red } };
		fromPath.InterpolationColors = new ColorBlend { Positions = new[] { 0F, 1F }, Colors = new[] { Color.Red, Color.Blue } };
		read = Assert.IsType<PathGradientBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, fromPath)));
		Assert.Equal(fromPath.Rectangle, read.Rectangle);
		Assert.Equal(fromPath.SurroundColors.Select(c => c.ToArgb()), read.SurroundColors.Select(c => c.ToArgb()));
		Assert.Equal(fromPath.CenterPoint, read.CenterPoint);
		Assert.Equal(fromPath.InterpolationColors.Colors.Select(c => c.ToArgb()), read.InterpolationColors!.Colors.Select(c => c.ToArgb()));
	}

	[Fact]
	public void TextureBrush_WholeImageAndPart()
	{
		using Bitmap bitmap = DrawingCorpus.Cases.MetafileRecordingScripts.TestBitmap();
		using TextureBrush whole = new(bitmap, WrapMode.TileFlipXY);
		whole.ScaleTransform(2, 3);
		TextureBrush read = Assert.IsType<TextureBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, whole)));
		Assert.Equal(WrapMode.TileFlipXY, read.WrapMode);
		Assert.Equal(whole.Transform.Elements, read.Transform.Elements);
		Assert.Equal(RecordingTestUtil.Pixels(bitmap), RecordingTestUtil.Pixels((Bitmap)read.Image));

		using TextureBrush part = new(bitmap, WrapMode.Clamp, new Rectangle(2, 3, 5, 4));
		read = Assert.IsType<TextureBrush>(this.RoundTrip(1, b => EmfPlusObjectWriter.WriteBrush(b, part)));
		Assert.Equal(new Size(5, 4), read.Image.Size);
		using Bitmap crop = bitmap.Clone(new Rectangle(2, 3, 5, 4), PixelFormat.Format32bppArgb);
		Assert.Equal(RecordingTestUtil.Pixels(crop), RecordingTestUtil.Pixels((Bitmap)read.Image));
	}

	[Fact]
	public void Pen_AllFields()
	{
		using LinearGradientBrush gradient = new(new Rectangle(0, 0, 10, 10), Color.Red, Color.Blue, 45F);
		using Pen pen = new(gradient, 7.5F)
		{
			StartCap = LineCap.RoundAnchor,
			EndCap = LineCap.Triangle,
			LineJoin = LineJoin.MiterClipped,
			MiterLimit = 4.5F,
			DashPattern = new[] { 3F, 1F, 0.5F, 1F },
			DashOffset = 2.25F,
			DashCap = DashCap.Round,
			Alignment = PenAlignment.Inset,
			CompoundArray = new[] { 0F, 0.3F, 0.6F, 1F },
		};
		pen.RotateTransform(30);
		EmfPlusPen read = Assert.IsType<EmfPlusPen>(this.RoundTrip(2, b => EmfPlusObjectWriter.WritePen(b, pen)));
		Assert.Equal(7.5F, read.Width);
		Assert.Equal(GraphicsUnit.World, read.Unit);
		Pen p = read.Pen;
		Assert.Equal(LineCap.RoundAnchor, p.StartCap);
		Assert.Equal(LineCap.Triangle, p.EndCap);
		Assert.Equal(LineJoin.MiterClipped, p.LineJoin);
		Assert.Equal(4.5F, p.MiterLimit);
		Assert.Equal(DashStyle.Custom, p.DashStyle);
		Assert.Equal(pen.DashPattern, p.DashPattern);
		Assert.Equal(2.25F, p.DashOffset);
		Assert.Equal(DashCap.Round, p.DashCap);
		Assert.Equal(PenAlignment.Inset, p.Alignment);
		Assert.Equal(pen.CompoundArray, p.CompoundArray);
		Assert.Equal(pen.Transform.Elements, p.Transform.Elements);
		Assert.Equal(PenType.LinearGradient, p.PenType);

		using Pen dotted = new(Color.Green, 2) { DashStyle = DashStyle.DashDot, DashCap = DashCap.Triangle };
		read = Assert.IsType<EmfPlusPen>(this.RoundTrip(2, b => EmfPlusObjectWriter.WritePen(b, dotted)));
		Assert.Equal(DashStyle.DashDot, read.Pen.DashStyle);
		Assert.Equal(DashCap.Triangle, read.Pen.DashCap);
		Assert.Equal(Color.Green.ToArgb(), read.Pen.Color.ToArgb());
	}

	[Fact]
	public void Pen_CustomCaps()
	{
		using AdjustableArrowCap arrow = new(3, 4, false) { MiddleInset = 1.5F, WidthScale = 2, StrokeJoin = LineJoin.Round };
		using GraphicsPath fill = new();
		fill.AddPolygon(new PointF[] { new(-1, 0), new(0, 2), new(1, 0) });
		using GraphicsPath line = new();
		line.AddLine(-1, 1, 1, 1);
		using CustomLineCap cap = new(fill, line, LineCap.Round, 0.5F) { WidthScale = 1.25F, StrokeJoin = LineJoin.Bevel };
		cap.SetStrokeCaps(LineCap.Square, LineCap.Triangle);
		using Pen pen = new(Color.Black, 3) { CustomStartCap = arrow, CustomEndCap = cap };
		EmfPlusPen read = Assert.IsType<EmfPlusPen>(this.RoundTrip(2, b => EmfPlusObjectWriter.WritePen(b, pen)));
		Assert.Equal(LineCap.Custom, read.Pen.StartCap);
		Assert.Equal(LineCap.Custom, read.Pen.EndCap);
		AdjustableArrowCap a = Assert.IsType<AdjustableArrowCap>(read.Pen.CustomStartCap);
		Assert.Equal((3F, 4F, false, 1.5F, 2F, LineJoin.Round), (a.Width, a.Height, a.Filled, a.MiddleInset, a.WidthScale, a.StrokeJoin));
		CustomLineCap c = read.Pen.CustomEndCap;
		Assert.Equal((LineCap.Round, 0.5F, 1.25F, LineJoin.Bevel), (c.BaseCap, c.BaseInset, c.WidthScale, c.StrokeJoin));
		c.GetStrokeCaps(out LineCap start, out LineCap end);
		Assert.Equal((LineCap.Square, LineCap.Triangle), (start, end));
	}

	[Fact]
	public void Path_PointsTypesAndFillMode()
	{
		using GraphicsPath path = new(FillMode.Winding);
		path.AddLine(1.5F, 2, 30, 4);
		path.AddBezier(30, 4, 40, 10, 50, -5, 60, 20);
		path.CloseFigure();
		path.StartFigure();
		path.AddEllipse(0, 0, 10, 10);
		path.SetMarkers();
		GraphicsPath read = Assert.IsType<GraphicsPath>(this.RoundTrip(3, b => EmfPlusObjectWriter.WritePath(b, path)));
		Assert.Equal(path.PathPoints, read.PathPoints);
		Assert.Equal(path.PathTypes, read.PathTypes);
		Assert.Equal(FillMode.Winding, read.FillMode);
		using GraphicsPath alternate = new();
		alternate.AddRectangle(new Rectangle(1, 2, 3, 4));
		Assert.Equal(FillMode.Alternate, Assert.IsType<GraphicsPath>(this.RoundTrip(3, b => EmfPlusObjectWriter.WritePath(b, alternate))).FillMode);
	}

	[Fact]
	public void Region_Tree()
	{
		using GraphicsPath path = new(FillMode.Winding);
		path.AddPolygon(new PointF[] { new(10, 0), new(20, 30), new(0, 10), new(30, 10), new(0, 30) });
		using Region region = new(new RectangleF(0.5F, 1, 40, 30));
		region.Xor(path);
		region.Exclude(new Rectangle(5, 5, 3, 3));
		region.Union(new Region());
		region.Intersect(new RectangleF(-5, -5, 100, 100));
		using Region empty = new();
		empty.MakeEmpty();
		region.Union(empty);
		Region read = Assert.IsType<Region>(this.RoundTrip(4, b => EmfPlusObjectWriter.WriteRegion(b, region)));
		AssertSameRegion(region, read);
	}

	[Fact]
	public void Region_TooDeep_IsWrittenAsItsScans()
	{
		using Region region = new(new Rectangle(0, 0, 1, 1));
		for (int i = 1; i < 120; i++)
		{
			region.Union(new Rectangle(i * 2, i % 7, 1, 2));
		}

		Region read = Assert.IsType<Region>(this.RoundTrip(4, b => EmfPlusObjectWriter.WriteRegion(b, region)));
		AssertSameRegion(region, read);
	}

	[Fact]
	public void Images_BitmapAndMetafile()
	{
		using Bitmap bitmap = new(7, 5, PixelFormat.Format24bppRgb);
		bitmap.SetPixel(3, 2, Color.Orange);
		Bitmap readBitmap = Assert.IsType<Bitmap>(this.RoundTrip(5, b => EmfPlusObjectWriter.WriteImage(b, bitmap)));
		Assert.Equal(RecordingTestUtil.Pixels(bitmap), RecordingTestUtil.Pixels(readBitmap));
		readBitmap.Dispose();

		byte[] nested = RecordingTestUtil.Record(g => g.FillEllipse(Brushes.Red, 0, 0, 50, 50));
		using Metafile metafile = new(new MemoryStream(nested));
		using Metafile readMetafile = Assert.IsType<Metafile>(this.RoundTrip(5, b => EmfPlusObjectWriter.WriteImage(b, metafile)));
		Assert.Equal(nested, readMetafile.Data.ToArray());
	}

	[Fact]
	public void Font()
	{
		using Font font = new("Arial", 13.5F, FontStyle.Bold | FontStyle.Strikeout, GraphicsUnit.Millimeter);
		EmfPlusFont read = Assert.IsType<EmfPlusFont>(this.RoundTrip(6, b => EmfPlusObjectWriter.WriteFont(b, font)));
		Assert.Equal(13.5F, read.EmSize);
		Assert.Equal(GraphicsUnit.Millimeter, read.Unit);
		Assert.Equal(FontStyle.Bold | FontStyle.Strikeout, read.Style);
		Assert.Equal(font.FontFamily.Name, read.Family.Name);
		read.Dispose();
	}

	[Fact]
	public void StringFormat_AllFields()
	{
		using StringFormat format = new(StringFormatFlags.NoWrap | StringFormatFlags.DirectionVertical | StringFormatFlags.LineLimit)
		{
			Alignment = StringAlignment.Center,
			LineAlignment = StringAlignment.Far,
			Trimming = StringTrimming.EllipsisPath,
			HotkeyPrefix = HotkeyPrefix.Hide,
		};
		format.SetTabStops(12, new[] { 20F, 30F });
		format.SetDigitSubstitution(0x0401, StringDigitSubstitute.National);
		format.SetMeasurableCharacterRanges(new[] { new CharacterRange(1, 2), new CharacterRange(4, 3) });
		StringFormat read = Assert.IsType<StringFormat>(this.RoundTrip(7, b => EmfPlusObjectWriter.WriteStringFormat(b, format)));
		Assert.Equal(format.FormatFlags, read.FormatFlags);
		Assert.Equal(format.Alignment, read.Alignment);
		Assert.Equal(format.LineAlignment, read.LineAlignment);
		Assert.Equal(format.Trimming, read.Trimming);
		Assert.Equal(format.HotkeyPrefix, read.HotkeyPrefix);
		Assert.Equal(format.GetTabStops(out float first), read.GetTabStops(out float readFirst));
		Assert.Equal(first, readFirst);
		Assert.Equal(format.DigitSubstitutionLanguage, read.DigitSubstitutionLanguage);
		Assert.Equal(format.DigitSubstitutionMethod, read.DigitSubstitutionMethod);
		Assert.Equal(format.MeasurableCharacterRanges, read.MeasurableCharacterRanges);
		Assert.False(read.IsTypographic);

		StringFormat typographic = Assert.IsType<StringFormat>(this.RoundTrip(7, b => EmfPlusObjectWriter.WriteStringFormat(b, StringFormat.GenericTypographic)));
		Assert.True(typographic.IsTypographic);
		Assert.Equal(StringFormat.GenericTypographic.FormatFlags, typographic.FormatFlags);
	}

	[Fact]
	public void ImageAttributes_WrapModeAndClampColor()
	{
		using ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.TileFlipX, Color.FromArgb(1, 2, 3, 4));
		ImageAttributes read = Assert.IsType<ImageAttributes>(this.RoundTrip(8, b => EmfPlusObjectWriter.WriteImageAttributes(b, attributes)));
		Assert.Equal(WrapMode.TileFlipX, read.WrapMode);
		Assert.Equal(Color.FromArgb(1, 2, 3, 4).ToArgb(), read.WrapColor.ToArgb());
	}

	private static void AssertSameRegion(Region expected, Region actual)
	{
		using Matrix identity = new();
		Assert.Equal(expected.GetRegionScans(identity), actual.GetRegionScans(identity));
		for (float y = -2; y < 40; y += 0.75F)
		{
			for (float x = -2; x < 260; x += 0.75F)
			{
				Assert.Equal(expected.IsVisible(x, y), actual.IsVisible(x, y));
			}
		}
	}

	private object? RoundTrip(int type, Action<EmfPlusBuffer> write)
	{
		EmfPlusBuffer buffer = new();
		write(buffer);
		Assert.Equal(0, buffer.Length % 4);
		object? read = this.reader.Read(type, buffer.Span);
		Assert.Empty(this.report.Warnings);
		return read;
	}
}
