// Copyright (c) Ice Tea Group LLC.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using SystemDrawing.Mcp;
using SystemDrawing.Mcp.Tools;

// In the SystemDrawing-NT package the server lives in tools/mcp and uses the package's own library, lib/netX.0
// (published with -p:SdmPackageLayout=true, without a copy of it).
PackageLibrary.Register();

// SDM extension: Image.SaveAdd writes animated GIFs (GDI+ writes a single frame).
AppContext.SetSwitch("System.Drawing.Managed.GifSaveAddFrames", true);

ServerOptions? options;
try
{
	options = ServerOptions.Parse(args);
}
catch (ArgumentException e)
{
	Console.Error.WriteLine(e.Message);
	Console.Error.WriteLine(ServerOptions.Usage);
	return 2;
}

if (options is null)
{
	Console.Error.WriteLine(ServerOptions.Usage);
	return 0;
}

HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

// stdout carries the protocol: logs go to stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<DocumentStoreHandle>();
builder.Services
	.AddMcpServer(o =>
	{
		o.ServerInfo = new Implementation
		{
			Name = "systemdrawing-nt",
			Title = "SystemDrawing-NT",
			Version = typeof(ServerOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0",
			Description = "Load, create, draw, edit and save images (BMP, GIF, JPEG, PNG, TIFF, WebP, ICO, EMF, WMF, SVG) with the fully managed System.Drawing engine.",
		};
		o.ServerInstructions = Instructions.Text;
	})
	.WithStdioServerTransport()
	.WithToolsFromAssembly()
	.WithResourcesFromAssembly()
	.WithPromptsFromAssembly();

await builder.Build().RunAsync();
return 0;
