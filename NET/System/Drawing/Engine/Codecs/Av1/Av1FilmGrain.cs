// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>The film grain parameters of a frame (AV1 specification, 5.9.30).</summary>
internal sealed class Av1FilmGrain
{
	public bool ApplyGrain { get; set; }

	public int GrainSeed { get; set; }

	public int NumYPoints { get; set; }

	public byte[] PointYValue { get; } = new byte[16];

	public byte[] PointYScaling { get; } = new byte[16];

	public bool ChromaScalingFromLuma { get; set; }

	public int NumCbPoints { get; set; }

	public byte[] PointCbValue { get; } = new byte[16];

	public byte[] PointCbScaling { get; } = new byte[16];

	public int NumCrPoints { get; set; }

	public byte[] PointCrValue { get; } = new byte[16];

	public byte[] PointCrScaling { get; } = new byte[16];

	public int GrainScalingMinus8 { get; set; }

	public int ArCoeffLag { get; set; }

	public int[] ArCoeffsYPlus128 { get; } = new int[24];

	public int[] ArCoeffsCbPlus128 { get; } = new int[25];

	public int[] ArCoeffsCrPlus128 { get; } = new int[25];

	public int ArCoeffShiftMinus6 { get; set; }

	public int GrainScaleShift { get; set; }

	public int CbMult { get; set; }

	public int CbLumaMult { get; set; }

	public int CbOffset { get; set; }

	public int CrMult { get; set; }

	public int CrLumaMult { get; set; }

	public int CrOffset { get; set; }

	public bool OverlapFlag { get; set; }

	public bool ClipToRestrictedRange { get; set; }
}
