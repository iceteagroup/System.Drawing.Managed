// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
Console.WriteLine($"SDM-WASM start: ProcessorCount={Environment.ProcessorCount}, OS={System.Runtime.InteropServices.RuntimeInformation.OSDescription}, Vector128={System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated}");
Scenarios.RegisterFonts();
Scenarios.CaptureThumbnails = true;
var sw = Stopwatch.StartNew();
string result = Scenarios.Run(() => sw.Elapsed.TotalMilliseconds);
Console.WriteLine("SDM-WASM-RESULT\n" + result + "SDM-WASM-END");
var json = new StringBuilder("[");
foreach (var (name, png) in Scenarios.Thumbnails)
{
	json.Append(json.Length > 1 ? "," : "").Append("{\"name\":\"").Append(name.Replace("\"", "\\\"")).Append("\",\"png\":\"").Append(png).Append("\"}");
}

json.Append(']');
Done.Show(result, json.ToString());
Done.SetTitle("DONE");
partial class Done
{
	[JSImport("setTitle", "main.js")] internal static partial void SetTitle(string t);
	[JSImport("show", "main.js")] internal static partial void Show(string result, string thumbs);
}
