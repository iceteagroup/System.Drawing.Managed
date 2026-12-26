// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The predictors of the modular mode (ISO/IEC 18181-1, table H.3).</summary>
internal enum JxlPredictor
{
	/// <summary>Zero.</summary>
	Zero = 0,

	/// <summary>The sample to the left.</summary>
	Left = 1,

	/// <summary>The sample above.</summary>
	Top = 2,

	/// <summary>The average of the left and top sample.</summary>
	AverageLeftTop = 3,

	/// <summary>The left or top sample, whichever is farther from the gradient.</summary>
	Select = 4,

	/// <summary>Left plus top minus top left, limited to the range of left and top.</summary>
	Gradient = 5,

	/// <summary>The prediction of <see cref="JxlWeightedPredictor"/>.</summary>
	Weighted = 6,

	/// <summary>The sample above to the right.</summary>
	TopRight = 7,

	/// <summary>The sample above to the left.</summary>
	TopLeft = 8,

	/// <summary>The second sample to the left.</summary>
	LeftLeft = 9,

	/// <summary>The average of the left and top left sample.</summary>
	AverageLeftTopLeft = 10,

	/// <summary>The average of the top left and top sample.</summary>
	AverageTopLeftTop = 11,

	/// <summary>The average of the top and top right sample.</summary>
	AverageTopTopRight = 12,

	/// <summary>A weighted average of six neighbors.</summary>
	AverageAll = 13,
}

/// <summary>The samples around the one that is predicted.</summary>
internal struct JxlNeighbors
{
	/// <summary>The sample to the left.</summary>
	public int Left;

	/// <summary>The sample above.</summary>
	public int Top;

	/// <summary>The sample above to the left.</summary>
	public int TopLeft;

	/// <summary>The sample above to the right.</summary>
	public int TopRight;

	/// <summary>The second sample to the left.</summary>
	public int LeftLeft;

	/// <summary>The sample two rows above.</summary>
	public int TopTop;

	/// <summary>The sample above, two to the right.</summary>
	public int TopRightRight;

	/// <summary>Loads the neighbors; those outside of the channel are replaced by others.</summary>
	/// <param name="row">The row, decoded up to the column.</param>
	/// <param name="x">The column.</param>
	/// <param name="y">The row's index; the rows above are before it in memory.</param>
	/// <param name="width">The width of the channel, and of a row in memory.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Load(int* row, int x, int y, int width)
	{
		int* p = row + x;
		if (y == 0)
		{
			this.Left = x > 0 ? p[-1] : 0;
			this.Top = this.Left;
			this.TopLeft = this.Left;
			this.TopRight = this.Left;
			this.TopRightRight = this.Left;
			this.TopTop = this.Left;
			this.LeftLeft = x > 1 ? p[-2] : this.Left;
			return;
		}

		int* above = p - width;
		this.Top = above[0];
		if (x > 0)
		{
			this.Left = p[-1];
			this.TopLeft = above[-1];
			this.LeftLeft = x > 1 ? p[-2] : this.Left;
		}
		else
		{
			this.Left = this.Top;
			this.TopLeft = this.Top;
			this.LeftLeft = this.Top;
		}

		this.TopRight = x + 1 < width ? above[1] : this.Top;
		this.TopRightRight = x + 2 < width ? above[2] : this.TopRight;
		this.TopTop = y > 1 ? above[-width] : this.Top;
	}

	/// <summary>Returns a prediction.</summary>
	/// <param name="predictor">The predictor.</param>
	/// <param name="weighted">The prediction of the weighted predictor.</param>
	/// <returns>The prediction.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public readonly long Predict(JxlPredictor predictor, long weighted) => predictor switch
	{
		JxlPredictor.Zero => 0,
		JxlPredictor.Left => this.Left,
		JxlPredictor.Top => this.Top,
		JxlPredictor.AverageLeftTop => ((long)this.Left + this.Top) / 2,
		JxlPredictor.Select => Select(this.Left, this.Top, this.TopLeft),
		JxlPredictor.Gradient => Gradient(this.Left, this.Top, this.TopLeft),
		JxlPredictor.Weighted => weighted,
		JxlPredictor.TopRight => this.TopRight,
		JxlPredictor.TopLeft => this.TopLeft,
		JxlPredictor.LeftLeft => this.LeftLeft,
		JxlPredictor.AverageLeftTopLeft => ((long)this.Left + this.TopLeft) / 2,
		JxlPredictor.AverageTopLeftTop => ((long)this.TopLeft + this.Top) / 2,
		JxlPredictor.AverageTopTopRight => ((long)this.Top + this.TopRight) / 2,
		_ => ((6L * this.Top) - (2L * this.TopTop) + (7L * this.Left) + this.LeftLeft + this.TopRightRight + (3L * this.TopRight) + 8) / 16,
	};

	/// <summary>Returns left plus top minus top left, limited to the range of left and top.</summary>
	/// <param name="left">The sample to the left.</param>
	/// <param name="top">The sample above.</param>
	/// <param name="topLeft">The sample above to the left.</param>
	/// <returns>The prediction.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Gradient(int left, int top, int topLeft)
	{
		int min = Math.Min(left, top);
		int max = Math.Max(left, top);
		int gradient = left + top - topLeft;
		gradient = topLeft < min ? max : gradient;
		return topLeft > max ? min : gradient;
	}

	private static long Select(long left, long top, long topLeft) => Math.Abs(top - topLeft) < Math.Abs(left - topLeft) ? left : top;
}
