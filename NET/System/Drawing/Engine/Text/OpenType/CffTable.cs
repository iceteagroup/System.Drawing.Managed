// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>CFF </c> and <c>CFF2</c> tables (Adobe TN #5176, TN #5177, OpenType CFF2): Top DICT, charset, encoding,
/// CharStrings, global and local subroutines, CID-keyed fonts with FDArray and FDSelect formats 0/3/4, and a Type 2
/// charstring interpreter. CFF2 glyphs are rendered at the instance of <see cref="SetVariation"/> (the blend deltas of
/// the charstrings weighted by the region scalars of the VariationStore), else at the default instance.
/// </summary>
/// <remarks>
/// The blend operators of the Private DICTs keep their default values: they only vary hint values (BlueValues, stem
/// widths), which SDM does not use for CFF outlines.
/// </remarks>
internal sealed class CffTable
{
	/// <summary>
	/// PostScript StandardEncoding as SIDs (TN #5176 appendix B), used to resolve the <c>seac</c> form of endchar.
	/// </summary>
	private static readonly ushort[] StandardEncodingSids = BuildStandardEncoding();

	private readonly ReadOnlyMemory<byte> data;
	private readonly CffIndex charStrings;
	private readonly CffIndex globalSubrs;
	private readonly CffIndex strings;
	private readonly CffPrivate[] privates;
	private readonly int fdSelectOffset;
	private readonly int charsetOffset;
	private readonly int encodingOffset;
	private readonly int[] regionCounts;
	private readonly Matrix3x2 topMatrix;
	private readonly bool hasTopMatrix;
	private readonly int unitsPerEm;

	// The offset of the CFF2 ItemVariationStore (after its length field), or -1.
	private int variationStoreOffset = -1;

	// The scalar of each region of each ItemVariationData (indexed by vsindex) at the instance of SetVariation, or null
	// for the default instance.
	private double[][]? blendScalars;
	private int[]? charset;
	private Dictionary<int, int>? sidToGlyph;

	private CffTable(ReadOnlyMemory<byte> data, bool cff2, CffIndex charStrings, CffIndex globalSubrs, CffIndex strings, CffPrivate[] privates, int fdSelect, int charset, int encoding, int[] regions, double[]? fontMatrix, int unitsPerEm)
	{
		this.data = data;
		this.IsCff2 = cff2;
		this.charStrings = charStrings;
		this.globalSubrs = globalSubrs;
		this.strings = strings;
		this.privates = privates;
		this.fdSelectOffset = fdSelect;
		this.charsetOffset = charset;
		this.encodingOffset = encoding;
		this.regionCounts = regions;
		this.hasTopMatrix = fontMatrix is { Length: 6 };
		this.topMatrix = this.hasTopMatrix ? ToMatrix(fontMatrix!) : new Matrix3x2(0.001F, 0, 0, 0.001F, 0, 0);
		this.unitsPerEm = unitsPerEm;
		if (charStrings.Count == 0)
		{
			throw BigEndian.Invalid("The CFF table has no glyphs.");
		}
	}

	/// <summary>Gets a value indicating whether this is a CFF2 table.</summary>
	public bool IsCff2 { get; }

	/// <summary>Gets a value indicating whether the font is CID-keyed (has ROS / FDArray).</summary>
	public bool IsCidKeyed { get; private init; }

	/// <summary>Gets the PostScript font name (CFF only).</summary>
	public string? FontName { get; private init; }

	/// <summary>Gets the number of glyphs (CharStrings count).</summary>
	public int GlyphCount => this.charStrings.Count;

	/// <summary>Gets the number of font dicts (1 unless CID-keyed or CFF2 with several FDs).</summary>
	public int FontDictCount => this.privates.Length;

	/// <summary>Gets the font bounding box from the Top DICT (CFF only).</summary>
	public RectangleF FontBBox { get; private init; }

	/// <summary>Parses a <c>CFF </c> or <c>CFF2</c> table.</summary>
	/// <param name="table">The table bytes.</param>
	/// <param name="cff2">Whether this is CFF2.</param>
	/// <param name="unitsPerEm">The head unitsPerEm, used with a non-default FontMatrix.</param>
	public static CffTable Parse(ReadOnlySpan<byte> table, bool cff2, int unitsPerEm)
		=> Parse((ReadOnlyMemory<byte>)table.ToArray(), cff2, unitsPerEm);

	/// <summary>
	/// Parses a <c>CFF </c> or <c>CFF2</c> table over the font data without copying it (the charstrings of a CJK font
	/// are most of the file: with a mapped file they stay in the shared mapping).
	/// </summary>
	/// <param name="table">The table bytes, kept by the table.</param>
	/// <param name="cff2">Whether this is CFF2.</param>
	/// <param name="unitsPerEm">The head unitsPerEm, used with a non-default FontMatrix.</param>
	public static CffTable Parse(ReadOnlyMemory<byte> table, bool cff2, int unitsPerEm)
		=> cff2 ? ParseCff2(table, unitsPerEm) : ParseCff(table, unitsPerEm);

	/// <summary>Returns the font dict index used by <paramref name="glyph"/>.</summary>
	public int GetFontDictIndex(int glyph)
	{
		if (this.privates.Length <= 1 || this.fdSelectOffset <= 0)
		{
			return 0;
		}

		ReadOnlySpan<byte> d = this.data.Span;
		int o = this.fdSelectOffset;
		int format = BigEndian.U8(d, o);
		int fd;
		switch (format)
		{
			case 0:
				fd = BigEndian.U8(d, o + 1 + glyph);
				break;

			case 3:
			case 4:
			{
				bool wide = format == 4;
				int nRanges = wide ? (int)Math.Min(BigEndian.U32(d, o + 1), int.MaxValue) : BigEndian.U16(d, o + 1);
				int rangeSize = wide ? 6 : 3;
				int ranges = o + (wide ? 5 : 3);
				fd = -1;
				int lo = 0, hi = nRanges - 1;
				while (lo <= hi)
				{
					int mid = (lo + hi) >> 1;
					int r = ranges + (mid * rangeSize);
					long first = wide ? BigEndian.U32(d, r) : BigEndian.U16(d, r);
					long next = wide ? BigEndian.U32(d, r + rangeSize) : BigEndian.U16(d, r + rangeSize);
					if (glyph < first)
					{
						hi = mid - 1;
					}
					else if (glyph >= next)
					{
						lo = mid + 1;
					}
					else
					{
						fd = wide ? BigEndian.U16(d, r + 4) : BigEndian.U8(d, r + 2);
						break;
					}
				}

				break;
			}

			default:
				throw BigEndian.Invalid("Unknown FDSelect format.");
		}

		return (uint)fd < (uint)this.privates.Length ? fd : throw BigEndian.Invalid("FDSelect index out of range.");
	}

	/// <summary>
	/// Returns the SID (name-keyed fonts) or CID (CID-keyed fonts) of <paramref name="glyph"/> from the charset, or -1.
	/// </summary>
	public int GetGlyphSidOrCid(int glyph)
	{
		int[] map = this.charset ??= this.ParseCharset();
		return (uint)glyph < (uint)map.Length ? map[glyph] : -1;
	}

	/// <summary>Returns the glyph whose charset SID/CID is <paramref name="sidOrCid"/>, or -1.</summary>
	public int GetGlyphForSidOrCid(int sidOrCid)
	{
		if (this.sidToGlyph is null)
		{
			int[] map = this.charset ??= this.ParseCharset();
			var dict = new Dictionary<int, int>(map.Length);
			for (int g = map.Length - 1; g >= 0; g--)
			{
				dict[map[g]] = g;
			}

			this.sidToGlyph = dict;
		}

		return this.sidToGlyph.TryGetValue(sidOrCid, out int glyph) ? glyph : -1;
	}

	/// <summary>Returns the custom glyph name (SIDs from 391, from the String INDEX), or <see langword="null"/>.</summary>
	public string? GetGlyphName(int glyph)
	{
		if (this.IsCff2 || this.IsCidKeyed)
		{
			return null;
		}

		int sid = this.GetGlyphSidOrCid(glyph);
		if (sid == 0)
		{
			return ".notdef";
		}

		int custom = sid - 391;
		return custom >= 0 && custom < this.strings.Count ? RuntimeCompat.Latin1.GetString(this.strings.Get(custom)) : null;
	}

	/// <summary>
	/// Returns the glyph of character code <paramref name="code"/> in the font's built-in encoding (standard or
	/// custom; the predefined Expert encoding is not supported), or 0.
	/// </summary>
	public int GetGlyphForCode(int code)
	{
		if (this.IsCff2 || this.IsCidKeyed || (uint)code > 255)
		{
			return 0;
		}

		if (this.encodingOffset == 0)
		{
			int sid = StandardEncodingSids[code];
			return sid == 0 ? 0 : Math.Max(0, this.GetGlyphForSidOrCid(sid));
		}

		if (this.encodingOffset == 1)
		{
			return 0;
		}

		ReadOnlySpan<byte> d = this.data.Span;
		int o = this.encodingOffset;
		int format = BigEndian.U8(d, o);
		int glyph = 0;
		if ((format & 0x7F) == 0)
		{
			int n = BigEndian.U8(d, o + 1);
			for (int i = 0; i < n; i++)
			{
				if (BigEndian.U8(d, o + 2 + i) == code)
				{
					return i + 1;
				}
			}

			o += 2 + n;
		}
		else if ((format & 0x7F) == 1)
		{
			int n = BigEndian.U8(d, o + 1);
			int g = 1;
			for (int i = 0; i < n; i++)
			{
				int first = BigEndian.U8(d, o + 2 + (2 * i));
				int left = BigEndian.U8(d, o + 3 + (2 * i));
				if (code >= first && code <= first + left)
				{
					return g + (code - first);
				}

				g += left + 1;
			}

			o += 2 + (2 * n);
		}
		else
		{
			throw BigEndian.Invalid("Unknown CFF encoding format.");
		}

		if ((format & 0x80) != 0)
		{
			int sups = BigEndian.U8(d, o);
			for (int i = 0; i < sups; i++)
			{
				if (BigEndian.U8(d, o + 1 + (3 * i)) == code)
				{
					glyph = Math.Max(0, this.GetGlyphForSidOrCid(BigEndian.U16(d, o + 2 + (3 * i))));
				}
			}
		}

		return glyph;
	}

	/// <summary>
	/// Interprets the charstring of <paramref name="glyph"/> and emits the outline in font units into
	/// <paramref name="sink"/>. Returns the advance width found in the charstring (CFF), or <see langword="null"/>.
	/// </summary>
	/// <exception cref="InvalidDataException">The charstring is malformed or exceeds a limit.</exception>
	public double? Decompose(int glyph, IPathSink sink)
	{
		IPathSink target = sink;
		TransformingSink? transforming = null;
		CffPrivate priv = this.privates[this.GetFontDictIndex(glyph)];
		Matrix3x2 matrix = this.topMatrix;
		if (priv.FontMatrix is { Length: 6 } fm)
		{
			// A Font DICT's FontMatrix is concatenated with the Top DICT's only when the Top DICT has one; with the Top
			// DICT's default (0.001) it applies alone. CID-keyed fonts whose FDArray matrix is 1/unitsPerEm (GNU Unifont:
			// unitsPerEm 64 and 1/64) would otherwise be 1000 times smaller than their own bounds (WPF NT,
			// docs/sdm-issues/cid-font-matrix.md).
			matrix = this.hasTopMatrix ? ToMatrix(fm) * this.topMatrix : ToMatrix(fm);
		}

		matrix *= this.unitsPerEm;
		if (!IsNearIdentity(matrix))
		{
			transforming = new TransformingSink(sink, matrix);
			target = transforming;
		}

		var interpreter = new CharStringInterpreter(this, target);
		interpreter.Run(glyph, 0, 0, 0);
		return interpreter.Width;
	}

	private static Matrix3x2 ToMatrix(double[] m) => new((float)m[0], (float)m[1], (float)m[2], (float)m[3], (float)m[4], (float)m[5]);

	private static bool IsNearIdentity(Matrix3x2 m)
		=> Math.Abs(m.M11 - 1) < 1e-4 && Math.Abs(m.M22 - 1) < 1e-4 && Math.Abs(m.M12) < 1e-6 && Math.Abs(m.M21) < 1e-6
			&& Math.Abs(m.M31) < 1e-3 && Math.Abs(m.M32) < 1e-3;

	private static CffTable ParseCff(ReadOnlyMemory<byte> data, int unitsPerEm)
	{
		ReadOnlySpan<byte> d = data.Span;
		int major = BigEndian.U8(d, 0);
		int hdrSize = BigEndian.U8(d, 2);
		if (major != 1 || hdrSize < 4)
		{
			throw BigEndian.Invalid("Unsupported CFF version.");
		}

		CffIndex names = CffIndex.Read(data, hdrSize, false);
		CffIndex topDicts = CffIndex.Read(data, names.End, false);
		CffIndex strings = CffIndex.Read(data, topDicts.End, false);
		CffIndex globalSubrs = CffIndex.Read(data, strings.End, false);
		if (topDicts.Count < 1)
		{
			throw BigEndian.Invalid("The CFF table has no Top DICT.");
		}

		CffDict top = CffDict.Parse(topDicts.Get(0), false);
		if (top.GetInt(1206, 2) != 2)
		{
			throw new NotSupportedException("Only Type 2 charstrings are supported.");
		}

		int charStringsOffset = top.GetInt(17, 0);
		if (charStringsOffset <= 0)
		{
			throw BigEndian.Invalid("The CFF table has no CharStrings.");
		}

		CffIndex charStrings = CffIndex.Read(data, charStringsOffset, false);
		bool cid = top.Has(1230);
		CffPrivate[] privates;
		int fdSelect = 0;
		if (cid)
		{
			int fdArrayOffset = top.GetInt(1236, 0);
			fdSelect = top.GetInt(1237, 0);
			if (fdArrayOffset <= 0 || fdSelect <= 0)
			{
				throw BigEndian.Invalid("CID-keyed CFF without FDArray/FDSelect.");
			}

			privates = ReadFdArray(data, fdArrayOffset, false);
		}
		else
		{
			privates = [ReadPrivate(data, top, false)];
		}

		double[]? bbox = top.Get(5);
		string? fontName = names.Count > 0 ? RuntimeCompat.Latin1.GetString(names.Get(0)) : null;
		double[]? fm = top.Get(1207);
		return new CffTable(data, false, charStrings, globalSubrs, strings, privates, fdSelect, top.GetInt(15, 0), top.GetInt(16, 0), [], fm, unitsPerEm)
		{
			IsCidKeyed = cid,
			FontName = fontName,
			FontBBox = bbox is { Length: 4 } ? RectangleF.FromLTRB((float)bbox[0], (float)bbox[1], (float)bbox[2], (float)bbox[3]) : RectangleF.Empty,
		};
	}

	private static CffTable ParseCff2(ReadOnlyMemory<byte> data, int unitsPerEm)
	{
		ReadOnlySpan<byte> d = data.Span;
		int major = BigEndian.U8(d, 0);
		int hdrSize = BigEndian.U8(d, 2);
		int topLength = BigEndian.U16(d, 3);
		if (major != 2 || hdrSize < 5)
		{
			throw BigEndian.Invalid("Unsupported CFF2 version.");
		}

		CffDict top = CffDict.Parse(BigEndian.Slice(d, hdrSize, topLength), true);
		CffIndex globalSubrs = CffIndex.Read(data, hdrSize + topLength, true);
		int charStringsOffset = top.GetInt(17, 0);
		int fdArrayOffset = top.GetInt(1236, 0);
		if (charStringsOffset <= 0 || fdArrayOffset <= 0)
		{
			throw BigEndian.Invalid("The CFF2 table has no CharStrings or FDArray.");
		}

		CffIndex charStrings = CffIndex.Read(data, charStringsOffset, true);
		int vstore = top.GetInt(24, 0);
		int[] regions = vstore > 0 ? ReadRegionCounts(d, vstore + 2) : [];
		CffPrivate[] privates = ReadFdArray(data, fdArrayOffset, true, regions);
		return new CffTable(data, true, charStrings, globalSubrs, default, privates, top.GetInt(1237, 0), 0, 0, regions, top.Get(1207), unitsPerEm)
		{
			IsCidKeyed = false,
			variationStoreOffset = vstore > 0 ? vstore + 2 : -1,
		};
	}

	/// <summary>
	/// Sets the instance the CFF2 charstrings are rendered at: each blend adds its deltas weighted by the scalars of
	/// the regions of the current vsindex (OpenType CFF2 "blend"; Font Variations, "Item variation store").
	/// </summary>
	/// <param name="variation">The instance.</param>
	/// <remarks>Without a VariationStore (or for CFF) nothing changes. Call before the table is used.</remarks>
	public void SetVariation(FontVariation variation)
	{
		if (!this.IsCff2 || this.variationStoreOffset < 0)
		{
			return;
		}

		ReadOnlySpan<byte> d = this.data.Span;
		int ivs = this.variationStoreOffset;
		long regionList = ivs + (long)BigEndian.U32(d, ivs + 2);
		if (!BigEndian.InRange(d, regionList, 4))
		{
			throw BigEndian.Truncated();
		}

		int axisCount = BigEndian.U16(d, (int)regionList);
		int regionCount = BigEndian.U16(d, (int)regionList + 2);
		if (!BigEndian.InRange(d, regionList + 4, (long)regionCount * axisCount * 6))
		{
			throw BigEndian.Truncated();
		}

		Span<float> start = stackalloc float[axisCount];
		Span<float> peak = stackalloc float[axisCount];
		Span<float> end = stackalloc float[axisCount];
		var scalars = new double[this.regionCounts.Length][];
		for (int i = 0; i < scalars.Length; i++)
		{
			int at = (int)(ivs + (long)BigEndian.U32(d, ivs + 8 + (4 * i)));
			int count = this.regionCounts[i];
			if (!BigEndian.InRange(d, at + 6, 2L * count))
			{
				throw BigEndian.Truncated();
			}

			scalars[i] = new double[count];
			for (int k = 0; k < count; k++)
			{
				int region = BigEndian.U16(d, at + 6 + (2 * k));
				if (region >= regionCount)
				{
					continue;
				}

				int r = (int)regionList + 4 + (region * axisCount * 6);
				for (int a = 0; a < axisCount; a++)
				{
					start[a] = BigEndian.F2Dot14(d, r + (6 * a));
					peak[a] = BigEndian.F2Dot14(d, r + (6 * a) + 2);
					end[a] = BigEndian.F2Dot14(d, r + (6 * a) + 4);
				}

				scalars[i][k] = variation.Scalar(peak, start, end);
			}
		}

		this.blendScalars = scalars;
	}

	private static int[] ReadRegionCounts(ReadOnlySpan<byte> d, int ivs)
	{
		int count = BigEndian.U16(d, ivs + 6);
		var result = new int[count];
		for (int i = 0; i < count; i++)
		{
			long at = ivs + (long)BigEndian.U32(d, ivs + 8 + (4 * i));
			if (!BigEndian.InRange(d, at, 6))
			{
				throw BigEndian.Truncated();
			}

			result[i] = BigEndian.U16(d, (int)at + 4);
		}

		return result;
	}

	private static CffPrivate[] ReadFdArray(ReadOnlyMemory<byte> data, int offset, bool cff2, int[]? regions = null)
	{
		CffIndex fdArray = CffIndex.Read(data, offset, cff2);
		if (fdArray.Count == 0 || fdArray.Count > 256 * (cff2 ? 256 : 1))
		{
			throw BigEndian.Invalid("Invalid FDArray.");
		}

		var result = new CffPrivate[fdArray.Count];
		for (int i = 0; i < result.Length; i++)
		{
			CffDict fd = CffDict.Parse(fdArray.Get(i), cff2);
			result[i] = ReadPrivate(data, fd, cff2, regions);
			double[]? fm = fd.Get(1207);
			result[i].FontMatrix = fm is { Length: 6 } ? fm : null;
		}

		return result;
	}

	private static CffPrivate ReadPrivate(ReadOnlyMemory<byte> data, CffDict dict, bool cff2, int[]? regions = null)
	{
		var priv = new CffPrivate();
		double[]? p = dict.Get(18);
		if (p is not { Length: 2 })
		{
			return priv;
		}

		if (p[0] < 0 || p[1] < 0 || p[0] > data.Length || p[1] > data.Length)
		{
			throw BigEndian.Invalid("Invalid Private DICT range.");
		}

		int size = (int)p[0];
		int offset = (int)p[1];
		Func<int, int>? regionCount = regions is null ? null
			: vs => (uint)vs < (uint)regions.Length ? regions[vs] : throw BigEndian.Invalid("Invalid CFF2 vsindex.");
		CffDict pd = CffDict.Parse(BigEndian.Slice(data.Span, offset, size), cff2, regionCount);
		priv.DefaultWidthX = pd.GetNumber(20, 0);
		priv.NominalWidthX = pd.GetNumber(21, 0);
		priv.VsIndex = pd.GetInt(22, 0);
		int subrs = pd.GetInt(19, 0);
		if (subrs > 0)
		{
			priv.LocalSubrs = CffIndex.Read(data, checked(offset + subrs), cff2);
		}

		return priv;
	}

	private int[] ParseCharset()
	{
		int n = this.GlyphCount;
		var map = new int[n];
		if (this.IsCff2)
		{
			for (int i = 0; i < n; i++)
			{
				map[i] = i;
			}

			return map;
		}

		int o = this.charsetOffset;
		if (o <= 2)
		{
			// Predefined charsets (ISOAdobe, Expert, ExpertSubset): ISOAdobe is the identity on SIDs 0-228.
			for (int i = 0; i < n; i++)
			{
				map[i] = o == 0 && i <= 228 ? i : -1;
			}

			return map;
		}

		ReadOnlySpan<byte> d = this.data.Span;
		int format = BigEndian.U8(d, o);
		int pos = o + 1;
		int g = 1;
		switch (format)
		{
			case 0:
				for (; g < n; g++)
				{
					map[g] = BigEndian.U16(d, pos);
					pos += 2;
				}

				break;

			case 1:
			case 2:
				while (g < n)
				{
					int first = BigEndian.U16(d, pos);
					int left = format == 1 ? BigEndian.U8(d, pos + 2) : BigEndian.U16(d, pos + 2);
					pos += format == 1 ? 3 : 4;
					for (int k = 0; k <= left && g < n; k++)
					{
						map[g++] = first + k;
					}
				}

				break;

			default:
				throw BigEndian.Invalid("Unknown CFF charset format.");
		}

		return map;
	}

	private static ushort[] BuildStandardEncoding()
	{
		var map = new ushort[256];
		for (int c = 32; c <= 126; c++)
		{
			map[c] = (ushort)(c - 31);
		}

		int[] codes = [161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174, 175, 177, 178, 179, 180, 182, 183, 184, 185, 186, 187, 188, 189, 191, 193, 194, 195, 196, 197, 198, 199, 200, 202, 203, 205, 206, 207, 208, 225, 227, 232, 233, 234, 235, 241, 245, 248, 249, 250, 251];
		for (int i = 0; i < codes.Length; i++)
		{
			map[codes[i]] = (ushort)(96 + i);
		}

		return map;
	}

	/// <summary>Applies a transform to every point before forwarding to the inner sink.</summary>
	private sealed class TransformingSink : IPathSink
	{
		private readonly IPathSink inner;
		private readonly Matrix3x2 m;

		public TransformingSink(IPathSink inner, Matrix3x2 m)
		{
			this.inner = inner;
			this.m = m;
		}

		public void MoveTo(PointF point) => this.inner.MoveTo(this.T(point));

		public void LineTo(PointF point) => this.inner.LineTo(this.T(point));

		public void QuadraticTo(PointF control, PointF end) => this.inner.QuadraticTo(this.T(control), this.T(end));

		public void CubicTo(PointF control1, PointF control2, PointF end) => this.inner.CubicTo(this.T(control1), this.T(control2), this.T(end));

		public void Close() => this.inner.Close();

		private PointF T(PointF p) => new((p.X * this.m.M11) + (p.Y * this.m.M21) + this.m.M31, (p.X * this.m.M12) + (p.Y * this.m.M22) + this.m.M32);
	}

	/// <summary>Type 2 / CFF2 charstring interpreter (TN #5177; OpenType CFF2 "CharString format").</summary>
	private sealed class CharStringInterpreter
	{
		private readonly CffTable font;
		private readonly IPathSink sink;
		private readonly double[] stack;
		private readonly double[] transient = new double[32];
		private CffPrivate priv = null!;
		private int sp;
		private int stems;
		private bool widthDone;
		private bool open;
		private bool ended;
		private double x;
		private double y;
		private int operations;
		private int vsRegions;
		private double[]? vsScalars;

		public CharStringInterpreter(CffTable font, IPathSink sink)
		{
			this.font = font;
			this.sink = sink;
			this.stack = new double[font.IsCff2 ? FontLimits.Cff2StackSize : FontLimits.CffStackSize];
			this.widthDone = font.IsCff2;
		}

		public double? Width { get; private set; }

		public void Run(int glyph, double dx, double dy, int seacDepth)
		{
			if ((uint)glyph >= (uint)this.font.charStrings.Count)
			{
				throw BigEndian.Invalid("Glyph index out of range.");
			}

			this.priv = this.font.privates[this.font.GetFontDictIndex(glyph)];
			this.SetVsIndex(this.priv.VsIndex);
			this.x = dx;
			this.y = dy;
			this.sp = 0;
			this.stems = 0;
			this.ended = false;
			this.Execute(this.font.charStrings.Get(glyph), 0, seacDepth);
			this.ClosePath();
		}

		private void SetVsIndex(int vsIndex)
		{
			this.vsRegions = this.RegionCount(vsIndex);
			this.vsScalars = this.font.blendScalars is { } all && (uint)vsIndex < (uint)all.Length ? all[vsIndex] : null;
		}

		private int RegionCount(int vsIndex)
		{
			if (!this.font.IsCff2)
			{
				return 0;
			}

			int[] counts = this.font.regionCounts;
			return (uint)vsIndex < (uint)counts.Length ? counts[vsIndex] : throw BigEndian.Invalid("Invalid CFF2 vsindex.");
		}

		private static int Bias(int count) => count < 1240 ? 107 : count < 33900 ? 1131 : 32768;

		private void Push(double v)
		{
			if (this.sp >= this.stack.Length)
			{
				throw BigEndian.Invalid("Charstring stack overflow.");
			}

			this.stack[this.sp++] = v;
		}

		private void Need(int n)
		{
			if (this.sp < n)
			{
				throw BigEndian.Invalid("Charstring stack underflow.");
			}
		}

		private void Execute(ReadOnlySpan<byte> code, int depth, int seacDepth)
		{
			if (depth > FontLimits.MaxSubrDepth)
			{
				throw BigEndian.Invalid("Charstring subroutines nested too deeply.");
			}

			int i = 0;
			while (i < code.Length && !this.ended)
			{
				if (++this.operations > FontLimits.MaxCharstringOperations)
				{
					throw BigEndian.Invalid("Charstring too long.");
				}

				int b0 = code[i];
				if (b0 >= 32 || b0 == 28)
				{
					this.Push(ReadNumber(code, ref i));
					continue;
				}

				i++;
				switch (b0)
				{
					case 1: // hstem
					case 3: // vstem
					case 18: // hstemhm
					case 23: // vstemhm
						this.ParseWidth(this.sp % 2 == 1);
						this.stems += this.sp / 2;
						this.sp = 0;
						break;

					case 19: // hintmask
					case 20: // cntrmask
						this.ParseWidth(this.sp % 2 == 1);
						this.stems += this.sp / 2;
						this.sp = 0;
						i += (this.stems + 7) / 8;
						if (i > code.Length)
						{
							throw BigEndian.Truncated();
						}

						break;

					case 21: // rmoveto
						this.ParseWidth(this.sp > 2);
						this.Need(2);
						this.MoveTo(this.stack[this.sp - 2], this.stack[this.sp - 1]);
						this.sp = 0;
						break;

					case 22: // hmoveto
						this.ParseWidth(this.sp > 1);
						this.Need(1);
						this.MoveTo(this.stack[this.sp - 1], 0);
						this.sp = 0;
						break;

					case 4: // vmoveto
						this.ParseWidth(this.sp > 1);
						this.Need(1);
						this.MoveTo(0, this.stack[this.sp - 1]);
						this.sp = 0;
						break;

					case 5: // rlineto
						for (int k = 0; k + 1 < this.sp; k += 2)
						{
							this.LineTo(this.stack[k], this.stack[k + 1]);
						}

						this.sp = 0;
						break;

					case 6: // hlineto
					case 7: // vlineto
					{
						bool horizontal = b0 == 6;
						for (int k = 0; k < this.sp; k++, horizontal = !horizontal)
						{
							if (horizontal)
							{
								this.LineTo(this.stack[k], 0);
							}
							else
							{
								this.LineTo(0, this.stack[k]);
							}
						}

						this.sp = 0;
						break;
					}

					case 8: // rrcurveto
						for (int k = 0; k + 5 < this.sp; k += 6)
						{
							this.CurveTo(this.stack[k], this.stack[k + 1], this.stack[k + 2], this.stack[k + 3], this.stack[k + 4], this.stack[k + 5]);
						}

						this.sp = 0;
						break;

					case 24: // rcurveline
					{
						int k = 0;
						for (; k + 7 < this.sp; k += 6)
						{
							this.CurveTo(this.stack[k], this.stack[k + 1], this.stack[k + 2], this.stack[k + 3], this.stack[k + 4], this.stack[k + 5]);
						}

						if (k + 1 < this.sp)
						{
							this.LineTo(this.stack[k], this.stack[k + 1]);
						}

						this.sp = 0;
						break;
					}

					case 25: // rlinecurve
					{
						int k = 0;
						for (; k + 7 < this.sp; k += 2)
						{
							this.LineTo(this.stack[k], this.stack[k + 1]);
						}

						if (k + 5 < this.sp)
						{
							this.CurveTo(this.stack[k], this.stack[k + 1], this.stack[k + 2], this.stack[k + 3], this.stack[k + 4], this.stack[k + 5]);
						}

						this.sp = 0;
						break;
					}

					case 26: // vvcurveto
					{
						int k = 0;
						double dx1 = 0;
						if (this.sp % 2 == 1)
						{
							dx1 = this.stack[0];
							k = 1;
						}

						for (; k + 3 < this.sp; k += 4)
						{
							this.CurveTo(dx1, this.stack[k], this.stack[k + 1], this.stack[k + 2], 0, this.stack[k + 3]);
							dx1 = 0;
						}

						this.sp = 0;
						break;
					}

					case 27: // hhcurveto
					{
						int k = 0;
						double dy1 = 0;
						if (this.sp % 2 == 1)
						{
							dy1 = this.stack[0];
							k = 1;
						}

						for (; k + 3 < this.sp; k += 4)
						{
							this.CurveTo(this.stack[k], dy1, this.stack[k + 1], this.stack[k + 2], this.stack[k + 3], 0);
							dy1 = 0;
						}

						this.sp = 0;
						break;
					}

					case 30: // vhcurveto
					case 31: // hvcurveto
					{
						bool horizontal = b0 == 31;
						int k = 0;
						while (k + 3 < this.sp)
						{
							bool last = this.sp - k == 5;
							double extra = last ? this.stack[k + 4] : 0;
							if (horizontal)
							{
								this.CurveTo(this.stack[k], 0, this.stack[k + 1], this.stack[k + 2], extra, this.stack[k + 3]);
							}
							else
							{
								this.CurveTo(0, this.stack[k], this.stack[k + 1], this.stack[k + 2], this.stack[k + 3], extra);
							}

							k += last ? 5 : 4;
							horizontal = !horizontal;
						}

						this.sp = 0;
						break;
					}

					case 10: // callsubr
					case 29: // callgsubr
					{
						this.Need(1);
						CffIndex subrs = b0 == 10 ? this.priv.LocalSubrs : this.font.globalSubrs;
						double v = this.stack[--this.sp];
						if (!MathCompat.IsFinite(v) || Math.Abs(v) > 100000)
						{
							throw BigEndian.Invalid("Invalid subroutine number.");
						}

						int index = (int)v + Bias(subrs.Count);
						if ((uint)index >= (uint)subrs.Count)
						{
							throw BigEndian.Invalid("Subroutine index out of range.");
						}

						this.Execute(subrs.Get(index), depth + 1, seacDepth);
						break;
					}

					case 11: // return
						return;

					case 14: // endchar
						if (this.font.IsCff2)
						{
							throw BigEndian.Invalid("endchar is not allowed in CFF2.");
						}

						this.ParseWidth(this.sp == 1 || this.sp == 5);
						if (this.sp >= 4)
						{
							this.Seac(seacDepth);
						}

						this.ClosePath();
						this.ended = true;
						this.sp = 0;
						return;

					case 15: // vsindex (CFF2)
						if (!this.font.IsCff2)
						{
							throw BigEndian.Invalid("Reserved charstring operator.");
						}

						this.Need(1);
						this.SetVsIndex((int)this.stack[--this.sp]);
						break;

					case 16: // blend (CFF2): each of the n default values plus its k deltas times the region scalars.
					{
						if (!this.font.IsCff2)
						{
							throw BigEndian.Invalid("Reserved charstring operator.");
						}

						this.Need(1);
						double nv = this.stack[--this.sp];
						if (nv < 0 || nv > this.sp)
						{
							throw BigEndian.Invalid("Invalid blend.");
						}

						int n = (int)nv;
						long needed = (long)n * (this.vsRegions + 1);
						if (needed > this.sp)
						{
							throw BigEndian.Invalid("Invalid blend.");
						}

						int k = this.vsRegions;
						int first = this.sp - (int)needed;
						if (this.vsScalars is { } scalars)
						{
							for (int v = 0; v < n; v++)
							{
								double value = this.stack[first + v];
								int deltas = first + n + (v * k);
								for (int r = 0; r < k; r++)
								{
									value += this.stack[deltas + r] * scalars[r];
								}

								this.stack[first + v] = value;
							}
						}

						this.sp = first + n;
						break;
					}

					case 12:
						this.Escape(BigEndian.U8(code, i++));
						break;

					default:
						throw BigEndian.Invalid("Reserved charstring operator.");
				}
			}
		}

		private void Escape(int op)
		{
			switch (op)
			{
				case 35: // flex
					this.Need(13);
					this.CurveTo(this.stack[0], this.stack[1], this.stack[2], this.stack[3], this.stack[4], this.stack[5]);
					this.CurveTo(this.stack[6], this.stack[7], this.stack[8], this.stack[9], this.stack[10], this.stack[11]);
					this.sp = 0;
					break;

				case 34: // hflex
				{
					this.Need(7);
					double[] s = this.stack;
					this.CurveTo(s[0], 0, s[1], s[2], s[3], 0);
					this.CurveTo(s[4], 0, s[5], -s[2], s[6], 0);
					this.sp = 0;
					break;
				}

				case 36: // hflex1
				{
					this.Need(9);
					double[] s = this.stack;
					this.CurveTo(s[0], s[1], s[2], s[3], s[4], 0);
					this.CurveTo(s[5], 0, s[6], s[7], s[8], -(s[1] + s[3] + s[7]));
					this.sp = 0;
					break;
				}

				case 37: // flex1
				{
					this.Need(11);
					double[] s = this.stack;
					double dx = s[0] + s[2] + s[4] + s[6] + s[8];
					double dy = s[1] + s[3] + s[5] + s[7] + s[9];
					this.CurveTo(s[0], s[1], s[2], s[3], s[4], s[5]);
					if (Math.Abs(dx) > Math.Abs(dy))
					{
						this.CurveTo(s[6], s[7], s[8], s[9], s[10], -dy);
					}
					else
					{
						this.CurveTo(s[6], s[7], s[8], s[9], -dx, s[10]);
					}

					this.sp = 0;
					break;
				}

				case 0: // dotsection (deprecated): no-op
					this.sp = 0;
					break;

				case 3: // and
					this.Binary((a, b) => a != 0 && b != 0 ? 1 : 0);
					break;
				case 4: // or
					this.Binary((a, b) => a != 0 || b != 0 ? 1 : 0);
					break;
				case 5: // not
					this.Unary(a => a == 0 ? 1 : 0);
					break;
				case 9: // abs
					this.Unary(Math.Abs);
					break;
				case 10: // add
					this.Binary((a, b) => a + b);
					break;
				case 11: // sub
					this.Binary((a, b) => a - b);
					break;
				case 12: // div
					this.Binary((a, b) => b == 0 ? 0 : a / b);
					break;
				case 14: // neg
					this.Unary(a => -a);
					break;
				case 15: // eq
					this.Binary((a, b) => a == b ? 1 : 0);
					break;
				case 18: // drop
					this.Need(1);
					this.sp--;
					break;
				case 20: // put
				{
					this.Need(2);
					int index = (int)this.stack[this.sp - 1];
					if ((uint)index < (uint)this.transient.Length)
					{
						this.transient[index] = this.stack[this.sp - 2];
					}

					this.sp -= 2;
					break;
				}

				case 21: // get
				{
					this.Need(1);
					int index = (int)this.stack[this.sp - 1];
					this.stack[this.sp - 1] = (uint)index < (uint)this.transient.Length ? this.transient[index] : 0;
					break;
				}

				case 22: // ifelse
				{
					this.Need(4);
					double s1 = this.stack[this.sp - 4], s2 = this.stack[this.sp - 3], v1 = this.stack[this.sp - 2], v2 = this.stack[this.sp - 1];
					this.sp -= 4;
					this.Push(v1 <= v2 ? s1 : s2);
					break;
				}

				case 23: // random: deterministic, in (0, 1]
					this.Push(0.5);
					break;
				case 24: // mul
					this.Binary((a, b) => a * b);
					break;
				case 26: // sqrt
					this.Unary(a => a <= 0 ? 0 : Math.Sqrt(a));
					break;
				case 27: // dup
					this.Need(1);
					this.Push(this.stack[this.sp - 1]);
					break;
				case 28: // exch
				{
					this.Need(2);
					(this.stack[this.sp - 1], this.stack[this.sp - 2]) = (this.stack[this.sp - 2], this.stack[this.sp - 1]);
					break;
				}

				case 29: // index
				{
					this.Need(1);
					int index = (int)MathCompat.Clamp(this.stack[this.sp - 1], -1, this.stack.Length);
					if (index < 0)
					{
						index = 0;
					}

					this.sp--;
					this.Need(index + 1);
					this.Push(this.stack[this.sp - 1 - index]);
					break;
				}

				case 30: // roll
				{
					this.Need(2);
					int j = (int)MathCompat.Clamp(this.stack[this.sp - 1], -10000, 10000);
					int n = (int)MathCompat.Clamp(this.stack[this.sp - 2], 0, this.stack.Length);
					this.sp -= 2;
					this.Need(n);
					if (n > 0)
					{
						Span<double> items = this.stack.AsSpan(this.sp - n, n);
						double[] copy = items.ToArray();
						int shift = ((j % n) + n) % n;
						for (int k = 0; k < n; k++)
						{
							items[(k + shift) % n] = copy[k];
						}
					}

					break;
				}

				default:
					throw BigEndian.Invalid("Reserved charstring operator.");
			}
		}

		private void Unary(Func<double, double> f)
		{
			this.Need(1);
			this.stack[this.sp - 1] = f(this.stack[this.sp - 1]);
		}

		private void Binary(Func<double, double, double> f)
		{
			this.Need(2);
			double b = this.stack[--this.sp];
			this.stack[this.sp - 1] = f(this.stack[this.sp - 1], b);
		}

		private void ParseWidth(bool hasWidth)
		{
			if (this.widthDone)
			{
				return;
			}

			this.widthDone = true;
			if (hasWidth)
			{
				this.Width = this.priv.NominalWidthX + this.stack[0];
				Array.Copy(this.stack, 1, this.stack, 0, this.sp - 1);
				this.sp--;
			}
			else
			{
				this.Width = this.priv.DefaultWidthX;
			}
		}

		private void Seac(int seacDepth)
		{
			if (seacDepth > 0)
			{
				throw BigEndian.Invalid("Nested seac.");
			}

			double ady = this.stack[this.sp - 3], adx = this.stack[this.sp - 4];
			int bchar = (int)this.stack[this.sp - 2], achar = (int)this.stack[this.sp - 1];
			if ((uint)bchar > 255 || (uint)achar > 255)
			{
				throw BigEndian.Invalid("Invalid seac character.");
			}

			int baseGlyph = this.font.GetGlyphForSidOrCid(StandardEncodingSids[bchar]);
			int accentGlyph = this.font.GetGlyphForSidOrCid(StandardEncodingSids[achar]);
			if (baseGlyph < 0 || accentGlyph < 0)
			{
				throw BigEndian.Invalid("seac component not found.");
			}

			this.ClosePath();
			double? width = this.Width;
			var nested = new CharStringInterpreter(this.font, this.sink) { widthDone = true };
			nested.Run(baseGlyph, 0, 0, seacDepth + 1);
			nested = new CharStringInterpreter(this.font, this.sink) { widthDone = true };
			nested.Run(accentGlyph, adx, ady, seacDepth + 1);
			this.Width = width;
		}

		private void MoveTo(double dx, double dy)
		{
			this.ClosePath();
			this.x += dx;
			this.y += dy;
			this.sink.MoveTo(new PointF((float)this.x, (float)this.y));
			this.open = true;
		}

		private void LineTo(double dx, double dy)
		{
			this.EnsureOpen();
			this.x += dx;
			this.y += dy;
			this.sink.LineTo(new PointF((float)this.x, (float)this.y));
		}

		private void CurveTo(double dxa, double dya, double dxb, double dyb, double dxc, double dyc)
		{
			this.EnsureOpen();
			double x1 = this.x + dxa, y1 = this.y + dya;
			double x2 = x1 + dxb, y2 = y1 + dyb;
			this.x = x2 + dxc;
			this.y = y2 + dyc;
			this.sink.CubicTo(new PointF((float)x1, (float)y1), new PointF((float)x2, (float)y2), new PointF((float)this.x, (float)this.y));
		}

		private void EnsureOpen()
		{
			if (!this.open)
			{
				// A drawing operator without a preceding moveto starts at the current point (0,0 at glyph start).
				this.sink.MoveTo(new PointF((float)this.x, (float)this.y));
				this.open = true;
			}
		}

		private void ClosePath()
		{
			if (this.open)
			{
				this.sink.Close();
				this.open = false;
			}
		}

		private static double ReadNumber(ReadOnlySpan<byte> code, ref int i)
		{
			int b0 = code[i];
			if (b0 <= 246 && b0 >= 32)
			{
				i++;
				return b0 - 139;
			}

			if (b0 <= 250 && b0 >= 247)
			{
				int v = ((b0 - 247) * 256) + BigEndian.U8(code, i + 1) + 108;
				i += 2;
				return v;
			}

			if (b0 <= 254 && b0 >= 251)
			{
				int v = (-(b0 - 251) * 256) - BigEndian.U8(code, i + 1) - 108;
				i += 2;
				return v;
			}

			if (b0 == 28)
			{
				short v = BigEndian.I16(code, i + 1);
				i += 3;
				return v;
			}

			// 255: 16.16 fixed.
			int f = BigEndian.I32(code, i + 1);
			i += 5;
			return f / 65536.0;
		}
	}
}
