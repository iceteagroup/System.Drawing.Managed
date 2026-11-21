// Copyright (c) Ice Tea Group LLC.

extern alias sdm;

using System;
using System.Drawing;
using System.Windows.Forms;
using Managed = sdm::System.Drawing;

namespace PackageScenarios;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		// Plain names are System.Drawing.Common's, as Windows Forms uses them.
		using Bitmap gdi = new(16, 16);
		using Graphics g = Graphics.FromImage(gdi);
		g.FillRectangle(Brushes.Red, 0, 0, 8, 8);

		using PictureBox box = new();
		box.Image = gdi;
		var fromWinForms = box.Image;
		Exactly.Is<Image>(ref fromWinForms);

		// SDM through its alias, converted where Windows Forms wants System.Drawing.Common.
		using Managed.Bitmap managed = new(16, 16);
		using (Managed.Graphics mg = Managed.Graphics.FromImage(managed))
		{
			mg.Clear(Color.Blue);
		}

		box.Image = managed;
		using Managed.Font font = new("Arial", 9);
		box.Font = font;

		if (typeof(Bitmap).Assembly.GetName().Name != "System.Drawing.Common" || typeof(Managed.Bitmap).Assembly.GetName().Name != "System.Drawing.Managed")
		{
			throw new InvalidOperationException("unexpected binding");
		}
	}
}
