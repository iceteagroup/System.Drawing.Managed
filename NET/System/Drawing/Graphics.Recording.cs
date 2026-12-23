// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Raster;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Recording;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// A <see cref="Graphics"/> created by <see cref="FromImage(Image)"/> on a <see cref="Metafile"/> that is being
/// recorded writes its drawing as EMF+ records: every drawing method checks <c>recorder</c> once and hands the call to
/// the <see cref="MetafileRecorder"/> instead of rasterizing it (the raster path is unchanged when it is
/// <see langword="null"/>). The state of the graphics (transformations, clip, settings, saved states and containers)
/// is kept as for any graphics, so the state queries work against the reference device of the metafile.
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>The recorder of a graphics that records into a metafile or draws a PDF page, or <see langword="null"/>.</summary>
	private GraphicsRecorder? recorder;

	/// <summary>Whether the setters do not record (the restore of a saved state, recorded as one record).</summary>
	private bool recordingSuppressed;

	/// <summary>
	/// Initializes a new instance of the <see cref="Graphics"/> class that records into a metafile.
	/// </summary>
	/// <param name="metafile">The metafile being recorded.</param>
	/// <param name="recorder">The recorder.</param>
	/// <param name="surface">The drawing surface in reference device pixels.</param>
	private Graphics(Metafile metafile, MetafileRecorder recorder, RectangleF surface)
	{
		this.image = metafile;
		metafile.AttachGraphics();
		this.recorder = recorder;
		this.clip = new();
		this.surfaceBounds = surface;
		this.matrix = new();
		this.stateStack = new();
		this.DpiX = recorder.Device.DpiX;
		this.DpiY = recorder.Device.DpiY;
		this.pageUnit = GraphicsUnit.Display;
		this.GraphicsType = GraphicsType.Screen;
		this.StrictPixelOffset = DefaultStrictPixelOffset;
		this.CrispRoundedRectangles = DefaultCrispRoundedRectangles;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Graphics"/> class that draws a PDF page: its drawing calls become PDF
	/// content (see <see cref="Pdf.Writing.PdfPageRecorder"/>). Device space is the page at 96 dpi.
	/// </summary>
	/// <param name="placeholder">An image the graphics is attached to (owned by the caller, never drawn on).</param>
	/// <param name="recorder">The recorder of the page.</param>
	private Graphics(Image placeholder, Pdf.Writing.PdfPageRecorder recorder)
	{
		this.image = placeholder;
		placeholder.AttachGraphics();
		this.recorder = recorder;
		this.clip = new();
		this.surfaceBounds = new RectangleF(PointF.Empty, recorder.DeviceSize);
		this.matrix = new();
		this.stateStack = new();
		this.DpiX = Pdf.Writing.PdfPageRecorder.DeviceDpi;
		this.DpiY = Pdf.Writing.PdfPageRecorder.DeviceDpi;
		this.pageUnit = GraphicsUnit.Display;
		this.GraphicsType = GraphicsType.Screen;
		this.StrictPixelOffset = DefaultStrictPixelOffset;
		this.CrispRoundedRectangles = DefaultCrispRoundedRectangles;
	}

	/// <summary>Gets the drawing surface in device pixels (the image, or the frame of a recording metafile).</summary>
	internal RectangleF SurfaceBounds => this.surfaceBounds;

	/// <summary>Gets the recorder of a graphics that records into a metafile, or <see langword="null"/>.</summary>
	internal GraphicsRecorder? Recorder => this.recorder;

	/// <summary>Gets a value indicating whether this graphics records into a metafile.</summary>
	internal bool IsRecordingMetafile => this.recorder is MetafileRecorder;

	/// <summary>
	/// Gets the recorder that the setters of the settings, the page and the world transformation record into: like
	/// GDI+, a graphics that records into a metafile writes a state record when a setter changes the state, at that
	/// point of the record stream (the metafiles/record-* goldens), and nothing when a restore changes it.
	/// </summary>
	private GraphicsRecorder? SettingRecorder => this.recordingSuppressed ? null : this.recorder;

	/// <summary>Returns the smoothing mode GDI+ keeps for a mode that is set: HighQuality as AntiAlias, HighSpeed as None.</summary>
	/// <param name="mode">The mode that is set.</param>
	/// <returns>The mode that is kept and recorded.</returns>
	private static SmoothingMode RecordedSmoothing(SmoothingMode mode) => mode switch
	{
		SmoothingMode.HighQuality => SmoothingMode.AntiAlias,
		SmoothingMode.HighSpeed => SmoothingMode.None,
		_ => mode,
	};

	/// <summary>
	/// Returns the visible clip bounds of a graphics that records into a metafile: the bounds of the clip in world
	/// coordinates, unbounded by a drawing surface; the infinite region (±4194304 device pixels) when there is no clip
	/// (GDI+ 10.0.26100: the metafiles/record-frame-inch golden reports -43690.66 inches and 87381.33 inches with the
	/// Inch page unit at 96 dpi).
	/// </summary>
	/// <returns>The bounds.</returns>
	private RectangleF GetRecordingVisibleClipBounds()
	{
		Region clip = this.EffectiveClip;
		if (!clip.IsInfiniteNode)
		{
			using Region visible = clip.Clone();
			if (Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
			{
				visible.Transform(inverse);
			}

			return visible.IsEmpty(this) ? RectangleF.Empty : visible.GetBounds();
		}

		RectangleF device = ScanRegion.InfiniteBounds;
		if (!Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 toWorld))
		{
			return device;
		}

		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[new(device.Left, device.Top), new(device.Right, device.Top), new(device.Right, device.Bottom), new(device.Left, device.Bottom)])
		{
			Vector2 p = Vector2.Transform(corner, toWorld);
			minX = MathF.Min(minX, p.X);
			minY = MathF.Min(minY, p.Y);
			maxX = MathF.Max(maxX, p.X);
			maxY = MathF.Max(maxY, p.Y);
		}

		return RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	/// <summary>
	/// Replaces the clip with a device region without recording it (the restore of a saved state, which the
	/// metafile records as EmfPlusRestore).
	/// </summary>
	/// <param name="deviceClip">The clip, in device coordinates; the graphics takes it over.</param>
	internal void RestoreDeviceClip(Region deviceClip) => this.ReplaceClip(deviceClip);

	/// <summary>Sets the world transformation as the <see cref="Transform"/> setter does, without a
	/// <see cref="Matrix"/> for it (the restore of a saved state).</summary>
	/// <param name="elements">The transformation.</param>
	internal void RestoreTransform(in Matrix3x2 elements)
	{
		Matrix3x2 previous = this.matrix.MatrixElements;
		this.matrix.MatrixElements = elements;
		if (!this.matrix.IsInvertible)
		{
			this.matrix.MatrixElements = previous;
			throw new ArgumentException("Parameter is not valid.", "value");
		}

		this.SettingRecorder?.SetWorldTransform(elements);
	}

	/// <summary>Creates a graphics that draws a PDF page; disposing it writes the page.</summary>
	/// <param name="recorder">The recorder of the page.</param>
	/// <param name="placeholder">An image the graphics is attached to (owned by the caller, disposed after the graphics).</param>
	/// <returns>The graphics.</returns>
	internal static Graphics FromPdfPage(Pdf.Writing.PdfPageRecorder recorder, Image placeholder) => new(placeholder, recorder);

	/// <summary>Ends the recording of a metafile when its graphics is disposed.</summary>
	private void EndRecording()
	{
		if (this.recorder is MetafileRecorder)
		{
			this.recorder = null;
			((Metafile)this.image).CompleteRecording();
		}
		else if (this.recorder is Pdf.Writing.PdfPageRecorder page)
		{
			this.recorder = null;
			page.Complete();
		}
	}
}
