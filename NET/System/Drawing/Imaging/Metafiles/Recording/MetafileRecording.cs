// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// The state of a <see cref="Metafile"/> created for recording, until the recording ends: the picture frame, the
/// description, where the metafile is written, and the recorder of the <see cref="Graphics"/> that records into it.
/// </summary>
/// <remarks>
/// <para>
/// The reference device is a 96 dpi video display of <see cref="MetafileRecorder.ReferenceWidth"/> x
/// <see cref="MetafileRecorder.ReferenceHeight"/> pixels (<see cref="MetafileRecorder.ReferenceWidthMm"/> x
/// <see cref="MetafileRecorder.ReferenceHeightMm"/> mm), whatever the device context handle given to the
/// constructor: a handle cannot be queried off Windows. GDI+ parity: unverified (GDI+ uses the device of the handle).
/// </para>
/// <para>
/// <see cref="EmfType.EmfPlusOnly"/> writes EMF+ records, <see cref="EmfType.EmfOnly"/> GDI records
/// (<see cref="EmfGdiWriter"/>), and <see cref="EmfType.EmfPlusDual"/> both: the EMF+ records, then their GDI
/// equivalent.
/// </para>
/// </remarks>
internal sealed class MetafileRecording
{
	private Stream? target;
	private bool ownsTarget;

	private MetafileRecording(RectangleF frame, EmfType type, string? description, MetafileReferenceDevice device)
	{
		this.Frame = frame;
		this.Type = type;
		this.Description = description;
		this.Device = device;
	}

	/// <summary>Gets the reference device.</summary>
	public MetafileReferenceDevice Device { get; }

	/// <summary>
	/// Gets or sets a value indicating whether the drawing lands on white paper (a printed page): the GDI records clear
	/// with the colour over white.
	/// </summary>
	public bool WhitePage { get; set; }

	/// <summary>
	/// Gets or sets a Windows device context of the reference device (a printer), or zero: the device context that
	/// <see cref="Graphics.GetHdc"/> returns records against it, so its units are the pixels of the device.
	/// </summary>
	public IntPtr ReferenceHdc { get; set; }

	/// <summary>Gets the picture frame in reference device pixels, or an empty rectangle for the bounds of the drawing.</summary>
	public RectangleF Frame { get; }

	/// <summary>Gets the EmfType asked for.</summary>
	public EmfType Type { get; }

	/// <summary>Gets the description, or <see langword="null"/>.</summary>
	public string? Description { get; }

	/// <summary>Gets or sets the recorder of the recording graphics, or <see langword="null"/> before Graphics.FromImage.</summary>
	public MetafileRecorder? Recorder { get; set; }

	/// <summary>Gets or sets a value indicating whether a recording graphics was created (only one can be).</summary>
	public bool GraphicsCreated { get; set; }

	/// <summary>
	/// Gets the bounds of the image while it is recorded: the frame in whole pixels, or the reference device.
	/// </summary>
	public Rectangle ProvisionalBounds
		=> this.Frame.Width > 0 && this.Frame.Height > 0
			? Rectangle.Round(this.Frame)
			: new Rectangle(0, 0, this.Device.Width, this.Device.Height);

	/// <summary>
	/// Gets the drawing surface of the recording graphics in reference device pixels: the frame, or the reference
	/// device when the frame is empty. GDI+ parity: unverified (the visible clip of a GDI+ recording graphics).
	/// </summary>
	public RectangleF Surface
		=> this.Frame.Width > 0 && this.Frame.Height > 0
			? this.Frame
			: new RectangleF(0, 0, this.Device.Width, this.Device.Height);

	/// <summary>Validates the arguments of a recording constructor and opens the file it writes.</summary>
	/// <param name="fileName">The file to write, or <see langword="null"/>.</param>
	/// <param name="stream">The stream to write, or <see langword="null"/>.</param>
	/// <param name="referenceHdc">The reference device context (only <see cref="IntPtr.Zero"/> is meaningful).</param>
	/// <param name="frameRect">The frame, empty for the bounds of the drawing.</param>
	/// <param name="frameUnit">The unit of the frame.</param>
	/// <param name="type">The EmfType.</param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <returns>The recording state.</returns>
	/// <exception cref="ArgumentNullException">A file name or stream overload got <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The unit or the type is not defined.</exception>
	public static MetafileRecording Create(string? fileName, Stream? stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		=> Create(fileName, stream, referenceHdc, frameRect, frameUnit, type, description, MetafileReferenceDevice.Display);

	/// <summary>Validates the arguments of a recording and opens the file it writes, against a reference device.</summary>
	/// <param name="fileName">The file to write, or <see langword="null"/>.</param>
	/// <param name="stream">The stream to write, or <see langword="null"/>.</param>
	/// <param name="referenceHdc">The reference device context (only <see cref="IntPtr.Zero"/> is meaningful).</param>
	/// <param name="frameRect">The frame, empty for the bounds of the drawing.</param>
	/// <param name="frameUnit">The unit of the frame.</param>
	/// <param name="type">The EmfType.</param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <param name="device">The reference device.</param>
	/// <returns>The recording state.</returns>
	public static MetafileRecording Create(string? fileName, Stream? stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description, MetafileReferenceDevice device)
	{
		// GDI+ parity: unverified. A non-zero device context cannot be queried off Windows: it is treated as unknown
		// and the 96 dpi reference display is used, as for IntPtr.Zero.
		_ = referenceHdc;
		if (type is not (EmfType.EmfOnly or EmfType.EmfPlusOnly or EmfType.EmfPlusDual))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(type));
		}

		if (frameUnit is < MetafileFrameUnit.Pixel or > MetafileFrameUnit.GdiCompatible)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(frameUnit));
		}

		float perInch = frameUnit switch
		{
			MetafileFrameUnit.Point => 1F / 72F,
			MetafileFrameUnit.Inch => 1F,
			MetafileFrameUnit.Document => 1F / 300F,
			MetafileFrameUnit.Millimeter => 1F / 25.4F,
			MetafileFrameUnit.GdiCompatible => 1F / 2540F,
			_ => 0F,
		};
		float kx = perInch == 0F ? 1F : device.DpiX * perInch, ky = perInch == 0F ? 1F : device.DpiY * perInch;
		RectangleF frame = kx == 1F && ky == 1F ? frameRect : new RectangleF(frameRect.X * kx, frameRect.Y * ky, frameRect.Width * kx, frameRect.Height * ky);
		if (!(MathCompat.IsFinite(frame.X) && MathCompat.IsFinite(frame.Y) && MathCompat.IsFinite(frame.Width) && MathCompat.IsFinite(frame.Height)))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(frameRect));
		}

		MetafileRecording recording = new(frame, type, description, device);
		if (fileName is not null)
		{
			// The file is created now, as GDI creates it, and written when the recording ends.
			recording.target = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Read);
			recording.ownsTarget = true;
		}
		else
		{
			recording.target = stream;
		}

		return recording;
	}

	/// <summary>Ends the recording: assembles the metafile.</summary>
	/// <returns>The bytes of the metafile.</returns>
	public byte[] Assemble() => (this.Recorder ?? this.CreateRecorder()).Finish(this.Frame, this.Description);

	/// <summary>Creates the recorder of the recording graphics.</summary>
	/// <returns>The recorder.</returns>
	public MetafileRecorder CreateRecorder() => new(this.Device, this.Type, this.WhitePage);

	/// <summary>Writes the metafile to the file (then closed) or the stream (left open) of the constructor.</summary>
	/// <param name="bytes">The bytes of the metafile.</param>
	public void Write(byte[] bytes)
	{
		Stream? stream = this.target;
		this.target = null;
		if (stream is null)
		{
			return;
		}

		try
		{
			stream.Write(bytes, 0, bytes.Length);
			stream.Flush();
		}
		finally
		{
			if (this.ownsTarget)
			{
				stream.Dispose();
			}
		}
	}

	/// <summary>Closes the file of a recording that is abandoned (finalization), without writing it.</summary>
	public void Abandon()
	{
		if (this.ownsTarget)
		{
			this.target?.Dispose();
		}

		this.target = null;
	}
}
