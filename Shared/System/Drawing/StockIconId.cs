// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Identifies a shell stock icon (the values of the Windows SHSTOCKICONID enumeration).
/// </summary>
public enum StockIconId
{
	/// <summary>The icon of a document without an associated application.</summary>
	DocumentNoAssociation = 0,

	/// <summary>The icon of a document with an associated application.</summary>
	DocumentWithAssociation = 1,

	/// <summary>The application icon.</summary>
	Application = 2,

	/// <summary>The folder icon.</summary>
	Folder = 3,

	/// <summary>The folder open icon.</summary>
	FolderOpen = 4,

	/// <summary>The 5.25-inch floppy drive icon.</summary>
	Drive525 = 5,

	/// <summary>The 3.5-inch floppy drive icon.</summary>
	Drive35 = 6,

	/// <summary>The drive removable icon.</summary>
	DriveRemovable = 7,

	/// <summary>The drive fixed icon.</summary>
	DriveFixed = 8,

	/// <summary>The drive net icon.</summary>
	DriveNet = 9,

	/// <summary>The drive net disabled icon.</summary>
	DriveNetDisabled = 10,

	/// <summary>The drive cd icon.</summary>
	DriveCD = 11,

	/// <summary>The drive ram icon.</summary>
	DriveRam = 12,

	/// <summary>The world icon.</summary>
	World = 13,

	/// <summary>The server icon.</summary>
	Server = 15,

	/// <summary>The printer icon.</summary>
	Printer = 16,

	/// <summary>The my network icon.</summary>
	MyNetwork = 17,

	/// <summary>The find icon.</summary>
	Find = 22,

	/// <summary>The help icon.</summary>
	Help = 23,

	/// <summary>The share icon.</summary>
	Share = 28,

	/// <summary>The link icon.</summary>
	Link = 29,

	/// <summary>The slow file icon.</summary>
	SlowFile = 30,

	/// <summary>The recycler icon.</summary>
	Recycler = 31,

	/// <summary>The recycler full icon.</summary>
	RecyclerFull = 32,

	/// <summary>The media cdaudio icon.</summary>
	MediaCDAudio = 40,

	/// <summary>The lock icon.</summary>
	Lock = 47,

	/// <summary>The auto list icon.</summary>
	AutoList = 49,

	/// <summary>The printer net icon.</summary>
	PrinterNet = 50,

	/// <summary>The server share icon.</summary>
	ServerShare = 51,

	/// <summary>The printer fax icon.</summary>
	PrinterFax = 52,

	/// <summary>The printer fax net icon.</summary>
	PrinterFaxNet = 53,

	/// <summary>The printer file icon.</summary>
	PrinterFile = 54,

	/// <summary>The stack icon.</summary>
	Stack = 55,

	/// <summary>The media svcd icon.</summary>
	MediaSVCD = 56,

	/// <summary>The stuffed folder icon.</summary>
	StuffedFolder = 57,

	/// <summary>The drive unknown icon.</summary>
	DriveUnknown = 58,

	/// <summary>The drive dvd icon.</summary>
	DriveDVD = 59,

	/// <summary>The media dvd icon.</summary>
	MediaDVD = 60,

	/// <summary>The media dvdram icon.</summary>
	MediaDVDRAM = 61,

	/// <summary>The media dvdrw icon.</summary>
	MediaDVDRW = 62,

	/// <summary>The media dvdr icon.</summary>
	MediaDVDR = 63,

	/// <summary>The media dvdrom icon.</summary>
	MediaDVDROM = 64,

	/// <summary>The media cdaudio plus icon.</summary>
	MediaCDAudioPlus = 65,

	/// <summary>The media cdrw icon.</summary>
	MediaCDRW = 66,

	/// <summary>The media cdr icon.</summary>
	MediaCDR = 67,

	/// <summary>The media cdburn icon.</summary>
	MediaCDBurn = 68,

	/// <summary>The media blank cd icon.</summary>
	MediaBlankCD = 69,

	/// <summary>The media cdrom icon.</summary>
	MediaCDROM = 70,

	/// <summary>The audio files icon.</summary>
	AudioFiles = 71,

	/// <summary>The image files icon.</summary>
	ImageFiles = 72,

	/// <summary>The video files icon.</summary>
	VideoFiles = 73,

	/// <summary>The mixed files icon.</summary>
	MixedFiles = 74,

	/// <summary>The folder back icon.</summary>
	FolderBack = 75,

	/// <summary>The folder front icon.</summary>
	FolderFront = 76,

	/// <summary>The shield icon.</summary>
	Shield = 77,

	/// <summary>The warning icon.</summary>
	Warning = 78,

	/// <summary>The info icon.</summary>
	Info = 79,

	/// <summary>The error icon.</summary>
	Error = 80,

	/// <summary>The key icon.</summary>
	Key = 81,

	/// <summary>The software icon.</summary>
	Software = 82,

	/// <summary>The rename icon.</summary>
	Rename = 83,

	/// <summary>The delete icon.</summary>
	Delete = 84,

	/// <summary>The media audio dvd icon.</summary>
	MediaAudioDVD = 85,

	/// <summary>The media movie dvd icon.</summary>
	MediaMovieDVD = 86,

	/// <summary>The media enhanced cd icon.</summary>
	MediaEnhancedCD = 87,

	/// <summary>The media enhanced dvd icon.</summary>
	MediaEnhancedDVD = 88,

	/// <summary>The media hddvd icon.</summary>
	MediaHDDVD = 89,

	/// <summary>The media blu ray icon.</summary>
	MediaBluRay = 90,

	/// <summary>The media vcd icon.</summary>
	MediaVCD = 91,

	/// <summary>The media dvdplus r icon.</summary>
	MediaDVDPlusR = 92,

	/// <summary>The media dvdplus rw icon.</summary>
	MediaDVDPlusRW = 93,

	/// <summary>The desktop pc icon.</summary>
	DesktopPC = 94,

	/// <summary>The mobile pc icon.</summary>
	MobilePC = 95,

	/// <summary>The users icon.</summary>
	Users = 96,

	/// <summary>The media smart media icon.</summary>
	MediaSmartMedia = 97,

	/// <summary>The media compact flash icon.</summary>
	MediaCompactFlash = 98,

	/// <summary>The device cell phone icon.</summary>
	DeviceCellPhone = 99,

	/// <summary>The device camera icon.</summary>
	DeviceCamera = 100,

	/// <summary>The device video camera icon.</summary>
	DeviceVideoCamera = 101,

	/// <summary>The device audio player icon.</summary>
	DeviceAudioPlayer = 102,

	/// <summary>The network connect icon.</summary>
	NetworkConnect = 103,

	/// <summary>The internet icon.</summary>
	Internet = 104,

	/// <summary>The zip file icon.</summary>
	ZipFile = 105,

	/// <summary>The settings icon.</summary>
	Settings = 106,

	/// <summary>The drive hddvd icon.</summary>
	DriveHDDVD = 132,

	/// <summary>The drive bd icon.</summary>
	DriveBD = 133,

	/// <summary>The media hddvdrom icon.</summary>
	MediaHDDVDROM = 134,

	/// <summary>The media hddvdr icon.</summary>
	MediaHDDVDR = 135,

	/// <summary>The media hddvdram icon.</summary>
	MediaHDDVDRAM = 136,

	/// <summary>The media bdrom icon.</summary>
	MediaBDROM = 137,

	/// <summary>The media bdr icon.</summary>
	MediaBDR = 138,

	/// <summary>The media bdre icon.</summary>
	MediaBDRE = 139,

	/// <summary>The clustered drive icon.</summary>
	ClusteredDrive = 140,
}
