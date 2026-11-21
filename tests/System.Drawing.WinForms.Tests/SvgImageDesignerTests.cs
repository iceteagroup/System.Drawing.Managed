// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The designer support of <see cref="SvgImage.TintColor"/> in <see cref="ImageConverter"/>: the property grid shows
/// TintColor under an SVG image, and an edit creates a new image that is assigned to the parent property.
/// </summary>
public class SvgImageDesignerTests
{
	private const string Icon = """<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><path d="M2 2 H14 V14 Z" fill="currentColor"/></svg>""";

	private static readonly Color Tint = Color.FromArgb(255, 0x20, 0x80, 0xC0);

	[Fact]
	public void GetPropertiesShowsTintColorForSvgImagesOnly()
	{
		ImageConverter converter = new();
		using SvgImage svg = new(new MemoryStream(Encoding.UTF8.GetBytes(Icon)));
		using Bitmap bitmap = new(4, 4);

		PropertyDescriptorCollection imageProperties = TypeDescriptor.GetProperties(typeof(Image));
		PropertyDescriptorCollection forBitmap = converter.GetProperties(null, bitmap, null)!;
		PropertyDescriptorCollection forSvg = converter.GetProperties(null, svg, null)!;

		Assert.True(converter.GetPropertiesSupported(null));
		Assert.Null(forBitmap.Find("TintColor", false));
		Assert.Equal(imageProperties.Count, forBitmap.Count);
		PropertyDescriptor tint = Assert.IsAssignableFrom<PropertyDescriptor>(forSvg.Find("TintColor", false));
		Assert.Equal(imageProperties.Count + 1, forSvg.Count);
		Assert.Equal(typeof(Color), tint.PropertyType);
		Assert.Equal(Color.Empty, tint.GetValue(svg));
	}

	[Fact]
	public void CreateInstanceReturnsANewTintedImage()
	{
		ImageConverter converter = new();
		Holder holder = new() { Image = new SvgImage(new MemoryStream(Encoding.UTF8.GetBytes(Icon))) };
		Context context = new(holder);
		Assert.True(converter.GetCreateInstanceSupported(context));

		SvgImage original = (SvgImage)holder.Image;
		Hashtable values = new() { ["TintColor"] = Tint, ["Width"] = 99 };
		SvgImage created = Assert.IsType<SvgImage>(converter.CreateInstance(context, values));
		Assert.NotSame(original, created);
		Assert.Equal(Tint, created.TintColor);
		Assert.Equal(Color.Empty, original.TintColor);
		Assert.Equal(original.Size, created.Size);

		// What the property grid does with the new instance: assign it to the parent property.
		context.PropertyDescriptor.SetValue(holder, created);
		Assert.Same(created, holder.Image);

		// The resx value (the converter's bytes) carries the tint.
		byte[] bytes = (byte[])converter.ConvertTo(holder.Image, typeof(byte[]))!;
		using Image back = (Image)converter.ConvertFrom(bytes)!;
		Assert.Equal(Tint.ToArgb(), Assert.IsType<SvgImage>(back).TintColor.ToArgb());
		original.Dispose();
		created.Dispose();
	}

	[Fact]
	public void CreateInstanceIsNotSupportedForOtherImages()
	{
		ImageConverter converter = new();
		Holder holder = new() { Image = new Bitmap(4, 4) };
		Assert.False(converter.GetCreateInstanceSupported(new Context(holder)));
		Assert.False(converter.GetCreateInstanceSupported(null));
		Assert.Null(converter.CreateInstance(new Context(holder), new Hashtable()));
		holder.Image.Dispose();
	}

	/// <summary>A component with an image property, as a WinForms control has.</summary>
	private sealed class Holder
	{
		public Image Image { get; set; } = null!;
	}

	/// <summary>The context the property grid passes for the Image property of a component.</summary>
	private sealed class Context(Holder holder) : ITypeDescriptorContext
	{
		public IContainer? Container => null;

		public object? Instance => holder;

		public PropertyDescriptor PropertyDescriptor { get; } = TypeDescriptor.GetProperties(typeof(Holder))["Image"]!;

		public object? GetService(Type serviceType) => null;

		public void OnComponentChanged()
		{
		}

		public bool OnComponentChanging() => true;
	}
}
