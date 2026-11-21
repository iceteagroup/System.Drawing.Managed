// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;

namespace System.Drawing.Imaging;

/// <summary>
/// Provides properties that get the frame dimensions of an image. Not inheritable.
/// </summary>
public sealed class FrameDimension
{
	private static readonly Guid TimeId = new("{6aedbd6d-3fb5-418a-83a6-7f45229dc872}");
	private static readonly Guid ResolutionId = new("{84236f7b-3bd3-428f-8dab-4ea1439ca315}");
	private static readonly Guid PageId = new("{7462dc86-6180-4c7e-8e3f-ee7333a7a483}");

	/// <summary>
	/// Initializes a new instance of the <see cref="FrameDimension"/> class with the specified GUID.
	/// </summary>
	/// <param name="guid">
	/// A <see cref="Guid"/> that represents the dimension to get.
	/// </param>
	public FrameDimension(Guid guid) => this.Guid = guid;

	/// <summary>
	/// Gets the global unique identifier (GUID) that represents this <see cref="FrameDimension"/>.
	/// </summary>
	public Guid Guid { get; }

	/// <summary>
	/// Gets the time dimension.
	/// </summary>
	public static FrameDimension Time { get; } = new(TimeId);

	/// <summary>
	/// Gets the resolution dimension.
	/// </summary>
	public static FrameDimension Resolution { get; } = new(ResolutionId);

	/// <summary>
	/// Gets the page dimension.
	/// </summary>
	public static FrameDimension Page { get; } = new(PageId);

	/// <inheritdoc/>
	public override bool Equals([NotNullWhen(true)] object? o)
		=> o is FrameDimension format && this.Guid == format.Guid;

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		return this.Guid.GetHashCode();
	}

	/// <inheritdoc/>
	public override string ToString()
	{
		if (this == Time)
		{
			return "Time";
		}

		if (this == Resolution)
		{
			return "Resolution";
		}

		if (this == Page)
		{
			return "Page";
		}

		return $"[FrameDimension: {this.Guid}]";
	}
}
