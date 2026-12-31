// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// The name of the <see cref="AppContext"/> switch that sets the initial value of
	/// <see cref="DefaultCrispRoundedRectangles"/>.
	/// </summary>
	internal const string CrispRoundedRectanglesSwitchName = "System.Drawing.Managed.CrispRoundedRectangles";

	/// <summary>
	/// Gets or sets a value indicating whether new <see cref="Graphics"/> objects draw rounded rectangles with crisp
	/// edges: the initial value of <see cref="CrispRoundedRectangles"/>. This is an extension of
	/// System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// The initial value is read from the <see cref="AppContext"/> switch
	/// <c>System.Drawing.Managed.CrispRoundedRectangles</c> and is <see langword="false"/> when the switch is not set.
	/// Changing the value does not change existing <see cref="Graphics"/> objects.
	/// </remarks>
	public static bool DefaultCrispRoundedRectangles { get; set; } =
		AppContext.TryGetSwitch(CrispRoundedRectanglesSwitchName, out bool isEnabled) && isEnabled;

	/// <summary>
	/// Gets or sets a value indicating whether <see cref="DrawRoundedRectangle(Pen, RectangleF, SizeF)"/> and
	/// <see cref="FillRoundedRectangle(Brush, RectangleF, SizeF)"/> draw crisp straight edges with smooth corners. This
	/// is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When <see langword="false"/> (the default) both methods draw the path of
	/// <see cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/> with the settings of the <see cref="Graphics"/>,
	/// as GDI+ does: the outline is centered on the rectangle, so with <see cref="SmoothingMode.AntiAlias"/> an even pen
	/// width ends in the middle of a pixel and leaves a soft line along each straight edge.
	/// </para>
	/// <para>
	/// When <see langword="true"/> both methods are antialiased whatever the <see cref="SmoothingMode"/>, and the outline
	/// lies inside the rectangle: its outer edge has the bounds and the corners of the filled rounded rectangle, so a
	/// rectangle at integer coordinates has crisp edges with every integer pen width. A one pixel wide outline is
	/// therefore one pixel narrower and lower than the default one, which also covers the right and bottom coordinates.
	/// </para>
	/// <para>
	/// The value is saved and restored with the state of the <see cref="Graphics"/>, like
	/// <see cref="StrictPixelOffset"/>.
	/// </para>
	/// </remarks>
	public bool CrispRoundedRectangles { get; set; }

	/// <summary>
	/// Fills the interior of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="brush"><see cref="Brush"/> that determines the characteristics of the fill.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="brush"/> is <see langword="null"/>.</exception>
	public void FillRoundedRectangle(Brush brush, Rectangle rect, Size radius)
		=> this.FillRoundedRectangle(brush, (RectangleF)rect, (SizeF)radius);

	/// <summary>
	/// Fills the interior of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="brush"><see cref="Brush"/> that determines the characteristics of the fill.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="brush"/> is <see langword="null"/>.</exception>
	/// <remarks>The shape is the figure of <see cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/>.</remarks>
	public void FillRoundedRectangle(Brush brush, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(brush);

		if (this.CrispRoundedRectangles)
		{
			this.FillCrispRoundedRectangle(brush, rect, radius);
			return;
		}

		if (this.CanCalculateShapes && this.TryFillShape(brush, rect, radius))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRoundedRectangle(rect, radius);
		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Draws the outline of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="pen"><see cref="Pen"/> that determines the color, width, and style of the outline.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pen"/> is <see langword="null"/>.</exception>
	public void DrawRoundedRectangle(Pen pen, Rectangle rect, Size radius)
		=> this.DrawRoundedRectangle(pen, (RectangleF)rect, (SizeF)radius);

	/// <summary>
	/// Draws the outline of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="pen"><see cref="Pen"/> that determines the color, width, and style of the outline.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pen"/> is <see langword="null"/>.</exception>
	/// <remarks>The shape is the figure of <see cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/>.</remarks>
	public void DrawRoundedRectangle(Pen pen, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(pen);

		if (this.CrispRoundedRectangles && rect.Width > 0 && rect.Height > 0 && radius.Width > 0 && radius.Height > 0)
		{
			this.DrawCrispRoundedRectangle(pen, rect, radius);
			return;
		}

		if (this.CanCalculateShapes && this.TryStrokeShape(pen, rect, radius))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRoundedRectangle(rect, radius);
		this.DrawPathCore(pen, path);
	}

	/// <summary>Draws an outline inside the rectangle (<see cref="CrispRoundedRectangles"/>).</summary>
	/// <param name="pen">The pen.</param>
	/// <param name="rect">The bounds of the outer edge; not empty.</param>
	/// <param name="radius">The size of the corner ellipse of the outer edge; not empty.</param>
	private void DrawCrispRoundedRectangle(Pen pen, RectangleF rect, SizeF radius)
	{
		this.ThrowIfDisposed();

		// The width of the line in world units: a pen thinner than a device pixel draws one device pixel.
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		float scaleX = new Vector2(worldToDevice.M11, worldToDevice.M12).Length();
		float scaleY = new Vector2(worldToDevice.M21, worldToDevice.M22).Length();
		float lineX = scaleX > 0 ? Math.Max(pen.Width, 1F / scaleX) : pen.Width;
		float lineY = scaleY > 0 ? Math.Max(pen.Width, 1F / scaleY) : pen.Width;

		if (pen.Alignment != PenAlignment.Inset)
		{
			if (lineX * 2 >= rect.Width || lineY * 2 >= rect.Height)
			{
				// The lines of opposite sides meet: nothing of the inside is left.
				this.FillCrispRoundedRectangle(pen.StrokeBrush, rect, radius);
				return;
			}

			// The center line. Its corners are smaller than the outer ones by the pen width, and never empty: the outer
			// corner of a line wider than the corner is as round as the line allows.
			rect = RectangleF.Inflate(rect, -lineX / 2, -lineY / 2);
			radius = new SizeF(Math.Max(radius.Width - lineX, lineX / 1000), Math.Max(radius.Height - lineY, lineY / 1000));
		}

		(SmoothingMode smoothing, PixelOffsetMode offset, bool strict) = this.BeginCrisp();
		try
		{
			if (this.CanCalculateShapes && this.TryStrokeShape(pen, rect, radius))
			{
				return;
			}

			GraphicsPath path = this.RentPath();
			path.AddRoundedRectangle(rect, radius);
			this.DrawPathCore(pen, path);
		}
		finally
		{
			this.EndCrisp(smoothing, offset, strict);
		}
	}

	/// <summary>Fills a rounded rectangle on the crisp pixel grid (<see cref="CrispRoundedRectangles"/>).</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="rect">The bounds.</param>
	/// <param name="radius">The size of the corner ellipse.</param>
	private void FillCrispRoundedRectangle(Brush brush, RectangleF rect, SizeF radius)
	{
		(SmoothingMode smoothing, PixelOffsetMode offset, bool strict) = this.BeginCrisp();
		try
		{
			if (this.CanCalculateShapes && this.TryFillShape(brush, rect, radius))
			{
				return;
			}

			GraphicsPath path = this.RentPath();
			path.AddRoundedRectangle(rect, radius);
			this.FillPathCore(brush, path);
		}
		finally
		{
			this.EndCrisp(smoothing, offset, strict);
		}
	}

	/// <summary>Selects antialiasing and pixels that start at integer coordinates.</summary>
	/// <returns>The settings to restore with <see cref="EndCrisp"/>.</returns>
	private (SmoothingMode Smoothing, PixelOffsetMode Offset, bool Strict) BeginCrisp()
	{
		var state = (this.smoothingMode, this.pixelOffsetMode, this.StrictPixelOffset);
		this.SmoothingMode = SmoothingMode.AntiAlias;
		this.PixelOffsetMode = PixelOffsetMode.HighQuality;
		this.StrictPixelOffset = true;
		return state;
	}

	private void EndCrisp(SmoothingMode smoothing, PixelOffsetMode offset, bool strict)
	{
		this.SmoothingMode = smoothing;
		this.PixelOffsetMode = offset;
		this.StrictPixelOffset = strict;
	}
}
