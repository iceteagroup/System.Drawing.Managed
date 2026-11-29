// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D
{
	/// <summary>
	/// Contains the graphical data that makes up a <see cref="GraphicsPath"/> object. This class cannot be inherited.
	/// </summary>
	public sealed class PathData
	{
		/// <summary>
		/// Gets or sets an array of <see cref="PointF"/> structures that represents the points through which the path is constructed.
		/// </summary>
		public PointF[]? Points
		{
			get;
			set;
		}

		/// <summary>
		/// Gets or sets the types of the corresponding points in the path.
		/// </summary>
		public byte[]? Types
		{
			get;
			set;
		}
	}
}
