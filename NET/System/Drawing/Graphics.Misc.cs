// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

// Miscellaneous Graphics members that do not belong to a drawing area (for now the world transform as a
// Matrix3x2, used by the internal callers that avoid allocating a Matrix).
namespace System.Drawing
{
	/// <summary>
	/// Encapsulates a drawing surface.
	/// This class cannot be inherited.
	/// </summary>
	public sealed partial class Graphics : MarshalByRefObject, IDisposable
	{
		/// <summary>
		/// Gets or sets the world transform elements for this Graphics.
		/// </summary>
		/// <remarks>
		/// This is a more performant alternative to Transform that does not need disposal.
		/// </remarks>
		internal Matrix3x2 TransformElementsCore
		{
			get => this.matrix.MatrixElements;
			set => this.matrix.MatrixElements = value;
		}
	}
}
