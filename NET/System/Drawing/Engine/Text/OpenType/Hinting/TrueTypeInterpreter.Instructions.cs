// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>The instruction set.</summary>
internal sealed partial class TrueTypeInterpreter
{
	/// <summary>Executes the program [<paramref name="start"/>, <paramref name="end"/>) of the font file.</summary>
	private void Execute(int start, int end)
	{
		if (start < 0 || end > this.code.Length || start > end)
		{
			throw Fail("Program out of range.");
		}

		int progStart = start;
		int progEnd = end;
		int pc = start;
		this.callDepth = 0;
		while (true)
		{
			if (pc >= progEnd)
			{
				if (this.callDepth > 0)
				{
					throw Fail("Function without ENDF.");
				}

				return;
			}

			if (--this.budget < 0)
			{
				throw Fail("Instruction budget exceeded.");
			}

			byte op = this.Code[pc];
			int next = pc + 1;
			switch (op)
			{
				case 0x00: // SVTCA[y]
				case 0x01: // SVTCA[x]
					this.SetVectors(op & 1, both: true, projection: true);
					break;
				case 0x02: // SPVTCA
				case 0x03:
					this.SetVectors(op & 1, both: false, projection: true);
					break;
				case 0x04: // SFVTCA
				case 0x05:
					this.SetVectors(op & 1, both: false, projection: false);
					break;
				case 0x06: // SPVTL
				case 0x07:
				case 0x08: // SFVTL
				case 0x09:
					this.SetVectorToLine(op);
					break;
				case 0x0A: // SPVFS
				case 0x0B: // SFVFS
				{
					int y = this.Pop();
					int x = this.Pop();
					Normalize((short)x, (short)y, out int vx, out int vy);
					if (op == 0x0A)
					{
						this.gs.ProjX = this.gs.DualX = vx;
						this.gs.ProjY = this.gs.DualY = vy;
					}
					else
					{
						this.gs.FreeX = vx;
						this.gs.FreeY = vy;
					}

					break;
				}

				case 0x0C: // GPV
					this.Push(this.gs.ProjX);
					this.Push(this.gs.ProjY);
					break;
				case 0x0D: // GFV
					this.Push(this.gs.FreeX);
					this.Push(this.gs.FreeY);
					break;
				case 0x0E: // SFVTPV
					this.gs.FreeX = this.gs.ProjX;
					this.gs.FreeY = this.gs.ProjY;
					break;
				case 0x0F:
					this.Intersect();
					break;
				case 0x10: // SRP0
					this.gs.Rp0 = this.Pop();
					break;
				case 0x11:
					this.gs.Rp1 = this.Pop();
					break;
				case 0x12:
					this.gs.Rp2 = this.Pop();
					break;
				case 0x13: // SZP0
					this.gs.Zp0 = ZonePointer(this.Pop());
					break;
				case 0x14:
					this.gs.Zp1 = ZonePointer(this.Pop());
					break;
				case 0x15:
					this.gs.Zp2 = ZonePointer(this.Pop());
					break;
				case 0x16: // SZPS
					this.gs.Zp0 = this.gs.Zp1 = this.gs.Zp2 = ZonePointer(this.Pop());
					break;
				case 0x17: // SLOOP
				{
					int n = this.Pop();
					if (n < 0)
					{
						throw Fail("Negative loop count.");
					}

					this.gs.Loop = n;
					break;
				}

				case 0x18: // RTG
					this.gs.Round = RoundState.Grid;
					break;
				case 0x19: // RTHG
					this.gs.Round = RoundState.HalfGrid;
					break;
				case 0x1A: // SMD
					this.gs.MinimumDistance = this.Pop();
					break;
				case 0x1B: // ELSE (reached at the end of a taken IF branch)
					next = this.SkipConditional(pc + 1, progEnd, stopAtElse: false);
					break;
				case 0x1C: // JMPR
					next = Jump(pc, this.Pop(), progStart, progEnd);
					break;
				case 0x1D: // SCVTCI
					this.gs.ControlValueCutIn = this.Pop();
					break;
				case 0x1E: // SSWCI
					this.gs.SingleWidthCutIn = this.Pop();
					break;
				case 0x1F: // SSW (font units)
					this.gs.SingleWidthValue = this.ScaleFUnits(this.Pop());
					break;
				case 0x20: // DUP
				{
					int v = this.Pop();
					this.Push(v);
					this.Push(v);
					break;
				}

				case 0x21: // POP
					this.Pop();
					break;
				case 0x22: // CLEAR
					this.sp = 0;
					break;
				case 0x23: // SWAP
				{
					int a = this.Pop();
					int b = this.Pop();
					this.Push(a);
					this.Push(b);
					break;
				}

				case 0x24: // DEPTH
					this.Push(this.sp);
					break;
				case 0x25: // CINDEX
				{
					int k = this.Pop();
					if (k <= 0 || k > this.sp)
					{
						throw Fail("CINDEX out of range.");
					}

					this.Push(this.stack[this.sp - k]);
					break;
				}

				case 0x26: // MINDEX
				{
					int k = this.Pop();
					if (k <= 0 || k > this.sp)
					{
						throw Fail("MINDEX out of range.");
					}

					int at = this.sp - k;
					int v = this.stack[at];
					Array.Copy(this.stack, at + 1, this.stack, at, k - 1);
					this.stack[this.sp - 1] = v;
					break;
				}

				case 0x27:
					this.AlignPoints();
					break;
				case 0x29: // UTP
				{
					HintingZone z = this.Zone(this.gs.Zp0);
					int p = Point(z, this.Pop());
					if (this.gs.FreeX != 0)
					{
						z.Touched[p] &= unchecked((byte)~HintingZone.TouchX);
					}

					if (this.gs.FreeY != 0)
					{
						z.Touched[p] &= unchecked((byte)~HintingZone.TouchY);
					}

					break;
				}

				case 0x2A: // LOOPCALL
				case 0x2B: // CALL
				{
					int f = this.Pop();
					int count = op == 0x2A ? this.Pop() : 1;
					if ((uint)f >= (uint)this.functions.Length || !this.functions[f].IsDefined)
					{
						throw Fail("Call of an undefined function.");
					}

					if (count > 0)
					{
						FunctionDefinition fn = this.functions[f];
						this.EnterCall(fn, count, next, ref progStart, ref progEnd);
						next = fn.Start;
					}

					break;
				}

				case 0x2C: // FDEF
				case 0x89: // IDEF
				{
					if (this.kind == ProgramKind.Glyph)
					{
						throw Fail("Definition in a glyph program.");
					}

					int n = this.Pop();
					int endf = this.FindEndf(pc + 1, progEnd);
					var definition = new FunctionDefinition(pc + 1, endf + 1);
					if (op == 0x2C)
					{
						if ((uint)n >= (uint)this.functions.Length)
						{
							throw Fail("Function number out of range.");
						}

						this.functions[n] = definition;
					}
					else
					{
						if ((uint)n > 255u)
						{
							throw Fail("Instruction definition out of range.");
						}

						this.idefs[n] = definition;
					}

					next = endf + 1;
					break;
				}

				case 0x2D: // ENDF
				{
					if (this.callDepth == 0)
					{
						throw Fail("ENDF outside a function.");
					}

					ref CallFrame frame = ref this.calls[this.callDepth - 1];
					if (--frame.Count > 0)
					{
						next = frame.BodyStart;
					}
					else
					{
						next = frame.ReturnPc;
						progStart = frame.ReturnStart;
						progEnd = frame.ReturnEnd;
						this.callDepth--;
					}

					break;
				}

				case 0x2E: // MDAP
				case 0x2F:
				{
					HintingZone z = this.Zone(this.gs.Zp0);
					int p = Point(z, this.Pop());
					int d = 0;
					if ((op & 1) != 0)
					{
						int c = this.ProjectCurrent(z, p);
						d = this.Round(c) - c;
					}

					this.Move(z, p, d);
					this.gs.Rp0 = this.gs.Rp1 = p;
					break;
				}

				case 0x30: // IUP[y]
				case 0x31: // IUP[x]
					this.InterpolateUntouched(op == 0x31);
					break;
				case 0x32: // SHP
				case 0x33:
					this.ShiftPoints(op & 1);
					break;
				case 0x34: // SHC
				case 0x35:
					this.ShiftContour(op & 1);
					break;
				case 0x36: // SHZ
				case 0x37:
					this.ShiftZone(op & 1);
					break;
				case 0x38: // SHPIX
					this.ShiftPixels();
					break;
				case 0x39:
					this.InterpolatePoints();
					break;
				case 0x3A: // MSIRP
				case 0x3B:
					this.MoveStackIndirectRelative((op & 1) != 0);
					break;
				case 0x3C: // ALIGNRP
					this.AlignToReference();
					break;
				case 0x3D: // RTDG
					this.gs.Round = RoundState.DoubleGrid;
					break;
				case 0x3E: // MIAP
				case 0x3F:
					this.MoveIndirectAbsolute((op & 1) != 0);
					break;
				case 0x40: // NPUSHB
				case 0x41: // NPUSHW
				case >= 0xB0 and <= 0xBF: // PUSHB, PUSHW
					next = this.PushData(pc, progEnd);
					break;
				case 0x42: // WS
				{
					int v = this.Pop();
					int l = this.Pop();
					if ((uint)l < (uint)this.storage.Length)
					{
						this.storage[l] = v;
					}

					break;
				}

				case 0x43: // RS
				{
					int l = this.Pop();
					this.Push((uint)l < (uint)this.storage.Length ? this.storage[l] : 0);
					break;
				}

				case 0x44: // WCVTP
				{
					int v = this.Pop();
					this.WriteCvt(this.Pop(), v);
					break;
				}

				case 0x45: // RCVT
					this.Push(this.ReadCvt(this.Pop()));
					break;
				case 0x46: // GC
				case 0x47:
				{
					HintingZone z = this.Zone(this.gs.Zp2);
					int p = Point(z, this.Pop());
					this.Push(op == 0x46 ? this.ProjectCurrent(z, p) : this.DualProject(z.OrgX[p], z.OrgY[p]));
					break;
				}

				case 0x48: // SCFS
				{
					int k = this.Pop();
					HintingZone z = this.Zone(this.gs.Zp2);
					int p = Point(z, this.Pop());
					this.Move(z, p, unchecked(k - this.ProjectCurrent(z, p)));
					if (this.gs.Zp2 == 0)
					{
						z.OrgX[p] = z.CurX[p];
						z.OrgY[p] = z.CurY[p];
					}

					break;
				}

				case 0x49: // MD
				case 0x4A:
				{
					HintingZone z1 = this.Zone(this.gs.Zp1);
					HintingZone z0 = this.Zone(this.gs.Zp0);
					int p1 = Point(z1, this.Pop());
					int p2 = Point(z0, this.Pop());
					int d = op == 0x49
						? this.Project(unchecked(z0.CurX[p2] - z1.CurX[p1]), unchecked(z0.CurY[p2] - z1.CurY[p1]))
						: this.DualProject(unchecked(z0.OrgX[p2] - z1.OrgX[p1]), unchecked(z0.OrgY[p2] - z1.OrgY[p1]));
					this.Push(d);
					break;
				}

				case 0x4B: // MPPEM
				case 0x4C: // MPS
					this.Push(this.ppem);
					break;
				case 0x4D: // FLIPON
					this.gs.AutoFlip = true;
					break;
				case 0x4E: // FLIPOFF
					this.gs.AutoFlip = false;
					break;
				case 0x4F: // DEBUG
					this.Pop();
					break;
				case 0x50: // LT
				case 0x51: // LTEQ
				case 0x52: // GT
				case 0x53: // GTEQ
				case 0x54: // EQ
				case 0x55: // NEQ
				{
					int b = this.Pop();
					int a = this.Pop();
					bool r = op switch
					{
						0x50 => a < b,
						0x51 => a <= b,
						0x52 => a > b,
						0x53 => a >= b,
						0x54 => a == b,
						_ => a != b,
					};
					this.Push(r ? 1 : 0);
					break;
				}

				case 0x56: // ODD
				case 0x57: // EVEN
				{
					bool odd = ((this.Round(this.Pop()) >> 6) & 1) == 1;
					this.Push(odd == (op == 0x56) ? 1 : 0);
					break;
				}

				case 0x58: // IF
					if (this.Pop() == 0)
					{
						next = this.SkipConditional(pc + 1, progEnd, stopAtElse: true);
					}

					break;
				case 0x59: // EIF
					break;
				case 0x5A: // AND
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(a != 0 && b != 0 ? 1 : 0);
					break;
				}

				case 0x5B: // OR
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(a != 0 || b != 0 ? 1 : 0);
					break;
				}

				case 0x5C: // NOT
					this.Push(this.Pop() == 0 ? 1 : 0);
					break;
				case 0x5D: // DELTAP1
					this.DeltaPoints(0);
					break;
				case 0x5E: // SDB
					this.gs.DeltaBase = this.Pop();
					break;
				case 0x5F: // SDS
				{
					int s = this.Pop();
					if ((uint)s > 6u)
					{
						throw Fail("Delta shift out of range.");
					}

					this.gs.DeltaShift = s;
					break;
				}

				case 0x60: // ADD
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(unchecked(a + b));
					break;
				}

				case 0x61: // SUB
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(unchecked(a - b));
					break;
				}

				case 0x62: // DIV
				{
					int b = this.Pop();
					int a = this.Pop();
					if (b == 0)
					{
						throw Fail("Division by zero.");
					}

					this.Push(Saturate((long)a * 64 / b));
					break;
				}

				case 0x63: // MUL
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(Saturate((long)a * b / 64));
					break;
				}

				case 0x64: // ABS
				{
					int v = this.Pop();
					this.Push(v == int.MinValue ? int.MaxValue : Math.Abs(v));
					break;
				}

				case 0x65: // NEG
					this.Push(unchecked(-this.Pop()));
					break;
				case 0x66: // FLOOR
					this.Push(this.Pop() & ~63);
					break;
				case 0x67: // CEILING
					this.Push(unchecked(this.Pop() + 63) & ~63);
					break;
				case >= 0x68 and <= 0x6B: // ROUND
					this.Push(this.Round(this.Pop()));
					break;
				case >= 0x6C and <= 0x6F: // NROUND (no engine compensation)
					break;
				case 0x70: // WCVTF (font units)
				{
					int v = this.Pop();
					this.WriteCvt(this.Pop(), this.ScaleFUnits(v));
					break;
				}

				case 0x71: // DELTAP2
					this.DeltaPoints(16);
					break;
				case 0x72: // DELTAP3
					this.DeltaPoints(32);
					break;
				case 0x73: // DELTAC1
					this.DeltaCvt(0);
					break;
				case 0x74:
					this.DeltaCvt(16);
					break;
				case 0x75:
					this.DeltaCvt(32);
					break;
				case 0x76: // SROUND
					this.SetSuperRound(this.Pop(), diagonal: false);
					break;
				case 0x77: // S45ROUND
					this.SetSuperRound(this.Pop(), diagonal: true);
					break;
				case 0x78: // JROT
				case 0x79: // JROF
				{
					int e = this.Pop();
					int offset = this.Pop();
					if ((e != 0) == (op == 0x78))
					{
						next = Jump(pc, offset, progStart, progEnd);
					}

					break;
				}

				case 0x7A: // ROFF
					this.gs.Round = RoundState.Off;
					break;
				case 0x7C: // RUTG
					this.gs.Round = RoundState.UpToGrid;
					break;
				case 0x7D: // RDTG
					this.gs.Round = RoundState.DownToGrid;
					break;
				case 0x7E: // SANGW (obsolete)
					this.Pop();
					break;
				case 0x85: // SCANCTRL
					this.SetScanControl(this.Pop());
					break;
				case 0x8D: // SCANTYPE
					this.gs.ScanType = this.Pop() & 0xFFFF;
					break;
				case 0x7F: // AA (obsolete)
					this.Pop();
					break;
				case 0x80: // FLIPPT
					this.FlipPoints();
					break;
				case 0x81: // FLIPRGON
				case 0x82: // FLIPRGOFF
				{
					int high = this.Pop();
					int low = this.Pop();
					HintingZone z = this.glyph;
					if (low < 0 || high < low || high >= z.Count)
					{
						throw Fail("Flip range out of range.");
					}

					for (int i = low; i <= high; i++)
					{
						z.OnCurve[i] = op == 0x81;
					}

					break;
				}

				case 0x86: // SDPVTL
				case 0x87:
					this.SetDualVectorToLine((op & 1) != 0);
					break;
				case 0x88: // GETINFO
					this.Push(this.GetInfo(this.Pop()));
					break;
				case 0x8A: // ROLL
				{
					int a = this.Pop();
					int b = this.Pop();
					int c = this.Pop();
					this.Push(b);
					this.Push(a);
					this.Push(c);
					break;
				}

				case 0x8B: // MAX
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(Math.Max(a, b));
					break;
				}

				case 0x8C: // MIN
				{
					int b = this.Pop();
					int a = this.Pop();
					this.Push(Math.Min(a, b));
					break;
				}

				case 0x8E: // INSTCTRL (control value program only)
				{
					int selector = this.Pop();
					int value = this.Pop();
					if (this.kind == ProgramKind.ControlValue && selector >= 1 && selector <= 3)
					{
						int mask = 1 << (selector - 1);
						this.gs.InstructControl = (this.gs.InstructControl & ~mask) | (value & mask);
					}

					break;
				}

				case >= 0xC0 and <= 0xDF:
					this.MoveDirectRelative(op);
					break;
				case >= 0xE0:
					this.MoveIndirectRelative(op);
					break;
				default:
				{
					// Unassigned opcodes may be defined by IDEF.
					FunctionDefinition idef = this.idefs[op];
					if (!idef.IsDefined)
					{
						throw Fail("Invalid instruction.");
					}

					this.EnterCall(idef, 1, next, ref progStart, ref progEnd);
					next = idef.Start;
					break;
				}
			}

			pc = next;
		}
	}

	private static int Saturate(long v) => v > int.MaxValue ? int.MaxValue : v < int.MinValue ? int.MinValue : (int)v;

	private static int Jump(int pc, int offset, int progStart, int progEnd)
	{
		long target = (long)pc + offset;
		if (target < progStart || target > progEnd)
		{
			throw Fail("Jump out of range.");
		}

		return (int)target;
	}

	private void EnterCall(FunctionDefinition fn, int count, int returnPc, ref int progStart, ref int progEnd)
	{
		if (this.callDepth >= HintingLimits.MaxCallDepth)
		{
			throw Fail("Calls nested too deeply.");
		}

		if (this.callDepth == this.calls.Length)
		{
			Array.Resize(ref this.calls, this.calls.Length * 2);
		}

		this.calls[this.callDepth++] = new CallFrame
		{
			ReturnPc = returnPc,
			ReturnStart = progStart,
			ReturnEnd = progEnd,
			BodyStart = fn.Start,
			Count = count,
		};
		progStart = fn.Start;
		progEnd = fn.End;
	}

	private int PushData(int pc, int end)
	{
		int length = this.InstructionLength(pc, end);
		byte op = this.Code[pc];
		int at;
		int count;
		bool words;
		if (op == 0x40 || op == 0x41)
		{
			count = this.Code[pc + 1];
			at = pc + 2;
			words = op == 0x41;
		}
		else
		{
			words = op >= 0xB8;
			count = words ? op - 0xB7 : op - 0xAF;
			at = pc + 1;
		}

		if (this.sp + count > this.stackLimit)
		{
			throw Fail("Stack overflow.");
		}

		for (int i = 0; i < count; i++)
		{
			this.stack[this.sp++] = words ? (short)((this.Code[at] << 8) | this.Code[at + 1]) : this.Code[at];
			at += words ? 2 : 1;
		}

		return pc + length;
	}

	/// <summary>Returns the offset of the <c>ENDF</c> closing the definition whose body starts at <paramref name="pc"/>.</summary>
	private int FindEndf(int pc, int end)
	{
		while (pc < end)
		{
			byte op = this.Code[pc];
			if (op == 0x2D)
			{
				return pc;
			}

			if (op is 0x2C or 0x89)
			{
				throw Fail("Nested definition.");
			}

			pc += this.InstructionLength(pc, end);
		}

		throw Fail("Definition without ENDF.");
	}

	/// <summary>
	/// Skips to just after the matching <c>EIF</c> (or the matching <c>ELSE</c> when <paramref name="stopAtElse"/>).
	/// </summary>
	private int SkipConditional(int pc, int end, bool stopAtElse)
	{
		int depth = 0;
		while (pc < end)
		{
			if (--this.budget < 0)
			{
				throw Fail("Instruction budget exceeded.");
			}

			byte op = this.Code[pc];
			if (op == 0x58)
			{
				depth++;
			}
			else if (op == 0x59)
			{
				if (depth == 0)
				{
					return pc + 1;
				}

				depth--;
			}
			else if (op == 0x1B && depth == 0 && stopAtElse)
			{
				return pc + 1;
			}

			pc += this.InstructionLength(pc, end);
		}

		throw Fail("IF without EIF.");
	}

	private void SetVectors(int axisX, bool both, bool projection)
	{
		int x = axisX != 0 ? 0x4000 : 0;
		int y = axisX != 0 ? 0 : 0x4000;
		if (projection)
		{
			this.gs.ProjX = this.gs.DualX = x;
			this.gs.ProjY = this.gs.DualY = y;
		}

		if (both || !projection)
		{
			this.gs.FreeX = x;
			this.gs.FreeY = y;
		}
	}

	private void SetVectorToLine(byte op)
	{
		HintingZone z2 = this.Zone(this.gs.Zp2);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int p1 = Point(z2, this.Pop());
		int p2 = Point(z1, this.Pop());
		double dx = (double)z1.CurX[p2] - z2.CurX[p1];
		double dy = (double)z1.CurY[p2] - z2.CurY[p1];
		if ((op & 1) != 0)
		{
			(dx, dy) = (-dy, dx);
		}

		Normalize(dx, dy, out int vx, out int vy);
		if (op <= 0x07)
		{
			this.gs.ProjX = this.gs.DualX = vx;
			this.gs.ProjY = this.gs.DualY = vy;
		}
		else
		{
			this.gs.FreeX = vx;
			this.gs.FreeY = vy;
		}
	}

	private void SetDualVectorToLine(bool perpendicular)
	{
		HintingZone z2 = this.Zone(this.gs.Zp2);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int p1 = Point(z2, this.Pop());
		int p2 = Point(z1, this.Pop());
		double ox = (double)z1.OrgX[p2] - z2.OrgX[p1];
		double oy = (double)z1.OrgY[p2] - z2.OrgY[p1];
		double cx = (double)z1.CurX[p2] - z2.CurX[p1];
		double cy = (double)z1.CurY[p2] - z2.CurY[p1];
		if (perpendicular)
		{
			(ox, oy) = (-oy, ox);
			(cx, cy) = (-cy, cx);
		}

		Normalize(ox, oy, out this.gs.DualX, out this.gs.DualY);
		Normalize(cx, cy, out this.gs.ProjX, out this.gs.ProjY);
	}

	/// <summary>
	/// Evaluates a <c>SCANCTRL</c> operand for this size: bits 0-7 the ppem threshold (255: every size), bit 8 on at
	/// or below the threshold, bits 9-10 on when rotated or stretched, bit 11 off above the threshold, bits 12-13 off
	/// unless rotated or stretched. Glyphs here are never rotated or stretched.
	/// </summary>
	private void SetScanControl(int flags)
	{
		int threshold = flags & 0xFF;
		bool small = threshold == 0xFF || this.ppem <= threshold;
		bool on = (flags & 0x100) != 0 && small;
		if (((flags & 0x800) != 0 && !small) || (flags & 0x3000) != 0)
		{
			on = false;
		}

		this.gs.ScanControl = on;
	}

	private int GetInfo(int selector)
	{
		// Font variations (bit 10): the face is a variable font, in every mode (OpenType "GETINFO"; FreeType too).
		int result = (selector & 8) != 0 && this.variable ? 1 << 10 : 0;
		if (this.mode == HintingMode.Subpixel)
		{
			// A ClearType rasterizer (version 40, as Windows and FreeType's v40 interpreter report): ClearType on
			// (bit 13) with compatible widths (bit 14), as GDI's ClearType. Not grayscale.
			if ((selector & 1) != 0)
			{
				result |= SubpixelRasterizerVersion;
			}

			if ((selector & 64) != 0)
			{
				result |= 1 << 13;
			}

			if ((selector & 128) != 0)
			{
				result |= 1 << 14;
			}

			return result;
		}

		if ((selector & 1) != 0)
		{
			result |= RasterizerVersion;
		}

		if ((selector & 32) != 0 && this.mode is HintingMode.Grayscale or HintingMode.ClearType)
		{
			result |= 1 << 12;
		}

		return result;
	}

	private void Intersect()
	{
		HintingZone zb = this.Zone(this.gs.Zp0);
		HintingZone za = this.Zone(this.gs.Zp1);
		HintingZone zp = this.Zone(this.gs.Zp2);
		int b1 = Point(zb, this.Pop());
		int b0 = Point(zb, this.Pop());
		int a1 = Point(za, this.Pop());
		int a0 = Point(za, this.Pop());
		int p = Point(zp, this.Pop());
		double ax = za.CurX[a0], ay = za.CurY[a0];
		double dax = za.CurX[a1] - ax, day = za.CurY[a1] - ay;
		double bx = zb.CurX[b0], by = zb.CurY[b0];
		double dbx = zb.CurX[b1] - bx, dby = zb.CurY[b1] - by;
		double det = (dax * dby) - (day * dbx);
		double x, y;
		if (Math.Abs(det) < 1E-6 * (Math.Abs(dax) + Math.Abs(day) + 1) * (Math.Abs(dbx) + Math.Abs(dby) + 1))
		{
			// Parallel lines: the middle of the four points.
			x = (ax + za.CurX[a1] + bx + zb.CurX[b1]) / 4;
			y = (ay + za.CurY[a1] + by + zb.CurY[b1]) / 4;
		}
		else
		{
			double t = (((bx - ax) * dby) - ((by - ay) * dbx)) / det;
			x = ax + (t * dax);
			y = ay + (t * day);
		}

		zp.CurX[p] = Clamp(Math.Round(x));
		zp.CurY[p] = Clamp(Math.Round(y));
		zp.Touched[p] |= HintingZone.TouchX | HintingZone.TouchY;
	}

	private void AlignPoints()
	{
		HintingZone z1 = this.Zone(this.gs.Zp1);
		HintingZone z0 = this.Zone(this.gs.Zp0);
		int p1 = Point(z1, this.Pop());
		int p2 = Point(z0, this.Pop());
		int d = this.Project(unchecked(z0.CurX[p2] - z1.CurX[p1]), unchecked(z0.CurY[p2] - z1.CurY[p1])) / 2;
		this.Move(z1, p1, d);
		this.Move(z0, p2, -d);
	}

	/// <summary>Takes the loop counter for a looping instruction and resets it to 1.</summary>
	private int TakeLoop()
	{
		int n = this.gs.Loop;
		this.gs.Loop = 1;
		this.budget -= n;
		if (this.budget < 0)
		{
			throw Fail("Instruction budget exceeded.");
		}

		return n;
	}

	/// <summary>Returns the reference point of SHP/SHC/SHZ and the distance it moved along the projection vector.</summary>
	private (HintingZone Zone, int Point, int Distance) ShiftReference(int a)
	{
		HintingZone z = a != 0 ? this.Zone(this.gs.Zp0) : this.Zone(this.gs.Zp1);
		int p = Point(z, a != 0 ? this.gs.Rp1 : this.gs.Rp2);
		int d = this.Project(unchecked(z.CurX[p] - z.OrgX[p]), unchecked(z.CurY[p] - z.OrgY[p]));
		return (z, p, d);
	}

	private void ShiftPoints(int a)
	{
		(_, _, int d) = this.ShiftReference(a);
		HintingZone z = this.Zone(this.gs.Zp2);
		for (int n = this.TakeLoop(); n > 0; n--)
		{
			this.Move(z, Point(z, this.Pop()), d);
		}
	}

	private void ShiftContour(int a)
	{
		(HintingZone rz, int rp, int d) = this.ShiftReference(a);
		HintingZone z = this.Zone(this.gs.Zp2);
		int c = this.Pop();
		if ((uint)c >= (uint)z.ContourCount)
		{
			throw Fail("Contour out of range.");
		}

		int start = c == 0 ? 0 : z.ContourEnds[c - 1] + 1;
		int end = z.ContourEnds[c];
		for (int i = start; i <= end && i < z.Count; i++)
		{
			if (i != rp || !ReferenceEquals(z, rz))
			{
				this.Move(z, i, d);
			}
		}
	}

	private void ShiftZone(int a)
	{
		(HintingZone rz, int rp, int d) = this.ShiftReference(a);
		HintingZone z = this.Zone(ZonePointer(this.Pop()));

		// The glyph zone's phantom points are not shifted.
		int count = ReferenceEquals(z, this.glyph) ? Math.Max(0, z.Count - 4) : z.Count;
		this.budget -= count / 16;
		for (int i = 0; i < count; i++)
		{
			if (i != rp || !ReferenceEquals(z, rz))
			{
				this.Move(z, i, d, touch: false);
			}
		}
	}

	private void ShiftPixels()
	{
		int d = this.Pop();
		HintingZone z = this.Zone(this.gs.Zp2);
		int dx = MulDiv(d, this.gs.FreeX, 0x4000);
		int dy = MulDiv(d, this.gs.FreeY, 0x4000);
		for (int n = this.TakeLoop(); n > 0; n--)
		{
			int p = Point(z, this.Pop());
			z.CurX[p] = unchecked(z.CurX[p] + dx);
			z.CurY[p] = unchecked(z.CurY[p] + dy);
			if (this.gs.FreeX != 0)
			{
				z.Touched[p] |= HintingZone.TouchX;
			}

			if (this.gs.FreeY != 0)
			{
				z.Touched[p] |= HintingZone.TouchY;
			}
		}
	}

	private void InterpolatePoints()
	{
		HintingZone z0 = this.Zone(this.gs.Zp0);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		HintingZone z2 = this.Zone(this.gs.Zp2);
		int rp1 = Point(z0, this.gs.Rp1);
		int rp2 = Point(z1, this.gs.Rp2);
		int orgRange = this.DualProject(unchecked(z1.OrgX[rp2] - z0.OrgX[rp1]), unchecked(z1.OrgY[rp2] - z0.OrgY[rp1]));
		int curRange = this.Project(unchecked(z1.CurX[rp2] - z0.CurX[rp1]), unchecked(z1.CurY[rp2] - z0.CurY[rp1]));
		for (int n = this.TakeLoop(); n > 0; n--)
		{
			int p = Point(z2, this.Pop());
			int orgD = this.DualProject(unchecked(z2.OrgX[p] - z0.OrgX[rp1]), unchecked(z2.OrgY[p] - z0.OrgY[rp1]));
			int newD = orgRange != 0 ? MulDiv(orgD, curRange, orgRange) : orgD;
			int curD = this.Project(unchecked(z2.CurX[p] - z0.CurX[rp1]), unchecked(z2.CurY[p] - z0.CurY[rp1]));
			this.Move(z2, p, unchecked(newD - curD));
		}
	}

	private void AlignToReference()
	{
		HintingZone z0 = this.Zone(this.gs.Zp0);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int rp0 = Point(z0, this.gs.Rp0);
		for (int n = this.TakeLoop(); n > 0; n--)
		{
			int p = Point(z1, this.Pop());
			int d = this.Project(unchecked(z1.CurX[p] - z0.CurX[rp0]), unchecked(z1.CurY[p] - z0.CurY[rp0]));
			this.Move(z1, p, unchecked(-d));
		}
	}

	private void FlipPoints()
	{
		HintingZone z = this.glyph;
		for (int n = this.TakeLoop(); n > 0; n--)
		{
			int p = Point(z, this.Pop());
			z.OnCurve[p] = !z.OnCurve[p];
		}
	}

	private void MoveStackIndirectRelative(bool setRp0)
	{
		int d = this.Pop();
		HintingZone z0 = this.Zone(this.gs.Zp0);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int p = Point(z1, this.Pop());
		int rp0 = Point(z0, this.gs.Rp0);
		if (this.gs.Zp1 == 0)
		{
			z1.OrgX[p] = z0.OrgX[rp0];
			z1.OrgY[p] = z0.OrgY[rp0];
			z1.CurX[p] = z1.OrgX[p];
			z1.CurY[p] = z1.OrgY[p];
		}

		int cur = this.Project(unchecked(z1.CurX[p] - z0.CurX[rp0]), unchecked(z1.CurY[p] - z0.CurY[rp0]));
		this.Move(z1, p, unchecked(d - cur));
		this.gs.Rp1 = this.gs.Rp0;
		this.gs.Rp2 = p;
		if (setRp0)
		{
			this.gs.Rp0 = p;
		}
	}

	private void MoveIndirectAbsolute(bool round)
	{
		int n = this.Pop();
		HintingZone z = this.Zone(this.gs.Zp0);
		int p = Point(z, this.Pop());
		int d = this.ReadCvt(n);
		if (this.gs.Zp0 == 0)
		{
			z.OrgX[p] = MulDiv(d, this.gs.ProjX, 0x4000);
			z.OrgY[p] = MulDiv(d, this.gs.ProjY, 0x4000);
			z.CurX[p] = z.OrgX[p];
			z.CurY[p] = z.OrgY[p];
		}

		int cur = this.ProjectCurrent(z, p);
		if (round)
		{
			if (Math.Abs((long)d - cur) > this.gs.ControlValueCutIn)
			{
				d = cur;
			}

			d = this.Round(d);
		}

		this.Move(z, p, unchecked(d - cur));
		this.gs.Rp0 = this.gs.Rp1 = p;
	}

	/// <summary>Applies the single width test: a distance close to the single width value becomes it.</summary>
	private int SingleWidth(int d)
	{
		int sw = this.gs.SingleWidthValue;
		if (Math.Abs((long)Math.Abs((long)d) - sw) < this.gs.SingleWidthCutIn)
		{
			return d >= 0 ? sw : -sw;
		}

		return d;
	}

	private int MinimumDistance(int d, int original)
	{
		int min = this.gs.MinimumDistance;
		if (original >= 0)
		{
			return d < min ? min : d;
		}

		return d > -min ? -min : d;
	}

	private void MoveDirectRelative(byte op)
	{
		HintingZone z0 = this.Zone(this.gs.Zp0);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int p = Point(z1, this.Pop());
		int rp0 = Point(z0, this.gs.Rp0);
		int org = this.SingleWidth(this.DualProject(unchecked(z1.OrgX[p] - z0.OrgX[rp0]), unchecked(z1.OrgY[p] - z0.OrgY[rp0])));
		int d = (op & 0x04) != 0 ? this.Round(org) : org;
		if ((op & 0x08) != 0)
		{
			d = this.MinimumDistance(d, org);
		}

		int cur = this.Project(unchecked(z1.CurX[p] - z0.CurX[rp0]), unchecked(z1.CurY[p] - z0.CurY[rp0]));
		this.Move(z1, p, unchecked(d - cur));
		this.gs.Rp1 = this.gs.Rp0;
		this.gs.Rp2 = p;
		if ((op & 0x10) != 0)
		{
			this.gs.Rp0 = p;
		}
	}

	private void MoveIndirectRelative(byte op)
	{
		int n = this.Pop();
		HintingZone z0 = this.Zone(this.gs.Zp0);
		HintingZone z1 = this.Zone(this.gs.Zp1);
		int p = Point(z1, this.Pop());
		int rp0 = Point(z0, this.gs.Rp0);
		int cvtDistance = this.SingleWidth(this.ReadCvt(n));
		if (this.gs.Zp1 == 0)
		{
			z1.OrgX[p] = unchecked(z0.OrgX[rp0] + MulDiv(cvtDistance, this.gs.FreeX, 0x4000));
			z1.OrgY[p] = unchecked(z0.OrgY[rp0] + MulDiv(cvtDistance, this.gs.FreeY, 0x4000));
			z1.CurX[p] = z1.OrgX[p];
			z1.CurY[p] = z1.OrgY[p];
		}

		int org = this.DualProject(unchecked(z1.OrgX[p] - z0.OrgX[rp0]), unchecked(z1.OrgY[p] - z0.OrgY[rp0]));
		int cur = this.Project(unchecked(z1.CurX[p] - z0.CurX[rp0]), unchecked(z1.CurY[p] - z0.CurY[rp0]));
		if (this.gs.AutoFlip && ((org ^ cvtDistance) < 0))
		{
			cvtDistance = unchecked(-cvtDistance);
		}

		int d;
		if ((op & 0x04) != 0)
		{
			d = Math.Abs((long)cvtDistance - org) > this.gs.ControlValueCutIn ? org : cvtDistance;
			d = this.Round(d);
		}
		else
		{
			d = cvtDistance;
		}

		if ((op & 0x08) != 0)
		{
			d = this.MinimumDistance(d, org);
		}

		this.Move(z1, p, unchecked(d - cur));
		this.gs.Rp1 = this.gs.Rp0;
		this.gs.Rp2 = p;
		if ((op & 0x10) != 0)
		{
			this.gs.Rp0 = p;
		}
	}

	/// <summary>Returns the delta magnitude of a <c>DELTA*</c> argument at this size, or 0 when it does not apply.</summary>
	private int DeltaAmount(int arg, int rangeBase)
	{
		int target = ((arg >> 4) & 15) + this.gs.DeltaBase + rangeBase;
		if (target != this.ppem)
		{
			return 0;
		}

		int step = arg & 15;
		step = step >= 8 ? step - 7 : step - 8;
		return step * 64 / (1 << this.gs.DeltaShift);
	}

	private void DeltaPoints(int rangeBase)
	{
		int n = this.Pop();
		HintingZone z = this.Zone(this.gs.Zp0);
		if (n < 0 || n > this.sp)
		{
			throw Fail("Delta count out of range.");
		}

		this.budget -= n;
		for (int i = 0; i < n; i++)
		{
			int p = this.Pop();
			int arg = this.Pop();
			int amount = this.DeltaAmount(arg, rangeBase);
			if (amount != 0)
			{
				this.Move(z, Point(z, p), amount);
			}
		}
	}

	private void DeltaCvt(int rangeBase)
	{
		int n = this.Pop();
		if (n < 0 || n > this.sp)
		{
			throw Fail("Delta count out of range.");
		}

		this.budget -= n;
		for (int i = 0; i < n; i++)
		{
			int c = this.Pop();
			int arg = this.Pop();
			int amount = this.DeltaAmount(arg, rangeBase);
			if (amount != 0)
			{
				this.WriteCvt(c, unchecked(this.ReadCvt(c) + amount));
			}
		}
	}

	/// <summary>Interpolates the untouched points of every contour of the glyph zone (IUP).</summary>
	private void InterpolateUntouched(bool xAxis)
	{
		HintingZone z = this.glyph;
		if (this.gs.Zp2 != 1)
		{
			return;
		}

		byte flag = xAxis ? HintingZone.TouchX : HintingZone.TouchY;
		int[] org = xAxis ? z.OrgX : z.OrgY;
		int[] cur = xAxis ? z.CurX : z.CurY;
		byte[] touched = z.Touched;
		this.budget -= z.Count / 8;
		int start = 0;
		for (int c = 0; c < z.ContourCount; c++)
		{
			int end = Math.Min(z.ContourEnds[c], z.Count - 1);
			if (end < start)
			{
				continue;
			}

			int first = -1;
			for (int i = start; i <= end; i++)
			{
				if ((touched[i] & flag) != 0)
				{
					first = i;
					break;
				}
			}

			if (first >= 0)
			{
				int a = first;
				do
				{
					// The next touched point after a (cyclic in the contour).
					int b = a;
					do
					{
						b = b == end ? start : b + 1;
					}
					while ((touched[b] & flag) == 0);

					// Points strictly between a and b.
					for (int i = a == end ? start : a + 1; i != b; i = i == end ? start : i + 1)
					{
						cur[i] = Interpolate(org[i], org[a], org[b], cur[a], cur[b]);
					}

					a = b;
				}
				while (a != first);
			}

			start = end + 1;
		}
	}

	private static int Interpolate(int o, int o1, int o2, int c1, int c2)
	{
		if (o1 > o2)
		{
			(o1, o2) = (o2, o1);
			(c1, c2) = (c2, c1);
		}

		if (o <= o1)
		{
			return unchecked(o + (c1 - o1));
		}

		if (o >= o2)
		{
			return unchecked(o + (c2 - o2));
		}

		return unchecked(c1 + MulDiv((long)o - o1, (long)c2 - c1, (long)o2 - o1));
	}
}
