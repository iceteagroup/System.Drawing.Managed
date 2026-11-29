// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates the data that makes up a <see cref="Region"/> object.
/// This class cannot be inherited.
/// </summary>
public sealed class RegionData
{
	internal RegionData(byte[] data)
	{
		this.Data = data;
	}

	/// <summary>
	/// Gets or sets an array of bytes that specify the <see cref="Region"/> object.
	/// </summary>
	public byte[] Data
	{
		get;
		set;
	}
}
