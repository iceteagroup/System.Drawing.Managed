// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>
/// The plain EMF that SDM records (<see cref="EmfType.EmfOnly"/>, the GDI records of a printed page) played by SDM's
/// EMF player: every record is played, none is ignored or approximated.
/// </summary>
public class SdmGdiRecordingTests
{
	[Fact]
	public void SdmEmfOnlyRecording_EveryRecordIsPlayed()
	{
		const int Width = 300, Height = 200;
		MemoryStream stream = new();
		using (Imaging.Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, Width, Height), MetafileFrameUnit.Pixel, EmfType.EmfOnly))
		using (Graphics g = Graphics.FromImage(metafile))
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Red, 10, 10, 80, 40);
			using (Pen pen = new(Color.Blue, 4) { DashStyle = DashStyle.DashDot, StartCap = LineCap.Round, EndCap = LineCap.ArrowAnchor })
			{
				g.DrawBezier(pen, 100, 20, 150, 0, 200, 80, 280, 30);
			}

			g.DrawLine(Pens.Black, 0, 199, 299, 100);
			using (HatchBrush hatch = new(HatchStyle.DiagonalBrick, Color.Black, Color.Yellow))
			{
				g.FillEllipse(hatch, 20, 80, 100, 100);
			}

			using (LinearGradientBrush gradient = new(new Point(140, 0), new Point(290, 0), Color.Green, Color.Orange))
			{
				g.FillPie(gradient, 140, 80, 150, 110, 0, 220);
			}

			g.SetClip(new Rectangle(0, 120, 300, 80));
			using Font font = new("Arial", 16);
			g.DrawString("EMF text", font, Brushes.Navy, 130, 110);
			g.ResetClip();
			using Bitmap image = new(4, 4);
			image.SetPixel(1, 1, Color.Magenta);
			for (int y = 0; y < 4; y++)
			{
				for (int x = 0; x < 4; x++)
				{
					image.SetPixel(x, y, (x + y) % 2 == 0 ? Color.Black : Color.White);
				}
			}

			g.DrawImage(image, new Rectangle(250, 150, 40, 40));
			g.RotateTransform(5);
			g.DrawImage(image, new Rectangle(200, 150, 40, 40));
		}

		byte[] data = stream.ToArray();
		using Bitmap bitmap = Render(data, Width, Height, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		foreach (EmfRecordType type in Enum.GetValues<EmfRecordType>())
		{
			Assert.True(report.Count(type, WmfRecordStatus.Ignored) == 0, $"{type} ignored: {report}");
			Assert.True(report.Count(type, WmfRecordStatus.Approximated) == 0, $"{type} approximated: {report}");
		}

		Assert.Equal(0, report.PlusRecordCount);
		AssertColor(bitmap, 50, 30, Color.Red);
		AssertColor(bitmap, 5, 5, Color.White);
		Assert.True(report.Count(EmfRecordType.StretchDIBits, WmfRecordStatus.Played) >= 2, report.ToString());
		Assert.True(report.Count(EmfRecordType.CreateDIBPatternBrushPt, WmfRecordStatus.Played) >= 1, report.ToString());
		Assert.True(report.Count(EmfRecordType.ExtSelectClipRgn, WmfRecordStatus.Played) >= 2, report.ToString());
	}
}
