// Copyright (c) Ice Tea Group LLC.

#nullable disable

// Vector playback (SDM, docs/pdf/PLAN.md phase 4): instead of rasterizing, the renderer hands
// its fills, strokes and clips to a target that draws them on a System.Drawing.Graphics.

namespace System.Drawing.Pdf.Engine.Rendering
{
	/// <summary>Receives the segments of a path.</summary>
	internal interface IPathWalker
	{
		/// <summary>Starts a subpath.</summary>
		void MoveTo(double x, double y);

		/// <summary>Adds a line.</summary>
		void LineTo(double x, double y);

		/// <summary>Adds a cubic Bezier curve.</summary>
		void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3);

		/// <summary>Closes the subpath.</summary>
		void Close();
	}

	/// <summary>
	/// A clipping path of vector playback, in device space, linked to the clipping paths it intersects.
	/// </summary>
	internal sealed class VectorClip
	{
		/// <summary>Initializes a new instance of <see cref="VectorClip"/>.</summary>
		public VectorClip(RenderPath path, FillRule rule, VectorClip parent)
		{
			this.Path = path;
			this.Rule = rule;
			this.Parent = parent;
		}

		/// <summary>The path, in device space.</summary>
		public RenderPath Path { get; }

		/// <summary>The fill rule of the path.</summary>
		public FillRule Rule { get; }

		/// <summary>The clipping path this one intersects, or null.</summary>
		public VectorClip Parent { get; }
	}

	/// <summary>
	/// The target of vector playback: paths in device space, under the clip of the state.
	/// </summary>
	internal interface IVectorTarget
	{
		/// <summary>Fills a device space path.</summary>
		/// <param name="path">The path, in device space.</param>
		/// <param name="rule">The fill rule.</param>
		/// <param name="paint">The paint: <see cref="SolidPaint"/>, <see cref="ImagePaint"/> or another paint sampled in device space.</param>
		/// <param name="alpha">The constant alpha.</param>
		/// <param name="clip">The vector clipping paths, or null.</param>
		/// <param name="window">The clipping window in device space.</param>
		void Fill(RenderPath path, FillRule rule, Paint paint, double alpha, VectorClip clip, ClipRegion window);

		/// <summary>Strokes a device space path with a line style in user space.</summary>
		/// <param name="path">The path, in device space.</param>
		/// <param name="ctm">The user space to device space matrix of the line style.</param>
		/// <param name="style">The line style.</param>
		/// <param name="paint">The paint.</param>
		/// <param name="alpha">The constant alpha.</param>
		/// <param name="clip">The vector clipping paths, or null.</param>
		/// <param name="window">The clipping window in device space.</param>
		void Stroke(RenderPath path, Matrix ctm, StrokeStyle style, Paint paint, double alpha, VectorClip clip, ClipRegion window);
	}
}
