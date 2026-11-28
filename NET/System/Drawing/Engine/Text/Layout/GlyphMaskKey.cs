// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>The key of a <see cref="GlyphMask"/>.</summary>
internal readonly struct GlyphMaskKey : IEquatable<GlyphMaskKey>
{
	private readonly long faceId;
	private readonly int glyph;
	private readonly float m11;
	private readonly float m12;
	private readonly float m21;
	private readonly float m22;
	private readonly float bold;
	private readonly float outlineSize;
	private readonly int packed;

	/// <summary>Initializes a new instance of the <see cref="GlyphMaskKey"/> struct.</summary>
	/// <param name="faceId">The face's process-unique id.</param>
	/// <param name="glyph">The glyph index.</param>
	/// <param name="linear">The linear part of the glyph-to-device transformation (its translation is ignored).</param>
	/// <param name="bold">The synthetic bold offset in device pixels (0: none).</param>
	/// <param name="subX">The horizontal sub-pixel position (0 to <see cref="GlyphMaskCache.Subpixels"/> - 1).</param>
	/// <param name="subY">The vertical sub-pixel position.</param>
	/// <param name="mode">The rasterization mode.</param>
	/// <param name="hinting">The hinting mode of the outline (<see cref="HintingMode.None"/>: scaled outline).</param>
	/// <param name="outlineSize">
	/// The size the cached outline is stored at, which <paramref name="linear"/> does not include: the pixels per em a
	/// hinted outline was grid-fitted at, or the <see cref="OpenType.GlyphOutlineCache.GetSizeBucket">size bucket</see>
	/// an unhinted outline is pre-scaled to (0: unscaled, font units). Without it, two sizes whose outlines are
	/// pre-scaled exactly to their bucket (every multiple of 1/4 px up to 128 ppem: residual scale 1) share a key.
	/// </param>
	public GlyphMaskKey(long faceId, int glyph, in Matrix3x2 linear, float bold, byte subX, byte subY, GlyphMaskMode mode, HintingMode hinting = HintingMode.None, float outlineSize = 0)
	{
		this.faceId = faceId;
		this.glyph = glyph;
		this.m11 = linear.M11;
		this.m12 = linear.M12;
		this.m21 = linear.M21;
		this.m22 = linear.M22;
		this.bold = bold;
		this.outlineSize = outlineSize;
		this.packed = subX | (subY << 8) | ((int)mode << 16) | ((int)hinting << 24);
	}

	/// <summary>Gets the key of the glyph's strike: everything but the glyph and its sub-pixel position.</summary>
	public GlyphStrikeKey Strike => new(this.faceId, this.m11, this.m12, this.m21, this.m22, this.bold, this.outlineSize, this.packed & ~0xFFFF);

	/// <summary>Gets the glyph and its sub-pixel position within the strike.</summary>
	public int GlyphInStrike => GlyphStrikeKey.GlyphKey(this.glyph, (byte)(this.packed & 0xFF), (byte)((this.packed >> 8) & 0xFF));

	/// <inheritdoc/>
	public bool Equals(GlyphMaskKey other)
		=> this.faceId == other.faceId && this.glyph == other.glyph && this.packed == other.packed
		&& this.m11.Equals(other.m11) && this.m12.Equals(other.m12) && this.m21.Equals(other.m21) && this.m22.Equals(other.m22)
		&& this.bold.Equals(other.bold) && this.outlineSize.Equals(other.outlineSize);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is GlyphMaskKey other && this.Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		uint h = (uint)this.glyph * 0x9E3779B1u;
		h ^= (uint)this.faceId * 0x85EBCA77u;
		h ^= (uint)this.packed * 0xC2B2AE3Du;
		h = (h << 13) | (h >> 19);
		h ^= (uint)MathCompat.SingleToInt32Bits(this.m11) * 0x27D4EB2Fu;
		h ^= (uint)MathCompat.SingleToInt32Bits(this.m21) * 0x165667B1u;
		h ^= (uint)(MathCompat.SingleToInt32Bits(this.m12) ^ MathCompat.SingleToInt32Bits(this.m22) ^ MathCompat.SingleToInt32Bits(this.bold));
		h ^= (uint)MathCompat.SingleToInt32Bits(this.outlineSize) * 0x9E3779B1u;
		return (int)(h ^ (h >> 15));
	}
}

/// <summary>
/// The key of a strike: the glyph masks of one face at one device transformation, synthetic bold, rasterization mode,
/// hinting and outline size (everything of a <see cref="GlyphMaskKey"/> but the glyph and its sub-pixel position).
/// </summary>
internal readonly struct GlyphStrikeKey : IEquatable<GlyphStrikeKey>
{
	private readonly long faceId;
	private readonly float m11;
	private readonly float m12;
	private readonly float m21;
	private readonly float m22;
	private readonly float bold;
	private readonly float outlineSize;
	private readonly int modes;

	/// <summary>Initializes a new instance of the <see cref="GlyphStrikeKey"/> struct.</summary>
	/// <param name="faceId">The face's process-unique id.</param>
	/// <param name="linear">The linear part of the glyph-to-device transformation.</param>
	/// <param name="bold">The synthetic bold offset in device pixels (0: none).</param>
	/// <param name="mode">The rasterization mode.</param>
	/// <param name="hinting">The hinting mode of the outline.</param>
	/// <param name="outlineSize">The size the cached outline is stored at (see <see cref="GlyphMaskKey"/>).</param>
	public GlyphStrikeKey(long faceId, in Matrix3x2 linear, float bold, GlyphMaskMode mode, HintingMode hinting, float outlineSize)
		: this(faceId, linear.M11, linear.M12, linear.M21, linear.M22, bold, outlineSize, ((int)mode << 16) | ((int)hinting << 24))
	{
	}

	internal GlyphStrikeKey(long faceId, float m11, float m12, float m21, float m22, float bold, float outlineSize, int modes)
	{
		this.faceId = faceId;
		this.m11 = m11;
		this.m12 = m12;
		this.m21 = m21;
		this.m22 = m22;
		this.bold = bold;
		this.outlineSize = outlineSize;
		this.modes = modes;
	}

	/// <summary>Returns the key of a glyph and its sub-pixel position within a strike.</summary>
	/// <param name="glyph">The glyph index (0 to 65535).</param>
	/// <param name="subX">The horizontal sub-pixel position (0 to 7).</param>
	/// <param name="subY">The vertical sub-pixel position (0 to 7).</param>
	/// <returns>The key.</returns>
	public static int GlyphKey(int glyph, byte subX, byte subY) => (glyph << 6) | ((subX & 7) << 3) | (subY & 7);

	/// <inheritdoc/>
	public bool Equals(GlyphStrikeKey other)
		=> this.faceId == other.faceId && this.modes == other.modes
		&& this.m11.Equals(other.m11) && this.m12.Equals(other.m12) && this.m21.Equals(other.m21) && this.m22.Equals(other.m22)
		&& this.bold.Equals(other.bold) && this.outlineSize.Equals(other.outlineSize);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is GlyphStrikeKey other && this.Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		uint h = (uint)this.faceId * 0x85EBCA77u;
		h ^= (uint)this.modes * 0xC2B2AE3Du;
		h = (h << 13) | (h >> 19);
		h ^= (uint)MathCompat.SingleToInt32Bits(this.m11) * 0x27D4EB2Fu;
		h ^= (uint)MathCompat.SingleToInt32Bits(this.m21) * 0x165667B1u;
		h ^= (uint)(MathCompat.SingleToInt32Bits(this.m12) ^ MathCompat.SingleToInt32Bits(this.m22) ^ MathCompat.SingleToInt32Bits(this.bold));
		h ^= (uint)MathCompat.SingleToInt32Bits(this.outlineSize) * 0x9E3779B1u;
		return (int)(h ^ (h >> 15));
	}
}
