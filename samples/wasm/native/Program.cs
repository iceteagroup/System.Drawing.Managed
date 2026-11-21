// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;

Scenarios.RegisterFonts();
var sw = Stopwatch.StartNew();
Console.Write(Scenarios.Run(() => sw.Elapsed.TotalMilliseconds));
