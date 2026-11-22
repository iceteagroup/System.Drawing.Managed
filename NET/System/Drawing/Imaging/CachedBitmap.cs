// Copyright (c) Ice Tea Group LLC.

#if NET
using System.Threading;

namespace System.Drawing.Imaging;

/// <summary>
/// A copy of a <see cref="Bitmap"/> prepared for fast drawing with <see cref="Graphics.DrawCachedBitmap"/>.
/// </summary>
/// <remarks>
/// GDI+ stores the image in the format of the device of the <see cref="Graphics"/> given to the constructor; SDM keeps
/// a premultiplied 32 bits-per-pixel copy, which its compositor draws without conversion. Later changes to the
/// bitmap are not seen.
/// </remarks>
public sealed class CachedBitmap : IDisposable
{
	private Bitmap? bitmap;

	/// <summary>Initializes a new instance of the <see cref="CachedBitmap"/> class.</summary>
	/// <param name="bitmap">The bitmap to copy.</param>
	/// <param name="graphics">The graphics the copy is prepared for.</param>
	/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> or <paramref name="graphics"/> is <see langword="null"/>.</exception>
	public CachedBitmap(Bitmap bitmap, Graphics graphics)
	{
		Arguments.ThrowIfNull(bitmap);
		Arguments.ThrowIfNull(graphics);
		this.bitmap = bitmap.Clone(new Rectangle(0, 0, bitmap.Width, bitmap.Height), PixelFormat.Format32bppPArgb);
	}

	/// <summary>Finalizes an instance of the <see cref="CachedBitmap"/> class.</summary>
	~CachedBitmap() => this.Dispose(false);

	/// <summary>Gets the copy, or <see langword="null"/> once disposed.</summary>
	internal Bitmap? Bitmap => Volatile.Read(ref this.bitmap);

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	private void Dispose(bool disposing)
	{
		Bitmap? copy = Interlocked.Exchange(ref this.bitmap, null);
		if (disposing)
		{
			copy?.Dispose();
		}
	}
}
#endif
