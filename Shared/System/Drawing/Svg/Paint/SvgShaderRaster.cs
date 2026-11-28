// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// Turns an <see cref="SvgSpanShader"/> (device-space spans) into a <see cref="TextureBrush"/> over a device rectangle,
/// for metafile recordings: EMF+ records hold GDI+ brushes, not engine shaders, and store the texture as PNG.
/// </summary>
internal static class SvgShaderRaster
{
	/// <summary>The largest texture, in pixels: larger areas are sampled at a lower resolution.</summary>
	private const long MaxPixels = 4L * 1024 * 1024;

	/// <summary>
	/// Renders the shader over <paramref name="deviceBounds"/> into a texture brush whose transform maps it back onto
	/// those device pixels under a world transform whose inverse is <paramref name="deviceToWorld"/>.
	/// </summary>
	/// <param name="shader">The shader.</param>
	/// <param name="deviceBounds">The device rectangle to cover.</param>
	/// <param name="deviceToWorld">The inverse of the world transform of the fill.</param>
	/// <returns>The brush, owned by the caller, or null for an empty rectangle.</returns>
	public static TextureBrush? ToTextureBrush(SvgSpanShader shader, RectangleF deviceBounds, Matrix3x2 deviceToWorld)
	{
		Rectangle rect = Rectangle.FromLTRB(
			(int)MathF.Floor(deviceBounds.Left),
			(int)MathF.Floor(deviceBounds.Top),
			(int)MathF.Ceiling(deviceBounds.Right),
			(int)MathF.Ceiling(deviceBounds.Bottom));
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return null;
		}

		float scale = (long)rect.Width * rect.Height > MaxPixels ? MathF.Sqrt(MaxPixels / ((float)rect.Width * rect.Height)) : 1f;
		int w = Math.Max(1, (int)MathF.Ceiling(rect.Width * scale));
		int h = Math.Max(1, (int)MathF.Ceiling(rect.Height * scale));
		shader.PixelOffset = 0.5f;
		// The brush keeps the bitmap (the recorder writes brush.Image): it is not disposed here; its pixels are managed
		// memory, released with it.
		Bitmap bitmap = new(w, h, PixelFormat.Format32bppPArgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
		try
		{
			uint[] full = new uint[rect.Width];
			int[] row = new int[w];
			for (int y = 0; y < h; y++)
			{
				int dy = rect.Y + Math.Min(rect.Height - 1, (int)((y + 0.5f) / scale));
				shader.GetSpan(rect.X, dy, full);
				for (int x = 0; x < w; x++)
				{
					row[x] = unchecked((int)full[Math.Min(rect.Width - 1, (int)((x + 0.5f) / scale))]);
				}

				Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), w);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		TextureBrush brush = new(bitmap, WrapMode.Clamp);
		using Matrix m = new(Matrix3x2.CreateScale(rect.Width / (float)w, rect.Height / (float)h) * Matrix3x2.CreateTranslation(rect.X, rect.Y) * deviceToWorld);
		brush.Transform = m;
		return brush;
	}
}
