// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Imaging;

/// <summary>
/// Used to pass a value, or an array of values, to an image encoder.
/// </summary>
/// <remarks>
/// GDI+ keeps the values in unmanaged memory in the layout of <c>EncoderParameter</c> (gdiplusimaging.h); this
/// implementation keeps the same bytes in a managed array, so <see cref="Dispose"/> has nothing to release.
/// </remarks>
public sealed class EncoderParameter : IDisposable
{
	private Encoder encoder;

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with the specified <see cref="Encoder"/> and one unsigned 8-bit integer.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The value.</param>
	public EncoderParameter(Encoder encoder, byte value)
		: this(encoder, EncoderParameterValueType.ValueTypeByte, 1, new[] { value })
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one 8-bit value, typed as <see cref="EncoderParameterValueType.ValueTypeUndefined"/> when <paramref name="undefined"/> is <c>true</c>.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The value.</param>
	/// <param name="undefined"><c>true</c> for the undefined type, <c>false</c> for bytes.</param>
	public EncoderParameter(Encoder encoder, byte value, bool undefined)
		: this(encoder, undefined ? EncoderParameterValueType.ValueTypeUndefined : EncoderParameterValueType.ValueTypeByte, 1, new[] { value })
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one 16-bit integer.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The value.</param>
	public EncoderParameter(Encoder encoder, short value)
		: this(encoder, EncoderParameterValueType.ValueTypeShort, 1, ToBytes(new[] { value }))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one 64-bit integer, stored as a 32-bit value as GDI+ does.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The value.</param>
	public EncoderParameter(Encoder encoder, long value)
		: this(encoder, EncoderParameterValueType.ValueTypeLong, 1, ToBytes(new[] { unchecked((int)value) }))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one rational number.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="numerator">The numerator.</param>
	/// <param name="denominator">The denominator.</param>
	public EncoderParameter(Encoder encoder, int numerator, int denominator)
		: this(encoder, EncoderParameterValueType.ValueTypeRational, 1, ToBytes(new[] { numerator, denominator }))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one range of 32-bit integers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="rangebegin">The start of the range.</param>
	/// <param name="rangeend">The end of the range.</param>
	public EncoderParameter(Encoder encoder, long rangebegin, long rangeend)
		: this(encoder, EncoderParameterValueType.ValueTypeLongRange, 1, ToBytes(new[] { unchecked((int)rangebegin), unchecked((int)rangeend) }))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with one range of rational numbers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="numerator1">The numerator of the start of the range.</param>
	/// <param name="demoninator1">The denominator of the start of the range.</param>
	/// <param name="numerator2">The numerator of the end of the range.</param>
	/// <param name="demoninator2">The denominator of the end of the range.</param>
	public EncoderParameter(Encoder encoder, int numerator1, int demoninator1, int numerator2, int demoninator2)
		: this(encoder, EncoderParameterValueType.ValueTypeRationalRange, 1, ToBytes(new[] { numerator1, demoninator1, numerator2, demoninator2 }))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with a null-terminated ASCII string.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The string.</param>
	public EncoderParameter(Encoder encoder, string value)
		: this(encoder, EncoderParameterValueType.ValueTypeAscii, (value ?? throw new ArgumentNullException(nameof(value))).Length, AsciiBytes(value))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of bytes.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The values.</param>
	public EncoderParameter(Encoder encoder, byte[] value)
		: this(encoder, EncoderParameterValueType.ValueTypeByte, (value ?? throw new ArgumentNullException(nameof(value))).Length, (byte[])value.Clone())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of bytes, typed as undefined when <paramref name="undefined"/> is <c>true</c>.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The values.</param>
	/// <param name="undefined"><c>true</c> for the undefined type, <c>false</c> for bytes.</param>
	public EncoderParameter(Encoder encoder, byte[] value, bool undefined)
		: this(encoder, undefined ? EncoderParameterValueType.ValueTypeUndefined : EncoderParameterValueType.ValueTypeByte, (value ?? throw new ArgumentNullException(nameof(value))).Length, (byte[])value.Clone())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of 16-bit integers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The values.</param>
	public EncoderParameter(Encoder encoder, short[] value)
		: this(encoder, EncoderParameterValueType.ValueTypeShort, (value ?? throw new ArgumentNullException(nameof(value))).Length, ToBytes(value))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of 64-bit integers, stored as 32-bit values as GDI+ does.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="value">The values.</param>
	public EncoderParameter(Encoder encoder, long[] value)
		: this(encoder, EncoderParameterValueType.ValueTypeLong, (value ?? throw new ArgumentNullException(nameof(value))).Length, ToBytes(Array.ConvertAll(value, v => unchecked((int)v))))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of rational numbers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="numerator">The numerators.</param>
	/// <param name="denominator">The denominators; same length as <paramref name="numerator"/>.</param>
	public EncoderParameter(Encoder encoder, int[] numerator, int[] denominator)
		: this(encoder, EncoderParameterValueType.ValueTypeRational, Pairs(numerator, denominator), Interleave(numerator, denominator))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of ranges of 32-bit integers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="rangebegin">The starts of the ranges.</param>
	/// <param name="rangeend">The ends of the ranges; same length as <paramref name="rangebegin"/>.</param>
	public EncoderParameter(Encoder encoder, long[] rangebegin, long[] rangeend)
		: this(
			encoder,
			EncoderParameterValueType.ValueTypeLongRange,
			Pairs(rangebegin, rangeend),
			Interleave(Array.ConvertAll(rangebegin, v => unchecked((int)v)), Array.ConvertAll(rangeend, v => unchecked((int)v))))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class with an array of ranges of rational numbers.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="numerator1">The numerators of the starts.</param>
	/// <param name="denominator1">The denominators of the starts.</param>
	/// <param name="numerator2">The numerators of the ends.</param>
	/// <param name="denominator2">The denominators of the ends.</param>
	public EncoderParameter(Encoder encoder, int[] numerator1, int[] denominator1, int[] numerator2, int[] denominator2)
		: this(encoder, EncoderParameterValueType.ValueTypeRationalRange, Quads(numerator1, denominator1, numerator2, denominator2), Interleave(numerator1, denominator1, numerator2, denominator2))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class from raw values of the specified GDI+ type.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="NumberOfValues">The number of values.</param>
	/// <param name="Type">The value type, an <see cref="EncoderParameterValueType"/> value.</param>
	/// <param name="Value">The address of the values.</param>
	[Obsolete("This constructor has been deprecated. Use EncoderParameter(Encoder encoder, int numberValues, EncoderParameterValueType type, IntPtr value) instead.")]
#pragma warning disable SA1313, IDE1006 // the parameter names are those of System.Drawing.
	public EncoderParameter(Encoder encoder, int NumberOfValues, int Type, int Value)
		: this(encoder, NumberOfValues, (EncoderParameterValueType)Type, (IntPtr)Value)
#pragma warning restore SA1313, IDE1006
	{
	}

	/// <summary>Initializes a new instance of the <see cref="EncoderParameter"/> class by copying values of the specified type from unmanaged memory.</summary>
	/// <param name="encoder">The parameter category.</param>
	/// <param name="numberValues">The number of values.</param>
	/// <param name="type">The value type.</param>
	/// <param name="value">The address of the values.</param>
	public EncoderParameter(Encoder encoder, int numberValues, EncoderParameterValueType type, IntPtr value)
		: this(encoder, type, numberValues, CopyFrom(value, checked(numberValues * ValueSize(type))))
	{
	}

	private EncoderParameter(Encoder encoder, EncoderParameterValueType type, int numberOfValues, byte[] data)
	{
		this.encoder = encoder;
		this.ValueType = type;
		this.NumberOfValues = numberOfValues;
		this.Data = data;
	}

	/// <summary>Gets or sets the <see cref="Imaging.Encoder"/> object associated with this <see cref="EncoderParameter"/>.</summary>
	public Encoder Encoder
	{
		get => this.encoder;
		set => this.encoder = value;
	}

	/// <summary>Gets the data type of the values stored in this <see cref="EncoderParameter"/>.</summary>
	public EncoderParameterValueType Type => this.ValueType;

	/// <summary>Gets the data type of the values stored in this <see cref="EncoderParameter"/>.</summary>
	public EncoderParameterValueType ValueType { get; }

	/// <summary>Gets the number of elements in the array of values stored in this <see cref="EncoderParameter"/>.</summary>
	public int NumberOfValues { get; }

	/// <summary>Gets the values in the GDI+ layout (little-endian, 32-bit for longs and rationals).</summary>
	internal byte[] Data { get; }

	/// <summary>Releases all resources used by this <see cref="EncoderParameter"/>.</summary>
	public void Dispose() => GC.SuppressFinalize(this);

	/// <summary>Returns value <paramref name="index"/> as an integer (bytes, shorts and longs), or <c>null</c>.</summary>
	/// <param name="index">The value index.</param>
	/// <returns>The value, or <c>null</c> for other types or a missing value.</returns>
	internal long? GetInteger(int index = 0)
	{
		if ((uint)index >= (uint)this.NumberOfValues)
		{
			return null;
		}

		return this.ValueType switch
		{
			EncoderParameterValueType.ValueTypeByte or EncoderParameterValueType.ValueTypeUndefined => this.Data[index],
			EncoderParameterValueType.ValueTypeShort when this.Data.Length >= (index + 1) * 2 => BitConverter.ToUInt16(this.Data, index * 2),
			EncoderParameterValueType.ValueTypeLong when this.Data.Length >= (index + 1) * 4 => BitConverter.ToUInt32(this.Data, index * 4),
			_ => null,
		};
	}

	/// <summary>Gets the size in bytes of one value of a type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The size.</returns>
	private static int ValueSize(EncoderParameterValueType type) => type switch
	{
		EncoderParameterValueType.ValueTypeByte or EncoderParameterValueType.ValueTypeAscii or EncoderParameterValueType.ValueTypeUndefined => 1,
		EncoderParameterValueType.ValueTypeShort => 2,
		EncoderParameterValueType.ValueTypeLong => 4,
		EncoderParameterValueType.ValueTypeRational or EncoderParameterValueType.ValueTypeLongRange => 8,
		EncoderParameterValueType.ValueTypeRationalRange => 16,
		EncoderParameterValueType.ValueTypePointer => IntPtr.Size,
		_ => throw new ArgumentException("Parameter is not valid.", nameof(type)),
	};

	private static byte[] CopyFrom(IntPtr value, int length)
	{
		byte[] data = new byte[length];
		if (length > 0)
		{
			if (value == IntPtr.Zero)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			Marshal.Copy(value, data, 0, length);
		}

		return data;
	}

	private static byte[] AsciiBytes(string value)
	{
		byte[] data = new byte[value.Length + 1];
		Encoding.ASCII.GetBytes(value, 0, value.Length, data, 0);
		return data;
	}

	private static byte[] ToBytes(short[] values)
	{
		byte[] data = new byte[values.Length * 2];
		Buffer.BlockCopy(values, 0, data, 0, data.Length);
		return data;
	}

	private static byte[] ToBytes(int[] values)
	{
		byte[] data = new byte[values.Length * 4];
		Buffer.BlockCopy(values, 0, data, 0, data.Length);
		return data;
	}

	private static int Pairs<T>(T[] first, T[] second)
	{
		if (first == null || second == null)
		{
			throw new ArgumentNullException(first == null ? nameof(first) : nameof(second));
		}

		if (first.Length != second.Length)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		return first.Length;
	}

	private static int Quads(int[] a, int[] b, int[] c, int[] d)
	{
		if (a == null || b == null || c == null || d == null)
		{
			throw new ArgumentNullException(a == null ? nameof(a) : b == null ? nameof(b) : c == null ? nameof(c) : nameof(d));
		}

		if (a.Length != b.Length || a.Length != c.Length || a.Length != d.Length)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		return a.Length;
	}

	private static byte[] Interleave(params int[][] arrays)
	{
		int count = arrays[0].Length;
		int[] values = new int[count * arrays.Length];
		for (int i = 0; i < count; i++)
		{
			for (int j = 0; j < arrays.Length; j++)
			{
				values[(i * arrays.Length) + j] = arrays[j][i];
			}
		}

		return ToBytes(values);
	}
}
