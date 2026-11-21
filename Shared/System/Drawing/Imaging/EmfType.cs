// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the nature of the records that are placed in an Enhanced Metafile (EMF) file.
/// </summary>
public enum EmfType
{
	/// <summary>Specifies that all the records in the metafile are EMF records, which can be displayed by GDI or GDI+.</summary>
	EmfOnly = MetafileType.Emf,

	/// <summary>Specifies that all the records in the metafile are EMF+ records, which can be displayed by GDI+ but not by GDI.</summary>
	EmfPlusOnly = MetafileType.EmfPlusOnly,

	/// <summary>Specifies that all EMF+ records in the metafile are associated with an alternate EMF record.</summary>
	EmfPlusDual = MetafileType.EmfPlusDual,
}
