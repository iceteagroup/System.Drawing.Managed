// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Provides access to the main buffered graphics context object for the application domain.
/// </summary>
public sealed class BufferedGraphicsManager
{
	private BufferedGraphicsManager()
	{
	}

	/// <summary>
	/// Gets the <see cref="BufferedGraphicsContext"/> for the current application domain.
	/// </summary>
	/// <remarks>
	/// One context per application domain (on .NET, per process), shared by every thread: its
	/// <see cref="BufferedGraphicsContext.Allocate(Graphics, Rectangle)"/> is thread-safe (a buffer still in use is never
	/// handed out twice), but one <see cref="BufferedGraphics"/> must be used by one thread at a time. Server code that
	/// renders on many threads at once can create its own contexts to keep a reusable buffer per thread.
	/// </remarks>
	public static BufferedGraphicsContext Current { get; } = new();
}
