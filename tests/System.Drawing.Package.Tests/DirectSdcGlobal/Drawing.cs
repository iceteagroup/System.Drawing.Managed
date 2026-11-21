// Copyright (c) Ice Tea Group LLC.

extern alias sdm;

using System.Drawing;

namespace PackageScenarios;

/// <summary>Plain names bind to System.Drawing.Common; SDM through extern alias sdm.</summary>
public static class Drawing
{
	/// <summary>Creates an SDM bitmap and converts it.</summary>
	/// <returns>The System.Drawing.Common image.</returns>
	public static Image Create()
	{
		sdm::System.Drawing.Bitmap bitmap = new(8, 8);
		var converted = (Image)bitmap;
		Exactly.Is<Image>(ref converted);
		return converted;
	}
}
