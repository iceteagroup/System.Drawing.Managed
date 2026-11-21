// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies types of metafiles. The <see cref="MetafileHeader.Type"/> property returns a member of this enumeration.
/// </summary>
public enum MetafileType
{
	/// <summary>Specifies a metafile format that is not recognized.</summary>
	Invalid = 0,

	/// <summary>Specifies a WMF (Windows Metafile) file. Such a file contains only GDI records.</summary>
	Wmf = 1,

	/// <summary>Specifies a WMF (Windows Metafile) file that has a placeable metafile header in front of it.</summary>
	WmfPlaceable = 2,

	/// <summary>Specifies an Enhanced Metafile (EMF) file. Such a file contains only GDI records.</summary>
	Emf = 3,

	/// <summary>Specifies an EMF+ file. Such a file contains only GDI+ records.</summary>
	EmfPlusOnly = 4,

	/// <summary>Specifies an EMF+ Dual file. Such a file contains GDI+ records and an alternative set of GDI records.</summary>
	EmfPlusDual = 5,
}
