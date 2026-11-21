// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>The frame header (T.81 B.2.2) and the geometry derived from it (A.1.1, A.2).</summary>
internal sealed class JpegFrame
{
	/// <summary>Initializes a new instance of the <see cref="JpegFrame"/> class.</summary>
	public JpegFrame(byte marker, int width, int height, JpegComponent[] components)
	{
		this.Marker = marker;
		this.Width = width;
		this.Height = height;
		this.Components = components;
		foreach (JpegComponent component in components)
		{
			this.MaxH = Math.Max(this.MaxH, component.H);
			this.MaxV = Math.Max(this.MaxV, component.V);
		}
	}

	/// <summary>Gets the SOF marker (0xC0 baseline, 0xC1 extended, 0xC2 progressive).</summary>
	public byte Marker { get; }

	/// <summary>Gets a value indicating whether the frame is progressive.</summary>
	public bool Progressive => this.Marker == JpegTables.SOF2;

	/// <summary>Gets the number of samples per line.</summary>
	public int Width { get; }

	/// <summary>Gets or sets the number of lines (set from DNL when the frame header says 0).</summary>
	public int Height { get; set; }

	/// <summary>Gets the components in frame order.</summary>
	public JpegComponent[] Components { get; }

	/// <summary>Gets the largest horizontal sampling factor.</summary>
	public int MaxH { get; }

	/// <summary>Gets the largest vertical sampling factor.</summary>
	public int MaxV { get; }

	/// <summary>Gets the number of MCUs per line of an interleaved scan.</summary>
	public int McusX { get; private set; }

	/// <summary>Gets the number of MCU lines of an interleaved scan.</summary>
	public int McusY { get; private set; }

	/// <summary>Gets the denominator of the output scale (1 = full size, 2, 4 or 8): see <see cref="ComputeGeometry"/>.</summary>
	public int Scale { get; private set; } = 1;

	/// <summary>Gets the output width: <see cref="Width"/> divided by <see cref="Scale"/>, rounded up.</summary>
	public int OutputWidth { get; private set; }

	/// <summary>Gets the output height: <see cref="Height"/> divided by <see cref="Scale"/>, rounded up.</summary>
	public int OutputHeight { get; private set; }

	/// <summary>Gets the number of output rows produced by one MCU line of an interleaved scan.</summary>
	public int OutputRowsPerMcuLine => 8 * this.MaxV / this.Scale;

	/// <summary>Computes the MCU and per-component block geometry once the height is known.</summary>
	/// <param name="scale">
	/// The output scale denominator (1, 2, 4 or 8). Each component is reduced by the largest factor that brings it to
	/// the output grid without upsampling (a 4:2:0 chroma component is reduced by <paramref name="scale"/> / 2), or by
	/// <paramref name="scale"/> when that is not possible; see <see cref="JpegScaledIdct"/>.
	/// </param>
	public void ComputeGeometry(int scale = 1)
	{
		this.Scale = scale;
		this.McusX = (this.Width + (8 * this.MaxH) - 1) / (8 * this.MaxH);
		this.McusY = (this.Height + (8 * this.MaxV) - 1) / (8 * this.MaxV);
		this.OutputWidth = (this.Width + scale - 1) / scale;
		this.OutputHeight = (this.Height + scale - 1) / scale;
		foreach (JpegComponent c in this.Components)
		{
			// A.1.1: x_i = ceil(X × H_i / Hmax), y_i = ceil(Y × V_i / Vmax).
			c.Width = (int)((((long)this.Width * c.H) + this.MaxH - 1) / this.MaxH);
			c.Height = (int)((((long)this.Height * c.V) + this.MaxV - 1) / this.MaxV);
			c.UsedBlocksPerLine = (c.Width + 7) / 8;
			c.UsedBlockRows = (c.Height + 7) / 8;
			c.BlocksPerLine = this.McusX * c.H;
			c.BlockRows = this.McusY * c.V;

			// The reduction of this component: scale × H_i / Hmax when that is a whole power of two (the component then
			// lands on the output grid), otherwise scale (the component keeps its upsampling ratio).
			c.ScaleX = ComponentScale(scale, c.H, this.MaxH, out bool upsampleH);
			c.ScaleY = ComponentScale(scale, c.V, this.MaxV, out bool upsampleV);
			c.UpsampleH = upsampleH;
			c.UpsampleV = upsampleV;
			c.OutWidth = (c.Width + c.ScaleX - 1) / c.ScaleX;
			c.OutHeight = (c.Height + c.ScaleY - 1) / c.ScaleY;
		}
	}

	private static int ComponentScale(int scale, int factor, int maxFactor, out bool upsample)
	{
		if (factor == maxFactor)
		{
			upsample = false;
			return scale;
		}

		int product = scale * factor;
		if (product % maxFactor == 0 && BitOperations.IsPow2(product / maxFactor))
		{
			upsample = false;
			return product / maxFactor;
		}

		upsample = true;
		return scale;
	}
}

/// <summary>One component of a frame and its decoding state.</summary>
internal sealed class JpegComponent
{
	/// <summary>Gets or sets the component identifier (C_i).</summary>
	public int Id { get; set; }

	/// <summary>Gets or sets the index in the frame.</summary>
	public int Index { get; set; }

	/// <summary>Gets or sets the horizontal sampling factor (1..4).</summary>
	public int H { get; set; }

	/// <summary>Gets or sets the vertical sampling factor (1..4).</summary>
	public int V { get; set; }

	/// <summary>Gets or sets the quantization table selector (0..3).</summary>
	public int QuantizationTable { get; set; }

	/// <summary>Gets or sets the component width in samples.</summary>
	public int Width { get; set; }

	/// <summary>Gets or sets the component height in samples.</summary>
	public int Height { get; set; }

	/// <summary>Gets or sets the number of blocks per line that hold component samples (non-interleaved scans).</summary>
	public int UsedBlocksPerLine { get; set; }

	/// <summary>Gets or sets the number of block lines that hold component samples.</summary>
	public int UsedBlockRows { get; set; }

	/// <summary>Gets or sets the allocated blocks per line (whole MCUs).</summary>
	public int BlocksPerLine { get; set; }

	/// <summary>Gets or sets the allocated block lines (whole MCUs).</summary>
	public int BlockRows { get; set; }

	/// <summary>Gets or sets the horizontal reduction of this component (1, 2, 4 or 8): blocks produce 8 / ScaleX columns.</summary>
	public int ScaleX { get; set; } = 1;

	/// <summary>Gets or sets the vertical reduction of this component (1, 2, 4 or 8): blocks produce 8 / ScaleY rows.</summary>
	public int ScaleY { get; set; } = 1;

	/// <summary>Gets or sets a value indicating whether the reduced component is upsampled horizontally (H_i / Hmax).</summary>
	public bool UpsampleH { get; set; }

	/// <summary>Gets or sets a value indicating whether the reduced component is upsampled vertically (V_i / Vmax).</summary>
	public bool UpsampleV { get; set; }

	/// <summary>Gets or sets the width of the reduced component in samples.</summary>
	public int OutWidth { get; set; }

	/// <summary>Gets or sets the height of the reduced component in samples.</summary>
	public int OutHeight { get; set; }

	/// <summary>Gets the number of sample columns one block produces.</summary>
	public int BlockWidth => 8 / this.ScaleX;

	/// <summary>Gets the number of sample rows one block produces.</summary>
	public int BlockHeight => 8 / this.ScaleY;

	/// <summary>Gets the stride of <see cref="Plane"/>.</summary>
	public int PlaneStride => this.BlocksPerLine * this.BlockWidth;

	/// <summary>
	/// Gets or sets the number of sample rows <see cref="Plane"/> holds: all rows, or a ring of a few MCU lines when the
	/// frame is decoded line by line (sample row r is then stored at row r modulo <see cref="PlaneRows"/>).
	/// </summary>
	public int PlaneRows { get; set; }

	/// <summary>Gets or sets the decoded samples, <see cref="PlaneStride"/> × <see cref="PlaneRows"/> (pinned).</summary>
	public byte[]? Plane { get; set; }

	/// <summary>Gets or sets the coefficients of a progressive frame.</summary>
	public JpegCoefficientStore? Coefficients { get; set; }

	/// <summary>Gets or sets the plain quantizers (natural order) of the reduced transforms, fixed with <see cref="Dequantization"/>.</summary>
	public float[]? Quantizers { get; set; }

	/// <summary>Gets or sets the dequantization table in use (fixed by the component's first scan).</summary>
	public float[]? Dequantization { get; set; }

	/// <summary>Gets or sets the DC predictor.</summary>
	public int DcPredictor { get; set; }

	/// <summary>Gets or sets the DC Huffman table of the current scan.</summary>
	public JpegHuffmanTable? DcTable { get; set; }

	/// <summary>Gets or sets the AC Huffman table of the current scan.</summary>
	public JpegHuffmanTable? AcTable { get; set; }
}
