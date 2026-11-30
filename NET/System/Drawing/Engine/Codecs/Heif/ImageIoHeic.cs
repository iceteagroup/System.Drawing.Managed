// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// HEIC decoding with ImageIO on macOS and iOS: <c>CGImageSourceCreateImageAtIndex</c> of the primary image (without
/// its orientation; SDM applies the HEIF transforms), drawn into an sRGB bitmap context, then unpremultiplied.
/// </summary>
/// <remarks>ImageIO converts the colors of the image to sRGB as it draws (from its ICC profile or CICP color).</remarks>
internal static unsafe class ImageIoHeic
{
	// kCGImageAlphaPremultipliedLast with the default byte order: R, G, B, A bytes.
	private const uint BitmapInfoRgba = 1;

	private static readonly Lazy<Functions?> Library = new(Functions.Load, LazyThreadSafetyMode.ExecutionAndPublication);

	/// <summary>Decodes a HEIC file.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The ARGB pixels and size, untransformed.</returns>
	public static (uint[] Argb, int Width, int Height, bool Transformed) Decode(byte[] data)
	{
		Functions f = Library.Value ?? throw new NotSupportedException("ImageIO is not available to decode the HEIC image.");
		IntPtr cfData, source = IntPtr.Zero, image = IntPtr.Zero, space = IntPtr.Zero, context = IntPtr.Zero;
		fixed (byte* p = data)
		{
			cfData = f.DataCreate(IntPtr.Zero, p, data.Length);
		}

		try
		{
			source = f.ImageSourceCreateWithData(cfData, IntPtr.Zero);
			image = source == IntPtr.Zero ? IntPtr.Zero : f.ImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);
			if (image == IntPtr.Zero)
			{
				throw new NotSupportedException("ImageIO cannot decode this HEIC image.");
			}

			int width = (int)f.ImageGetWidth(image), height = (int)f.ImageGetHeight(image);
			if (width <= 0 || height <= 0 || width > 65535 || height > 65535)
			{
				throw new InvalidDataException("The HEIC image size is not valid.");
			}

			byte[] pixels = new byte[(long)width * height * 4];
			space = f.ColorSpaceCreateWithName(*f.SrgbName);
			fixed (byte* q = pixels)
			{
				context = f.BitmapContextCreate(q, (nuint)width, (nuint)height, 8, (nuint)(width * 4), space, BitmapInfoRgba);
				if (context == IntPtr.Zero)
				{
					throw new InvalidDataException("ImageIO could not draw the HEIC image.");
				}

				f.ContextDrawImage(context, new CGRect(0, 0, width, height), image);

				// The context holds premultiplied colors.
				for (long i = 0; i < pixels.Length; i += 4)
				{
					int a = q[i + 3];
					if (a != 0 && a != 255)
					{
						q[i] = (byte)Math.Min(255, ((q[i] * 255) + (a / 2)) / a);
						q[i + 1] = (byte)Math.Min(255, ((q[i + 1] * 255) + (a / 2)) / a);
						q[i + 2] = (byte)Math.Min(255, ((q[i + 2] * 255) + (a / 2)) / a);
					}
				}

				return (HeicDecoder.FromRgba(q, width, height, width * 4L), width, height, false);
			}
		}
		finally
		{
			if (context != IntPtr.Zero)
			{
				f.ContextRelease(context);
			}

			if (space != IntPtr.Zero)
			{
				f.ColorSpaceRelease(space);
			}

			if (image != IntPtr.Zero)
			{
				f.ImageRelease(image);
			}

			if (source != IntPtr.Zero)
			{
				f.Release(source);
			}

			if (cfData != IntPtr.Zero)
			{
				f.Release(cfData);
			}
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private readonly struct CGRect
	{
		public readonly double X;
		public readonly double Y;
		public readonly double Width;
		public readonly double Height;

		public CGRect(double x, double y, double width, double height)
		{
			this.X = x;
			this.Y = y;
			this.Width = width;
			this.Height = height;
		}
	}

	private sealed class Functions
	{
		private Functions(IntPtr cf, IntPtr imageIo, IntPtr cg)
		{
			this.DataCreate = (delegate* unmanaged<IntPtr, byte*, nint, IntPtr>)NativeLibrary.GetExport(cf, "CFDataCreate");
			this.Release = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(cf, "CFRelease");
			this.ImageSourceCreateWithData = (delegate* unmanaged<IntPtr, IntPtr, IntPtr>)NativeLibrary.GetExport(imageIo, "CGImageSourceCreateWithData");
			this.ImageSourceCreateImageAtIndex = (delegate* unmanaged<IntPtr, nuint, IntPtr, IntPtr>)NativeLibrary.GetExport(imageIo, "CGImageSourceCreateImageAtIndex");
			this.ImageGetWidth = (delegate* unmanaged<IntPtr, nuint>)NativeLibrary.GetExport(cg, "CGImageGetWidth");
			this.ImageGetHeight = (delegate* unmanaged<IntPtr, nuint>)NativeLibrary.GetExport(cg, "CGImageGetHeight");
			this.ImageRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(cg, "CGImageRelease");
			this.ColorSpaceCreateWithName = (delegate* unmanaged<IntPtr, IntPtr>)NativeLibrary.GetExport(cg, "CGColorSpaceCreateWithName");
			this.ColorSpaceRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(cg, "CGColorSpaceRelease");
			this.BitmapContextCreate = (delegate* unmanaged<void*, nuint, nuint, nuint, nuint, IntPtr, uint, IntPtr>)NativeLibrary.GetExport(cg, "CGBitmapContextCreate");
			this.ContextDrawImage = (delegate* unmanaged<IntPtr, CGRect, IntPtr, void>)NativeLibrary.GetExport(cg, "CGContextDrawImage");
			this.ContextRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(cg, "CGContextRelease");
			this.SrgbName = (IntPtr*)NativeLibrary.GetExport(cg, "kCGColorSpaceSRGB");
		}

		public delegate* unmanaged<IntPtr, byte*, nint, IntPtr> DataCreate { get; }

		public delegate* unmanaged<IntPtr, void> Release { get; }

		public delegate* unmanaged<IntPtr, IntPtr, IntPtr> ImageSourceCreateWithData { get; }

		public delegate* unmanaged<IntPtr, nuint, IntPtr, IntPtr> ImageSourceCreateImageAtIndex { get; }

		public delegate* unmanaged<IntPtr, nuint> ImageGetWidth { get; }

		public delegate* unmanaged<IntPtr, nuint> ImageGetHeight { get; }

		public delegate* unmanaged<IntPtr, void> ImageRelease { get; }

		public delegate* unmanaged<IntPtr, IntPtr> ColorSpaceCreateWithName { get; }

		public delegate* unmanaged<IntPtr, void> ColorSpaceRelease { get; }

		public delegate* unmanaged<void*, nuint, nuint, nuint, nuint, IntPtr, uint, IntPtr> BitmapContextCreate { get; }

		public delegate* unmanaged<IntPtr, CGRect, IntPtr, void> ContextDrawImage { get; }

		public delegate* unmanaged<IntPtr, void> ContextRelease { get; }

		/// <summary>Gets the address of kCGColorSpaceSRGB (a CFStringRef).</summary>
		public IntPtr* SrgbName { get; }

		public static Functions? Load()
		{
			const string Frameworks = "/System/Library/Frameworks/";
			if (NativeLibrary.TryLoad(Frameworks + "CoreFoundation.framework/CoreFoundation", out IntPtr cf)
				&& NativeLibrary.TryLoad(Frameworks + "ImageIO.framework/ImageIO", out IntPtr imageIo)
				&& NativeLibrary.TryLoad(Frameworks + "CoreGraphics.framework/CoreGraphics", out IntPtr cg))
			{
				try
				{
					return new Functions(cf, imageIo, cg);
				}
				catch (EntryPointNotFoundException)
				{
					return null;
				}
			}

			return null;
		}
	}
}
#endif
