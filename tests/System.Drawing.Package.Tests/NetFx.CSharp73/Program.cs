// Copyright (c) Ice Tea Group LLC.

using System.Drawing;

internal static class Program
{
	private static void Main()
	{
		// CS0433: Bitmap exists in System.Drawing.dll and in System.Drawing.Managed.
		using (Bitmap bitmap = new Bitmap(10, 10))
		{
		}
	}
}
