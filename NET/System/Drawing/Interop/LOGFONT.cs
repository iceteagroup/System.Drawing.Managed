// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET
using System.Diagnostics.CodeAnalysis;
#endif
using System.Runtime.InteropServices;

// The fields keep the names of the Windows SDK, as in System.Drawing.Common.
#pragma warning disable SA1300, SA1307

namespace System.Drawing.Interop;

/// <summary>
/// The Windows <c>LOGFONTW</c> structure: the attributes of a font, as <c>Font.ToLogFont</c> and
/// <c>Font.FromLogFont</c> exchange them.
/// </summary>
/// <remarks>
/// <para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it is managed and
/// works on every platform.</para>
/// <para>Public on .NET 8 and later, as in System.Drawing.Common; internal on .NET Framework.</para>
/// </remarks>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
#if NET
public
#else
internal
#endif
unsafe struct LOGFONT
{
	/// <summary>The height: negative, the em height in device units; positive, the cell height; 0, a default.</summary>
	public int lfHeight;

	/// <summary>The average character width (0: matched to the height).</summary>
	public int lfWidth;

	/// <summary>The angle of the baseline, in tenths of a degree.</summary>
	public int lfEscapement;

	/// <summary>The angle of each character's baseline, in tenths of a degree.</summary>
	public int lfOrientation;

	/// <summary>The weight, 0 to 1000 (400 normal, 700 bold).</summary>
	public int lfWeight;

	/// <summary>Nonzero for an italic font.</summary>
	public byte lfItalic;

	/// <summary>Nonzero for an underlined font.</summary>
	public byte lfUnderline;

	/// <summary>Nonzero for a strikeout font.</summary>
	public byte lfStrikeOut;

	/// <summary>The character set.</summary>
	public byte lfCharSet;

	/// <summary>The output precision.</summary>
	public byte lfOutPrecision;

	/// <summary>The clipping precision.</summary>
	public byte lfClipPrecision;

	/// <summary>The output quality.</summary>
	public byte lfQuality;

	/// <summary>The pitch and family.</summary>
	public byte lfPitchAndFamily;

	// The name of System.Drawing.Common's field, so that API comparisons find the same fixed buffer type.
#pragma warning disable SA1309 // Field names should not begin with underscore
	private fixed char _lfFaceName[FaceSize];
#pragma warning restore SA1309

	/// <summary>The length of the typeface name, the terminating null included.</summary>
	internal const int FaceSize = 32;

#if NET
	/// <summary>Gets the typeface name: up to 31 characters and a terminating null; a leading '@' marks a vertical font.</summary>
	[UnscopedRef]
	public Span<char> lfFaceName => MemoryMarshal.CreateSpan(ref this._lfFaceName[0], FaceSize);
#endif

	/// <summary>Gets or sets the typeface name as a string (up to the first null; when set, truncated to 31 characters).</summary>
	internal string FaceName
	{
		readonly get
		{
			fixed (char* p = this._lfFaceName)
			{
				int n = 0;
				while (n < FaceSize && p[n] != '\0')
				{
					n++;
				}

				return new string(p, 0, n);
			}
		}

		set
		{
			fixed (char* p = this._lfFaceName)
			{
				int n = Math.Min(value.Length, FaceSize - 1);
				for (int i = 0; i < FaceSize; i++)
				{
					p[i] = i < n ? value[i] : '\0';
				}
			}
		}
	}
}
