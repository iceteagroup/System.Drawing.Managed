// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// The callback that <c>Graphics.EnumerateMetafileProc</c> receives in its <c>callbackData</c> parameter. GDI+
/// documents it as not used: System.Drawing.Managed passes <see langword="null"/> unless a non-zero callback data
/// pointer was given to <c>Graphics.EnumerateMetafile</c>.
/// </summary>
/// <param name="recordType">The type of the record.</param>
/// <param name="flags">The flags of the record.</param>
/// <param name="dataSize">The size of the record data in bytes.</param>
/// <param name="recordData">A pointer to the record data.</param>
public delegate void PlayRecordCallback(EmfPlusRecordType recordType, int flags, int dataSize, IntPtr recordData);
