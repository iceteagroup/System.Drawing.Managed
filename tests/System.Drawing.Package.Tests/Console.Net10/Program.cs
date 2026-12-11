// Copyright (c) Ice Tea Group LLC.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

using Bitmap bitmap = new(40, 20);
using (Graphics g = Graphics.FromImage(bitmap))
using (Font font = new("Arial", 10))
{
	g.Clear(Color.White);
	g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
	g.DrawString("ok", font, Brushes.Black, 12, 2);
}

using MemoryStream png = new();
bitmap.Save(png, ImageFormat.Png);

// The runtime binder lists the user-defined conversions of Bitmap and Image: in SDM's netX.0 build none of them names a
// System.Drawing.Common type, so this does not try to load System.Drawing.Common (Wisej-QA #3132, Android).
dynamic dynamicBitmap = bitmap;
try
{
	string notAString = dynamicBitmap;
	Console.WriteLine(notAString);
}
catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
{
}

string assembly = typeof(Bitmap).Assembly.GetName().Name!;
bool sdcLoaded = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "System.Drawing.Common");
Console.WriteLine($"Bitmap from {assembly}, {png.Length} bytes of PNG, red pixel {bitmap.GetPixel(5, 5).R}, System.Drawing.Common loaded: {sdcLoaded}");
return assembly == "System.Drawing.Managed" && !sdcLoaded && bitmap.GetPixel(5, 5).R == 255 ? 0 : 1;
