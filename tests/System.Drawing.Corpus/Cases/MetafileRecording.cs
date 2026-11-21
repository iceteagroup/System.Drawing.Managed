// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Metafile recording: each case records a script of <see cref="MetafileRecordingScripts"/> into an EMF+ only metafile
/// with the Metafile API (<c>new Metafile(stream, hdc, frame, MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly)</c> and
/// <c>Graphics.FromImage</c>), then draws the metafile onto the canvas. With GDI+ that is GDI+ recording and playing
/// its own file; with System.Drawing.Managed it is SDM's recorder and player, so the goldens compare both round trips.
/// The cases also record the sequence of record types that EnumerateMetafile reports.
/// </summary>
/// <remarks>
/// GDI+ records against the screen's device context (<see cref="MetafileRecordingScripts.ReferenceDevice"/>, taken for
/// each recording), SDM against its 96 dpi reference display. The frames are given in pixels or inches and the recorded
/// values do not depend on the resolution of the reference device; that resolution is kept as information.
/// </remarks>
internal static class MetafileRecording
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		foreach ((string name, Action<Graphics> draw) in MetafileRecordingScripts.All)
		{
			list.Add($"metafiles/record-{name}", MetafileRecordingScripts.Width, MetafileRecordingScripts.Height, c =>
			{
				using MemoryStream stream = MetafileRecordingScripts.Record(draw);
				using Metafile metafile = new(stream);
				c.G.DrawImage(metafile, new Rectangle(0, 0, MetafileRecordingScripts.Width, MetafileRecordingScripts.Height));
				c.Record("types", Types(metafile));
				MetafileHeader header = metafile.GetMetafileHeader();
				c.Record("type", header.Type);
				c.Record("bounds", (RectangleF)header.Bounds);
				c.Info("reference-dpi", header.DpiX.ToString(CultureInfo.InvariantCulture));
			});
		}

		// The frame given in another unit, and an empty frame (the bounds of the drawing). The inch frame is drawn and
		// measured in inches, so that its values do not depend on the resolution of the reference device.
		list.Add("metafiles/record-frame-inch", 120, 96, c =>
		{
			MemoryStream stream = new();
			using (MetafileRecordingScripts.ReferenceDevice reference = MetafileRecordingScripts.ReferenceDevice.Acquire())
			using (Metafile metafile = new(stream, reference.Hdc, new RectangleF(0, 0, 1.25F, 1F), MetafileFrameUnit.Inch, EmfType.EmfPlusOnly))
			using (Graphics g = Graphics.FromImage(metafile))
			{
				g.PageUnit = GraphicsUnit.Inch;
				g.FillEllipse(Brushes.Teal, 0, 0, 1.25F, 1F);
				c.Record("visible-clip-inches", g.VisibleClipBounds, 0.02);
				c.Info("dpi", g.DpiX.ToString(CultureInfo.InvariantCulture));
			}

			stream.Position = 0;
			using Metafile loaded = new(stream);
			MetafileHeader header = loaded.GetMetafileHeader();
			c.Record("size-inches", new SizeF(header.Bounds.Width / header.DpiX, header.Bounds.Height / header.DpiY), 0.02);
			c.G.DrawImage(loaded, new Rectangle(0, 0, 120, 96));
		});
		list.Add("metafiles/record-frame-empty", 120, 96, c =>
		{
			MemoryStream stream = new();
			using (MetafileRecordingScripts.ReferenceDevice reference = MetafileRecordingScripts.ReferenceDevice.Acquire())
			using (Metafile metafile = new(stream, reference.Hdc, EmfType.EmfPlusOnly))
			using (Graphics g = Graphics.FromImage(metafile))
			{
				g.FillRectangle(Brushes.Navy, 24, 24, 48, 24);
				g.FillEllipse(Brushes.Orange, 48, 36, 48, 36);
			}

			stream.Position = 0;
			using Metafile loaded = new(stream);
			RectangleF bounds = loaded.GetMetafileHeader().Bounds;
			c.Record("bounds", bounds, 2);
			c.G.DrawImage(loaded, new Rectangle(0, 0, 120, 96));
		});
	}

	/// <summary>Returns the record types EnumerateMetafile reports, in hexadecimal, separated by spaces.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <returns>The sequence.</returns>
	private static string Types(Metafile metafile)
	{
		StringBuilder types = new();
		using Bitmap scratch = new(8, 8);
		using Graphics g = Graphics.FromImage(scratch);
		g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
		{
			types.Append(((int)type).ToString("X", CultureInfo.InvariantCulture)).Append(' ');
			return true;
		});
		return types.ToString().TrimEnd();
	}
}
