// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Numerics;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The GPOS lookup types (OpenType 1.9 "GPOS - The Glyph Positioning Table"). Device tables are not applied.</summary>
internal sealed partial class LookupEngine
{
	private bool ApplyGposSubtable(int type, int sub, int index)
	{
		return type switch
		{
			1 => this.ApplySinglePosition(sub, index),
			2 => this.ApplyPairPosition(sub, index),
			3 => this.ApplyCursive(sub, index),
			4 => this.ApplyMarkToBase(sub, index, ligature: false),
			5 => this.ApplyMarkToBase(sub, index, ligature: true),
			6 => this.ApplyMarkToMark(sub, index),
			7 => this.ApplyContextSubtable(sub, index),
			8 => this.ApplyChainSubtable(sub, index),
			_ => false,
		};
	}

	private static int ValueSize(int format) => 2 * BitOperations.PopCount((uint)format & 0xFF);

	/// <summary>Adds the value record at <paramref name="offset"/> (format <paramref name="format"/>) to glyph <paramref name="index"/>.</summary>
	private void AddValue(int index, int offset, int format)
	{
		if ((format & 0x0F) == 0)
		{
			return;
		}

		ref GlyphPosition p = ref this.buffer.PositionAt(index);
		int o = offset;
		if ((format & 1) != 0)
		{
			p.XOffset += BigEndian.I16(this.data, o);
			o += 2;
		}

		if ((format & 2) != 0)
		{
			p.YOffset += BigEndian.I16(this.data, o);
			o += 2;
		}

		if ((format & 4) != 0)
		{
			p.XAdvance += BigEndian.I16(this.data, o);
			o += 2;
		}

		if ((format & 8) != 0)
		{
			p.YAdvance += BigEndian.I16(this.data, o);
		}
	}

	/// <summary>Lookup type 1: single adjustment, formats 1 and 2.</summary>
	private bool ApplySinglePosition(int sub, int index)
	{
		int coverage = this.Coverage(sub + this.U16(sub + 2), this.buffer[index].Glyph);
		if (coverage < 0)
		{
			return false;
		}

		int format = this.U16(sub);
		int valueFormat = this.U16(sub + 4);
		if (format == 1)
		{
			this.AddValue(index, sub + 6, valueFormat);
		}
		else if (format == 2 && coverage < this.U16(sub + 6))
		{
			this.AddValue(index, sub + 8 + (coverage * ValueSize(valueFormat)), valueFormat);
		}
		else
		{
			return false;
		}

		this.next = index + 1;
		return true;
	}

	/// <summary>Lookup type 2: pair adjustment, formats 1 (glyph pairs) and 2 (class pairs).</summary>
	private bool ApplyPairPosition(int sub, int index)
	{
		GlyphBuffer b = this.buffer;
		int coverage = this.Coverage(sub + this.U16(sub + 2), b[index].Glyph);
		if (coverage < 0)
		{
			return false;
		}

		int second = this.NextUnignored(index);
		if (second < 0)
		{
			return false;
		}

		int format = this.U16(sub);
		int format1 = this.U16(sub + 4);
		int format2 = this.U16(sub + 6);
		int size1 = ValueSize(format1);
		int size2 = ValueSize(format2);
		int glyph2 = b[second].Glyph;
		int record;
		if (format == 1)
		{
			if (coverage >= this.U16(sub + 8))
			{
				return false;
			}

			int set = sub + this.U16(sub + 10 + (2 * coverage));
			int count = this.U16(set);
			int recordSize = 2 + size1 + size2;
			int lo = 0, hi = count - 1;
			record = -1;
			while (lo <= hi)
			{
				if (--this.budget < 0)
				{
					return false;
				}

				int mid = (lo + hi) >> 1;
				int r = set + 2 + (mid * recordSize);
				int g = this.U16(r);
				if (glyph2 < g)
				{
					hi = mid - 1;
				}
				else if (glyph2 > g)
				{
					lo = mid + 1;
				}
				else
				{
					record = r + 2;
					break;
				}
			}

			if (record < 0)
			{
				return false;
			}
		}
		else if (format == 2)
		{
			int class1 = LayoutTable.ClassIndex(this.data, sub + this.U16(sub + 8), b[index].Glyph);
			int class2 = LayoutTable.ClassIndex(this.data, sub + this.U16(sub + 10), glyph2);
			int class1Count = this.U16(sub + 12);
			int class2Count = this.U16(sub + 14);
			if (class1 >= class1Count || class2 >= class2Count)
			{
				return false;
			}

			record = sub + 16 + (((class1 * class2Count) + class2) * (size1 + size2));
		}
		else
		{
			return false;
		}

		this.AddValue(index, record, format1);
		this.AddValue(second, record + size1, format2);
		this.next = format2 != 0 ? second + 1 : second;
		return true;
	}

	private (int X, int Y) Anchor(int offset)
	{
		// Formats 1-3 start with x and y; the contour point (2) and device tables (3) are not used.
		int format = this.U16(offset);
		if (format is < 1 or > 3)
		{
			throw BigEndian.Invalid("Unknown anchor format.");
		}

		return (BigEndian.I16(this.data, offset + 2), BigEndian.I16(this.data, offset + 4));
	}

	/// <summary>Lookup type 3: cursive attachment of the exit anchor of a glyph to the entry anchor of the next.</summary>
	private bool ApplyCursive(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		int coverageTable = sub + this.U16(sub + 2);
		int count = this.U16(sub + 4);
		int c1 = this.Coverage(coverageTable, b[index].Glyph);
		if (c1 < 0 || c1 >= count)
		{
			return false;
		}

		int exitOffset = this.U16(sub + 6 + (4 * c1) + 2);
		if (exitOffset == 0)
		{
			return false;
		}

		int j = this.NextUnignored(index);
		if (j < 0)
		{
			return false;
		}

		int c2 = this.Coverage(coverageTable, b[j].Glyph);
		if (c2 < 0 || c2 >= count)
		{
			return false;
		}

		int entryOffset = this.U16(sub + 6 + (4 * c2));
		if (entryOffset == 0)
		{
			return false;
		}

		(int exitX, int exitY) = this.Anchor(sub + exitOffset);
		(int entryX, int entryY) = this.Anchor(sub + entryOffset);
		ref GlyphPosition pi = ref b.PositionAt(index);
		ref GlyphPosition pj = ref b.PositionAt(j);
		if (b.RightToLeft)
		{
			int d = exitX + pi.XOffset;
			pi.XAdvance -= d;
			pi.XOffset -= d;
			pj.XAdvance = entryX + pj.XOffset;
		}
		else
		{
			pi.XAdvance = exitX + pi.XOffset;
			int d = entryX + pj.XOffset;
			pj.XAdvance -= d;
			pj.XOffset -= d;
		}

		// Without the RightToLeft lookup flag the first glyph of the chain stays on the baseline, with it the last.
		if ((this.flags & LayoutLookup.RightToLeft) != 0)
		{
			if (pj.CursiveParent != index)
			{
				pi.CursiveParent = j;
				pi.CursiveDy = entryY - exitY;
			}
		}
		else if (pi.CursiveParent != j)
		{
			pj.CursiveParent = index;
			pj.CursiveDy = exitY - entryY;
		}

		this.next = j;
		return true;
	}

	/// <summary>Finds the glyph a mark attaches to: the closest preceding glyph that is not a mark or a hidden glyph.</summary>
	private int FindMarkBase(int index)
	{
		GlyphBuffer b = this.buffer;
		for (int j = index - 1; j >= 0; j--)
		{
			if (--this.budget < 0)
			{
				return -1;
			}

			if (b[j].GlyphClass != GdefTable.ClassMark && (b[j].Flags & GlyphFlags.Hidden) == 0)
			{
				return j;
			}
		}

		return -1;
	}

	/// <summary>Reads the mark class and anchor of mark coverage index <paramref name="markCoverage"/>.</summary>
	private bool TryMarkRecord(int markArray, int markCoverage, int classCount, out int markClass, out int anchor)
	{
		markClass = 0;
		anchor = 0;
		if (markCoverage >= this.U16(markArray))
		{
			return false;
		}

		int record = markArray + 2 + (4 * markCoverage);
		markClass = this.U16(record);
		anchor = markArray + this.U16(record + 2);
		return markClass < classCount;
	}

	private void Attach(int mark, int target, int targetAnchor, int markAnchor)
	{
		(int tx, int ty) = this.Anchor(targetAnchor);
		(int mx, int my) = this.Anchor(markAnchor);
		ref GlyphPosition p = ref this.buffer.PositionAt(mark);
		p.AttachTo = target;
		p.XOffset = tx - mx;
		p.YOffset = ty - my;
		this.next = mark + 1;
	}

	/// <summary>Lookup types 4 (mark-to-base) and 5 (mark-to-ligature).</summary>
	private bool ApplyMarkToBase(int sub, int index, bool ligature)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		int markCoverage = this.Coverage(sub + this.U16(sub + 2), b[index].Glyph);
		if (markCoverage < 0)
		{
			return false;
		}

		int j = this.FindMarkBase(index);
		if (j < 0)
		{
			return false;
		}

		int baseCoverage = this.Coverage(sub + this.U16(sub + 4), b[j].Glyph);
		if (baseCoverage < 0)
		{
			return false;
		}

		int classCount = this.U16(sub + 6);
		int markArray = sub + this.U16(sub + 8);
		int array = sub + this.U16(sub + 10);
		if (!this.TryMarkRecord(markArray, markCoverage, classCount, out int markClass, out int markAnchor) || baseCoverage >= this.U16(array))
		{
			return false;
		}

		int anchorOffset;
		int anchorBase;
		if (!ligature)
		{
			anchorBase = array;
			anchorOffset = this.U16(array + 2 + (2 * ((baseCoverage * classCount) + markClass)));
		}
		else
		{
			int attach = array + this.U16(array + 2 + (2 * baseCoverage));
			int components = this.U16(attach);
			if (components == 0)
			{
				return false;
			}

			ref GlyphInfo m = ref b[index];
			int component = m.LigatureId != 0 && m.LigatureId == b[j].LigatureId && m.LigatureComponent > 0
				? Math.Min((int)m.LigatureComponent, components) - 1
				: components - 1;
			anchorBase = attach;
			anchorOffset = this.U16(attach + 2 + (2 * ((component * classCount) + markClass)));
		}

		if (anchorOffset == 0)
		{
			return false;
		}

		this.Attach(index, j, anchorBase + anchorOffset, markAnchor);
		return true;
	}

	/// <summary>Lookup type 6: mark-to-mark attachment to the preceding mark (after the lookup flags).</summary>
	private bool ApplyMarkToMark(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		int mark1Coverage = this.Coverage(sub + this.U16(sub + 2), b[index].Glyph);
		if (mark1Coverage < 0)
		{
			return false;
		}

		int j = this.PreviousUnignored(index);
		if (j < 0 || b[j].GlyphClass != GdefTable.ClassMark)
		{
			return false;
		}

		// Marks on different components of one ligature do not attach to each other.
		ref GlyphInfo m1 = ref b[index];
		ref GlyphInfo m2 = ref b[j];
		if (m1.LigatureId != 0 && m1.LigatureId == m2.LigatureId && m1.LigatureComponent != m2.LigatureComponent)
		{
			return false;
		}

		int mark2Coverage = this.Coverage(sub + this.U16(sub + 4), b[j].Glyph);
		if (mark2Coverage < 0)
		{
			return false;
		}

		int classCount = this.U16(sub + 6);
		int mark1Array = sub + this.U16(sub + 8);
		int mark2Array = sub + this.U16(sub + 10);
		if (!this.TryMarkRecord(mark1Array, mark1Coverage, classCount, out int markClass, out int markAnchor) || mark2Coverage >= this.U16(mark2Array))
		{
			return false;
		}

		int anchorOffset = this.U16(mark2Array + 2 + (2 * ((mark2Coverage * classCount) + markClass)));
		if (anchorOffset == 0)
		{
			return false;
		}

		this.Attach(index, j, mark2Array + anchorOffset, markAnchor);
		return true;
	}
}
