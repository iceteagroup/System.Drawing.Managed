// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;

namespace System.Drawing.Engine.Raster;

/// <summary>Takes the coverage of shapes from the <see cref="Compositor"/>, which would otherwise blend it itself.</summary>
internal interface IShapeCanvas
{
	/// <summary>Gets the device pixels that coverage is taken for.</summary>
	Rectangle Bounds { get; }

	/// <summary>Starts a shape.</summary>
	/// <param name="paint">The colours, or <see langword="null"/> for a solid colour. Not used after <see cref="End"/>.</param>
	/// <param name="solid">The solid colour, premultiplied.</param>
	/// <param name="opaque">Whether every colour is opaque.</param>
	/// <param name="copy">Whether the colours replace the pixels instead of being blended over them.</param>
	/// <param name="gamma">Whether to blend in linear light (<see cref="GammaMath"/>).</param>
	/// <param name="additive">Whether the colours are added to the pixels; the other settings are then not set.</param>
	void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma, bool additive);

	/// <summary>Adds a rectangle with one coverage.</summary>
	/// <param name="x">The left pixel.</param>
	/// <param name="y">The top pixel.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="coverage">The coverage.</param>
	void Fill(int x, int y, int width, int height, byte coverage);

	/// <summary>Adds a rectangle with a coverage for every pixel.</summary>
	/// <param name="x">The left pixel.</param>
	/// <param name="y">The top pixel.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="coverage">The coverage, from the first pixel.</param>
	/// <param name="stride">The bytes between two rows.</param>
	void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride);

	/// <summary>Completes the shape.</summary>
	void End();
}
