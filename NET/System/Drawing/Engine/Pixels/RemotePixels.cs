// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// The pixels of a <see cref="PixelBuffer"/> while the memory of a GPU holds them
/// (<see cref="PixelBuffer.MoveOut"/>). The first access to the pixels brings them back.
/// </summary>
internal abstract class RemotePixels
{
	/// <summary>
	/// Writes every pixel that differs from the memory of the buffer into <see cref="PixelBuffer.HomeSpan"/>, and gives
	/// the buffer back with <see cref="PixelBuffer.MoveIn"/>. Does nothing when another thread has done it.
	/// </summary>
	public abstract void Fetch();

	/// <summary>Waits until everything is drawn. The pixels stay where they are.</summary>
	public abstract void Finish();

	/// <summary>Moves the pixels of an area within it.</summary>
	/// <returns><see langword="false"/> when nothing changed.</returns>
	public abstract bool TryMove(Rectangle area, int dx, int dy);

	/// <summary>Forgets the pixels: the buffer is no longer used.</summary>
	public abstract void Drop();
}
