// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>The GDI+ <c>ColorAdjustType</c> values (same numeric values).</summary>
internal enum ColorAdjustKind
{
	/// <summary>Settings that apply to every category without settings of its own.</summary>
	Default = 0,

	/// <summary>Bitmaps (DrawImage).</summary>
	Bitmap = 1,

	/// <summary>Brush fills.</summary>
	Brush = 2,

	/// <summary>Pens.</summary>
	Pen = 3,

	/// <summary>Text.</summary>
	Text = 4,
}

/// <summary>The GDI+ <c>ColorMatrixFlag</c> values (same numeric values).</summary>
internal enum ColorMatrixFlagKind
{
	/// <summary>Every colour, greys included, goes through the colour matrix.</summary>
	Default = 0,

	/// <summary>Greys (R = G = B) are not adjusted.</summary>
	SkipGrays = 1,

	/// <summary>Greys go through the grey matrix.</summary>
	AltGrays = 2,
}

/// <summary>The GDI+ <c>ColorChannelFlag</c> values (same numeric values).</summary>
internal enum ColorChannelKind
{
	/// <summary>Cyan.</summary>
	C = 0,

	/// <summary>Magenta.</summary>
	M = 1,

	/// <summary>Yellow.</summary>
	Y = 2,

	/// <summary>Black.</summary>
	K = 3,
}

/// <summary>
/// The state of a GDI+ ImageAttributes: colour-adjustment settings per <see cref="ColorAdjustKind"/>, plus the wrap
/// mode used by DrawImage. <see cref="CreateTransform"/> resolves the settings that apply to one category into a
/// <see cref="ColorTransform"/>.
/// </summary>
/// <remarks>
/// Category fallback (GDI+ documentation, ImageAttributes::SetColorMatrix remarks): the Default settings apply to
/// every category that has no setting of its own; as soon as a category has any setting, none of the Default
/// settings apply to it. <see cref="SetNoOp"/> turns colour adjustment off for a category.
/// GDI+ parity: unverified (whether a category that had a setting and then cleared it falls back to Default again:
/// assumed yes, a category counts as "own" only while it holds a setting or a NoOp).
/// Invalid arguments throw <see cref="ArgumentException"/> (GDI+ InvalidParameter).
/// </remarks>
internal sealed class ImageAttributesState
{
	private readonly Category[] categories = new Category[5];

	/// <summary>
	/// Initializes a new instance of the <see cref="ImageAttributesState"/> class: no adjustment, wrap mode Clamp,
	/// transparent border.
	/// </summary>
	public ImageAttributesState()
	{
		for (int i = 0; i < this.categories.Length; i++)
		{
			this.categories[i] = new Category();
		}
	}

	/// <summary>Gets the wrap mode DrawImage uses at the image edges (ImageAttributes.SetWrapMode).</summary>
	public WrapModeKind WrapMode { get; private set; } = WrapModeKind.Clamp;

	/// <summary>Gets the straight ARGB border colour sampled outside the image in Clamp mode.</summary>
	public uint BorderColor { get; private set; }

	/// <summary>Sets the colour matrix (5 × 5, row-major, row vectors [R G B A 1] multiplied on the left).</summary>
	public void SetColorMatrix(ReadOnlySpan<float> matrix, ColorMatrixFlagKind flag, ColorAdjustKind type) =>
		this.SetColorMatrices(matrix, default, flag, type);

	/// <summary>Sets the colour matrix and the grey matrix (used for greys with <see cref="ColorMatrixFlagKind.AltGrays"/>).</summary>
	public void SetColorMatrices(ReadOnlySpan<float> matrix, ReadOnlySpan<float> grayMatrix, ColorMatrixFlagKind flag, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		if (matrix.Length != 25 || (uint)flag > (uint)ColorMatrixFlagKind.AltGrays)
		{
			throw new ArgumentException("Parameter is not valid.", matrix.Length != 25 ? nameof(matrix) : nameof(flag));
		}

		if (flag == ColorMatrixFlagKind.AltGrays && grayMatrix.Length != 25)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(grayMatrix));
		}

		if (!grayMatrix.IsEmpty && grayMatrix.Length != 25)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(grayMatrix));
		}

		c.Matrix = matrix.ToArray();
		c.GrayMatrix = grayMatrix.IsEmpty ? null : grayMatrix.ToArray();
		c.MatrixFlag = flag;
	}

	/// <summary>Removes the colour and grey matrices of a category.</summary>
	public void ClearColorMatrix(ColorAdjustKind type)
	{
		Category c = this.Get(type);
		c.Matrix = null;
		c.GrayMatrix = null;
		c.MatrixFlag = ColorMatrixFlagKind.Default;
	}

	/// <summary>Sets the gamma (output = input ^ gamma on R, G and B).</summary>
	/// <remarks>GDI+ parity: unverified (accepted range: gamma &gt; 0; alpha not affected).</remarks>
	public void SetGamma(float gamma, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		if (!(gamma > 0) || !MathCompat.IsFinite(gamma))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(gamma));
		}

		c.Gamma = gamma;
	}

	/// <summary>Removes the gamma of a category.</summary>
	public void ClearGamma(ColorAdjustKind type) => this.Get(type).Gamma = null;

	/// <summary>Sets the threshold (0..1): each of R, G, B becomes 255 when at or above threshold × 255, else 0.</summary>
	public void SetThreshold(float threshold, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		if (float.IsNaN(threshold))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(threshold));
		}

		c.Threshold = threshold;
	}

	/// <summary>Removes the threshold of a category.</summary>
	public void ClearThreshold(ColorAdjustKind type) => this.Get(type).Threshold = null;

	/// <summary>Sets the colour key: colours whose R, G and B each lie in [low, high] become transparent.</summary>
	public void SetColorKey(uint lowArgb, uint highArgb, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		c.KeyLow = lowArgb;
		c.KeyHigh = highArgb;
		c.HasKey = true;
	}

	/// <summary>Removes the colour key of a category.</summary>
	public void ClearColorKey(ColorAdjustKind type) => this.Get(type).HasKey = false;

	/// <summary>Sets the remap table (exact ARGB matches of OldColor become NewColor; the first matching entry wins).</summary>
	public void SetRemapTable(ReadOnlySpan<(uint OldColor, uint NewColor)> map, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		Dictionary<uint, uint> d = new Dictionary<uint, uint>(map.Length);
		foreach ((uint o, uint n) in map)
		{
			d.TryAdd(o, n);
		}

		c.Remap = d;
	}

	/// <summary>Removes the remap table of a category.</summary>
	public void ClearRemapTable(ColorAdjustKind type) => this.Get(type).Remap = null;

	/// <summary>Selects a CMYK output channel: the output is that channel's intensity as a grey level.</summary>
	public void SetOutputChannel(ColorChannelKind channel, ColorAdjustKind type)
	{
		Category c = this.Get(type);
		if ((uint)channel > (uint)ColorChannelKind.K)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(channel));
		}

		c.Channel = channel;
	}

	/// <summary>Removes the output channel of a category.</summary>
	public void ClearOutputChannel(ColorAdjustKind type) => this.Get(type).Channel = null;

	/// <summary>
	/// Records the output channel colour profile (ICC file name). The profile is kept for the API but not applied.
	/// </summary>
	/// <remarks>GDI+ parity: unverified (ICC transforms of SetOutputChannelColorProfile are not implemented).</remarks>
	public void SetOutputChannelColorProfile(string profile, ColorAdjustKind type) => this.Get(type).Profile = profile;

	/// <summary>Removes the output channel colour profile of a category.</summary>
	public void ClearOutputChannelColorProfile(ColorAdjustKind type) => this.Get(type).Profile = null;

	/// <summary>Turns colour adjustment off for a category (the Default settings do not apply to it either).</summary>
	public void SetNoOp(ColorAdjustKind type) => this.Get(type).NoOp = true;

	/// <summary>Turns colour adjustment back on for a category.</summary>
	public void ClearNoOp(ColorAdjustKind type) => this.Get(type).NoOp = false;

	/// <summary>Sets the wrap mode and border colour DrawImage uses at the image edges.</summary>
	public void SetWrapMode(WrapModeKind mode, uint borderArgb = 0)
	{
		if ((uint)mode > (uint)WrapModeKind.Clamp)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(mode));
		}

		this.WrapMode = mode;
		this.BorderColor = borderArgb;
	}

	/// <summary>Resets every setting of a category (ImageAttributes.Reset(type)).</summary>
	public void Reset(ColorAdjustKind type)
	{
		this.Get(type);
		this.categories[(int)type] = new Category();
	}

	/// <summary>Returns a deep copy.</summary>
	public ImageAttributesState Clone()
	{
		ImageAttributesState s = new ImageAttributesState { WrapMode = this.WrapMode, BorderColor = this.BorderColor };
		for (int i = 0; i < this.categories.Length; i++)
		{
			s.categories[i] = this.categories[i].Clone();
		}

		return s;
	}

	/// <summary>
	/// Resolves the settings that apply to <paramref name="type"/> (own settings, else Default, nothing with NoOp)
	/// into a transform, or returns <c>null</c> when nothing changes colours.
	/// </summary>
	public ColorTransform? CreateTransform(ColorAdjustKind type)
	{
		Category own = this.Get(type);
		Category c = own.IsSet || type == ColorAdjustKind.Default ? own : this.categories[0];
		if (c.NoOp || !c.HasAdjustment)
		{
			return null;
		}

		return new ColorTransform(c.Remap, c.HasKey, c.KeyLow, c.KeyHigh, c.Matrix, c.GrayMatrix, c.MatrixFlag, c.Gamma, c.Threshold, c.Channel);
	}

	private Category Get(ColorAdjustKind type)
	{
		if ((uint)type > (uint)ColorAdjustKind.Text)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(type));
		}

		return this.categories[(int)type];
	}

	private sealed class Category
	{
		public bool NoOp { get; set; }

		public float[]? Matrix { get; set; }

		public float[]? GrayMatrix { get; set; }

		public ColorMatrixFlagKind MatrixFlag { get; set; }

		public float? Gamma { get; set; }

		public float? Threshold { get; set; }

		public bool HasKey { get; set; }

		public uint KeyLow { get; set; }

		public uint KeyHigh { get; set; }

		public Dictionary<uint, uint>? Remap { get; set; }

		public ColorChannelKind? Channel { get; set; }

		public string? Profile { get; set; }

		public bool HasAdjustment => this.Matrix != null || this.Gamma != null || this.Threshold != null || this.HasKey || this.Remap != null || this.Channel != null;

		public bool IsSet => this.NoOp || this.HasAdjustment || this.Profile != null;

		public Category Clone()
		{
			Category c = (Category)this.MemberwiseClone();
			c.Remap = this.Remap == null ? null : new Dictionary<uint, uint>(this.Remap);
			return c;
		}
	}
}

/// <summary>
/// A resolved ImageAttributes colour pipeline for one category, applied to spans of colours. Steps, in order:
/// remap table, colour key, colour matrix (with the grey handling of <see cref="ColorMatrixFlagKind"/>), gamma,
/// threshold, output channel.
/// </summary>
/// <remarks>
/// GDI+ parity: unverified (order of the steps; matrix arithmetic in floating point with values clamped to 0..1 and
/// rounded to nearest; CMYK channel derived as C' = 1 - R, K = min(C', M', Y'), C = C' - K and shown as grey
/// 255 - C).
/// </remarks>
internal sealed class ColorTransform
{
	private readonly Dictionary<uint, uint>? remap;
	private readonly bool hasKey;
	private readonly uint keyLow;
	private readonly uint keyHigh;
	private readonly float[]? matrix;
	private readonly float[]? grayMatrix;
	private readonly ColorMatrixFlagKind flag;
	private readonly byte[]? gammaTable;
	private readonly byte[]? thresholdTable;
	private readonly ColorChannelKind? channel;

	// A matrix whose output channels each depend on their own input channel only (a diagonal matrix with a
	// translation row: the common opacity, brightness and channel-scaling forms): the matrix step as four tables of
	// 256 entries (channel × 256 + value, channels B, G, R, A), built with the matrix arithmetic itself, so they give
	// the same bytes as the float evaluation.
	private readonly byte[]? diagonal;

	// The matrix only scales alpha (an opacity matrix: identity except Matrix33, no translation): the vector paths
	// compute the alpha channel only and keep the colour channels.
	private readonly bool alphaOnly;
	private readonly float alphaScale;

	// Nothing but an opacity matrix, which keeps alpha 0.
	private readonly bool opacityOnly;

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorTransform"/> class; null or absent arguments skip their step.
	/// </summary>
	public ColorTransform(
		Dictionary<uint, uint>? remap,
		bool hasKey,
		uint keyLow,
		uint keyHigh,
		float[]? matrix,
		float[]? grayMatrix,
		ColorMatrixFlagKind flag,
		float? gamma,
		float? threshold,
		ColorChannelKind? channel)
	{
		this.remap = remap;
		this.hasKey = hasKey;
		this.keyLow = keyLow;
		this.keyHigh = keyHigh;
		this.matrix = matrix != null && !IsIdentity(matrix) ? matrix : null;
		this.grayMatrix = grayMatrix;
		this.flag = matrix == null ? ColorMatrixFlagKind.Default : flag;
		if (this.matrix == null && this.flag == ColorMatrixFlagKind.AltGrays && grayMatrix != null && !IsIdentity(grayMatrix))
		{
			// The colour matrix is the identity but greys still change.
			this.matrix = Identity();
		}

		// Work on 0..255 values: scale the translation row once (the scalar and vector paths use the same arithmetic).
		this.matrix = Prepare(this.matrix);
		this.grayMatrix = Prepare(this.grayMatrix);
		this.channel = channel;
		if (this.matrix != null && this.flag == ColorMatrixFlagKind.Default && IsDiagonal(this.matrix))
		{
			this.diagonal = new byte[4 * 256];
			for (uint v = 0; v < 256; v++)
			{
				// Each output channel depends on its own input only: one evaluation fills the four tables.
				uint c = Multiply(v * 0x01010101u, this.matrix);
				this.diagonal[v] = (byte)c;
				this.diagonal[256 + v] = (byte)(c >> 8);
				this.diagonal[512 + v] = (byte)(c >> 16);
				this.diagonal[768 + v] = (byte)(c >> 24);
			}

			float[] m = this.matrix;
			this.alphaOnly = m[0] == 1 && m[6] == 1 && m[12] == 1 && m[20] == 0 && m[21] == 0 && m[22] == 0 && m[23] == 0;
			this.alphaScale = m[18];
		}

		if (gamma is float g && g != 1)
		{
			this.gammaTable = new byte[256];
			for (int i = 0; i < 256; i++)
			{
				this.gammaTable[i] = (byte)MathCompat.Clamp(Math.Round(Math.Pow(i / 255.0, g) * 255, MidpointRounding.AwayFromZero), 0, 255);
			}
		}

		this.opacityOnly = this.alphaOnly && this.diagonal![768] == 0 && remap == null && !hasKey && channel == null && threshold == null && this.gammaTable == null;
		if (threshold is float t)
		{
			this.thresholdTable = new byte[256];
			double cut = t * 255.0;
			for (int i = 0; i < 256; i++)
			{
				this.thresholdTable[i] = i >= cut ? (byte)255 : (byte)0;
			}
		}
	}

	/// <summary>
	/// Describes a transform that only multiplies premultiplied colours: an opacity, or a matrix that replaces every colour
	/// by one and scales the alpha, as shadows do.
	/// </summary>
	/// <param name="factors">Receives the factors of red, green, blue and alpha.</param>
	/// <param name="ofAlpha">
	/// Receives whether they multiply the alpha of the pixel, for a colour that replaces its own, or each its own channel.
	/// </param>
	/// <returns><see langword="false"/> for any other transform.</returns>
	public bool TryDescribe(out System.Numerics.Vector4 factors, out bool ofAlpha)
	{
		factors = default;
		ofAlpha = false;
		if (this.matrix is not { } m || this.flag != ColorMatrixFlagKind.Default || !(m[18] >= 0 && m[18] <= 1) || m[23] != 0
			|| this.remap != null || this.hasKey || this.channel != null || this.gammaTable != null || this.thresholdTable != null)
		{
			return false;
		}

		if (this.opacityOnly)
		{
			factors = new System.Numerics.Vector4(m[18]);
			return true;
		}

		for (int row = 0; row < 4; row++)
		{
			if (m[row * 5] != 0 || m[(row * 5) + 1] != 0 || m[(row * 5) + 2] != 0 || (row < 3 && m[(row * 5) + 3] != 0))
			{
				return false;
			}
		}

		ofAlpha = true;
		factors = new System.Numerics.Vector4(Channel(m[20]), Channel(m[21]), Channel(m[22]), 1) * m[18];
		return true;

		static float Channel(float value) => (float)Math.Round(MathCompat.Clamp(value, 0F, 255F)) / 255;
	}

	/// <summary>Applies the transform to straight ARGB colours in place.</summary>
	public void Apply(Span<uint> argb)
	{
		// A colour key ends the pipeline early per pixel: keep the per-pixel form, which is also the scalar path (the
		// only one on .NET Framework). An opacity matrix has a vector path of basic operations (Mono's level too).
#if NET
		if (this.hasKey || !(SimdMath.UseVector128 || (this.alphaOnly && SimdMath.UseVector128Basic)))
#endif
		{
			for (int k = 0; k < argb.Length; k++)
			{
				argb[k] = this.Apply(argb[k]);
			}

			return;
		}

#if NET
		// Step by step over the span; the matrix step is vectorized.
		if (this.remap != null)
		{
			for (int k = 0; k < argb.Length; k++)
			{
				if (this.remap.TryGetValue(argb[k], out uint mapped))
				{
					argb[k] = mapped;
				}
			}
		}

		if (this.matrix != null)
		{
			int done = this.alphaOnly ? this.ScaleAlphaVector(argb) : this.MultiplyVector(argb);
			for (int k = done; k < argb.Length; k++)
			{
				argb[k] = this.MultiplyOne(argb[k]);
			}
		}

		if (this.gammaTable != null)
		{
			LookupSpan(argb, this.gammaTable);
		}

		if (this.thresholdTable != null)
		{
			LookupSpan(argb, this.thresholdTable);
		}

		if (this.channel != null)
		{
			for (int k = 0; k < argb.Length; k++)
			{
				argb[k] = this.Channel(argb[k]);
			}
		}
#endif
	}

	/// <summary>Applies the transform to premultiplied ARGB colours in place.</summary>
	public void ApplyPremultiplied(Span<uint> pargb)
	{
		// Unpremultiply, transform and premultiply again, each step over the whole span (the vectorized kernels give
		// the same bytes as the per-pixel ColorMath forms).
		PixelConverter.UnpremultiplyInPlace(pargb);
		this.Apply(pargb);
		PixelConverter.PremultiplyInPlace(pargb);
	}

	/// <summary>
	/// Converts pixels of a source row to premultiplied ARGB with the transform applied: the same bytes as
	/// <see cref="PixelConverter.ToArgb"/>, <see cref="Apply(Span{uint})"/> and
	/// <see cref="PixelConverter.PremultiplyInPlace"/> one after the other (the texels of a colour-adjusted DrawImage).
	/// </summary>
	public void ToAdjustedPArgb(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<uint> destination)
	{
#if NET
		if (layout == PixelLayout.Format32bppPArgb && this.opacityOnly && SimdMath.UseVector128Basic)
		{
			this.ScalePremultiplied(MemoryMarshal.Cast<byte, uint>(row).Slice(x, destination.Length), destination);
			return;
		}

#endif
		PixelConverter.ToArgb(layout, row, x, palette, destination);
		this.Apply(destination);
		PixelConverter.PremultiplyInPlace(destination);
	}

#if NET
	/// <summary>
	/// An opacity matrix on premultiplied pixels (a layer drawn with an opacity). Opaque pixels are the same straight and
	/// premultiplied, so all their channels are scaled by the opacity as the premultiplication scales them, and
	/// transparent black stays as it is; only stretches with other pixels (antialiased edges) take the three steps of
	/// <see cref="ApplyPremultiplied"/>.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void ScalePremultiplied(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		uint opacity = this.diagonal![768 + 255];
		int i = 0;
		while (i < source.Length)
		{
			int kind = Stretch(source, i, out int end);
			Span<uint> stretch = destination.Slice(i, end - i);
			if (kind == 0)
			{
				stretch.Clear();
			}
			else
			{
				source.Slice(i, end - i).CopyTo(stretch);
				if (kind == 1)
				{
					Raster.PixelMath.ScaleInPlace(stretch, opacity);
				}
				else
				{
					this.ApplyPremultiplied(stretch);
				}
			}

			i = end;
		}
	}

	/// <summary>
	/// Blends a layer over premultiplied pixels with the opacity matrix: the bytes of <see cref="ToAdjustedPArgb"/> and
	/// <see cref="Raster.PixelMath.Over(Span{uint}, ReadOnlySpan{uint})"/>, in one pass over its opaque stretches. Returns
	/// false, having drawn nothing, for other transforms.
	/// </summary>
	/// <param name="source">The premultiplied pixels of the layer.</param>
	/// <param name="destination">The premultiplied pixels drawn over.</param>
	/// <returns>Whether the layer was drawn.</returns>
	public bool TryBlendPremultiplied(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		if (!this.opacityOnly || !SimdMath.UseVector128Basic)
		{
			return false;
		}

		uint opacity = this.diagonal![768 + 255];
		Span<uint> scratch = stackalloc uint[256];
		int i = 0;
		while (i < source.Length)
		{
			int kind = Stretch(source, i, out int end);
			if (kind == 1)
			{
				Raster.PixelMath.OverWithOpacity(destination.Slice(i, end - i), source.Slice(i, end - i), opacity);
			}
			else if (kind == 2)
			{
				for (int k = i; k < end; k += scratch.Length)
				{
					Span<uint> part = scratch.Slice(0, Math.Min(scratch.Length, end - k));
					source.Slice(k, part.Length).CopyTo(part);
					this.ApplyPremultiplied(part);
					Raster.PixelMath.Over(destination.Slice(k, part.Length), part);
				}
			}

			i = end;
		}

		return true;
	}

	/// <summary>Finds the pixels from <paramref name="start"/> to <paramref name="end"/> of one kind (<see cref="Classify"/>).</summary>
	private static int Stretch(ReadOnlySpan<uint> source, int start, out int end)
	{
		const int Block = 16;
		int kind = Classify(source.Slice(start, Math.Min(Block, source.Length - start)));
		end = Math.Min(start + Block, source.Length);
		while (end < source.Length && Classify(source.Slice(end, Math.Min(Block, source.Length - end))) == kind)
		{
			end = Math.Min(end + Block, source.Length);
		}

		return kind;
	}

	/// <summary>Returns 0 for pixels that are all transparent black, 1 for pixels that are all opaque, else 2.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Classify(ReadOnlySpan<uint> pixels)
	{
		ref uint p = ref MemoryMarshal.GetReference(pixels);
		uint any = 0, all = uint.MaxValue;
		if (pixels.Length == 16)
		{
			Vector128<uint> a = Vector128.LoadUnsafe(ref p), b = Vector128.LoadUnsafe(ref p, 4), c = Vector128.LoadUnsafe(ref p, 8), d = Vector128.LoadUnsafe(ref p, 12);
			Vector128<uint> or = a | b | c | d;
			if (or == Vector128<uint>.Zero)
			{
				return 0;
			}

			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			return (a & b & c & d & alpha) == alpha ? 1 : 2;
		}

		for (int i = 0; i < pixels.Length; i++)
		{
			any |= Unsafe.Add(ref p, i);
			all &= Unsafe.Add(ref p, i);
		}

		return any == 0 ? 0 : all >= 0xFF000000u ? 1 : 2;
	}
#endif

	/// <summary>Applies the transform to one straight ARGB colour.</summary>
	public uint Apply(uint c)
	{
		if (this.remap != null && this.remap.TryGetValue(c, out uint mapped))
		{
			c = mapped;
		}

		if (this.hasKey && InKey(c, this.keyLow, this.keyHigh))
		{
			return 0;
		}

		if (this.matrix != null)
		{
			c = this.MultiplyOne(c);
		}

		if (this.gammaTable != null)
		{
			c = Lookup(c, this.gammaTable);
		}

		if (this.thresholdTable != null)
		{
			c = Lookup(c, this.thresholdTable);
		}

		if (this.channel != null)
		{
			c = this.Channel(c);
		}

		return c;
	}

	private uint Channel(uint c)
	{
		uint cc = 255 - ((c >> 16) & 0xFF);
		uint mm = 255 - ((c >> 8) & 0xFF);
		uint yy = 255 - (c & 0xFF);
		uint kk = Math.Min(cc, Math.Min(mm, yy));
		uint v = this.channel switch
		{
			ColorChannelKind.C => cc - kk,
			ColorChannelKind.M => mm - kk,
			ColorChannelKind.Y => yy - kk,
			_ => kk,
		};
		uint grey = 255 - v;
		return (c & 0xFF000000) | (grey * 0x010101);
	}

	private uint MultiplyOne(uint c)
	{
		if (this.diagonal is byte[] t)
		{
			ref byte d = ref ArrayCompat.GetDataReference(t);
			return ((uint)Unsafe.Add(ref d, 768 + (int)(c >> 24)) << 24)
				| ((uint)Unsafe.Add(ref d, 512 + (int)((c >> 16) & 0xFF)) << 16)
				| ((uint)Unsafe.Add(ref d, 256 + (int)((c >> 8) & 0xFF)) << 8)
				| Unsafe.Add(ref d, (int)(c & 0xFF));
		}

		bool gray = ((c >> 16) & 0xFF) == ((c >> 8) & 0xFF) && ((c >> 8) & 0xFF) == (c & 0xFF);
		if (!gray || this.flag == ColorMatrixFlagKind.Default)
		{
			return Multiply(c, this.matrix!);
		}

		if (this.flag == ColorMatrixFlagKind.AltGrays && this.grayMatrix != null)
		{
			return Multiply(c, this.grayMatrix);
		}

		return c;
	}

#if NET
	/// <summary>
	/// The opacity matrix (<see cref="alphaOnly"/>) on 16, 8 or 4 pixels at a time: alpha becomes a × scale rounded and
	/// clamped to 0..255 with the float arithmetic of <see cref="Multiply"/>, the colour channels are kept. Returns the
	/// number of pixels done.
	/// </summary>
	/// <remarks>
	/// The 128-bit path uses only the operations of <see cref="SimdMath.UseVector128Basic"/> (no shift, no integer
	/// multiplication), so Mono runs it too: alpha is read in place as a × 2^24 and written back the same way. The
	/// power-of-two factor changes no rounding (a × 2^24 × scale is the rounded a × scale times 2^24; it overflows to
	/// infinity only where a × scale is above 255 anyway).
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private int ScaleAlphaVector(Span<uint> argb)
	{
		float s = this.alphaScale;
		ref uint p = ref MemoryMarshal.GetReference(argb);
		int n = argb.Length;
		int k = 0;
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<float> scale = Vector512.Create(s);
			Vector512<float> half = Vector512.Create(0.5f);
			Vector512<float> max = Vector512.Create(255f);
			Vector512<uint> rgb = Vector512.Create(0x00FFFFFFu);
			for (; k + 16 <= n; k += 16)
			{
				Vector512<uint> c = Vector512.LoadUnsafe(ref p, (nuint)k);
				Vector512<float> a = SimdMath.ToSingle(Vector512.ShiftRightLogical(c, 24)) * scale;
				a = Vector512.Min(Vector512.Max(a, Vector512<float>.Zero), max);
				Vector512<uint> oa = SimdMath.ToUInt32Truncate(a + half);
				((c & rgb) | Vector512.ShiftLeft(oa, 24)).StoreUnsafe(ref p, (nuint)k);
			}
		}

		if (SimdMath.UseVector256)
		{
			Vector256<float> scale = Vector256.Create(s);
			Vector256<float> half = Vector256.Create(0.5f);
			Vector256<float> max = Vector256.Create(255f);
			Vector256<uint> rgb = Vector256.Create(0x00FFFFFFu);
			for (; k + 8 <= n; k += 8)
			{
				Vector256<uint> c = Vector256.LoadUnsafe(ref p, (nuint)k);
				Vector256<float> a = SimdMath.ToSingle(Vector256.ShiftRightLogical(c, 24)) * scale;
				a = Vector256.Min(Vector256.Max(a, Vector256<float>.Zero), max);
				Vector256<uint> oa = SimdMath.ToUInt32Truncate(a + half);
				((c & rgb) | Vector256.ShiftLeft(oa, 24)).StoreUnsafe(ref p, (nuint)k);
			}
		}

		if (SimdMath.UseVector128)
		{
			// CoreCLR's 128-bit path (ARM64): the Vector256 steps on four pixels. Mono takes the basic path below.
			Vector128<float> scale = Vector128.Create(s);
			Vector128<float> half = Vector128.Create(0.5f);
			Vector128<float> max = Vector128.Create(255f);
			Vector128<uint> rgb = Vector128.Create(0x00FFFFFFu);
			for (; k + 4 <= n; k += 4)
			{
				Vector128<uint> c = Vector128.LoadUnsafe(ref p, (nuint)k);
				Vector128<float> a = SimdMath.ToSingle(Vector128.ShiftRightLogical(c, 24)) * scale;
				a = Vector128.Min(Vector128.Max(a, Vector128<float>.Zero), max);
				Vector128<uint> oa = SimdMath.ToUInt32Truncate(a + half);
				((c & rgb) | Vector128.ShiftLeft(oa, 24)).StoreUnsafe(ref p, (nuint)k);
			}
		}

		if (SimdMath.UseVector128Basic)
		{
			Vector128<float> scale = Vector128.Create(s);
			Vector128<float> down = Vector128.Create(1f / 16777216f);
			Vector128<float> up = Vector128.Create(16777216f);
			Vector128<float> wrap = Vector128.Create(4294967296f);
			Vector128<float> signBit = Vector128.Create(2147483648f);
			Vector128<float> half = Vector128.Create(0.5f);
			Vector128<float> max = Vector128.Create(255f);
			Vector128<uint> rgb = Vector128.Create(0x00FFFFFFu);
			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			for (; k + 4 <= n; k += 4)
			{
				Vector128<uint> c = Vector128.LoadUnsafe(ref p, (nuint)k);

				// a × 2^24 read as a signed integer: negative from alpha 128 on, corrected by 2^32.
				Vector128<float> a = Vector128.ConvertToSingle((c & alpha).AsInt32());
				a += Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<float>.Zero), wrap, Vector128<float>.Zero);
				a = (a * scale) * down;
				a = Vector128.Min(Vector128.Max(a, Vector128<float>.Zero), max);

				// The rounded alpha times 2^24, back through the signed range.
				Vector128<float> oa = Vector128.ConvertToSingle(Vector128.ConvertToInt32(a + half)) * up;
				oa -= Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(oa, signBit), wrap, Vector128<float>.Zero);
				((c & rgb) | Vector128.ConvertToInt32(oa).AsUInt32()).StoreUnsafe(ref p, (nuint)k);
			}
		}

		return k;
	}

	/// <summary>The colour matrix on 16, 8 or 4 pixels at a time (structure of arrays); returns the number of pixels done.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private int MultiplyVector(Span<uint> argb)
	{
		float[] m = this.matrix!;
		float[]? gm = this.flag == ColorMatrixFlagKind.AltGrays ? this.grayMatrix : null;
		bool skipGrays = this.flag == ColorMatrixFlagKind.SkipGrays;
		ref uint p = ref MemoryMarshal.GetReference(argb);
		int k = 0;
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<uint> mask512 = Vector512.Create(0xFFu);
			for (; k + 16 <= argb.Length; k += 16)
			{
				Vector512<uint> c = Vector512.LoadUnsafe(ref p, (nuint)k);
				Vector512<uint> ri = Vector512.ShiftRightLogical(c, 16) & mask512;
				Vector512<uint> gi = Vector512.ShiftRightLogical(c, 8) & mask512;
				Vector512<uint> bi = c & mask512;
				Vector512<float> r = SimdMath.ToSingle(ri);
				Vector512<float> g = SimdMath.ToSingle(gi);
				Vector512<float> b = SimdMath.ToSingle(bi);
				Vector512<float> a = SimdMath.ToSingle(Vector512.ShiftRightLogical(c, 24));
				Vector512<uint> result = Transform512(r, g, b, a, m);
				if (skipGrays || gm != null)
				{
					Vector512<uint> gray = Vector512.Equals(ri, gi) & Vector512.Equals(gi, bi);
					if (!Vector512.EqualsAll(gray, Vector512<uint>.Zero))
					{
						result = Vector512.ConditionalSelect(gray, gm != null ? Transform512(r, g, b, a, gm) : c, result);
					}
				}

				result.StoreUnsafe(ref p, (nuint)k);
			}
		}

		Vector256<uint> mask = Vector256.Create(0xFFu);
		for (; SimdMath.UseVector256 && k + 8 <= argb.Length; k += 8)
		{
			Vector256<uint> c = Vector256.LoadUnsafe(ref p, (nuint)k);
			Vector256<uint> ri = Vector256.ShiftRightLogical(c, 16) & mask;
			Vector256<uint> gi = Vector256.ShiftRightLogical(c, 8) & mask;
			Vector256<uint> bi = c & mask;
			Vector256<float> r = SimdMath.ToSingle(ri);
			Vector256<float> g = SimdMath.ToSingle(gi);
			Vector256<float> b = SimdMath.ToSingle(bi);
			Vector256<float> a = SimdMath.ToSingle(Vector256.ShiftRightLogical(c, 24));
			Vector256<uint> result = Transform(r, g, b, a, m);
			if (skipGrays || gm != null)
			{
				Vector256<uint> gray = Vector256.Equals(ri, gi) & Vector256.Equals(gi, bi);
				if (!Vector256.EqualsAll(gray, Vector256<uint>.Zero))
				{
					result = Vector256.ConditionalSelect(gray, gm != null ? Transform(r, g, b, a, gm) : c, result);
				}
			}

			result.StoreUnsafe(ref p, (nuint)k);
		}

		Vector128<uint> mask128 = Vector128.Create(0xFFu);
		for (; k + 4 <= argb.Length; k += 4)
		{
			Vector128<uint> c = Vector128.LoadUnsafe(ref p, (nuint)k);
			Vector128<uint> ri = Vector128.ShiftRightLogical(c, 16) & mask128;
			Vector128<uint> gi = Vector128.ShiftRightLogical(c, 8) & mask128;
			Vector128<uint> bi = c & mask128;
			Vector128<float> r = SimdMath.ToSingle(ri);
			Vector128<float> g = SimdMath.ToSingle(gi);
			Vector128<float> b = SimdMath.ToSingle(bi);
			Vector128<float> a = SimdMath.ToSingle(Vector128.ShiftRightLogical(c, 24));
			Vector128<uint> result = Transform128(r, g, b, a, m);
			if (skipGrays || gm != null)
			{
				Vector128<uint> gray = Vector128.Equals(ri, gi) & Vector128.Equals(gi, bi);
				if (!Vector128.EqualsAll(gray, Vector128<uint>.Zero))
				{
					result = Vector128.ConditionalSelect(gray, gm != null ? Transform128(r, g, b, a, gm) : c, result);
				}
			}

			result.StoreUnsafe(ref p, (nuint)k);
		}

		return k;

		static Vector128<uint> Transform128(Vector128<float> r, Vector128<float> g, Vector128<float> b, Vector128<float> a, float[] m)
		{
			Vector128<uint> or = Channel4((r * m[0]) + (g * m[5]) + (b * m[10]) + (a * m[15]) + Vector128.Create(m[20]));
			Vector128<uint> og = Channel4((r * m[1]) + (g * m[6]) + (b * m[11]) + (a * m[16]) + Vector128.Create(m[21]));
			Vector128<uint> ob = Channel4((r * m[2]) + (g * m[7]) + (b * m[12]) + (a * m[17]) + Vector128.Create(m[22]));
			Vector128<uint> oa = Channel4((r * m[3]) + (g * m[8]) + (b * m[13]) + (a * m[18]) + Vector128.Create(m[23]));
			return Vector128.ShiftLeft(oa, 24) | Vector128.ShiftLeft(or, 16) | Vector128.ShiftLeft(og, 8) | ob;
		}

		static Vector128<uint> Channel4(Vector128<float> v)
		{
			v = Vector128.ConditionalSelect(Vector128.Equals(v, v), v, Vector128<float>.Zero);
			v = Vector128.Min(Vector128.Max(v, Vector128<float>.Zero), Vector128.Create(255f));
			return SimdMath.ToUInt32Truncate(v + Vector128.Create(0.5f));
		}

		static Vector256<uint> Transform(Vector256<float> r, Vector256<float> g, Vector256<float> b, Vector256<float> a, float[] m)
		{
			Vector256<uint> or = Channel8((r * m[0]) + (g * m[5]) + (b * m[10]) + (a * m[15]) + Vector256.Create(m[20]));
			Vector256<uint> og = Channel8((r * m[1]) + (g * m[6]) + (b * m[11]) + (a * m[16]) + Vector256.Create(m[21]));
			Vector256<uint> ob = Channel8((r * m[2]) + (g * m[7]) + (b * m[12]) + (a * m[17]) + Vector256.Create(m[22]));
			Vector256<uint> oa = Channel8((r * m[3]) + (g * m[8]) + (b * m[13]) + (a * m[18]) + Vector256.Create(m[23]));
			return Vector256.ShiftLeft(oa, 24) | Vector256.ShiftLeft(or, 16) | Vector256.ShiftLeft(og, 8) | ob;
		}

		static Vector512<uint> Transform512(Vector512<float> r, Vector512<float> g, Vector512<float> b, Vector512<float> a, float[] m)
		{
			Vector512<uint> or = Channel512((r * m[0]) + (g * m[5]) + (b * m[10]) + (a * m[15]) + Vector512.Create(m[20]));
			Vector512<uint> og = Channel512((r * m[1]) + (g * m[6]) + (b * m[11]) + (a * m[16]) + Vector512.Create(m[21]));
			Vector512<uint> ob = Channel512((r * m[2]) + (g * m[7]) + (b * m[12]) + (a * m[17]) + Vector512.Create(m[22]));
			Vector512<uint> oa = Channel512((r * m[3]) + (g * m[8]) + (b * m[13]) + (a * m[18]) + Vector512.Create(m[23]));
			return Vector512.ShiftLeft(oa, 24) | Vector512.ShiftLeft(or, 16) | Vector512.ShiftLeft(og, 8) | ob;
		}

		static Vector512<uint> Channel512(Vector512<float> v)
		{
			v = Vector512.ConditionalSelect(Vector512.Equals(v, v), v, Vector512<float>.Zero);
			v = Vector512.Min(Vector512.Max(v, Vector512<float>.Zero), Vector512.Create(255f));
			return SimdMath.ToUInt32Truncate(v + Vector512.Create(0.5f));
		}

		static Vector256<uint> Channel8(Vector256<float> v)
		{
			// NaN → 0; then the scalar To8: 0 below 0, 255 from 255, else round half up.
			v = Vector256.ConditionalSelect(Vector256.Equals(v, v), v, Vector256<float>.Zero);
			v = Vector256.Min(Vector256.Max(v, Vector256<float>.Zero), Vector256.Create(255f));
			return SimdMath.ToUInt32Truncate(v + Vector256.Create(0.5f));
		}
	}
#endif

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void LookupSpan(Span<uint> argb, byte[] table)
	{
		ref byte t = ref ArrayCompat.GetDataReference(table);
		ref uint p = ref MemoryMarshal.GetReference(argb);
		for (int k = 0; k < argb.Length; k++)
		{
			uint c = Unsafe.Add(ref p, k);
			Unsafe.Add(ref p, k) = (c & 0xFF000000) | ((uint)Unsafe.Add(ref t, (int)((c >> 16) & 0xFF)) << 16)
				| ((uint)Unsafe.Add(ref t, (int)((c >> 8) & 0xFF)) << 8) | Unsafe.Add(ref t, (int)(c & 0xFF));
		}
	}

	private static float[]? Prepare(float[]? m)
	{
		if (m == null)
		{
			return null;
		}

		float[] p = (float[])m.Clone();
		for (int j = 20; j < 25; j++)
		{
			p[j] *= 255f;
		}

		return p;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool InKey(uint c, uint low, uint high)
	{
		for (int shift = 0; shift <= 16; shift += 8)
		{
			uint v = (c >> shift) & 0xFF;
			if (v < ((low >> shift) & 0xFF) || v > ((high >> shift) & 0xFF))
			{
				return false;
			}
		}

		return true;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Lookup(uint c, byte[] t) =>
		(c & 0xFF000000) | ((uint)t[(c >> 16) & 0xFF] << 16) | ((uint)t[(c >> 8) & 0xFF] << 8) | t[c & 0xFF];

	private static uint Multiply(uint c, float[] m)
	{
		// Values on the 0..255 scale; the translation row was scaled by 255 in Prepare.
		float vr = (int)((c >> 16) & 0xFF);
		float vg = (int)((c >> 8) & 0xFF);
		float vb = (int)(c & 0xFF);
		float va = (int)(c >> 24);
		float r = (vr * m[0]) + (vg * m[5]) + (vb * m[10]) + (va * m[15]) + m[20];
		float g = (vr * m[1]) + (vg * m[6]) + (vb * m[11]) + (va * m[16]) + m[21];
		float b = (vr * m[2]) + (vg * m[7]) + (vb * m[12]) + (va * m[17]) + m[22];
		float a = (vr * m[3]) + (vg * m[8]) + (vb * m[13]) + (va * m[18]) + m[23];
		return (To8(a) << 24) | (To8(r) << 16) | (To8(g) << 8) | To8(b);

		static uint To8(float f)
		{
			if (!(f > 0))
			{
				return 0;
			}

			return f >= 255 ? 255u : (uint)(int)(f + 0.5f);
		}
	}

	/// <summary>
	/// Whether each output channel of the prepared matrix depends on its own input channel only, with finite entries
	/// (so that the zero terms of the float evaluation add exactly nothing).
	/// </summary>
	private static bool IsDiagonal(float[] m)
	{
		for (int row = 0; row < 5; row++)
		{
			for (int col = 0; col < 4; col++)
			{
				float v = m[(row * 5) + col];
				if (!MathCompat.IsFinite(v) || (row < 4 && row != col && v != 0))
				{
					return false;
				}
			}
		}

		return true;
	}

	private static bool IsIdentity(float[] m)
	{
		for (int i = 0; i < 25; i++)
		{
			if (m[i] != (i % 6 == 0 ? 1 : 0))
			{
				return false;
			}
		}

		return true;
	}

	private static float[] Identity()
	{
		float[] m = new float[25];
		for (int i = 0; i < 25; i += 6)
		{
			m[i] = 1;
		}

		return m;
	}
}
