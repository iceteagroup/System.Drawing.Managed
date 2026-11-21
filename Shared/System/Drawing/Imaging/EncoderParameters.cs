// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Encapsulates an array of <see cref="EncoderParameter"/> objects.
/// </summary>
public sealed class EncoderParameters : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="EncoderParameters"/> class that can contain the specified number of <see cref="EncoderParameter"/> objects.</summary>
	/// <param name="count">The number of parameters.</param>
	public EncoderParameters(int count) => this.Param = new EncoderParameter[count];

	/// <summary>Initializes a new instance of the <see cref="EncoderParameters"/> class that can contain one <see cref="EncoderParameter"/> object.</summary>
	public EncoderParameters()
		: this(1)
	{
	}

	/// <summary>Gets or sets an array of <see cref="EncoderParameter"/> objects.</summary>
#pragma warning disable CA1819 // the System.Drawing API exposes the array.
	public EncoderParameter[] Param { get; set; }
#pragma warning restore CA1819

	/// <summary>Releases all resources used by this <see cref="EncoderParameters"/> object.</summary>
	public void Dispose()
	{
		foreach (EncoderParameter? p in this.Param)
		{
			p?.Dispose();
		}

		this.Param = null!;
	}

	/// <summary>Returns the first parameter of the category <paramref name="encoder"/>, or <c>null</c>.</summary>
	/// <param name="encoder">The category.</param>
	/// <returns>The parameter.</returns>
	internal EncoderParameter? Find(Encoder encoder)
	{
		foreach (EncoderParameter? p in this.Param ?? Array.Empty<EncoderParameter>())
		{
			if (p?.Encoder?.Guid == encoder.Guid)
			{
				return p;
			}
		}

		return null;
	}
}
