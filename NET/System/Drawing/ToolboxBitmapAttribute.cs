// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NETFRAMEWORK
extern alias sdc;
#else
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
#endif

namespace System.Drawing;

/// <summary>
/// Allows you to specify an icon to represent a control in a container, such as the Microsoft Visual Studio Form Designer.
/// </summary>
/// <remarks>
/// On .NET Framework it is the framework's attribute, which the Windows Forms designer reads. Elsewhere the images are
/// read as System.Drawing.Common reads them: from the file, or from the manifest resources of the type's assembly
/// (<c>Name.bmp</c>, <c>Name.ico</c>, or the name as given), large images being 32 by 32 and small ones 16 by 16; the
/// bottom-left pixel of a bitmap is its transparent color. SDM has no default component image: a type without an image
/// gets <see langword="null"/>.
/// </remarks>
#if !NETFRAMEWORK
[AttributeUsage(AttributeTargets.Class)]
#endif
public class ToolboxBitmapAttribute
#if NETFRAMEWORK
	: sdc::System.Drawing.ToolboxBitmapAttribute
#else
	: Attribute
#endif
{
#if !NETFRAMEWORK
	/// <summary>A <see cref="ToolboxBitmapAttribute"/> with no images.</summary>
	public static readonly ToolboxBitmapAttribute Default = new(null, (Image?)null);

	private static readonly Size LargeSize = new(32, 32);
	private static readonly Size SmallSize = new(16, 16);

	private Image? smallImage;
	private Image? largeImage;
#endif

	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class with an image file.</summary>
	/// <param name="imageFile">The path of a 16 by 16 bitmap, or of an icon.</param>
	public ToolboxBitmapAttribute(string imageFile)
#if NETFRAMEWORK
		: base(imageFile)
#else
		: this(GetImageFromFile(imageFile, false), GetImageFromFile(imageFile, true))
#endif
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class from a type.</summary>
	/// <param name="t">The type whose assembly contains a 16 by 16 bitmap named after it.</param>
	public ToolboxBitmapAttribute(Type t)
#if NETFRAMEWORK
		: base(t)
#else
		: this(GetImageFromResource(t, null, false), GetImageFromResource(t, null, true))
#endif
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class from a type and a resource name.</summary>
	/// <param name="t">The type whose assembly contains the bitmap.</param>
	/// <param name="name">The name of the resource.</param>
	public ToolboxBitmapAttribute(Type t, string name)
#if NETFRAMEWORK
		: base(t, name)
#else
		: this(GetImageFromResource(t, name, false), GetImageFromResource(t, name, true))
#endif
	{
	}

#if !NETFRAMEWORK
	private ToolboxBitmapAttribute(Image? smallImage, Image? largeImage)
	{
		this.smallImage = smallImage;
		this.largeImage = largeImage;
	}

	/// <summary>Returns an image from the resources of a type's assembly.</summary>
	/// <param name="t">The type whose assembly has the resource.</param>
	/// <param name="imageName">The name of the resource, or <see langword="null"/> for the type's name.</param>
	/// <param name="large">Whether the large (32 by 32) image is wanted.</param>
	/// <returns>The image, or <see langword="null"/> when there is none.</returns>
	public static Image? GetImageFromResource(Type t, string? imageName, bool large)
	{
		try
		{
			string? rawName = null;
			string? bmpName = null;
			string? iconName = null;
			if (imageName is null)
			{
				string name = t.FullName!;
				int dot = name.LastIndexOf('.');
				rawName = dot >= 0 ? name.Substring(dot + 1) : name;
				bmpName = rawName + ".bmp";
				iconName = rawName + ".ico";
			}
			else if (string.Equals(Path.GetExtension(imageName), ".ico", StringComparison.OrdinalIgnoreCase))
			{
				iconName = imageName;
			}
			else if (string.Equals(Path.GetExtension(imageName), ".bmp", StringComparison.OrdinalIgnoreCase))
			{
				bmpName = imageName;
			}
			else
			{
				rawName = imageName;
				bmpName = imageName + ".bmp";
				iconName = imageName + ".ico";
			}

			return (rawName is null ? null : BitmapFromResource(t, rawName, large) ?? IconFromResource(t, rawName, large))
				?? (bmpName is null ? null : BitmapFromResource(t, bmpName, large))
				?? (iconName is null ? null : IconFromResource(t, iconName, large));
		}
		catch (Exception e) when (e is not (OutOfMemoryException or StackOverflowException))
		{
			return null;
		}
	}

	/// <inheritdoc/>
	public override bool Equals([NotNullWhen(true)] object? value)
		=> value == this || (value is ToolboxBitmapAttribute other && other.smallImage == this.smallImage && other.largeImage == this.largeImage);

	/// <inheritdoc/>
	public override int GetHashCode() => base.GetHashCode();

	/// <summary>Returns the large image of a component.</summary>
	/// <param name="component">The component, or <see langword="null"/>.</param>
	/// <returns>The image, or <see langword="null"/>.</returns>
	public Image? GetImage(object? component) => this.GetImage(component, true);

	/// <summary>Returns the small or large image of a component.</summary>
	/// <param name="component">The component, or <see langword="null"/>.</param>
	/// <param name="large">Whether the large (32 by 32) image is wanted.</param>
	/// <returns>The image, or <see langword="null"/>.</returns>
	public Image? GetImage(object? component, bool large) => component is not null ? this.GetImage(component.GetType(), large) : null;

	/// <summary>Returns the small image of a type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The image, or <see langword="null"/>.</returns>
	public Image? GetImage(Type type) => this.GetImage(type, false);

	/// <summary>Returns the small or large image of a type.</summary>
	/// <param name="type">The type.</param>
	/// <param name="large">Whether the large (32 by 32) image is wanted.</param>
	/// <returns>The image, or <see langword="null"/>.</returns>
	public Image? GetImage(Type type, bool large) => this.GetImage(type, null, large);

	/// <summary>Returns the image of the attribute, or else the named image of a type's resources.</summary>
	/// <param name="type">The type.</param>
	/// <param name="imgName">The name of the resource, or <see langword="null"/> for the type's name.</param>
	/// <param name="large">Whether the large (32 by 32) image is wanted.</param>
	/// <returns>The image, or <see langword="null"/>.</returns>
	public Image? GetImage(Type type, string? imgName, bool large)
	{
		if ((large && this.largeImage is null) || (!large && this.smallImage is null))
		{
			Image? image = (large ? this.largeImage : this.smallImage) ?? GetImageFromResource(type, imgName, large);

			// The last resort for a large image: the small one scaled.
			if (large && this.largeImage is null && this.smallImage is Bitmap small)
			{
				image = new Bitmap(small, LargeSize.Width, LargeSize.Height);
			}

			if (image is Bitmap bitmap)
			{
				MakeBackgroundAlphaZero(bitmap);
			}

			if (large)
			{
				this.largeImage = image;
			}
			else
			{
				this.smallImage = image;
			}
		}

		Image? result = large ? this.largeImage : this.smallImage;
		if (this.Equals(Default))
		{
			this.largeImage = null;
			this.smallImage = null;
		}

		return result;
	}

	private static Image? GetImageFromFile(string? imageFile, bool large)
	{
		try
		{
			if (imageFile is null)
			{
				return null;
			}

			if (string.Equals(Path.GetExtension(imageFile), ".ico", StringComparison.OrdinalIgnoreCase))
			{
				using FileStream stream = File.OpenRead(imageFile);
				return IconFromStream(stream, large);
			}

			// Only the small image is read from other files.
			return large ? null : Image.FromFile(imageFile);
		}
		catch (Exception e) when (e is not (OutOfMemoryException or StackOverflowException))
		{
			return null;
		}
	}

	private static Stream? ResourceStream(Type t, string name)
		=> t.Module.Assembly.GetManifestResourceStream(t, name) ?? t.Module.Assembly.GetManifestResourceStream(name);

	private static Image? BitmapFromResource(Type t, string name, bool large)
	{
		using Stream? stream = ResourceStream(t, name);
		if (stream is null)
		{
			return null;
		}

		try
		{
			Bitmap bitmap = new(stream);
			MakeBackgroundAlphaZero(bitmap);
			if (!large)
			{
				return bitmap;
			}

			using (bitmap)
			{
				return new Bitmap(bitmap, LargeSize.Width, LargeSize.Height);
			}
		}
		catch (Exception e) when (e is ArgumentException or ExternalException or IOException)
		{
			return null;
		}
	}

	private static Image? IconFromResource(Type t, string name, bool large)
	{
		using Stream? stream = ResourceStream(t, name);
		return IconFromStream(stream, large);
	}

	private static Bitmap? IconFromStream(Stream? stream, bool large)
	{
		if (stream is null)
		{
			return null;
		}

		try
		{
			using Icon icon = new(stream);
			using Icon sized = new(icon, large ? LargeSize : SmallSize);
			return sized.ToBitmap();
		}
		catch (Exception e) when (e is ArgumentException or ExternalException or IOException)
		{
			return null;
		}
	}

	// The bottom-left pixel of a bitmap is its transparent color (icons are transparent already).
	private static void MakeBackgroundAlphaZero(Bitmap image)
	{
		if (image.RawFormat.Guid == ImageFormat.Icon.Guid)
		{
			return;
		}

		Color bottomLeft = image.GetPixel(0, image.Height - 1);
		image.MakeTransparent();
		image.SetPixel(0, image.Height - 1, Color.FromArgb(0, bottomLeft));
	}
#endif
}
