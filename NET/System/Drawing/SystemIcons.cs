// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="SystemIcons"/> class is an <see cref="Icon"/> object for a system-wide icon.
/// </summary>
/// <remarks>
/// <para>
/// The icons are SDM's own artwork (<c>Resources/Icons</c>, drawn by <c>tools/IconArt</c> with SDM itself, at
/// 16, 24, 32, 48 and 256 pixels): they look like the usual message box symbols but are not the Windows images.
/// Each property returns the same instance every time, at the system icon size (32 x 32); <c>new Icon(icon, size)</c>
/// picks another size from it. Disposing a shared icon does nothing.
/// </para>
/// <para>
/// <see cref="GetStockIcon(StockIconId, StockIconOptions)"/> maps the shell stock icons onto a small set of generic
/// images (see <see cref="GetArtwork"/>) and returns a new icon on every call.
/// </para>
/// </remarks>
public static class SystemIcons
{
	/// <summary>The prefix of the embedded icon resources.</summary>
	private const string ResourcePrefix = "System.Drawing.Resources.Icons.";

	private static Icon? application;
	private static Icon? error;
	private static Icon? information;
	private static Icon? question;
	private static Icon? shield;
	private static Icon? warning;
	private static Icon? winLogo;

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the default application icon (a window frame).
	/// </summary>
	public static Icon Application => Shared(ref application, "Application");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system asterisk icon (the information icon).
	/// </summary>
	public static Icon Asterisk => Information;

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system error icon (a red circle with a cross).
	/// </summary>
	public static Icon Error => Shared(ref error, "Error");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system exclamation icon (the warning icon).
	/// </summary>
	public static Icon Exclamation => Warning;

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system hand icon (the error icon).
	/// </summary>
	public static Icon Hand => Error;

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system information icon (a blue circle with an "i").
	/// </summary>
	public static Icon Information => Shared(ref information, "Information");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system question icon (a blue circle with a "?").
	/// </summary>
	public static Icon Question => Shared(ref question, "Question");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the shield icon.
	/// </summary>
	public static Icon Shield => Shared(ref shield, "Shield");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the system warning icon (a yellow triangle with a "!").
	/// </summary>
	public static Icon Warning => Shared(ref warning, "Warning");

	/// <summary>
	/// Gets an <see cref="Icon"/> object that contains the logo icon (a neutral four-pane logo).
	/// </summary>
	public static Icon WinLogo => Shared(ref winLogo, "WinLogo");

	/// <summary>
	/// Gets the specified stock shell icon.
	/// </summary>
	/// <param name="stockIcon">The stock icon to retrieve.</param>
	/// <param name="options">Flags to modify the retrieved icon.</param>
	/// <returns>A new <see cref="Icon"/> (the caller disposes it).</returns>
	/// <exception cref="ArgumentException"><paramref name="stockIcon"/> is not a defined stock icon.</exception>
	public static Icon GetStockIcon(StockIconId stockIcon, StockIconOptions options = StockIconOptions.Default)
	{
		int size = (options & StockIconOptions.SmallIcon) != 0 ? Icon.SmallSize : Icon.DefaultSize;
		PixelBuffer pixels = Render(stockIcon, size);
		if ((options & StockIconOptions.LinkOverlay) != 0)
		{
			AddLinkOverlay(pixels);
		}

		if ((options & StockIconOptions.Selected) != 0)
		{
			Highlight(pixels);
		}

		return Icon.FromPixels(pixels);
	}

	/// <summary>
	/// Gets the specified stock shell icon at the specified size.
	/// </summary>
	/// <param name="stockIcon">The stock icon to retrieve.</param>
	/// <param name="size">The desired size (resampled from the closest image when the artwork lacks that size).</param>
	/// <returns>A new <see cref="Icon"/> (the caller disposes it).</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or larger than <see cref="ushort.MaxValue"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stockIcon"/> is not a defined stock icon.</exception>
	public static Icon GetStockIcon(StockIconId stockIcon, int size)
	{
		Arguments.ThrowIfNegative(size);
		Arguments.ThrowIfGreaterThan(size, ushort.MaxValue);
		return CreateStockIcon(stockIcon, size == 0 ? Icon.DefaultSize : size);
	}

	/// <summary>Creates a single-image icon of a stock icon.</summary>
	/// <param name="stockIcon">The stock icon.</param>
	/// <param name="size">The width and height.</param>
	/// <returns>The new icon.</returns>
	internal static Icon CreateStockIcon(StockIconId stockIcon, int size) => Icon.FromPixels(Render(stockIcon, size));

	/// <summary>
	/// Returns the artwork of a stock icon. The mapping (documented in <c>Resources/Icons/README.md</c>):
	/// documents and file types → Document; Application, Software → Application; folders, Share → Folder; fixed,
	/// removable, RAM and memory card drives → Drive; optical drives and media → Disc; printers → Printer; World,
	/// Internet, MyNetwork, NetworkConnect, network drives → Globe; Server, ServerShare, DesktopPC, MobilePC and
	/// devices → Computer; Lock, Key → Lock; Find → Search; Settings → Settings; Users → Users; Recycler,
	/// RecyclerFull, Delete → Trash; Link → Link; Help → Question; Shield, Warning, Info, Error → their system icons.
	/// </summary>
	/// <param name="stockIcon">The stock icon.</param>
	/// <returns>The artwork name.</returns>
	/// <exception cref="ArgumentException"><paramref name="stockIcon"/> is not a defined stock icon.</exception>
	internal static string GetArtwork(StockIconId stockIcon) => stockIcon switch
	{
		StockIconId.DocumentNoAssociation or StockIconId.DocumentWithAssociation or StockIconId.SlowFile or StockIconId.AutoList
			or StockIconId.Stack or StockIconId.AudioFiles or StockIconId.ImageFiles or StockIconId.VideoFiles
			or StockIconId.MixedFiles or StockIconId.Rename or StockIconId.ZipFile => "Document",
		StockIconId.Application or StockIconId.Software => "Application",
		StockIconId.Folder or StockIconId.FolderOpen or StockIconId.FolderBack or StockIconId.FolderFront
			or StockIconId.StuffedFolder or StockIconId.Share => "Folder",
		StockIconId.Drive525 or StockIconId.Drive35 or StockIconId.DriveRemovable or StockIconId.DriveFixed
			or StockIconId.DriveRam or StockIconId.DriveUnknown or StockIconId.ClusteredDrive
			or StockIconId.MediaSmartMedia or StockIconId.MediaCompactFlash => "Drive",
		StockIconId.DriveCD or StockIconId.DriveDVD or StockIconId.DriveHDDVD or StockIconId.DriveBD
			or StockIconId.MediaCDAudio or StockIconId.MediaSVCD or StockIconId.MediaDVD or StockIconId.MediaDVDRAM
			or StockIconId.MediaDVDRW or StockIconId.MediaDVDR or StockIconId.MediaDVDROM or StockIconId.MediaCDAudioPlus
			or StockIconId.MediaCDRW or StockIconId.MediaCDR or StockIconId.MediaCDBurn or StockIconId.MediaBlankCD
			or StockIconId.MediaCDROM or StockIconId.MediaAudioDVD or StockIconId.MediaMovieDVD or StockIconId.MediaEnhancedCD
			or StockIconId.MediaEnhancedDVD or StockIconId.MediaHDDVD or StockIconId.MediaBluRay or StockIconId.MediaVCD
			or StockIconId.MediaDVDPlusR or StockIconId.MediaDVDPlusRW or StockIconId.MediaHDDVDROM or StockIconId.MediaHDDVDR
			or StockIconId.MediaHDDVDRAM or StockIconId.MediaBDROM or StockIconId.MediaBDR or StockIconId.MediaBDRE => "Disc",
		StockIconId.Printer or StockIconId.PrinterNet or StockIconId.PrinterFax or StockIconId.PrinterFaxNet
			or StockIconId.PrinterFile => "Printer",
		StockIconId.World or StockIconId.Internet or StockIconId.MyNetwork or StockIconId.NetworkConnect
			or StockIconId.DriveNet or StockIconId.DriveNetDisabled => "Globe",
		StockIconId.Server or StockIconId.ServerShare or StockIconId.DesktopPC or StockIconId.MobilePC
			or StockIconId.DeviceCellPhone or StockIconId.DeviceCamera or StockIconId.DeviceVideoCamera
			or StockIconId.DeviceAudioPlayer => "Computer",
		StockIconId.Lock or StockIconId.Key => "Lock",
		StockIconId.Find => "Search",
		StockIconId.Settings => "Settings",
		StockIconId.Users => "Users",
		StockIconId.Recycler or StockIconId.RecyclerFull or StockIconId.Delete => "Trash",
		StockIconId.Link => "Link",
		StockIconId.Help => "Question",
		StockIconId.Shield => "Shield",
		StockIconId.Warning => "Warning",
		StockIconId.Info => "Information",
		StockIconId.Error => "Error",

		// GDI+ parity: unverified (the exception for an undefined id; the shell reports E_INVALIDARG).
		_ => throw new ArgumentException($"Value of '{(int)stockIcon}' is not valid for 'stockIcon'.", nameof(stockIcon)),
	};

	/// <summary>Reads an embedded icon file.</summary>
	/// <param name="name">The artwork name.</param>
	/// <returns>The ICO file.</returns>
	internal static byte[] ReadArtwork(string name)
	{
		using Stream stream = typeof(SystemIcons).Assembly.GetManifestResourceStream(ResourcePrefix + name + ".ico")
			?? throw new InvalidOperationException($"The icon resource '{name}' is missing.");
		using MemoryStream copy = new();
		stream.CopyTo(copy);
		return copy.ToArray();
	}

	private static Icon Shared(ref Icon? field, string name)
	{
		Icon? icon = Volatile.Read(ref field);
		if (icon is null)
		{
			Icon created = new(ReadArtwork(name), Icon.DefaultSize, Icon.DefaultSize) { IsShared = true };
			icon = Interlocked.CompareExchange(ref field, created, null) ?? created;
		}

		return icon;
	}

	private static PixelBuffer Render(StockIconId stockIcon, int size)
	{
		using Icon single = Icon.SingleImage(ReadArtwork(GetArtwork(stockIcon)), size);
		return single.DrawingImage.Raster.Clone();
	}

	/// <summary>Draws the link arrow over the lower-left quarter (a little larger than a quarter for small icons).</summary>
	private static void AddLinkOverlay(PixelBuffer pixels)
	{
		int overlay = Math.Max(8, (pixels.Width + 1) / 2);
		using Icon link = Icon.SingleImage(ReadArtwork("Link"), overlay);
		using Bitmap target = new(pixels.Clone());
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(link.DrawingImage, 0, pixels.Height - overlay, overlay, overlay);
		}

		target.Raster.Span.CopyTo(pixels.Span);
	}

	/// <summary>Blends the visible pixels halfway towards the selection colour (alpha kept).</summary>
	private static void Highlight(PixelBuffer pixels)
	{
		Color highlight = Color.FromArgb(0x00, 0x78, 0xD7);
		for (int y = 0; y < pixels.Height; y++)
		{
			Span<byte> row = pixels.Row(y);
			for (int x = 0; x < pixels.Width; x++)
			{
				Span<byte> p = row.Slice(x * 4, 4);
				p[0] = (byte)((p[0] + highlight.B + 1) / 2);
				p[1] = (byte)((p[1] + highlight.G + 1) / 2);
				p[2] = (byte)((p[2] + highlight.R + 1) / 2);
			}
		}
	}
}
