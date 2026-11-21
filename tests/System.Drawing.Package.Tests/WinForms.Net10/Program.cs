// Copyright (c) Ice Tea Group LLC.

using System;
using System.Windows.Forms;

namespace PackageScenarios;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		ApplicationConfiguration.Initialize();
		Application.Run(new MainForm());
	}
}
