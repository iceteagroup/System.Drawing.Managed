// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a 5 x 5 matrix that contains the homogeneous coordinates for the RGBA space.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public sealed class ColorMatrix
{
	private readonly float[,] matrix;

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorMatrix"/> class.
	/// </summary>
	public ColorMatrix()
	{
		this.matrix = new float[5, 5];
		this[0, 0] = 1F;
		this[1, 1] = 1F;
		this[2, 2] = 1F;
		this[3, 3] = 1F;
		this[4, 4] = 1F;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorMatrix"/> class with the elements in the specified matrix.
	/// </summary>
	/// <param name="newColorMatrix">The values of the elements for the new <see cref="ColorMatrix"/>.</param>
	[CLSCompliant(false)]
	public ColorMatrix(float[][] newColorMatrix)
	{
		Arguments.ThrowIfNull(newColorMatrix, nameof(newColorMatrix));

		// System.Drawing reads the first 5 × 5 values: smaller arrays throw IndexOutOfRangeException (GDI+ goldens),
		// extra rows and columns are ignored.
		this.matrix = new float[5, 5];
		for (int y = 0; y < 5; y++)
		{
			for (int x = 0; x < 5; x++)
			{
				this.matrix[y, x] = newColorMatrix[y][x];
			}
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorMatrix"/> class with 25 values in row-major order
	/// (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="newColorMatrix">The 25 elements, row by row (<c>Matrix00</c>, <c>Matrix01</c>, ...).</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="newColorMatrix"/> does not have 25 values.</exception>
	// GDI+ parity: verified by the imageattributes/colormatrix-span-length golden (System.Drawing.Common 9.0.23).
	public ColorMatrix(params ReadOnlySpan<float> newColorMatrix)
	{
		if (newColorMatrix.Length != 25)
		{
			// System.Drawing.Common throws ArgumentOutOfRangeException (imageattributes/colormatrix-span-length).
			throw new ArgumentOutOfRangeException(nameof(newColorMatrix), "The color matrix must have 25 values.");
		}

		this.matrix = new float[5, 5];
		for (int y = 0; y < 5; y++)
		{
			for (int x = 0; x < 5; x++)
			{
				this.matrix[y, x] = newColorMatrix[(y * 5) + x];
			}
		}
	}

	internal ColorMatrix(ColorMatrix colorMatrix)
	{
		this.matrix = new float[5, 5];
		for (int y = 0; y < 5; y++)
		{
			for (int x = 0; x < 5; x++)
			{
				this.matrix[y, x] = colorMatrix[y, x];
			}
		}
	}

	/// <summary>
	/// Gets or sets the element at the 0th row and 0th column.
	/// </summary>
	public float Matrix00
	{
		get => this[0, 0];
		set => this[0, 0] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 0th row and 1st column.
	/// </summary>
	public float Matrix01
	{
		get => this[0, 1];
		set => this[0, 1] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 0th row and 2nd column.
	/// </summary>
	public float Matrix02
	{
		get => this[0, 2];
		set => this[0, 2] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 0th row and 3rd column.
	/// </summary>
	public float Matrix03
	{
		get => this[0, 3];
		set => this[0, 3] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 0th row and 4th column.
	/// </summary>
	public float Matrix04
	{
		get => this[0, 4];
		set => this[0, 4] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 1st row and 0th column.
	/// </summary>
	public float Matrix10
	{
		get => this[1, 0];
		set => this[1, 0] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 1st row and 1st column.
	/// </summary>
	public float Matrix11
	{
		get => this[1, 1];
		set => this[1, 1] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 1st row and 2nd column.
	/// </summary>
	public float Matrix12
	{
		get => this[1, 2];
		set => this[1, 2] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 1st row and 3rd column.
	/// </summary>
	public float Matrix13
	{
		get => this[1, 3];
		set => this[1, 3] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 1st row and 4th column.
	/// </summary>
	public float Matrix14
	{
		get => this[1, 4];
		set => this[1, 4] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 2nd row and 0th column.
	/// </summary>
	public float Matrix20
	{
		get => this[2, 0];
		set => this[2, 0] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 2nd row and 1st column.
	/// </summary>
	public float Matrix21
	{
		get => this[2, 1];
		set => this[2, 1] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 2nd row and 2nd column.
	/// </summary>
	public float Matrix22
	{
		get => this[2, 2];
		set => this[2, 2] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 2nd row and 3rd column.
	/// </summary>
	public float Matrix23
	{
		get => this[2, 3];
		set => this[2, 3] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 2nd row and 4th column.
	/// </summary>
	public float Matrix24
	{
		get => this[2, 4];
		set => this[2, 4] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 3rd row and 0th column.
	/// </summary>
	public float Matrix30
	{
		get => this[3, 0];
		set => this[3, 0] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 3rd row and 1st column.
	/// </summary>
	public float Matrix31
	{
		get => this[3, 1];
		set => this[3, 1] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 3rd row and 2nd column.
	/// </summary>
	public float Matrix32
	{
		get => this[3, 2];
		set => this[3, 2] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 3rd row and 3rd column.
	/// </summary>
	public float Matrix33
	{
		get => this[3, 3];
		set => this[3, 3] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 3rd row and 4th column.
	/// </summary>
	public float Matrix34
	{
		get => this[3, 4];
		set => this[3, 4] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 4th row and 0th column.
	/// </summary>
	public float Matrix40
	{
		get => this[4, 0];
		set => this[4, 0] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 4th row and 1st column.
	/// </summary>
	public float Matrix41
	{
		get => this[4, 1];
		set => this[4, 1] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 4th row and 2nd column.
	/// </summary>
	public float Matrix42
	{
		get => this[4, 2];
		set => this[4, 2] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 4th row and 3rd column.
	/// </summary>
	public float Matrix43
	{
		get => this[4, 3];
		set => this[4, 3] = value;
	}

	/// <summary>
	/// Gets or sets the element at the 4th row and 4th column.
	/// </summary>
	public float Matrix44
	{
		get => this[4, 4];
		set => this[4, 4] = value;
	}

	/// <summary>
	/// Gets or sets the value of the specified element of this <see cref="ColorMatrix"/>.
	/// </summary>
	/// <param name="row">The row of the element.</param>
	/// <param name="column">The column of the element.</param>
	public float this[int row, int column]
	{
		get => this.matrix[row, column];
		set => this.matrix[row, column] = value;
	}
}
