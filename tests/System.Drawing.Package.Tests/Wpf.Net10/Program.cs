// Copyright (c) Ice Tea Group LLC.

extern alias sdm;

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace PackageScenarios;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		using Bitmap bitmap = new(64, 64);
		using (Graphics g = Graphics.FromImage(bitmap))
		using (Font font = new("Arial", 20, System.Drawing.FontStyle.Bold))
		{
			g.Clear(System.Drawing.Color.White);
			g.FillEllipse(System.Drawing.Brushes.Orange, 4, 4, 56, 56);
			g.DrawString("W", font, System.Drawing.Brushes.Black, 14, 16);

			Graphics graphics = g;
			Exactly.Is<sdm::System.Drawing.Graphics>(ref graphics);
		}

		Bitmap sdmBitmap = bitmap;
		Exactly.Is<sdm::System.Drawing.Bitmap>(ref sdmBitmap);

		// WPF interop: through an encoded stream (WPF does not use System.Drawing types).
		using MemoryStream png = new();
		bitmap.Save(png, ImageFormat.Png);
		png.Position = 0;
		BitmapImage source = new();
		source.BeginInit();
		source.CacheOption = BitmapCacheOption.OnLoad;
		source.StreamSource = png;
		source.EndInit();

		Window window = new() { Title = "SDM", Content = new System.Windows.Controls.Image { Source = source } };
		new Application().Run(window);
	}
}
