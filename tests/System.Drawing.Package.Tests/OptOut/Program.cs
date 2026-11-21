// Copyright (c) Ice Tea Group LLC.

using System.Drawing;

internal static class Program
{
	private static void Main()
	{
		// CS0433: Bitmap and Graphics exist in System.Drawing.Common and in System.Drawing.Managed.
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
	}
}
