// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>A CICP color description (ISO/IEC 23091-2): color primaries, transfer characteristics, matrix coefficients and range.</summary>
/// <param name="Primaries">The color primaries (1: BT.709/sRGB, 9: BT.2020, 12: Display P3).</param>
/// <param name="Transfer">The transfer characteristics (13: sRGB, 16: PQ, 18: HLG).</param>
/// <param name="Matrix">The matrix coefficients (0: identity/GBR, 1: BT.709, 5/6: BT.601, 9: BT.2020).</param>
/// <param name="FullRange">Whether the samples use the full range.</param>
internal readonly record struct HeifColor(int Primaries, int Transfer, int Matrix, bool FullRange);
