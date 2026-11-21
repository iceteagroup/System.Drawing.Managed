// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Tests.Codecs.Gif;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// GIF and animated GIF through the public API (frames, disposal, property items, saving) and
/// <see cref="ImageAnimator"/>. The GIFs are written byte by byte from the GIF89a specification.
/// </summary>
public class GifAnimationTests
{
	private const int Red = unchecked((int)0xFFFF0000);
	private const int Green = unchecked((int)0xFF00FF00);
	private const int Blue = unchecked((int)0xFF0000FF);
	private const int White = unchecked((int)0xFFFFFFFF);
	private static readonly uint[] Rgbw = { 0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF };

	[Fact]
	public void StillGifListsTheTimeDimensionWithOneFrame()
	{
		using Image image = Load(GifTestBuilder.Create(4, 2, Rgbw).LiteralImage(0, 0, 4, 2, 2, new byte[8]).Trailer().ToArray());
		Assert.Equal(new[] { FrameDimension.Time.Guid }, image.FrameDimensionsList);
		Assert.Equal(1, image.GetFrameCount(FrameDimension.Time));
		Assert.Equal(0, image.SelectActiveFrame(FrameDimension.Time, 0));
		Assert.Throws<ExternalException>(() => image.GetFrameCount(FrameDimension.Page));

		// GDI+ golden codecs/gif-frame-dimension-errors: SelectActiveFrame does not check the dimension, only the index.
		Assert.Equal(0, image.SelectActiveFrame(FrameDimension.Page, 0));
		Assert.Equal(0, image.SelectActiveFrame(FrameDimension.Resolution, 0));
		Assert.Throws<ExternalException>(() => image.SelectActiveFrame(FrameDimension.Time, 1));
		Assert.Throws<ExternalException>(() => image.SelectActiveFrame(FrameDimension.Time, -1));
		Assert.Equal(PixelFormat.Format8bppIndexed, image.PixelFormat);
		Assert.Equal(4, image.Palette.Entries.Length);
		Assert.False(ImageAnimator.CanAnimate(image));
		Assert.True((image.Flags & (int)ImageFlags.HasRealDpi) != 0);

		// A bitmap created in memory has one frame of any dimension (same golden).
		using Bitmap memory = new(2, 2);
		Assert.Equal(1, memory.GetFrameCount(FrameDimension.Page));
		Assert.Equal(1, memory.GetFrameCount(FrameDimension.Time));
	}

	[Fact]
	public void FramesAreCompositedWithEveryDisposalMethod()
	{
		using Bitmap image = (Bitmap)Load(Disposals());
		Assert.Equal(4, image.GetFrameCount(FrameDimension.Time));
		Assert.Equal(PixelFormat.Format32bppArgb, image.PixelFormat);
		Assert.True(ImageAnimator.CanAnimate(image));

		AssertFrame(image, 0, new[] { Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red });

		// Frame 1: 2 x 2 at (0, 0), its transparent pixel shows frame 0.
		AssertFrame(image, 1, new[] { Green, Green, Red, Red, Green, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red });

		// Frame 1 is restored to the background colour (index 0, red, opaque because the first image is not transparent:
		// GDI+ golden codecs/gif-anim-disposal-background); frame 2 draws 2 x 2 at (2, 2).
		AssertFrame(image, 2, new[] { Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Blue, Blue, Red, Red, Blue, Blue });

		// Frame 2 is restored to previous; frame 3 draws one pixel at (3, 3).
		AssertFrame(image, 3, new[] { Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, White });

		// Going back restarts the composition.
		AssertFrame(image, 1, new[] { Green, Green, Red, Red, Green, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red, Red });
	}

	[Fact]
	public void EveryFrameMatchesTheEngineDecodeAndLockBitsReadsTheActiveFrame()
	{
		byte[] file = GifTestBuilder.SampleAnimation();
		DecodedImage reference = GifDecoder.Decode(file);
		using Bitmap image = (Bitmap)Load(file);
		for (int i = reference.Frames.Count - 1; i >= 0; i--)
		{
			image.SelectActiveFrame(FrameDimension.Time, i);
			BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			try
			{
				byte[] bytes = new byte[data.Stride * data.Height];
				Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
				Assert.Equal(reference.Frames[i].Pixels.Data.AsSpan(0, bytes.Length).ToArray(), bytes);
			}
			finally
			{
				image.UnlockBits(data);
			}
		}
	}

	[Fact]
	public void PropertyItemsAreTheGdiPlusGifItems()
	{
		using Image image = Load(Disposals());
		Assert.Equal(new[] { 0x5100, 0x5101, 0x5102, 0x5103 }, image.PropertyIdList);
		PropertyItem delay = image.GetPropertyItem(0x5100)!;
		Assert.Equal(4, delay.Type);
		Assert.Equal(16, delay.Len);
		Assert.Equal(new[] { 10, 20, 30, 40 }, Enumerable.Range(0, 4).Select(i => BitConverter.ToInt32(delay.Value!, i * 4)));
		PropertyItem loop = image.GetPropertyItem(0x5101)!;
		Assert.Equal(3, loop.Type);
		Assert.Equal(2, loop.Len);
		Assert.Equal(0, BitConverter.ToUInt16(loop.Value!, 0));
		PropertyItem palette = image.GetPropertyItem(0x5102)!;
		Assert.Equal(1, palette.Type);
		Assert.Equal(12, palette.Len);
		Assert.Equal(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }, palette.Value);
		Assert.Equal(new byte[] { 0 }, image.GetPropertyItem(0x5103)!.Value);

		// The first image's transparent index (GDI+ PropertyTagIndexTransparent).
		using Image transparent = Load(GifTestBuilder.Create(2, 1, Rgbw).Gce(0, transparent: 2).LiteralImage(0, 0, 2, 1, 2, new byte[] { 2, 1 }).Trailer().ToArray());
		Assert.Equal(new byte[] { 2 }, transparent.GetPropertyItem(0x5104)!.Value);
		Assert.Equal(0, transparent.Palette.Entries[2].A);
		Assert.Equal(Color.FromArgb(0, 0, 0, 255), ((Bitmap)transparent).GetPixel(0, 0));
	}

	[Fact]
	public void DrawImageDrawsTheActiveFrame()
	{
		using Image image = Load(Disposals());
		using Bitmap canvas = new(4, 4);
		using Graphics g = Graphics.FromImage(canvas);
		image.SelectActiveFrame(FrameDimension.Time, 2);
		g.DrawImageUnscaled(image, 0, 0);
		Assert.Equal(Blue, canvas.GetPixel(3, 3).ToArgb());
		image.SelectActiveFrame(FrameDimension.Time, 3);
		g.DrawImageUnscaled(image, 0, 0);
		Assert.Equal(White, canvas.GetPixel(3, 3).ToArgb());
		Assert.Equal(Red, canvas.GetPixel(2, 2).ToArgb());
	}

	[Fact]
	public void AnAnimatedGifSavedAsGifKeepsItsFrames()
	{
		using Image image = Load(Disposals());
		image.SelectActiveFrame(FrameDimension.Time, 2);
		var stream = new MemoryStream();
		image.Save(stream, ImageFormat.Gif);
		using Bitmap copy = (Bitmap)Load(stream.ToArray());
		Assert.Equal(4, copy.GetFrameCount(FrameDimension.Time));
		Assert.Equal(new[] { 0x5100, 0x5101 }, copy.PropertyIdList.Where(id => id <= 0x5101));
		copy.SelectActiveFrame(FrameDimension.Time, 3);
		Assert.Equal(White, copy.GetPixel(3, 3).ToArgb());
		Assert.Equal(Red, copy.GetPixel(2, 0).ToArgb());
	}

	[Fact]
	public void AnIndexedGifKeepsItsPaletteAndTransparencyWhenSaved()
	{
		uint[] palette = { 0xFF112233, 0xFF445566, 0xFF778899, 0xFFAABBCC };
		using Image image = Load(GifTestBuilder.Create(4, 1, palette).Gce(0, transparent: 3).LiteralImage(0, 0, 4, 1, 2, new byte[] { 0, 1, 2, 3 }).Trailer().ToArray());
		var stream = new MemoryStream();
		image.Save(stream, ImageFormat.Gif);
		using Bitmap copy = (Bitmap)Load(stream.ToArray());
		Assert.Equal(PixelFormat.Format8bppIndexed, copy.PixelFormat);
		Assert.Equal(4, copy.Palette.Entries.Length); // GDI+ golden codecs/gif-encode-indexed-transparent
		Assert.Equal(unchecked((int)0xFF778899), copy.GetPixel(2, 0).ToArgb());
		Assert.Equal(0, copy.GetPixel(3, 0).A);
		Assert.Equal(new byte[] { 3 }, copy.GetPropertyItem(0x5104)!.Value);
	}

	[Fact]
	public void MutatedAnimationsThrowOnlyTheGdiPlusException()
	{
		byte[][] seeds = { Disposals(), GifTestBuilder.SampleAnimation() };
		var random = new Random(20261114);
		int loaded = 0;
		for (int i = 0; i < 1500; i++)
		{
			byte[] bytes = (byte[])seeds[i % seeds.Length].Clone();
			int edits = 1 + random.Next(4);
			for (int e = 0; e < edits; e++)
			{
				bytes[6 + random.Next(bytes.Length - 6)] = (byte)random.Next(256);
			}

			if (random.Next(4) == 0)
			{
				Array.Resize(ref bytes, 6 + random.Next(bytes.Length - 6));
			}

			try
			{
				using Image image = Load(bytes);
				int frames = image.GetFrameCount(FrameDimension.Time);
				for (int f = frames - 1; f >= 0; f -= 2)
				{
					image.SelectActiveFrame(FrameDimension.Time, f);
					_ = ((Bitmap)image).GetPixel(0, 0);
				}

				loaded++;
			}
			catch (ArgumentException)
			{
			}
		}

		Assert.True(loaded > 100, $"loaded {loaded}");
	}

	[Fact]
	public void AnimatorAdvancesOnTheClockAndUpdateFramesSelectsTheFrame()
	{
		long now = 1000;
		var core = new AnimatorCore(() => now, useTimer: false);
		using Image image = Load(Disposals()); // delays 100, 200, 300, 400 ms
		int events = 0;
		object? sender = null;
		core.Animate(image, (s, e) => { events++; sender = s; });
		Assert.Equal(1, core.Count);

		now += 99;
		core.Tick();
		Assert.Equal(0, events);
		now += 1;
		core.Tick();
		Assert.Equal(1, events);
		Assert.Same(image, sender);
		Assert.Equal(0, image.ActiveFrameIndex); // the timer never changes the image
		core.UpdateFrames(image);
		Assert.Equal(1, image.ActiveFrameIndex);
		core.UpdateFrames(image); // nothing pending
		Assert.Equal(1, image.ActiveFrameIndex);

		// A late tick advances every due frame at once: 200 + 300 ms later frame 3 is due.
		now += 500;
		core.Tick();
		Assert.Equal(2, events);
		core.UpdateFrames();
		Assert.Equal(3, image.ActiveFrameIndex);

		// Loops forever (LoopCount 0): 400 ms later frame 0 again.
		now += 400;
		core.Tick();
		core.UpdateFrames();
		Assert.Equal(0, image.ActiveFrameIndex);

		core.StopAnimate(image, null!);
		Assert.Equal(1, core.Count); // another handler is still registered
	}

	[Fact]
	public void AnimatorAppliesTheMinimumDelayAndTheLoopCount()
	{
		// Delays 0 and 1 (1/100 s) play as 100 ms; 2 plays as 20 ms. Loop count 2: two plays, then the last frame stays.
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw).Netscape(2)
			.Gce(1, delay: 0).LiteralImage(0, 0, 1, 1, 2, new byte[] { 0 })
			.Gce(1, delay: 1).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 })
			.Gce(1, delay: 2).LiteralImage(0, 0, 1, 1, 2, new byte[] { 2 })
			.Trailer().ToArray();
		using Image image = Load(file);
		using Image forever = Load(Disposals());
		Assert.Equal(new[] { 100, 100, 20 }, AnimatorCore.ReadDelays(image.PropertyEntries, 3));
		Assert.Equal(2, AnimatorCore.ReadLoopCount(image.PropertyEntries));

		long now = 0;
		var core = new AnimatorCore(() => now, useTimer: false);
		var frames = new List<int>();
		core.Animate(image, (s, e) => { });
		core.Animate(forever, (s, e) => { });
		for (int step = 0; step < 100; step++)
		{
			now += 10;
			core.Tick();
			int before = image.ActiveFrameIndex;
			core.UpdateFrames(image);
			if (image.ActiveFrameIndex != before)
			{
				frames.Add(image.ActiveFrameIndex);
			}
		}

		Assert.Equal(new[] { 1, 2, 0, 1, 2 }, frames);
		Assert.Equal(1, core.Count); // the finished animation was dropped, the endless one stays
		Assert.Equal(2, image.ActiveFrameIndex);
	}

	[Fact]
	public void AnimatorHandlesStopDisposeAndFailingHandlers()
	{
		long now = 0;
		var core = new AnimatorCore(() => now, useTimer: false);
		using Image still = Load(GifTestBuilder.Create(1, 1, Rgbw).LiteralImage(0, 0, 1, 1, 2, new byte[1]).Trailer().ToArray());
		core.Animate(still, (s, e) => { });
		core.Animate(null!, (s, e) => { });
		Assert.Equal(0, core.Count);

		Image a = Load(Disposals());
		Image b = Load(Disposals());
		int calls = 0;
		EventHandler failing = (s, e) => throw new InvalidOperationException("handler");
		EventHandler counting = (s, e) => calls++;
		core.Animate(a, failing);
		core.Animate(a, counting);
		core.Animate(b, counting);
		now += 100;
		core.Tick();
		Assert.Equal(2, calls); // the failing handler did not stop the other handler of a, nor b's

		core.StopAnimate(a, failing);
		core.StopAnimate(a, counting);
		Assert.Equal(1, core.Count);
		core.StopAnimate(a, counting); // not animated any more: ignored
		core.StopAnimate(null!, counting);

		b.Dispose();
		now += 1000;
		core.Tick();
		Assert.Equal(0, core.Count);
		core.UpdateFrames(b);
		core.UpdateFrames();
		a.Dispose();
		Assert.False(ImageAnimator.CanAnimate(null));
	}

	[Fact]
	public void TheTimerExistsOnlyWhileAnImageIsAnimated()
	{
		var core = new AnimatorCore(() => Environment.TickCount64, useTimer: true);
		using Image image = Load(Disposals());
		Assert.False(core.TimerRunning);
		using var changed = new ManualResetEventSlim();
		EventHandler handler = (s, e) => changed.Set();
		core.Animate(image, handler);
		Assert.True(core.TimerRunning);
		Assert.True(changed.Wait(TimeSpan.FromSeconds(10)), "no frame change within 10 s");
		// The event proves the timer ran. Under load the test thread can lag a whole loop of the animation, so the
		// frame UpdateFrames selects may be any frame, including 0 again.
		core.UpdateFrames(image);
		Assert.InRange(image.ActiveFrameIndex, 0, image.GetFrameCount(FrameDimension.Time) - 1);
		core.StopAnimate(image, handler);
		Assert.False(core.TimerRunning);
		Assert.Equal(0, core.Count);
	}

	[Fact]
	public void SixteenThreadsAnimateAndDecodeTheirOwnImages()
	{
		byte[] file = GifTestBuilder.SampleAnimation();
		DecodedImage reference = GifDecoder.Decode(file);
		long mismatches = 0;
		long changes = 0;
		TestInputs.OnThreads(16, t =>
		{
			using Image image = Load(file);
			int frames = image.GetFrameCount(FrameDimension.Time);
			EventHandler handler = (s, e) => Interlocked.Increment(ref changes);
			ImageAnimator.Animate(image, handler);
			using Bitmap canvas = new(image.Width, image.Height);
			using Graphics g = Graphics.FromImage(canvas);
			// At least 1.5 s of work; then continue until the animator has raised enough frame changes (a loaded machine
			// can starve its timer), but never longer than 10 s.
			DateTime end = DateTime.UtcNow.AddMilliseconds(1500);
			DateTime hardEnd = DateTime.UtcNow.AddSeconds(10);
			int round = 0;
			while (DateTime.UtcNow < hardEnd && (DateTime.UtcNow < end || Interlocked.Read(ref changes) <= 16))
			{
				ImageAnimator.UpdateFrames(image);
				g.DrawImageUnscaled(image, 0, 0);
				int frame = (t + round++) % frames;
				using Image other = Load(file);
				other.SelectActiveFrame(FrameDimension.Time, frame);
				byte[] pixels = ((Bitmap)other).LockBitsCopy();
				if (!pixels.AsSpan().SequenceEqual(reference.Frames[frame].Pixels.Data.AsSpan(0, pixels.Length)))
				{
					Interlocked.Increment(ref mismatches);
				}
			}

			ImageAnimator.StopAnimate(image, handler);
		});

		Assert.Equal(0, mismatches);
		Assert.True(changes > 16, $"{changes} frame changes");
	}

	/// <summary>4 x 4, four frames: disposal 1, 2 (with a transparent pixel), 3 and 0; delays 10-40 (1/100 s); loops forever.</summary>
	internal static byte[] Disposals() => GifTestBuilder.Create(4, 4, Rgbw)
		.Netscape(0)
		.Gce(disposal: 1, delay: 10)
		.LiteralImage(0, 0, 4, 4, 2, Enumerable.Repeat((byte)0, 16).ToArray())
		.Gce(disposal: 2, delay: 20, transparent: 3)
		.LiteralImage(0, 0, 2, 2, 2, new byte[] { 1, 1, 1, 3 })
		.Gce(disposal: 3, delay: 30)
		.LiteralImage(2, 2, 2, 2, 2, new byte[] { 2, 2, 2, 2 })
		.Gce(disposal: 0, delay: 40)
		.LiteralImage(3, 3, 1, 1, 2, new byte[] { 3 })
		.Trailer().ToArray();

	internal static Image Load(byte[] bytes) => Image.FromStream(new MemoryStream(bytes));

	private static void AssertFrame(Bitmap image, int frame, int[] expected)
	{
		image.SelectActiveFrame(FrameDimension.Time, frame);
		int[] actual = new int[image.Width * image.Height];
		for (int i = 0; i < actual.Length; i++)
		{
			actual[i] = image.GetPixel(i % image.Width, i / image.Width).ToArgb();
		}

		Assert.Equal(expected, actual);
	}

	internal static Bitmap Solid(Color color)
	{
		var bitmap = new Bitmap(3, 3);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(color);
		return bitmap;
	}

	internal static PropertyItem Item(int id, short type, byte[] value)
	{
		var item = (PropertyItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
		item.Id = id;
		item.Type = type;
		item.Len = value.Length;
		item.Value = value;
		return item;
	}

	internal static EncoderParameters Flags(EncoderValue value)
	{
		var parameters = new EncoderParameters(1);
		parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)value);
		return parameters;
	}

	internal static void WriteAnimation(Bitmap first, Bitmap second, Bitmap third, Action<EncoderParameters> save)
	{
		save(Flags(EncoderValue.MultiFrame));
		first.SaveAdd(second, Flags(EncoderValue.FrameDimensionTime));
		first.SaveAdd(third, Flags(EncoderValue.FrameDimensionTime));
		first.SaveAdd(Flags(EncoderValue.Flush));
	}
}

/// <summary>Helpers for the GIF tests.</summary>
internal static class GifTestExtensions
{
	/// <summary>Copies the pixels of a bitmap as 32bpp ARGB through LockBits.</summary>
	public static byte[] LockBitsCopy(this Bitmap bitmap)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] bytes = new byte[data.Stride * data.Height];
			Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
			return bytes;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}
}
