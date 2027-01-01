// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging
{
	/// <summary>What <see cref="ImageEffects.GaussianBlur(Bitmap, Rectangle, float, BlurEdgeMode)"/> reads outside the blurred area.</summary>
	public enum BlurEdgeMode
	{
		/// <summary>
		/// Transparent black, as the CSS <c>blur()</c> filter of an element and SVG <c>feGaussianBlur</c> with
		/// <c>edgeMode="none"</c>: the edges of the area fade out.
		/// </summary>
		Transparent,

		/// <summary>
		/// The nearest pixel of the area, repeated, as SVG <c>edgeMode="duplicate"</c>: no faded edges (the blurred
		/// backdrop of a panel).
		/// </summary>
		Duplicate,
	}

	/// <summary>
	/// Image effects that System.Drawing does not have: a fast Gaussian blur, drop shadows and opacity masks, for the
	/// shadows, acrylic backdrops and fading groups of user interfaces drawn with System.Drawing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The blur is the Gaussian approximation of CSS and SVG: for a radius (standard deviation) of 2 or more, three
	/// successive box blurs of size <c>floor(radius × 3 × sqrt(2π) / 4 + 0.5)</c> (Filter Effects 1, feGaussianBlur);
	/// below 2, a sampled Gaussian kernel of radius <c>ceil(3 × radius)</c>. It runs in integer arithmetic on
	/// premultiplied pixels (so no colour bleeds from transparent pixels and the result stays valid premultiplied ARGB),
	/// with vector instructions where the runtime has them, and on several threads for large areas (the
	/// <see cref="AppContext"/> switch <c>System.Drawing.Managed.DisableParallelRendering</c> turns that off). The result
	/// does not depend on the vector width or on the number of threads, and its cost does not depend on the radius.
	/// </para>
	/// <para>The methods are thread-safe for different bitmaps and graphics.</para>
	/// </remarks>
	public static partial class ImageEffects
	{
		/// <summary>The largest radius (standard deviation) in pixels; larger radii blur like this one.</summary>
		public const float MaxBlurRadius = 2000F;

		/// <summary>
		/// Blurs the pixels of <paramref name="area"/> of <paramref name="bitmap"/> in place with a Gaussian of standard
		/// deviation <paramref name="radius"/> pixels, reading transparent black outside the area.
		/// </summary>
		/// <param name="bitmap">The bitmap.</param>
		/// <param name="area">The pixels to blur (clipped to the bitmap); the pixels outside are neither read nor changed.</param>
		/// <param name="radius">The standard deviation in pixels, as the CSS <c>blur()</c> radius; 0 changes nothing.</param>
		/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="radius"/> is negative or not a number.</exception>
		public static void GaussianBlur(Bitmap bitmap, Rectangle area, float radius)
			=> GaussianBlur(bitmap, area, radius, BlurEdgeMode.Transparent);

		/// <summary>
		/// Blurs the pixels of <paramref name="area"/> of <paramref name="bitmap"/> in place with a Gaussian of standard
		/// deviation <paramref name="radius"/> pixels.
		/// </summary>
		/// <param name="bitmap">The bitmap.</param>
		/// <param name="area">The pixels to blur (clipped to the bitmap); the pixels outside are neither read nor changed.</param>
		/// <param name="radius">The standard deviation in pixels, as the CSS <c>blur()</c> radius; 0 changes nothing.</param>
		/// <param name="edgeMode">What the blur reads outside the area.</param>
		/// <remarks>
		/// A 32 bpp premultiplied bitmap (<see cref="PixelFormat.Format32bppPArgb"/>, the format of drawing layers) is
		/// blurred in its own memory; other formats are converted to premultiplied ARGB and back, as
		/// <see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/> does. A format without alpha drops the
		/// alpha of the faded edges when the pixels are written back (their colour stays): use
		/// <see cref="BlurEdgeMode.Duplicate"/> for those.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException">
		/// <paramref name="radius"/> is negative or not a number, or <paramref name="edgeMode"/> is not defined.
		/// </exception>
		public static void GaussianBlur(Bitmap bitmap, Rectangle area, float radius, BlurEdgeMode edgeMode)
			=> GaussianBlur(bitmap, area, radius, edgeMode, AcceleratorMode.Default);

		/// <summary>The public blur, with the setting of the GPU package for this call.</summary>
		internal static void GaussianBlur(Bitmap bitmap, Rectangle area, float radius, BlurEdgeMode edgeMode, AcceleratorMode acceleration)
		{
			Arguments.ThrowIfNull(bitmap);
			float deviation = CheckRadius(radius, nameof(radius));
			if (edgeMode is not BlurEdgeMode.Transparent and not BlurEdgeMode.Duplicate)
			{
				throw new ArgumentOutOfRangeException(nameof(edgeMode));
			}

			Rectangle r = Rectangle.Intersect(area, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
			if (r.Width <= 0 || r.Height <= 0 || deviation == 0)
			{
				return;
			}

			if (PixelAccelerator.Current is { } remote && remote.TryBlurRemote(bitmap.WritableRaster, r, deviation, (BlurEdge)edgeMode, null, acceleration))
			{
				return;
			}

			BitmapData data = bitmap.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
			try
			{
				AcceleratorTiming timing = default;
				if (PixelAccelerator.Current?.TryBlur(new BlurJob(data.Scan0, data.Stride, r.Size, deviation, (BlurEdge)edgeMode, null), acceleration, out timing) != true)
				{
					Engine.Pixels.GaussianBlur.BlurPArgb(Pixels(data, r.Height), data.Stride, new Rectangle(0, 0, r.Width, r.Height), deviation, deviation, (BlurEdge)edgeMode);
				}

				timing.Stop();
			}
			finally
			{
				bitmap.UnlockBits(data);
			}
		}

		/// <summary>
		/// Draws the blurred shadow of <paramref name="shape"/> in <paramref name="color"/>, moved by
		/// <paramref name="offset"/>, as the CSS <c>box-shadow</c> and <c>drop-shadow()</c> do. Draw the shape itself
		/// afterwards.
		/// </summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="shape">The shape, in world coordinates of <paramref name="graphics"/>.</param>
		/// <param name="color">The shadow colour; its alpha is the opacity of the shadow.</param>
		/// <param name="blurRadius">The standard deviation of the blur, in world units; 0 draws a sharp shadow.</param>
		/// <param name="offset">The offset of the shadow, in world units.</param>
		/// <remarks>
		/// The shape is filled (with the fill mode of the path and the smoothing and pixel offset modes of
		/// <paramref name="graphics"/>) on the device, blurred there and blended over the device pixels with the clip and
		/// the compositing settings of <paramref name="graphics"/>. Only the alpha of the shape is blurred, so a shadow
		/// costs about a quarter of the blur of a coloured area of the same size. The world transformation scales the
		/// blur radius by the square root of its determinant (an average scale, for transforms that scale both axes
		/// alike) and transforms the offset like a vector. Only the part of the shadow that can reach the visible clip
		/// area is computed.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="blurRadius"/> is negative or not a number.</exception>
		public static void DropShadow(Graphics graphics, GraphicsPath shape, Color color, float blurRadius, PointF offset)
		{
			Arguments.ThrowIfNull(graphics);
			Arguments.ThrowIfNull(shape);
			float radius = CheckRadius(blurRadius, nameof(blurRadius));
			if (color.A == 0 || shape.PointCount == 0 || !MathCompat.IsFinite(offset.X) || !MathCompat.IsFinite(offset.Y))
			{
				return;
			}

			Matrix3x2 m = graphics.GetWorldToDevice();
			float deviation = Math.Min(MaxBlurRadius, radius * MathF.Sqrt(Math.Abs(m.GetDeterminant())));
			if (!MathCompat.IsFinite(deviation))
			{
				return;
			}

			if (graphics.TryDrawShadow(shape, color, radius, offset))
			{
				return;
			}

			Vector2 shift = Vector2.TransformNormal(new Vector2(offset.X, offset.Y), m);
			int pad = BlurPlan.Create(deviation).Reach + 1;

			// The device bounds of the shadow, and of what can reach the visible area.
			RectangleF bounds;
			using (Matrix toDevice = new(m.M11, m.M12, m.M21, m.M22, m.M31 + shift.X, m.M32 + shift.Y))
			{
				bounds = shape.GetBounds(toDevice);
			}

			RectangleF visible = DeviceBounds(graphics.VisibleClipBounds, m);
			if (!MathCompat.IsFinite(bounds.X + bounds.Y + bounds.Width + bounds.Height) || !MathCompat.IsFinite(visible.X + visible.Y + visible.Width + visible.Height))
			{
				return;
			}

			Rectangle region = Rectangle.Intersect(Outer(bounds, pad), Outer(visible, pad));
			if (region.Width <= 0 || region.Height <= 0)
			{
				return;
			}

			using Bitmap layer = new(region.Width, region.Height, PixelFormat.Format32bppPArgb);
			using (Graphics lg = Graphics.FromImage(layer))
			using (SolidBrush opaque = new(Color.Black))
			using (Matrix toLayer = new(m.M11, m.M12, m.M21, m.M22, m.M31 + shift.X - region.X, m.M32 + shift.Y - region.Y))
			{
				lg.Acceleration = graphics.Acceleration;
				lg.SmoothingMode = graphics.SmoothingMode;
				lg.PixelOffsetMode = graphics.PixelOffsetMode;
				lg.Transform = toLayer;
				lg.FillPath(opaque, shape);
			}

			// Blur the coverage and colour it.
			uint premultiplied = ColorMath.Premultiply(unchecked((uint)color.ToArgb()));
			if (PixelAccelerator.Current is { } remote && layer.Raster is { Remote: not null } buffer
				&& remote.TryBlurRemote(buffer, new Rectangle(0, 0, region.Width, region.Height), deviation, BlurEdge.Transparent, premultiplied, graphics.Acceleration))
			{
				DrawLayer(graphics, layer, region);
				return;
			}

			BitmapData data = layer.LockBits(new Rectangle(0, 0, region.Width, region.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
			byte[] alpha = Engine.Memory.ArrayBuffers<byte>.Rent(checked(region.Width * region.Height));
			try
			{
				Span<byte> pixels = Pixels(data, region.Height);
				AcceleratorTiming timing = default;
				if (PixelAccelerator.Current?.TryBlur(new BlurJob(data.Scan0, data.Stride, region.Size, deviation, BlurEdge.Transparent, alpha), graphics.Acceleration, out timing) != true)
				{
					Engine.Pixels.GaussianBlur.BlurAlpha(pixels, data.Stride, new Rectangle(0, 0, region.Width, region.Height), deviation, deviation, BlurEdge.Transparent, alpha);
				}

				timing.Stop();
				for (int y = 0; y < region.Height; y++)
				{
					Span<uint> row = MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * data.Stride, region.Width * 4));
					ReadOnlySpan<byte> a = alpha.AsSpan(y * region.Width, region.Width);
					for (int x = 0; x < row.Length; x++)
					{
						row[x] = PixelMath.Scale(premultiplied, a[x]);
					}
				}
			}
			finally
			{
				Engine.Memory.ArrayBuffers<byte>.Return(alpha);
				layer.UnlockBits(data);
			}

			DrawLayer(graphics, layer, region);
		}

		/// <summary>Blends a layer in device pixels: an unscaled draw at whole pixels.</summary>
		private static void DrawLayer(Graphics graphics, Bitmap layer, Rectangle region)
		{
			GraphicsState state = graphics.Save();
			try
			{
				graphics.ResetTransform();
				graphics.PageUnit = GraphicsUnit.Pixel;
				graphics.PageScale = 1F;
				Matrix3x2 rest = graphics.GetWorldToDevice();
				if (!rest.IsIdentity && Matrix3x2.Invert(rest, out Matrix3x2 inverse))
				{
					// Containers keep their own transformation: undo it.
					using Matrix undo = new(inverse.M11, inverse.M12, inverse.M21, inverse.M22, inverse.M31, inverse.M32);
					graphics.Transform = undo;
				}

				graphics.DrawImage(layer, new Rectangle(region.X, region.Y, region.Width, region.Height), 0, 0, region.Width, region.Height, GraphicsUnit.Pixel);
			}
			finally
			{
				graphics.Restore(state);
			}
		}

		/// <summary>
		/// Multiplies the pixels of <paramref name="area"/> of <paramref name="bitmap"/> by the alpha of
		/// <paramref name="mask"/> painted over the same area, as the WPF <c>OpacityMask</c> and the CSS <c>mask</c> do
		/// for a group drawn into a layer: a transparent mask hides the pixels, an opaque one keeps them.
		/// </summary>
		/// <param name="bitmap">The bitmap (a layer).</param>
		/// <param name="area">The pixels to mask (clipped to the bitmap); the pixels outside are not changed.</param>
		/// <param name="mask">
		/// The brush whose alpha masks the pixels (a gradient fades the layer), in pixel coordinates of
		/// <paramref name="bitmap"/>; only its alpha counts.
		/// </param>
		/// <remarks>
		/// Every channel of the premultiplied pixels is multiplied by the mask alpha / 255, rounded to nearest, with
		/// vector instructions where the runtime has them.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> or <paramref name="mask"/> is <see langword="null"/>.</exception>
		public static void ApplyOpacityMask(Bitmap bitmap, Rectangle area, Brush mask)
		{
			Arguments.ThrowIfNull(bitmap);
			Arguments.ThrowIfNull(mask);
			Rectangle r = Rectangle.Intersect(area, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
			if (r.Width <= 0 || r.Height <= 0)
			{
				return;
			}

			using Bitmap alpha = new(r.Width, r.Height, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(alpha))
			{
				g.TranslateTransform(-r.X, -r.Y);
				g.FillRectangle(mask, r);
			}

			if (r.Size == bitmap.Size && TryMaskRemote(bitmap.WritableRaster, alpha.WritableRaster))
			{
				return;
			}

			BitmapData m = alpha.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
			try
			{
				BitmapData data = bitmap.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
				try
				{
					Span<byte> pixels = Pixels(data, r.Height);
					Span<byte> maskPixels = Pixels(m, r.Height);
					for (int y = 0; y < r.Height; y++)
					{
						PixelMath.MultiplyByAlpha(
							MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * data.Stride, r.Width * 4)),
							MemoryMarshal.Cast<byte, uint>(maskPixels.Slice(y * m.Stride, r.Width * 4)));
					}
				}
				finally
				{
					bitmap.UnlockBits(data);
				}
			}
			finally
			{
				alpha.UnlockBits(m);
			}
		}

		/// <summary>Masks pixels that the GPU has without a copy to memory, which would wait for it.</summary>
		private static bool TryMaskRemote(PixelBuffer buffer, PixelBuffer mask)
			=> buffer.Remote is not null && buffer.Layout is PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb
				&& PixelAccelerator.Current?.TryOpen(buffer, new Rectangle(0, 0, buffer.Width, buffer.Height), AcceleratorMode.Default)?.TryKeepInside(mask) == true;

		private static float CheckRadius(float radius, string name)
		{
			if (!(radius >= 0))
			{
				throw new ArgumentOutOfRangeException(name, radius, "The radius must be 0 or more.");
			}

			return Math.Min(radius, MaxBlurRadius);
		}

		/// <summary>The rows of locked pixels (32 bpp, top-down) as one span.</summary>
		private static unsafe Span<byte> Pixels(BitmapData data, int height)
			=> new((void*)data.Scan0, checked((data.Stride * (height - 1)) + (data.Width * 4)));

		/// <summary>The device bounding box of a rectangle in world coordinates.</summary>
		private static RectangleF DeviceBounds(RectangleF world, Matrix3x2 m)
		{
			Vector2 a = Vector2.Transform(new Vector2(world.Left, world.Top), m);
			Vector2 b = Vector2.Transform(new Vector2(world.Right, world.Top), m);
			Vector2 c = Vector2.Transform(new Vector2(world.Left, world.Bottom), m);
			Vector2 d = Vector2.Transform(new Vector2(world.Right, world.Bottom), m);
			Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
			Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
			return RectangleF.FromLTRB(min.X, min.Y, max.X, max.Y);
		}

		/// <summary>The whole pixels that cover <paramref name="r"/>, widened by <paramref name="pad"/> on each side.</summary>
		private static Rectangle Outer(RectangleF r, int pad)
		{
			const float Limit = 1 << 24;
			float left = Math.Max(-Limit, MathF.Floor(r.Left) - pad);
			float top = Math.Max(-Limit, MathF.Floor(r.Top) - pad);
			float right = Math.Min(Limit, MathF.Ceiling(r.Right) + pad);
			float bottom = Math.Min(Limit, MathF.Ceiling(r.Bottom) + pad);
			return right > left && bottom > top ? Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom) : Rectangle.Empty;
		}
	}
}
