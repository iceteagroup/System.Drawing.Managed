// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// Infers the frame of a non-placeable WMF, which does not store one: the window set by the first SETWINDOWORG and
/// SETWINDOWEXT records ([MS-WMF] 3.1.3: the metafile specifies its window), or else the extent of the coordinates
/// of the drawing records.
/// </summary>
internal static class WmfFrameInference
{
	/// <summary>Infers the frame in logical units.</summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="recordsOffset">The offset of the first record.</param>
	/// <returns>The frame; a 1000 x 1000 square when nothing can be inferred.</returns>
	public static Rectangle InferBounds(ReadOnlySpan<byte> data, int recordsOffset)
	{
		int? orgX = null, orgY = null, extX = null, extY = null;
		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
		int position = recordsOffset, count = 0;
		while (position >= 0 && position <= data.Length - 6 && count++ < WmfLimits.MaxRecords)
		{
			uint words = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
			ushort function = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 4)..]);
			if (words < 3 || words > (uint)(data.Length - position) / 2)
			{
				break;
			}

			ReadOnlySpan<byte> p = data.Slice(position + 6, ((int)words * 2) - 6);
			position += (int)words * 2;
			switch ((WmfRecordType)function)
			{
				case WmfRecordType.Eof:
					position = data.Length;
					break;
				case WmfRecordType.SetWindowOrg when orgX is null && p.Length >= 4:
					orgX = Word(p, 1);
					orgY = Word(p, 0);
					break;
				case WmfRecordType.SetWindowExt when extX is null && p.Length >= 4 && Word(p, 0) != 0 && Word(p, 1) != 0:
					extX = Word(p, 1);
					extY = Word(p, 0);
					break;
				case WmfRecordType.Rectangle:
				case WmfRecordType.Ellipse:
				case WmfRecordType.Arc:
				case WmfRecordType.Chord:
				case WmfRecordType.Pie:
				case WmfRecordType.RoundRect:
				{
					// The bounding box: the last four words before the shape-specific ones (left, top, right, bottom reversed).
					int first = function switch { 0x061C => 2, 0x0817 or 0x0830 or 0x081A => 4, _ => 0 };
					if (p.Length >= (first + 4) * 2)
					{
						Add(Word(p, first + 3), Word(p, first + 2));
						Add(Word(p, first + 1), Word(p, first));
					}

					break;
				}

				case WmfRecordType.MoveTo:
				case WmfRecordType.LineTo:
					if (p.Length >= 4)
					{
						Add(Word(p, 1), Word(p, 0));
					}

					break;
				case WmfRecordType.Polygon:
				case WmfRecordType.Polyline:
				{
					int n = Math.Min((int)(ushort)Word(p, 0), (p.Length - 2) / 4);
					for (int i = 0; i < n; i++)
					{
						Add(Word(p, 1 + (i * 2)), Word(p, 2 + (i * 2)));
					}

					break;
				}

				case WmfRecordType.PolyPolygon:
				{
					int polygons = (ushort)Word(p, 0);
					int start = 1 + polygons;
					int n = Math.Max(0, (p.Length - (start * 2)) / 4);
					for (int i = 0; i < n; i++)
					{
						Add(Word(p, start + (i * 2)), Word(p, start + 1 + (i * 2)));
					}

					break;
				}
			}
		}

		if (extX is int ex && extY is int ey)
		{
			int ox = orgX ?? 0, oy = orgY ?? 0;
			return Rectangle.FromLTRB(Math.Min(ox, ox + ex), Math.Min(oy, oy + ey), Math.Max(ox, ox + ex), Math.Max(oy, oy + ey));
		}

		if (maxX > minX && maxY > minY)
		{
			return Rectangle.FromLTRB(minX, minY, maxX, maxY);
		}

		return new Rectangle(0, 0, 1000, 1000);

		static short Word(ReadOnlySpan<byte> p, int i) => (i * 2) + 2 <= p.Length ? BinaryPrimitives.ReadInt16LittleEndian(p[(i * 2)..]) : (short)0;

		void Add(int x, int y)
		{
			minX = Math.Min(minX, x);
			minY = Math.Min(minY, y);
			maxX = Math.Max(maxX, x);
			maxY = Math.Max(maxY, y);
		}
	}
}
