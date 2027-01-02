// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging
{
	/// <content>Glass.</content>
	public static partial class ImageEffects
	{
		/// <summary>
		/// Lays a piece of glass over what is drawn so far: it blurs the picture, bends it at its rounded edge, and has a
		/// tint, light on its rim and a shadow.
		/// </summary>
		/// <param name="graphics">The graphics of the bitmap with the picture.</param>
		/// <param name="bounds">The glass, in world coordinates. It is drawn on whole pixels.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units; half of the height or more makes a capsule.</param>
		/// <param name="style">How it looks.</param>
		/// <remarks>
		/// The glass reads the bitmap, also outside the clip, as it is: draw what is behind it first, and all of it
		/// (<see cref="GlassStyle.Margin"/>) again before the glass is. The clip of <paramref name="graphics"/> applies to
		/// what it draws. Where there is no picture to read (a metafile, a PDF page) or the world transformation rotates or
		/// skews, only the shadow and the tint are drawn.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawGlass(Graphics graphics, RectangleF bounds, float cornerRadius, GlassStyle style)
		{
			Arguments.ThrowIfNull(graphics);
			Arguments.ThrowIfNull(style);
			if (!(cornerRadius >= 0F))
			{
				throw new ArgumentOutOfRangeException(nameof(cornerRadius));
			}

			if (!(bounds.Width > 0F) || !(bounds.Height > 0F))
			{
				return;
			}

			Matrix3x2 m = graphics.GetWorldToDevice();
			RectangleF device = DeviceBounds(bounds, m);
			if (!MathCompat.IsFinite(device.X + device.Y + device.Width + device.Height))
			{
				return;
			}

			cornerRadius = Math.Min(cornerRadius, Math.Min(bounds.Width, bounds.Height) / 2F);
			using GraphicsPath shape = new();
			if (cornerRadius > 0F)
			{
				shape.AddRoundedRectangle(bounds, new SizeF(2F * cornerRadius, 2F * cornerRadius));
			}
			else
			{
				shape.AddRectangle(bounds);
			}

			// The layer is complete before the shadow is drawn: glass does not show its own shadow.
			PixelBuffer? picture = m.M12 == 0F && m.M21 == 0F && m.M11 > 0F && m.M22 > 0F ? graphics.TargetBuffer : null;
			RectangleF visible = DeviceBounds(graphics.VisibleClipBounds, m);
			Rectangle pane = Whole(device);
			using Bitmap? layer = picture is null || !visible.IntersectsWith(pane) ? null : Glass(graphics, picture, pane, cornerRadius, style, MathF.Sqrt(m.M11 * m.M22));
			GraphicsState state = graphics.Save();
			try
			{
				graphics.CompositingMode = CompositingMode.SourceOver;
				if (style.ShadowColor.A != 0)
				{
					DropShadow(graphics, shape, style.ShadowColor, style.ShadowRadius, style.ShadowOffset);
				}

				if (layer is not null)
				{
					DrawLayer(graphics, layer, pane);
				}
				else if (picture is null && style.Tint.A != 0)
				{
					using SolidBrush tint = new(style.Tint);
					graphics.FillPath(tint, shape);
				}
			}
			finally
			{
				graphics.Restore(state);
			}
		}

		/// <summary>
		/// Returns how bright the picture is in an area, from 0 (black) to 1 (white): dark symbols are easier to read on glass
		/// over something bright, white ones over something dark.
		/// </summary>
		/// <param name="graphics">The graphics of the bitmap with the picture.</param>
		/// <param name="bounds">The area, in world coordinates.</param>
		/// <returns>The mean of the relative brightness of the pixels, or <see langword="null"/> where there is no picture.</returns>
		/// <remarks>Transparent pixels count as black. When a GPU has the pixels, the call waits for it.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		public static unsafe float? MeasureBrightness(Graphics graphics, RectangleF bounds)
		{
			Arguments.ThrowIfNull(graphics);
			RectangleF device = DeviceBounds(bounds, graphics.GetWorldToDevice());
			if (graphics.TargetBuffer is not { } picture || !MathCompat.IsFinite(device.X + device.Y + device.Width + device.Height))
			{
				return null;
			}

			Rectangle area = Rectangle.Intersect(Whole(device), new Rectangle(0, 0, picture.Width, picture.Height));
			if (area.Width <= 0 || area.Height <= 0)
			{
				return null;
			}

			if (picture.Remote is not null && PixelAccelerator.Current?.TryMeasure(picture, area) is { } measured)
			{
				return measured;
			}

			// Every pixel of a small area, and about 4000 of a large one.
			int step = Math.Max(1, (int)MathF.Sqrt(area.Width * (float)area.Height / 4096F));
			uint[] row = ArrayBuffers<uint>.Rent(area.Width);
			try
			{
				long sum = 0;
				int count = 0;
				for (int y = area.Top + (step / 2); y < area.Bottom; y += step)
				{
					PixelConverter.ToPArgb(picture.Layout, picture.Row(y), area.X, picture.Palette, row.AsSpan(0, area.Width));
					for (int x = step / 2; x < area.Width; x += step, count++)
					{
						sum += Gray(row[x]);
					}
				}

				return count == 0 ? null : sum / (255F * 256F * count);
			}
			finally
			{
				ArrayBuffers<uint>.Return(row);
			}
		}

		/// <summary>The brightness of a premultiplied pixel times 256.</summary>
		internal static uint Gray(uint c) => (((c >> 16) & 0xFF) * 54) + (((c >> 8) & 0xFF) * 183) + ((c & 0xFF) * 19);

		private static unsafe Bitmap? Glass(Graphics graphics, PixelBuffer picture, Rectangle pane, float cornerRadius, GlassStyle style, float scale)
		{
			float deviation = Math.Min(MaxBlurRadius, style.BlurRadius * scale), half = Math.Min(pane.Width, pane.Height) / 2F;
			Rectangle area = Rectangle.Intersect(Rectangle.Inflate(pane, BlurPlan.Create(deviation).Reach + 1, BlurPlan.Create(deviation).Reach + 1), new Rectangle(0, 0, picture.Width, picture.Height));
			if (half <= 0F || area.Width <= 0 || area.Height <= 0 || (long)pane.Width * pane.Height > 1 << 28)
			{
				return null;
			}

			GlassJob job = new()
			{
				Bounds = pane,
				Area = area,
				Radius = Math.Min(cornerRadius * scale, half),
				Deviation = deviation,
				Edge = Math.Min(style.EdgeWidth * scale, half),
				Depth = style.Refraction * scale,
				Highlight = Math.Min(style.Highlight, 1F),
				Saturation = style.Saturation,
				Tint = unchecked((uint)style.Tint.ToArgb()),
				Scale = scale,
			};
			Bitmap layer = new(pane.Width, pane.Height, PixelFormat.Format32bppPArgb);
			if (picture.Remote is not null && PixelAccelerator.Current?.TryGlass(picture, layer.WritableRaster, job) == true)
			{
				return layer;
			}

			uint[]? converted = null;
			BitmapData data = layer.LockBits(new Rectangle(Point.Empty, pane.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
			try
			{
				if (picture.Layout == PixelLayout.Format32bppPArgb)
				{
					fixed (byte* pixels = picture.Span)
					{
						GlassRenderer.Render(pixels + ((long)area.Y * picture.Stride) + (area.X * 4L), picture.Stride, (byte*)data.Scan0, data.Stride, job);
					}
				}
				else
				{
					converted = ArrayBuffers<uint>.Rent(checked(area.Width * area.Height));
					for (int y = 0; y < area.Height; y++)
					{
						PixelConverter.ToPArgb(picture.Layout, picture.Row(area.Y + y), area.X, picture.Palette, converted.AsSpan(y * area.Width, area.Width));
					}

					fixed (uint* pixels = converted)
					{
						GlassRenderer.Render((byte*)pixels, area.Width * 4, (byte*)data.Scan0, data.Stride, job);
					}
				}
			}
			finally
			{
				layer.UnlockBits(data);
				if (converted is not null)
				{
					ArrayBuffers<uint>.Return(converted);
				}
			}

			return layer;
		}

		private static Rectangle Whole(RectangleF r)
		{
			static int Round(float v) => (int)Math.Floor(Math.Min(Math.Max(v, -1e6F), 1e6F) + 0.5F);
			return Rectangle.FromLTRB(Round(r.Left), Round(r.Top), Round(r.Right), Round(r.Bottom));
		}
	}
}
