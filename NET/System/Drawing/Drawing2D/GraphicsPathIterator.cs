// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Provides the ability to iterate through subpaths in a <see cref="GraphicsPath"/> and test the types of shapes
/// contained in each subpath. This class cannot be inherited.
/// </summary>
public sealed partial class GraphicsPathIterator : MarshalByRefObject, IDisposable
{
	private readonly GraphicsPath path;
	private bool isDisposed;
	private bool ownedPath;
	private int markerPosition;
	private int subPathPosition;
	private int pathTypePosition;

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPathIterator"/> class.
	/// </summary>
	/// <param name="path">
	/// The <see cref="GraphicsPath"/> object for which this helper class is to be initialized.
	/// </param>
	public GraphicsPathIterator(GraphicsPath? path)
	{
		// We do not have to have a path
		if (path is null)
		{
			this.path = new GraphicsPath();
			this.ownedPath = true;
		}
		else
		{
			// We will clone the path so if things change it will not effect the iterator
			this.path = (GraphicsPath)path.Clone();
		}
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="GraphicsPathIterator"/> class.
	/// </summary>
	~GraphicsPathIterator() => this.Dispose(false);

	/// <summary>
	/// Gets the number of points in the path.
	/// </summary>
	public int Count => this.path.PointCount;

	/// <summary>
	/// Gets the number of sub paths in the path.
	/// </summary>
	public int SubpathCount
	{
		get
		{
			int count = 0;
			byte current;
			const byte start = (byte)PathPointType.Start;

			for (int i = 0; i < this.path.PointsView.Length; i++)
			{
				current = this.path.TypesView[i];

				// Count only the starts
				if ((current & (byte)PathPointType.PathTypeMask) == start)
				{
					count++;
				}
			}

			return count;
		}
	}

	/// <summary>
	/// Copies the <see cref="GraphicsPath.PathPoints"/> property and <see cref="GraphicsPath.PathTypes"/> property
	/// arrays of the associated <see cref="GraphicsPath"/> into the two specified arrays.
	/// </summary>
	/// <param name="points">
	/// Upon return, contains an array of <see cref="PointF"/> structures that represents the points in the path.
	/// </param>
	/// <param name="types">Upon return, contains an array of bytes that represents the types of points in the path.</param>
	/// <param name="startIndex">Specifies the starting index of the arrays.</param>
	/// <param name="endIndex">Specifies the ending index of the arrays.</param>
	/// <returns>The number of points copied.</returns>
	public int CopyData(ref PointF[] points, ref byte[] types, int startIndex, int endIndex)
	{
		Arguments.ThrowIfNull(points, nameof(points));
		Arguments.ThrowIfNull(types, nameof(types));

		int count = endIndex - startIndex + 1;
		if ((points.Length != types.Length)
			|| endIndex < 0
			|| startIndex < 0
			|| endIndex < startIndex
			|| count > points.Length
			|| endIndex >= this.Count)
		{
			throw new ArgumentException("Incorrect arguments.");
		}

		int resultCount = 0;
		for (int s = startIndex, i = 0; s <= endIndex; s++, i++)
		{
			points[i] = this.path.PointsView[s];
			types[i] = this.path.TypesView[s];
			resultCount++;
		}

		return resultCount;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Copies the <see cref="GraphicsPath.PathPoints"/> property and <see cref="GraphicsPath.PathTypes"/> property
	/// arrays of the associated <see cref="GraphicsPath"/> into the two specified arrays.
	/// </summary>
	/// <param name="points">
	/// Upon return, contains an array of <see cref="PointF"/> structures that represents the points in the path.
	/// </param>
	/// <param name="types">Upon return, contains an array of bytes that represents the types of points in the path.</param>
	/// <returns>The number of points copied.</returns>
	public int Enumerate(ref PointF[] points, ref byte[] types)
	{
		Arguments.ThrowIfNull(points, nameof(points));
		Arguments.ThrowIfNull(types, nameof(types));

		if (points.Length == 0)
		{
			return 0;
		}

		return this.CopyData(ref points, ref types, 0, this.Count - 1);
	}

	/// <summary>
	/// Indicates whether the path associated with this <see cref="GraphicsPathIterator"/> contains a curve.
	/// </summary>
	/// <returns>
	/// This method returns <c>true</c> if the current subpath contains a curve; otherwise, <c>false</c>.
	/// </returns>
	public bool HasCurve()
		=> GeometryUtilities.PathHasCurve(this.path);

	/// <summary>
	/// Moves the iterator to the next marker in the path.
	/// </summary>
	/// <param name="path">The <see cref="GraphicsPath"/> object to which the points will be copied.</param>
	/// <returns>The number of points between this marker and the next.</returns>
	public int NextMarker(GraphicsPath path)
	{
		int resultCount = 0;

		// There are no paths or markers or we are done with all the markers
		if (path == null ||
			this.path.PointsView.Length == 0 ||
			this.markerPosition == this.path.PointsView.Length)
		{
			return resultCount;
		}

		// Clear the existing values from path
		if (path.PointsView.Length > 0)
		{
			FillMode mode = path.FillMode;
			path.Reset();
			path.FillMode = mode;
		}

		int index;
		for (index = this.markerPosition; index < this.path.PointsView.Length; index++)
		{
			byte type = this.path.TypesView[index];
			PointF point = this.path.PointsView[index];
			path.Append(point.X, point.Y, (PathPointType)type, false);

			// Copy the marker and stop copying the points when we reach a marker type
			if ((type & (byte)PathPointType.PathMarker) != 0)
			{
				index++;
				break;
			}
		}

		resultCount = index - this.markerPosition;
		this.markerPosition = index;

		return resultCount;
	}

	/// <summary>
	/// Increments the <see cref="GraphicsPathIterator"/> to the next marker in the path and returns the start
	/// and stop indexes by way of the <see langword="out"/> parameters.
	/// </summary>
	/// <param name="startIndex">
	/// The integer reference supplied to this parameter receives the index of the point that starts a subpath.
	/// </param>
	/// <param name="endIndex">
	/// The integer reference supplied to this parameter receives the index of the point that ends the
	/// subpath to which <paramref name="startIndex"/> points.
	/// </param>
	/// <returns>The number of points between this marker and the next.</returns>
	public int NextMarker(out int startIndex, out int endIndex)
	{
		int resultCount = 0;
		startIndex = 0;
		endIndex = 0;

		// There are no markers or we are done with all the markers
		if (this.path.PointsView.Length == 0 ||
			this.markerPosition == this.path.PointsView.Length)
		{
			return resultCount;
		}

		int index;
		for (index = this.markerPosition; index < this.path.TypesView.Length; index++)
		{
			byte type = this.path.TypesView[index];
			if ((type & (byte)PathPointType.PathMarker) != 0)
			{
				index++;
				break;
			}
		}

		startIndex = this.markerPosition;
		endIndex = index - 1;
		resultCount = endIndex - startIndex + 1;
		this.markerPosition = index;

		return resultCount;
	}

	/// <summary>
	/// Gets the starting index and the ending index of the next group of data points that all have the same type.
	/// </summary>
	/// <param name="pathType">
	/// Receives the point type shared by all points in the group. Possible types can be retrieved from
	/// the <see cref="PathPointType"/> enumeration.
	/// </param>
	/// <param name="startIndex">Receives the starting index of the group of points.</param>
	/// <param name="endIndex">Receives the ending index of the group of points.</param>
	/// <returns>
	/// This method returns the number of data points in the group.
	/// If there are no more groups in the path, this method returns 0.
	/// </returns>
	public int NextPathType(out byte pathType, out int startIndex, out int endIndex)
	{
		int resultCount = 0;
		pathType = 0;
		startIndex = 0;
		endIndex = 0;

		int index;
		byte currentType;
		byte lastTypeSeen;

		// There are no sub paths or we are done with all the sub paths
		if ((this.path.PointsView.Length == 0) || (this.subPathPosition == 0))
		{
			return resultCount;
		}
		else if (this.pathTypePosition < this.subPathPosition)
		{
			// Path type position lags behind sub path position
			lastTypeSeen = this.path.TypesView[this.pathTypePosition + 1];

			// Mask the flags
			lastTypeSeen &= (byte)PathPointType.PathTypeMask;

			// Check for the change in type
			for (index = this.pathTypePosition + 2; index < this.subPathPosition; index++)
			{
				currentType = this.path.TypesView[index];
				currentType &= (byte)PathPointType.PathTypeMask;

				if (currentType != lastTypeSeen)
				{
					break;
				}
			}

			startIndex = this.pathTypePosition;
			endIndex = index - 1;
			resultCount = endIndex - startIndex + 1;
			pathType = lastTypeSeen;

			// If lastTypeSeen is a line, it becomes the starting point for the next
			// path type. We get this when we have connected figures. We need to step
			// back in that case. We don't need to step back if we are finished with
			// current sub path.
			if ((lastTypeSeen == (byte)PathPointType.Line) && (index != this.subPathPosition))
			{
				this.pathTypePosition = index - 1;
			}
			else
			{
				this.pathTypePosition = index;
			}
		}
		else
		{
			// If path type position and sub path position coincide we return the resultCount = 0
			resultCount = 0;
		}

		return resultCount;
	}

	/// <summary>
	/// Gets the next figure (subpath) from the associated path of this <see cref="GraphicsPathIterator"/>.
	/// </summary>
	/// <param name="path">
	/// A <see cref="GraphicsPath"/> that is to have its data points set to match the data points of
	/// the retrieved figure (subpath) for this iterator.
	/// </param>
	/// <param name="isClosed">
	/// Indicates whether the current subpath is closed.
	/// It is <c>true</c> if the figure is closed, otherwise it is <c>false</c>.
	/// </param>
	/// <returns>
	/// The number of data points in the retrieved figure (subpath).
	/// If there are no more figures to retrieve, zero is returned.
	/// </returns>
	public int NextSubpath(GraphicsPath path, out bool isClosed)
	{
		int resultCount = 0;

		// There are no sub paths or we are done with all the sub paths
		if (path == null ||
			this.path.PointsView.Length == 0 ||
			this.subPathPosition == this.path.PointsView.Length)
		{
			isClosed = false;
			return resultCount;
		}

		// Clear the existing values from path
		if (this.path.PointsView.Length > 0)
		{
			FillMode mode = path.FillMode;
			path.Reset();
			path.FillMode = mode;
		}

		// Copy the starting point
		byte currentType = this.path.TypesView[this.subPathPosition];
		PointF point = this.path.PointsView[this.subPathPosition];
		path.Append(point.X, point.Y, (PathPointType)currentType, false);

		// Check for next start point
		int index;
		for (index = this.subPathPosition + 1; index < this.path.PointsView.Length; index++)
		{
			currentType = this.path.TypesView[index];

			// Copy the start point till next start point
			if ((currentType & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Start)
			{
				break;
			}

			point = this.path.PointsView[index];
			path.Append(point.X, point.Y, (PathPointType)currentType, false);
		}

		resultCount = index - this.subPathPosition;

		// set positions for next iteration
		this.pathTypePosition = this.subPathPosition;
		this.subPathPosition = index;

		// Check if last sub path was closed
		currentType = this.path.TypesView[index - 1];
		isClosed = (currentType & (byte)PathPointType.CloseSubpath) != 0;

		return resultCount;
	}

	/// <summary>
	/// Moves the <see cref="GraphicsPathIterator"/> to the next subpath in the path.
	/// The start index and end index of the next subpath are contained in the <see langword="out"/> parameters.
	/// </summary>
	/// <param name="startIndex">Receives the starting index of the next subpath.</param>
	/// <param name="endIndex">Receives the ending index of the next subpath.</param>
	/// <param name="isClosed">
	/// Indicates whether the current subpath is closed.
	/// It is <c>true</c> if the figure is closed, otherwise it is <c>false</c>.
	/// </param>
	/// <returns>
	/// The number of subpaths in the <see cref="GraphicsPath"/> object.
	/// </returns>
	public int NextSubpath(out int startIndex, out int endIndex, out bool isClosed)
	{
		int resultCount = 0;
		startIndex = 0;
		endIndex = 0;

		// There are no sub paths or we are done with all the sub paths
		if ((this.path.TypesView.Length == 0) ||
			(this.subPathPosition == this.path.TypesView.Length))
		{
			// we don't touch startIndex and endIndex in this case
			isClosed = false;
			return resultCount;
		}

		// Check for next start point
		int index;
		byte currentType;
		for (index = this.subPathPosition + 1; index < this.path.TypesView.Length; index++)
		{
			currentType = this.path.TypesView[index];
			if ((currentType & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Start)
			{
				break;
			}
		}

		startIndex = this.subPathPosition;
		endIndex = index - 1;
		resultCount = endIndex - startIndex + 1;

		// Set positions for next iteration
		this.pathTypePosition = this.subPathPosition;
		this.subPathPosition = index;

		// Check if last sub path was closed
		currentType = this.path.TypesView[index - 1];
		isClosed = (currentType & (byte)PathPointType.CloseSubpath) != 0;

		return resultCount;
	}

	/// <summary>
	/// Rewinds this <see cref="GraphicsPathIterator"/> to the beginning of its associated path.
	/// </summary>
	/// <remarks>
	/// The first time you call the <see cref="NextSubpath(GraphicsPath, out bool)"/> method of an iterator, it gets
	/// the first figure (subpath) of that iterator's associated path.
	/// The second time, it gets the second figure, and so on. When you call the <see cref="Rewind"/> method, the
	/// sequence starts over; that is, after you call <see cref="Rewind"/>, the next call to
	/// <see cref="NextSubpath(GraphicsPath, out bool)"/> gets the first figure in the path.
	/// The <see cref="NextMarker(GraphicsPath)"/> and <see cref="NextPathType(out byte, out int, out int)"/> methods
	/// behave similarly.
	/// </remarks>
	public void Rewind()
	{
		this.subPathPosition = 0;
		this.pathTypePosition = 0;
		this.markerPosition = 0;
	}

	private void Dispose(bool disposing)
	{
		if (!this.isDisposed)
		{
			if (disposing)
			{
				if (this.ownedPath)
				{
					this.path.Dispose();
				}
			}

			this.isDisposed = true;
			this.ownedPath = false;
		}
	}
}
