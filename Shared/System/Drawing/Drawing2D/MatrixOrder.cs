// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies the order for matrix transform operations.
/// </summary>
/// <remarks>
/// Matrix transform operations are not necessarily commutative. The order in which they are applied is important.
/// </remarks>
public enum MatrixOrder
{
	/// <summary>
	/// The new operation is applied before the old operation.
	/// </summary>
	Prepend,

	/// <summary>
	/// The new operation is applied after the old operation.
	/// </summary>
	Append
}
