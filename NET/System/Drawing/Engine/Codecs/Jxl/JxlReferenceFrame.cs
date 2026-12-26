// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>A decoded frame later ones refer to.</summary>
internal sealed class JxlReferenceFrame
{
	/// <summary>Creates a reference frame.</summary>
	/// <param name="planes">The color planes and those of the extra channels; they aren't changed any more.</param>
	/// <param name="isBeforeColorTransform">Whether the colors weren't transformed to the color encoding of the image.</param>
	public JxlReferenceFrame(JxlPlane[] planes, bool isBeforeColorTransform)
	{
		this.Planes = planes;
		this.IsBeforeColorTransform = isBeforeColorTransform;
	}

	/// <summary>Gets the color planes and those of the extra channels.</summary>
	public JxlPlane[] Planes { get; }

	/// <summary>Gets a value indicating whether the colors weren't transformed to the color encoding of the image.</summary>
	public bool IsBeforeColorTransform { get; }

	/// <summary>Gets the width.</summary>
	public int Width => this.Planes[0].Width;

	/// <summary>Gets the height.</summary>
	public int Height => this.Planes[0].Height;
}
