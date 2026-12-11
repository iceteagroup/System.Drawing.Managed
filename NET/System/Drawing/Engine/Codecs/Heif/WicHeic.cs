// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// HEIC decoding with the Windows Imaging Component: the HEIF decoder of the HEIF Image Extensions, with the HEVC
/// Video Extensions (Microsoft Store) for the HEVC data. The frame is converted to 32 bpp BGRA by WIC; WIC does not
/// apply the HEIF display transforms (SDM applies them).
/// </summary>
/// <remarks>COM is called through its vtables (no COM interop types), so it also works trimmed and on .NET Framework.</remarks>
internal static unsafe class WicHeic
{
	// WINCODEC_ERR_UNKNOWNIMAGEFORMAT: no installed decoder recognizes the stream (no HEIF Image Extensions). Not supported
	// only when creating the decoder (CreateDecoderFromStream); at a later step it is a fault in the image.
	private const int UnknownImageFormat = unchecked((int)0x88982F07);

	// WINCODEC_ERR_COMPONENTNOTFOUND: there is no decoder for the stream. Not supported only when creating the decoder.
	private const int ComponentNotFound = unchecked((int)0x88982F50);

	// WINCODEC_ERR_COMPONENTINITIALIZEFAILURE: the HEIF decoder is there but cannot start (no HEVC Video Extensions). Not
	// supported only when creating the decoder.
	private const int ComponentInitializeFailure = unchecked((int)0x88982F8B);

	// MF_E_TOPO_CODEC_NOT_FOUND: "No suitable transform was found to decode the content": the HEIF decoder recognizes the
	// container and finds no HEVC decoder (no HEVC Video Extensions), at the first step that decodes (open, frame, pixels).
	private const int CodecNotFound = unchecked((int)0xC00D5212);

	private const int CoInitMultithreaded = 0;

	private static readonly Guid ClsidWicImagingFactory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
	private static readonly Guid IidWicImagingFactory = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
	private static readonly Guid PixelFormat32bppBgra = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");

	/// <summary>Decodes a HEIC file.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The ARGB pixels and size, untransformed.</returns>
	public static (uint[] Argb, int Width, int Height, bool Transformed) Decode(byte[] data)
	{
		int init = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
		IntPtr factory = IntPtr.Zero, stream = IntPtr.Zero, decoder = IntPtr.Zero, frame = IntPtr.Zero, converter = IntPtr.Zero;
		try
		{
			Guid clsid = ClsidWicImagingFactory, iid = IidWicImagingFactory;
			Check(CoCreateInstance(&clsid, IntPtr.Zero, 1 /* CLSCTX_INPROC_SERVER */, &iid, &factory), "create the imaging factory");

			// IWICImagingFactory::CreateStream (14), IWICStream::InitializeFromMemory (16).
			Check(Call(factory, 14, &stream), "create a stream");
			fixed (byte* p = data)
			{
				Check(((delegate* unmanaged[Stdcall]<IntPtr, byte*, uint, int>)Method(stream, 16))(stream, p, (uint)data.Length), "read");

				// IWICImagingFactory::CreateDecoderFromStream (4): no vendor preference, metadata on demand.
				Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, int, IntPtr*, int>)Method(factory, 4))(factory, stream, null, 0, &decoder), "open", decoderCreation: true);

				// IWICBitmapDecoder::GetFrame (13).
				Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Method(decoder, 13))(decoder, 0, &frame), "decode");

				// IWICImagingFactory::CreateFormatConverter (10), IWICFormatConverter::Initialize (8).
				Check(Call(factory, 10, &converter), "create a format converter");
				Guid bgra = PixelFormat32bppBgra;
				Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, int, IntPtr, double, int, int>)Method(converter, 8))(converter, frame, &bgra, 0, IntPtr.Zero, 0.0, 0), "convert");

				// IWICBitmapSource::GetSize (3), CopyPixels (7).
				uint width, height;
				Check(((delegate* unmanaged[Stdcall]<IntPtr, uint*, uint*, int>)Method(converter, 3))(converter, &width, &height), "measure");
				if (width == 0 || height == 0 || width > 65535 || height > 65535)
				{
					throw new InvalidDataException("The HEIC image size is not valid.");
				}

				long stride = width * 4L;
				byte[] pixels = new byte[stride * height];
				fixed (byte* q = pixels)
				{
					Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, byte*, int>)Method(converter, 7))(converter, IntPtr.Zero, (uint)stride, (uint)pixels.Length, q), "copy");
					return (HeicDecoder.FromBgra(q, (int)width, (int)height, stride), (int)width, (int)height, false);
				}
			}
		}
		finally
		{
			Release(converter);
			Release(frame);
			Release(decoder);
			Release(stream);
			Release(factory);
			if (init >= 0)
			{
				CoUninitialize();
			}
		}
	}

	private static IntPtr Method(IntPtr instance, int index) => (*(IntPtr**)instance)[index];

	private static int Call(IntPtr instance, int index, IntPtr* result) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Method(instance, index))(instance, result);

	private static void Release(IntPtr instance)
	{
		if (instance != IntPtr.Zero)
		{
			((delegate* unmanaged[Stdcall]<IntPtr, uint>)Method(instance, 2))(instance);
		}
	}

	/// <summary>
	/// Throws for a failed HRESULT of any WIC step. A decoder that is missing or cannot decode (no HEIF Image Extensions, or
	/// no HEVC Video Extensions) is not supported by this system, <see cref="NotSupportedException"/>, not invalid data:
	/// WINCODEC_ERR_UNKNOWNIMAGEFORMAT, WINCODEC_ERR_COMPONENTNOTFOUND and WINCODEC_ERR_COMPONENTINITIALIZEFAILURE only
	/// when the decoder is created (<paramref name="decoderCreation"/>: at a later step they would describe the image),
	/// MF_E_TOPO_CODEC_NOT_FOUND at any step.
	/// </summary>
	private static void Check(int hr, string action, bool decoderCreation = false)
	{
		if ((decoderCreation && hr is (UnknownImageFormat or ComponentNotFound or ComponentInitializeFailure)) || hr == CodecNotFound)
		{
			throw new NotSupportedException(
				$"Windows cannot decode this HEIC image (HRESULT 0x{hr:X8}): install the HEIF Image Extensions and the HEVC Video Extensions from the Microsoft Store.");
		}

		if (hr < 0)
		{
			throw new InvalidDataException($"Windows Imaging Component could not {action} the HEIC image (HRESULT 0x{hr:X8}).");
		}
	}

	[DllImport("ole32.dll")]
	private static extern int CoInitializeEx(IntPtr reserved, int coInit);

	[DllImport("ole32.dll")]
	private static extern void CoUninitialize();

	[DllImport("ole32.dll")]
	private static extern int CoCreateInstance(Guid* clsid, IntPtr outer, int context, Guid* iid, IntPtr* instance);
}
