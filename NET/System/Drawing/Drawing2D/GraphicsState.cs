// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents the state of a <see cref="Graphics"/> object. This object is returned by a call to the
/// <see cref="Graphics.Save"/> method. This class cannot be inherited.
/// </summary>
public sealed class GraphicsState : MarshalByRefObject
{
	internal GraphicsState()
	{
	}
}
