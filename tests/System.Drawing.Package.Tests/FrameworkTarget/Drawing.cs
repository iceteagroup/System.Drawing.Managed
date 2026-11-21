// Copyright (c) Ice Tea Group LLC.

#if WINDOWS
extern alias sdc;
#endif
extern alias sdm;

using System.Drawing;

namespace PackageScenarios;

/// <summary>Plain names bind to SDM on both targets.</summary>
public static class Drawing
{
	/// <summary>Creates an SDM bitmap.</summary>
	/// <returns>The bitmap.</returns>
	public static Bitmap Create()
	{
		Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.Red);
		Graphics graphics = g;
		Exactly.Is<sdm::System.Drawing.Graphics>(ref graphics);
		Exactly.Is<sdm::System.Drawing.Bitmap>(ref bitmap);
		return bitmap;
	}

#if WINDOWS
	/// <summary>System.Drawing.Common through the alias the package target gave it.</summary>
	/// <returns>The System.Drawing.Common image.</returns>
	public static sdc::System.Drawing.Image ToGdi() => Create();
#endif
}
