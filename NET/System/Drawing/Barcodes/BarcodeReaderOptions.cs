// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Barcodes;

/// <summary>
/// The settings of <see cref="BarcodeReader.Read(Image, BarcodeReaderOptions?)"/>.
/// </summary>
public sealed class BarcodeReaderOptions
{
	private int maxResults = int.MaxValue;

	/// <summary>Gets the formats to find. All of them are found when this is empty. Fewer formats take less time.</summary>
	public ICollection<BarcodeFormat> Formats { get; } = new HashSet<BarcodeFormat>();

	/// <summary>
	/// Gets or sets the largest number of codes to return. By default all are returned. With 1, the search ends at the first code,
	/// which is often much faster.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
	public int MaxResults
	{
		get => this.maxResults;
		set => this.maxResults = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "At least one code must be allowed.");
	}
}
