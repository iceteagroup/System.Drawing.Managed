// Copyright (c) Ice Tea Group LLC.

extern alias sdc;
extern alias sdm;

using System.Drawing;

namespace PackageScenarios;

/// <summary>Plain names bind to SDM; System.Drawing.Common through extern alias sdc.</summary>
public static class Drawing
{
	/// <summary>Creates an SDM bitmap and converts it.</summary>
	/// <returns>The System.Drawing.Common image.</returns>
	public static sdc::System.Drawing.Image Create()
	{
		Bitmap bitmap = new(8, 8);
		Exactly.Is<sdm::System.Drawing.Bitmap>(ref bitmap);
		return bitmap;
	}
}
