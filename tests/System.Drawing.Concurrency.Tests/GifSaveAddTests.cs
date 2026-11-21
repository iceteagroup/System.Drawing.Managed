// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// <c>Image.SaveAdd</c> for GIF: by default as GDI+ (one frame showing the last image), with the AppContext switch
/// <c>System.Drawing.Managed.GifSaveAddFrames</c> an animation. The switch is process-wide, so these tests do not run in
/// parallel with others.
/// </summary>
[Collection("Pools")]
public class GifSaveAddTests
{
	private const string SwitchName = "System.Drawing.Managed.GifSaveAddFrames";
	private const int Red = unchecked((int)0xFFFF0000);
	private const int Green = unchecked((int)0xFF00FF00);
	private const int Blue = unchecked((int)0xFF0000FF);

	[Fact]
	public void SaveAddWritesWhatGdiPlusWritesByDefault()
	{
		bool previous = AppContext.TryGetSwitch(SwitchName, out bool enabled) && enabled;
		AppContext.SetSwitch(SwitchName, false);
		try
		{
			ImageCodecInfo gif = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Gif.Guid);
			using Bitmap first = GifAnimationTests.Solid(Color.Red);
			using Bitmap second = GifAnimationTests.Solid(Color.Lime);
			using Bitmap third = GifAnimationTests.Solid(Color.Blue);
			var stream = new MemoryStream();
			GifAnimationTests.WriteAnimation(first, second, third, (p) => first.Save(stream, gif, p));

			// GDI+ goldens codecs/gif-saveadd-stream and -file: one frame showing the last image, three delays of 0, loop 1.
			using Bitmap loaded = (Bitmap)GifAnimationTests.Load(stream.ToArray());
			Assert.Equal(1, loaded.GetFrameCount(FrameDimension.Time));
			Assert.Equal(PixelFormat.Format32bppArgb, loaded.PixelFormat);
			Assert.Equal(Blue, loaded.GetPixel(1, 1).ToArgb());
			Assert.Equal(new byte[12], loaded.GetPropertyItem(0x5100)!.Value);
			Assert.Equal(new byte[] { 1, 0 }, loaded.GetPropertyItem(0x5101)!.Value);

			// The GIF encoder lists ImageItems (no value) and SaveFlag, as GDI+.
			EncoderParameters parameters = first.GetEncoderParameterList(gif.Clsid)!;
			Assert.Equal(new[] { (Encoder.ImageItems.Guid, 0), (Encoder.SaveFlag.Guid, 1) }, parameters.Param.Select(p => (p.Encoder.Guid, p.NumberOfValues)));
		}
		finally
		{
			AppContext.SetSwitch(SwitchName, previous);
		}
	}

	[Fact]
	public void SaveAddWritesAnAnimatedGifToStreamsAndFilesWithTheOptIn()
	{
		AppContext.SetSwitch(SwitchName, true);
		ImageCodecInfo gif = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Gif.Guid);
		using Bitmap first = GifAnimationTests.Solid(Color.Red);
		using Bitmap second = GifAnimationTests.Solid(Color.Lime);
		using Bitmap third = GifAnimationTests.Solid(Color.Blue);
		first.SetPropertyItem(GifAnimationTests.Item(0x5100, 4, new byte[] { 5, 0, 0, 0, 50, 0, 0, 0, 7, 0, 0, 0 }));
		first.SetPropertyItem(GifAnimationTests.Item(0x5101, 3, new byte[] { 2, 0 }));

		var stream = new MemoryStream();
		GifAnimationTests.WriteAnimation(first, second, third, (p) => first.Save(stream, gif, p));
		string path = Path.Combine(Path.GetTempPath(), $"sdm-gif-{Guid.NewGuid():N}.gif");
		try
		{
			GifAnimationTests.WriteAnimation(first, second, third, (p) => first.Save(path, gif, p));
			foreach (byte[] bytes in new[] { stream.ToArray(), File.ReadAllBytes(path) })
			{
				using Bitmap animation = (Bitmap)GifAnimationTests.Load(bytes);
				Assert.Equal(3, animation.GetFrameCount(FrameDimension.Time));
				Assert.Equal(new[] { 5, 50, 7 }, Enumerable.Range(0, 3).Select(i => BitConverter.ToInt32(animation.GetPropertyItem(0x5100)!.Value!, i * 4)));
				Assert.Equal(2, BitConverter.ToUInt16(animation.GetPropertyItem(0x5101)!.Value!, 0));
				int[] expected = { Red, Green, Blue };
				for (int i = 0; i < 3; i++)
				{
					animation.SelectActiveFrame(FrameDimension.Time, i);
					Assert.Equal(expected[i], animation.GetPixel(1, 1).ToArgb());
				}
			}
		}
		finally
		{
			File.Delete(path);
		}

		// SaveAdd without a MultiFrame save is the GDI+ generic error.
		Assert.Throws<ExternalException>(() => second.SaveAdd(first, GifAnimationTests.Flags(EncoderValue.FrameDimensionTime)));
	}
}
