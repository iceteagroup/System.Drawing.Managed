// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// HEIC decoding with the NDK image decoder on Android (<c>AImageDecoder</c> of libjnigraphics.so, Android 11 / API 30
/// and later): unpremultiplied RGBA_8888. The decoder applies the image's orientation itself.
/// </summary>
internal static unsafe class AndroidHeic
{
	private const int Success = 0;
	private const int BitmapFormatRgba8888 = 1;

	private static readonly Lazy<Functions?> Library = new(Functions.Load, LazyThreadSafetyMode.ExecutionAndPublication);

	/// <summary>Decodes a HEIC file.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The ARGB pixels and size, with the orientation applied.</returns>
	public static (uint[] Argb, int Width, int Height, bool Transformed) Decode(byte[] data)
	{
		Functions f = Library.Value ?? throw new NotSupportedException(
			"HEIC images (HEVC) are decoded by the system's image decoder (AImageDecoder), which needs Android 11 (API 30) or later.");
		IntPtr decoder;
		fixed (byte* p = data)
		{
			int result = f.CreateFromBuffer(p, (nuint)data.Length, &decoder);
			if (result != Success || decoder == IntPtr.Zero)
			{
				throw new NotSupportedException($"Android cannot decode this HEIC image (AImageDecoder error {result}).");
			}
		}

		try
		{
			f.SetAndroidBitmapFormat(decoder, BitmapFormatRgba8888);
			f.SetUnpremultipliedRequired(decoder, 1);
			IntPtr info = f.GetHeaderInfo(decoder);
			int width = f.GetWidth(info), height = f.GetHeight(info);
			if (width <= 0 || height <= 0 || width > 65535 || height > 65535)
			{
				throw new InvalidDataException("The HEIC image size is not valid.");
			}

			nuint stride = f.GetMinimumStride(decoder);
			byte[] pixels = new byte[(long)stride * height];
			fixed (byte* q = pixels)
			{
				int result = f.DecodeImage(decoder, q, stride, (nuint)pixels.Length);
				if (result != Success)
				{
					throw new InvalidDataException($"Android could not decode the HEIC image (AImageDecoder error {result}).");
				}

				return (HeicDecoder.FromRgba(q, width, height, (long)stride), width, height, true);
			}
		}
		finally
		{
			f.Delete(decoder);
		}
	}

	private sealed class Functions
	{
		private Functions(IntPtr lib)
		{
			this.CreateFromBuffer = (delegate* unmanaged<void*, nuint, IntPtr*, int>)NativeLibrary.GetExport(lib, "AImageDecoder_createFromBuffer");
			this.GetHeaderInfo = (delegate* unmanaged<IntPtr, IntPtr>)NativeLibrary.GetExport(lib, "AImageDecoder_getHeaderInfo");
			this.GetWidth = (delegate* unmanaged<IntPtr, int>)NativeLibrary.GetExport(lib, "AImageDecoderHeaderInfo_getWidth");
			this.GetHeight = (delegate* unmanaged<IntPtr, int>)NativeLibrary.GetExport(lib, "AImageDecoderHeaderInfo_getHeight");
			this.SetAndroidBitmapFormat = (delegate* unmanaged<IntPtr, int, int>)NativeLibrary.GetExport(lib, "AImageDecoder_setAndroidBitmapFormat");
			this.SetUnpremultipliedRequired = (delegate* unmanaged<IntPtr, byte, int>)NativeLibrary.GetExport(lib, "AImageDecoder_setUnpremultipliedRequired");
			this.GetMinimumStride = (delegate* unmanaged<IntPtr, nuint>)NativeLibrary.GetExport(lib, "AImageDecoder_getMinimumStride");
			this.DecodeImage = (delegate* unmanaged<IntPtr, void*, nuint, nuint, int>)NativeLibrary.GetExport(lib, "AImageDecoder_decodeImage");
			this.Delete = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(lib, "AImageDecoder_delete");
		}

		public delegate* unmanaged<void*, nuint, IntPtr*, int> CreateFromBuffer { get; }

		public delegate* unmanaged<IntPtr, IntPtr> GetHeaderInfo { get; }

		public delegate* unmanaged<IntPtr, int> GetWidth { get; }

		public delegate* unmanaged<IntPtr, int> GetHeight { get; }

		public delegate* unmanaged<IntPtr, int, int> SetAndroidBitmapFormat { get; }

		public delegate* unmanaged<IntPtr, byte, int> SetUnpremultipliedRequired { get; }

		public delegate* unmanaged<IntPtr, nuint> GetMinimumStride { get; }

		public delegate* unmanaged<IntPtr, void*, nuint, nuint, int> DecodeImage { get; }

		public delegate* unmanaged<IntPtr, void> Delete { get; }

		public static Functions? Load()
		{
			if (!NativeLibrary.TryLoad("libjnigraphics.so", out IntPtr lib))
			{
				return null;
			}

			try
			{
				return new Functions(lib);
			}
			catch (EntryPointNotFoundException)
			{
				// Older than Android 11: no AImageDecoder.
				return null;
			}
		}
	}
}
#endif
