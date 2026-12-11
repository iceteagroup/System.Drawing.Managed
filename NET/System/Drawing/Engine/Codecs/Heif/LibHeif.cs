// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// HEIC decoding with libheif (libheif.so.1, loaded at run time) on Linux and FreeBSD: the primary image decoded to
/// interleaved RGBA by libheif's HEVC plugin (libde265 or another), without its display transforms (SDM applies them).
/// </summary>
internal static unsafe class LibHeif
{
	private const int ColorspaceRgb = 1;
	private const int ChromaInterleavedRgba = 11;
	private const int ChannelInterleaved = 10;

	private static readonly Lazy<Functions?> Library = new(Functions.Load, LazyThreadSafetyMode.ExecutionAndPublication);

	/// <summary>Decodes a HEIC file.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The ARGB pixels and size, untransformed.</returns>
	public static (uint[] Argb, int Width, int Height, bool Transformed) Decode(byte[] data)
	{
		Functions f = Library.Value ?? throw new NotSupportedException(
			"HEIC images (HEVC) are decoded by libheif on Linux and FreeBSD: install libheif (libheif1) with an HEVC decoder plugin (libheif-plugin-libde265).");
		IntPtr context = f.ContextAlloc();
		IntPtr handle = IntPtr.Zero, image = IntPtr.Zero, options = IntPtr.Zero;
		try
		{
			fixed (byte* p = data)
			{
				Check(f.ReadFromMemory(context, p, (nuint)data.Length, IntPtr.Zero), "read");
				Check(f.GetPrimaryImageHandle(context, &handle), "find the primary image of");

				// SDM applies the crop, rotation and mirroring from the container, as for AVIF.
				options = f.DecodingOptionsAlloc();
				if (options != IntPtr.Zero)
				{
					((byte*)options)[1] = 1;
				}

				Check(f.DecodeImage(handle, &image, ColorspaceRgb, ChromaInterleavedRgba, options), "decode");
				int width = f.ImageGetWidth(image, ChannelInterleaved);
				int height = f.ImageGetHeight(image, ChannelInterleaved);
				int stride;
				byte* pixels = f.ImageGetPlaneReadonly(image, ChannelInterleaved, &stride);
				if (pixels is null || width <= 0 || height <= 0 || stride < width * 4)
				{
					throw new InvalidDataException("libheif returned no image.");
				}

				return (HeicDecoder.FromRgba(pixels, width, height, stride), width, height, false);
			}
		}
		finally
		{
			if (options != IntPtr.Zero)
			{
				f.DecodingOptionsFree(options);
			}

			if (image != IntPtr.Zero)
			{
				f.ImageRelease(image);
			}

			if (handle != IntPtr.Zero)
			{
				f.ImageHandleRelease(handle);
			}

			f.ContextFree(context);
		}
	}

	private static void Check(HeifError error, string action)
	{
		if (error.Code != 0)
		{
			string? message = error.Message == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(error.Message);

			// heif_error_code 3: heif_error_Unsupported_filetype, 4: heif_error_Unsupported_feature, 11:
			// heif_error_Plugin_loading_error (11.6003: no decoder plugin for the compression format, as libheif without
			// libde265). A missing system codec is not supported, not invalid data. (5 is heif_error_Usage_error: a fault of
			// the caller, not of the system.)
			string text = $"libheif could not {action} the HEIC image: {message} (error {error.Code}.{error.Subcode}).";
			throw error.Code is 3 or 4 or 11 ? new NotSupportedException(text) : new InvalidDataException(text);
		}
	}

	/// <summary>libheif's struct heif_error.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct HeifError
	{
		public int Code;
		public int Subcode;
		public IntPtr Message;
	}

	private sealed class Functions
	{
		private Functions(IntPtr lib)
		{
			this.Init = (delegate* unmanaged<IntPtr, HeifError>)NativeLibrary.GetExport(lib, "heif_init");
			this.ContextAlloc = (delegate* unmanaged<IntPtr>)NativeLibrary.GetExport(lib, "heif_context_alloc");
			this.ContextFree = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(lib, "heif_context_free");
			this.ReadFromMemory = (delegate* unmanaged<IntPtr, void*, nuint, IntPtr, HeifError>)NativeLibrary.GetExport(lib, "heif_context_read_from_memory_without_copy");
			this.GetPrimaryImageHandle = (delegate* unmanaged<IntPtr, IntPtr*, HeifError>)NativeLibrary.GetExport(lib, "heif_context_get_primary_image_handle");
			this.DecodingOptionsAlloc = (delegate* unmanaged<IntPtr>)NativeLibrary.GetExport(lib, "heif_decoding_options_alloc");
			this.DecodingOptionsFree = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(lib, "heif_decoding_options_free");
			this.DecodeImage = (delegate* unmanaged<IntPtr, IntPtr*, int, int, IntPtr, HeifError>)NativeLibrary.GetExport(lib, "heif_decode_image");
			this.ImageGetWidth = (delegate* unmanaged<IntPtr, int, int>)NativeLibrary.GetExport(lib, "heif_image_get_width");
			this.ImageGetHeight = (delegate* unmanaged<IntPtr, int, int>)NativeLibrary.GetExport(lib, "heif_image_get_height");
			this.ImageGetPlaneReadonly = (delegate* unmanaged<IntPtr, int, int*, byte*>)NativeLibrary.GetExport(lib, "heif_image_get_plane_readonly");
			this.ImageRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(lib, "heif_image_release");
			this.ImageHandleRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(lib, "heif_image_handle_release");
		}

		public delegate* unmanaged<IntPtr, HeifError> Init { get; }

		public delegate* unmanaged<IntPtr> ContextAlloc { get; }

		public delegate* unmanaged<IntPtr, void> ContextFree { get; }

		public delegate* unmanaged<IntPtr, void*, nuint, IntPtr, HeifError> ReadFromMemory { get; }

		public delegate* unmanaged<IntPtr, IntPtr*, HeifError> GetPrimaryImageHandle { get; }

		public delegate* unmanaged<IntPtr> DecodingOptionsAlloc { get; }

		public delegate* unmanaged<IntPtr, void> DecodingOptionsFree { get; }

		public delegate* unmanaged<IntPtr, IntPtr*, int, int, IntPtr, HeifError> DecodeImage { get; }

		public delegate* unmanaged<IntPtr, int, int> ImageGetWidth { get; }

		public delegate* unmanaged<IntPtr, int, int> ImageGetHeight { get; }

		public delegate* unmanaged<IntPtr, int, int*, byte*> ImageGetPlaneReadonly { get; }

		public delegate* unmanaged<IntPtr, void> ImageRelease { get; }

		public delegate* unmanaged<IntPtr, void> ImageHandleRelease { get; }

		public static Functions? Load()
		{
			foreach (string name in new[] { "libheif.so.1", "libheif.so", "libheif.1.dylib" })
			{
				if (NativeLibrary.TryLoad(name, out IntPtr lib))
				{
					try
					{
						var functions = new Functions(lib);

						// heif_init loads the decoder plugins (libheif 1.14 and later keeps HEVC decoders in plugins).
						functions.Init(IntPtr.Zero);
						return functions;
					}
					catch (EntryPointNotFoundException)
					{
						return null;
					}
				}
			}

			return null;
		}
	}
}
#endif
