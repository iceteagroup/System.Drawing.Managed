// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
///  Encapsulates a metadata property to be included in an image file.
/// </summary>
public sealed unsafe class PropertyItem
{
	internal PropertyItem()
	{
	}

	/// <summary>
	/// Gets or sets the  the ID of the property.
	/// </summary>
	public int Id { get; set; }

	/// <summary>
	/// Gets or sets the  the length of the property.
	/// </summary>
	public int Len { get; set; }

	/// <summary>
	/// Gets or sets the type of the property.
	/// </summary>
	public short Type { get; set; }

	/// <summary>
	/// Gets or sets the property value.
	/// </summary>
	public byte[]? Value { get; set; }
}
