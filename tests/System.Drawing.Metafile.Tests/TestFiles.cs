// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;

namespace SdmMetafileTests;

/// <summary>Test metafiles and helpers.</summary>
internal static class TestFiles
{
	/// <summary>A placeable WMF: 2 x 1 inch at 1440 units per inch, a filled rectangle.</summary>
	public static byte[] Placeable(int left = 0, int top = 0, int right = 2880, int bottom = 1440, int inch = 1440)
	{
		WmfWriter w = new();
		int brush = w.CreateBrush(0, WmfWriter.Rgb(255, 0, 0));
		w.Select(brush);
		w.Rectangle(left, top, right, bottom);
		return w.Build(Rectangle.FromLTRB(left, top, right, bottom), inch);
	}

	/// <summary>A WMF without a placeable header that sets its window.</summary>
	public static byte[] PlainWithWindow(int orgX, int orgY, int extX, int extY)
	{
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(orgX, orgY);
		w.SetWindowExt(extX, extY);
		w.Rectangle(orgX, orgY, orgX + extX, orgY + extY);
		return w.Build(null);
	}

	/// <summary>A minimal valid PNG.</summary>
	public static byte[] Png()
	{
		using Bitmap bitmap = new(4, 4);
		using MemoryStream stream = new();
		bitmap.Save(stream, ImageFormat.Png);
		return stream.ToArray();
	}

	/// <summary>Recomputes the checksum of a placeable header after a test changed it.</summary>
	public static void FixChecksum(byte[] data)
	{
		ushort checksum = 0;
		for (int i = 0; i < 20; i += 2)
		{
			checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i));
		}

		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(20), checksum);
	}

	/// <summary>Writes a temporary file and returns its path.</summary>
	public static string TempFile(byte[] data, string extension = ".wmf")
	{
		string path = Path.Combine(Path.GetTempPath(), "sdm-wmf-" + Guid.NewGuid().ToString("N") + extension);
		File.WriteAllBytes(path, data);
		return path;
	}
}

/// <summary>
/// Replaces the WMF player on the current thread while it is alive. The fake player fills the destination with a
/// color and records its calls.
/// </summary>
internal sealed class FakePlayer : IDisposable
{
	public FakePlayer(Color? color = null, float inflate = 0)
	{
		this.Color = color ?? Color.Red;
		this.Inflate = inflate;
		Metafile.TestPlayer = this.Play;
	}

	public Color Color { get; }

	/// <summary>Gets how much the fake player draws beyond the destination (to test the clip).</summary>
	public float Inflate { get; }

	public int Calls { get; private set; }

	public RectangleF LastDestination { get; private set; }

	public System.Numerics.Matrix3x2 LastTransform { get; private set; }

	public void Dispose() => Metafile.TestPlayer = null;

	private void Play(ReadOnlySpan<byte> data, System.Drawing.Imaging.Metafiles.WmfHeader header, Graphics graphics, RectangleF destination)
	{
		this.Calls++;
		this.LastDestination = destination;
		this.LastTransform = graphics.TransformElements;
		RectangleF fill = destination;
		fill.Inflate(this.Inflate, this.Inflate);
		using SolidBrush brush = new(this.Color);
		graphics.FillRectangle(brush, fill);
	}
}
