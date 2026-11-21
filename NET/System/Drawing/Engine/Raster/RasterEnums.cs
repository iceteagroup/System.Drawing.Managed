// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Raster;

/// <summary>Mirror of the GDI+ <c>PixelOffsetMode</c> enumeration (same numeric values).</summary>
internal enum PixelOffsetMode
{
	/// <summary>Invalid mode.</summary>
	Invalid = -1,

	/// <summary>Default: same as <see cref="None"/>.</summary>
	Default = 0,

	/// <summary>High speed: same as <see cref="None"/>.</summary>
	HighSpeed = 1,

	/// <summary>High quality: same as <see cref="Half"/>.</summary>
	HighQuality = 2,

	/// <summary>No offset: pixel centres are at integer coordinates.</summary>
	None = 3,

	/// <summary>Pixels are offset by half a unit: pixel centres are at integer + 0.5 coordinates.</summary>
	Half = 4,
}

/// <summary>Mirror of the GDI+ <c>CompositingMode</c> enumeration (same numeric values).</summary>
internal enum CompositingMode
{
	/// <summary>The source is blended over the destination.</summary>
	SourceOver = 0,

	/// <summary>The source replaces the destination (lerped by the coverage on antialiased edges).</summary>
	SourceCopy = 1,
}

/// <summary>Mirror of the GDI+ <c>CompositingQuality</c> enumeration (same numeric values).</summary>
internal enum CompositingQuality
{
	/// <summary>Invalid quality.</summary>
	Invalid = -1,

	/// <summary>Default quality: 8-bit premultiplied blending in gamma (sRGB) space.</summary>
	Default = 0,

	/// <summary>High speed: same arithmetic as <see cref="Default"/>.</summary>
	HighSpeed = 1,

	/// <summary>High quality: blends in linear light like <see cref="GammaCorrected"/>.</summary>
	HighQuality = 2,

	/// <summary>Blends in linear light (colours are converted from sRGB, blended, converted back).</summary>
	GammaCorrected = 3,

	/// <summary>Assumes linear values: same arithmetic as <see cref="Default"/>.</summary>
	AssumeLinear = 4,
}

/// <summary>Mirror of the GDI+ <c>CombineMode</c> enumeration (same numeric values), used by region operations.</summary>
internal enum CombineMode
{
	/// <summary>The result is the other region.</summary>
	Replace = 0,

	/// <summary>The result is the intersection.</summary>
	Intersect = 1,

	/// <summary>The result is the union.</summary>
	Union = 2,

	/// <summary>The result is the symmetric difference.</summary>
	Xor = 3,

	/// <summary>The result is this region minus the other region.</summary>
	Exclude = 4,

	/// <summary>The result is the other region minus this region.</summary>
	Complement = 5,
}
