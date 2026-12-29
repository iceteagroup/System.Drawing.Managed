// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>A compressed picture as a sample of an MP4 file.</summary>
internal readonly struct H264Picture
{
	/// <summary>Initializes a new instance of the <see cref="H264Picture"/> struct.</summary>
	/// <param name="data">The NAL units, each with its length in front. Empty for a picture that the encoder left out.</param>
	/// <param name="isKey">Whether decoding can start at the picture.</param>
	public H264Picture(byte[] data, bool isKey)
	{
		this.Data = data;
		this.IsKey = isKey;
	}

	/// <summary>Gets the NAL units, each with its length in front.</summary>
	public byte[] Data { get; }

	/// <summary>Gets a value indicating whether decoding can start at the picture.</summary>
	public bool IsKey { get; }
}
