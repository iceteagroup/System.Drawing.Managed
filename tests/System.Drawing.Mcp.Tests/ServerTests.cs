// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace System.Drawing.Mcp.Tests;

/// <summary>
/// End-to-end tests of the systemdrawing-nt MCP server: every call goes through the protocol to a child process.
/// </summary>
[Collection("server")]
public sealed class ServerTests
{
	private const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 64 64"><rect width="64" height="64" fill="#ff0000"/><circle cx="32" cy="32" r="16" fill="#0000ff"/></svg>""";

	private readonly ServerFixture server;

	public ServerTests(ServerFixture server) => this.server = server;

	private async Task<string> NewBitmap(int w = 100, int h = 80, string? background = "white")
		=> (await this.server.OkAsync("create_bitmap", new { width = w, height = h, background })).Str("id");

	private async Task<string> Pixel(string doc, int x, int y)
		=> (await this.server.OkAsync("get_pixels", new { doc, rect = new[] { x, y, 1, 1 } })).Json.GetProperty("rows")[0].GetString()!;

	[Fact]
	public async Task ListsTheTools()
	{
		var tools = await this.server.Client.ListToolsAsync();
		string[] names = tools.Select(t => t.Name).ToArray();
		foreach (string expected in new[]
		{
			"formats", "create_bitmap", "create_metafile", "create_svg", "load", "save", "info", "list_documents", "close", "duplicate", "rasterize", "preview",
			"draw", "resize", "crop", "rotate_flip", "resize_canvas", "convert_pixel_format", "apply_effect", "make_transparent", "set_resolution", "get_pixels", "set_pixels",
			"list_frames", "select_frame", "add_frame", "remove_frame", "set_animation", "get_metadata", "set_metadata", "remove_metadata",
			"get_svg_source", "set_svg_source", "set_svg_options", "list_fonts", "add_font", "measure_text", "metafile_records", "compare",
			"generate", "generate_svg_frames", "contact_sheet",
		})
		{
			Assert.Contains(expected, names);
		}

		// the draw schema describes the operations with camelCase fields.
		JsonElement schema = tools.Single(t => t.Name == "draw").JsonSchema;
		string text = schema.GetRawText();
		Assert.Contains("\"ops\"", text);
		Assert.Contains("\"strokeWidth\"", text);
		Assert.Contains("\"startCap\"", text);
	}

	[Fact]
	public async Task DrawsShapesAndReturnsAPreview()
	{
		string doc = await this.NewBitmap();
		ToolResult r = await this.server.OkAsync("draw", new
		{
			doc,
			ops = new object[]
			{
				new { op = "rectangle", rect = new[] { 10, 10, 30, 30 }, fill = "#00ff00" },
				new { op = "ellipse", rect = new[] { 50, 10, 40, 40 }, fill = "blue", stroke = "black", strokeWidth = 2 },
				new { op = "path", d = "M10 60 L40 60 L25 75 Z", fill = "red" },
				new { op = "line", points = new[] { 0, 79, 99, 79 }, pen = new { color = "black", width = 1, dash = "dash" } },
				new { op = "text", text = "Hi", rect = new[] { 50, 55, 50, 25 }, fontSize = 16, fill = "black" },
			},
		});
		Assert.Single(r.Images);
		Assert.Equal("#00ff00ff", await this.Pixel(doc, 25, 25));
		Assert.Equal("#0000ffff", await this.Pixel(doc, 70, 30));
		Assert.Equal("#ff0000ff", await this.Pixel(doc, 25, 63));
		Assert.Equal("#ffffffff", await this.Pixel(doc, 5, 5));
	}

	[Fact]
	public async Task DrawIsAtomic()
	{
		string doc = await this.NewBitmap();
		ToolResult r = await this.server.CallAsync("draw", new
		{
			doc,
			ops = new object[]
			{
				new { op = "rectangle", rect = new[] { 0, 0, 100, 80 }, fill = "black" },
				new { op = "rectangle", rect = new[] { 0, 0, 10 }, fill = "red" },
			},
		});
		Assert.True(r.IsError);
		Assert.Contains("ops[1]", r.Text);
		Assert.Equal("#ffffffff", await this.Pixel(doc, 50, 40));
	}

	[Fact]
	public async Task DrawsBarcodes()
	{
		string logo = await this.NewBitmap(8, 8, "red");
		string doc = await this.NewBitmap(300, 400);
		await this.server.OkAsync("draw", new
		{
			doc,
			ops = new object[]
			{
				new { op = "barcode", text = "https://systemdrawing-nt.org", rect = new[] { 0, 0, 300, 300 }, source = logo, fill = "navy", background = "ivory" },
				new { op = "barcode", format = "ean13", text = "950110153000", rect = new[] { 0, 300, 300, 100 } },
			},
		});
		Assert.Equal("#ff0000ff", await this.Pixel(doc, 150, 150));
		Assert.Equal("#fffff0ff", await this.Pixel(doc, 14, 14));

		// Two pixels for each of the 113 modules, in the middle: the first guard bar is 11 modules from the left.
		Assert.Equal("#000000ff", await this.Pixel(doc, 37 + 22, 310));

		ToolResult wrong = await this.server.CallAsync("draw", new { doc, ops = new object[] { new { op = "barcode", format = "Ean13", text = "9501101530004", rect = new[] { 0, 0, 300, 100 } } } });
		Assert.True(wrong.IsError);
		Assert.Contains("must be 3", wrong.Text);
		await this.server.OkAsync("close", new { doc });
		await this.server.OkAsync("close", new { doc = logo });
	}

	[Fact]
	public async Task KeepsTheDrawStateBetweenCalls()
	{
		string doc = await this.NewBitmap();
		await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "transform", translate = new[] { 50, 0 } } } });
		await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 10, 10 }, fill = "red" } } });
		Assert.Equal("#ff0000ff", await this.Pixel(doc, 55, 5));
		Assert.Equal("#ffffffff", await this.Pixel(doc, 5, 5));
	}

	[Fact]
	public async Task GradientsHatchesAndTextures()
	{
		string tex = await this.NewBitmap(4, 4, "orange");
		string doc = await this.NewBitmap(120, 40);
		await this.server.OkAsync("draw", new
		{
			doc,
			ops = new object[]
			{
				new { op = "rectangle", rect = new[] { 0, 0, 40, 40 }, brush = new { type = "linear", start = new[] { 0, 0 }, end = new[] { 40, 0 }, colors = new[] { "black", "white" } } },
				new { op = "rectangle", rect = new[] { 40, 0, 40, 40 }, brush = new { type = "hatch", hatch = "Cross", color = "black", background = "yellow" } },
				new { op = "rectangle", rect = new[] { 80, 0, 40, 40 }, brush = new { type = "texture", source = tex } },
			},
		});
		Assert.Equal("#ffa500ff", await this.Pixel(doc, 100, 20));
		string left = await this.Pixel(doc, 2, 20);
		string right = await this.Pixel(doc, 37, 20);
		Assert.True(string.CompareOrdinal(left, right) < 0, $"{left} should be darker than {right}");
	}

	[Theory]
	[InlineData("png")]
	[InlineData("jpeg")]
	[InlineData("gif")]
	[InlineData("bmp")]
	[InlineData("tiff")]
	[InlineData("webp")]
	[InlineData("emf")]
	[InlineData("svg")]
	[InlineData("svgz")]
	public async Task SavesAndLoadsEveryFormat(string format)
	{
		string doc = await this.NewBitmap(40, 30);
		await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 20, 30 }, fill = "#0000ff" } } });
		string path = $"out-{format}.{format}";
		ToolResult saved = await this.server.OkAsync("save", new { doc, path });
		Assert.Equal(format, saved.Str("format"));
		Assert.True(File.Exists(Path.Combine(this.server.Root, path)));

		ToolResult loaded = await this.server.OkAsync("load", new { path });
		Assert.Equal(40, loaded.Int("width"));
		Assert.Equal(30, loaded.Int("height"));
		string id = loaded.Str("id");
		string blue = await this.Pixel(id, 5, 15);
		string white = await this.Pixel(id, 35, 15);
		Assert.StartsWith("#0", blue);
		Assert.EndsWith("ff", blue);
		Assert.StartsWith("#f", white);
	}

	[Fact]
	public async Task SavesBase64WithoutAPath()
	{
		string doc = await this.NewBitmap(8, 8, "red");
		ToolResult saved = await this.server.OkAsync("save", new { doc, format = "png" });
		byte[] png = Convert.FromBase64String(saved.Str("base64"));
		using Bitmap b = new(new MemoryStream(png));
		Assert.Equal(8, b.Width);
		ToolResult loaded = await this.server.OkAsync("load", new { base64 = saved.Str("base64") });
		Assert.Equal("raster", loaded.Str("kind"));
	}

	[Fact]
	public async Task AnimatedGifRoundTrip()
	{
		string doc = await this.NewBitmap(20, 20, "red");
		await this.server.OkAsync("add_frame", new { doc, background = "lime", delayMs = 200 });
		await this.server.OkAsync("add_frame", new { doc, background = "blue", delayMs = 300 });
		await this.server.OkAsync("set_animation", new { doc, loopCount = 0 });
		await this.server.OkAsync("save", new { doc, path = "anim.gif" });

		string id = (await this.server.OkAsync("load", new { path = "anim.gif" })).Str("id");
		JsonElement frames = (await this.server.OkAsync("list_frames", new { doc = id })).Json.GetProperty("frames");
		Assert.Equal(3, frames.GetArrayLength());
		Assert.Equal(200, frames[1].GetProperty("delayMs").GetInt32());
		await this.server.OkAsync("select_frame", new { doc = id, index = 2 });
		Assert.Equal("#0000ffff", await this.Pixel(id, 10, 10));
	}

	[Theory]
	[InlineData("Jxl/animation.jxl", new[] { 50, 100, 150, 200 })]
	[InlineData("WebP/animation.webp", new[] { 200, 30, 10 })]
	[InlineData("Apng/rgba.png", new[] { 70, 200, 30, 10, 20, 600, 50, 10, 20, 100, 60, 10 })]
	public async Task AnimationsLoadWithTheirDelays(string name, int[] delays)
	{
		string file = Path.Combine(Path.GetDirectoryName(SourceFile())!, "..", "System.Drawing.Engine.Tests", "Codecs", name);
		string copy = Path.GetFileName(name);
		File.Copy(file, Path.Combine(this.server.Root, copy), overwrite: true);
		string id = (await this.server.OkAsync("load", new { path = copy })).Str("id");
		JsonElement frames = (await this.server.OkAsync("list_frames", new { doc = id })).Json.GetProperty("frames");
		Assert.Equal(delays, frames.EnumerateArray().Select(f => f.GetProperty("delayMs").GetInt32()));
	}

	[Fact]
	public async Task MultiPageTiff()
	{
		string doc = await this.NewBitmap(20, 20, "red");
		await this.server.OkAsync("add_frame", new { doc, background = "blue" });
		await this.server.OkAsync("save", new { doc, path = "pages.tif" });
		string id = (await this.server.OkAsync("load", new { path = "pages.tif" })).Str("id");
		Assert.Equal(2, (await this.server.OkAsync("info", new { doc = id })).Int("frames"));
	}

	[Fact]
	public async Task IconFromSvg()
	{
		string svg = (await this.server.OkAsync("create_svg", new { source = Svg })).Str("id");
		await this.server.OkAsync("save", new { doc = svg, path = "app.ico", sizes = new[] { 16, 32, 48, 256 } });
		ToolResult loaded = await this.server.OkAsync("load", new { path = "app.ico" });
		Assert.Equal("ico", loaded.Str("format"));
		Assert.Equal(4, loaded.Int("frames"));
		Assert.Equal(256, loaded.Int("width"));
		string id = loaded.Str("id");
		Assert.Equal("#0000ffff", await this.Pixel(id, 128, 128));
		Assert.Equal("#ff0000ff", await this.Pixel(id, 4, 4));

		using Icon icon = new(Path.Combine(this.server.Root, "app.ico"), 32, 32);
		Assert.Equal(32, icon.Width);
	}

	[Fact]
	public async Task SvgSourceOptionsAndDrawingIntoABitmap()
	{
		ToolResult created = await this.server.OkAsync("create_svg", new { source = Svg });
		string svg = created.Str("id");
		Assert.Single(created.Images);
		Assert.Equal(Svg, (await this.server.OkAsync("get_svg_source", new { doc = svg })).Text);

		await this.server.OkAsync("set_svg_source", new { doc = svg, source = Svg.Replace("#0000ff", "#00ff00") });
		Assert.Equal("#00ff00ff", await this.Pixel(svg, 32, 32));

		await this.server.OkAsync("set_svg_options", new { doc = svg, tint = "black", width = 128 });
		ToolResult info = await this.server.OkAsync("info", new { doc = svg });
		Assert.Equal(128, info.Int("width"));
		Assert.Equal("#000000ff", await this.Pixel(svg, 64, 64));
		await this.server.OkAsync("set_svg_options", new { doc = svg, tint = "none" });

		ToolResult bad = await this.server.CallAsync("set_svg_source", new { doc = svg, source = "<svg" });
		Assert.True(bad.IsError);
		Assert.Equal("#00ff00ff", await this.Pixel(svg, 64, 64));

		ToolResult drawOnSvg = await this.server.CallAsync("draw", new { doc = svg, ops = new object[] { new { op = "clear" } } });
		Assert.True(drawOnSvg.IsError);
		Assert.Contains("set_svg_source", drawOnSvg.Text);

		string bmp = await this.NewBitmap(100, 100);
		await this.server.OkAsync("draw", new { doc = bmp, ops = new object[] { new { op = "image", source = svg, rect = new[] { 0, 0, 50, 50 } } } });
		Assert.Equal("#00ff00ff", await this.Pixel(bmp, 25, 25));
		Assert.Equal("#ffffffff", await this.Pixel(bmp, 75, 75));
	}

	[Fact]
	public async Task MetafileRecordsVectors()
	{
		string mf = (await this.server.OkAsync("create_metafile", new { width = 100, height = 80, background = "white" })).Str("id");
		object[] ops =
		{
			new { op = "rectangle", rect = new[] { 10, 10, 50, 40 }, fill = "#ff0000" },
			new { op = "ellipse", rect = new[] { 40, 30, 50, 40 }, stroke = "#0000ff", strokeWidth = 4 },
			new { op = "text", text = "EMF", points = new[] { 5, 55 }, fontSize = 14, fill = "black" },
		};
		await this.server.OkAsync("draw", new { doc = mf, ops });
		Assert.Equal("#ff0000ff", await this.Pixel(mf, 20, 20));

		ToolResult records = await this.server.OkAsync("metafile_records", new { doc = mf });
		Assert.Contains("EmfPlus", records.Text);
		Assert.True(records.Int("total") > 5);

		await this.server.OkAsync("save", new { doc = mf, path = "drawing.emf" });
		ToolResult loaded = await this.server.OkAsync("load", new { path = "drawing.emf" });
		Assert.Equal("metafile", loaded.Str("kind"));
		string id = loaded.Str("id");
		Assert.Equal("#ff0000ff", await this.Pixel(id, 20, 20));

		// the same ops on a bitmap give (nearly) the same pixels.
		string bmp = await this.NewBitmap(100, 80);
		await this.server.OkAsync("draw", new { doc = bmp, ops });
		ToolResult cmp = await this.server.OkAsync("compare", new { a = bmp, b = id, threshold = 64 });
		Assert.True(cmp.Json.GetProperty("differingPercent").GetDouble() < 2, cmp.Text);

		// a loaded metafile takes more drawing and stays a metafile.
		await this.server.OkAsync("draw", new { doc = id, ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 5, 5 }, fill = "lime" } } });
		Assert.Equal("#00ff00ff", await this.Pixel(id, 2, 2));
		Assert.Equal("#ff0000ff", await this.Pixel(id, 20, 20));

		ToolResult failing = await this.server.CallAsync("draw", new { doc = id, ops = new object[] { new { op = "restore" } } });
		Assert.True(failing.IsError);
		Assert.Contains("ops[0]", failing.Text);
		Assert.Equal(1, (await this.server.OkAsync("info", new { doc = id })).Int("operations"));
	}

	[Fact]
	public async Task SvgToEmfStaysVectors()
	{
		string svg = (await this.server.OkAsync("create_svg", new { source = Svg })).Str("id");
		await this.server.OkAsync("save", new { doc = svg, path = "svg.emf" });
		string id = (await this.server.OkAsync("load", new { path = "svg.emf" })).Str("id");
		ToolResult records = await this.server.OkAsync("metafile_records", new { doc = id });
		Assert.DoesNotContain("DrawImage", records.Json.GetProperty("counts").GetRawText());
		Assert.Equal("#0000ffff", await this.Pixel(id, 32, 32));
	}

	[Fact]
	public async Task Edits()
	{
		string doc = await this.NewBitmap(100, 50, "white");
		await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 50, 50 }, fill = "red" } } });

		await this.server.OkAsync("rotate_flip", new { doc, flipX = true });
		Assert.Equal("#ff0000ff", await this.Pixel(doc, 75, 25));

		ToolResult resized = await this.server.OkAsync("resize", new { doc, width = 50 });
		Assert.Equal(25, resized.Int("height"));

		await this.server.OkAsync("resize_canvas", new { doc, width = 60, height = 35, background = "black" });
		Assert.Equal("#000000ff", await this.Pixel(doc, 1, 1));
		await this.server.OkAsync("crop", new { doc, rect = new[] { 5, 5, 50, 25 } });
		Assert.Equal(50, (await this.server.OkAsync("info", new { doc })).Int("width"));

		await this.server.OkAsync("apply_effect", new { doc, effect = "grayscale" });
		string p = await this.Pixel(doc, 40, 10);
		Assert.Equal(p.Substring(1, 2), p.Substring(3, 2));
		Assert.Equal(p.Substring(3, 2), p.Substring(5, 2));

		await this.server.OkAsync("apply_effect", new { doc, effect = "blur", values = new[] { 3f } });
		await this.server.OkAsync("convert_pixel_format", new { doc, pixelFormat = "Format8bppIndexed" });
		Assert.Equal("Format8bppIndexed", (await this.server.OkAsync("info", new { doc })).Str("pixelFormat"));

		// drawing converts indexed images back to 32bpp.
		ToolResult drawn = await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "clear", color = "white" } } });
		Assert.Equal("Format8bppIndexed", drawn.Str("convertedFrom"));

		await this.server.OkAsync("make_transparent", new { doc, color = "white" });
		Assert.EndsWith("00", await this.Pixel(doc, 10, 10));

		await this.server.OkAsync("set_pixels", new { doc, pixels = new[] { new { x = 1, y = 1, color = "#123456" } } });
		Assert.Equal("#123456ff", await this.Pixel(doc, 1, 1));
	}

	[Fact]
	public async Task Metadata()
	{
		string doc = await this.NewBitmap(10, 10);
		await this.server.OkAsync("set_metadata", new { doc, id = "Artist", value = "systemdrawing-nt test" });
		await this.server.OkAsync("save", new { doc, path = "meta.jpg", quality = 90 });
		string id = (await this.server.OkAsync("load", new { path = "meta.jpg" })).Str("id");
		ToolResult meta = await this.server.OkAsync("get_metadata", new { doc = id });
		Assert.Contains("systemdrawing-nt test", meta.Text);
		ToolResult removed = await this.server.OkAsync("remove_metadata", new { doc = id, id = "Artist" });
		Assert.DoesNotContain("systemdrawing-nt test", removed.Text);
	}

	[Fact]
	public async Task TextTools()
	{
		ToolResult fonts = await this.server.OkAsync("list_fonts");
		Assert.True(fonts.Int("count") > 0);
		ToolResult m = await this.server.OkAsync("measure_text", new { text = "Hello world", fontSize = 20 });
		Assert.True(m.Json.GetProperty("width").GetDouble() > 50);
		ToolResult wrapped = await this.server.OkAsync("measure_text", new { text = "Hello world again", fontSize = 20, width = 60 });
		Assert.True(wrapped.Int("lines") > 1);
	}

	[Fact]
	public async Task Errors()
	{
		ToolResult missing = await this.server.CallAsync("info", new { doc = "nope" });
		Assert.True(missing.IsError);
		Assert.Contains("No document 'nope'", missing.Text);

		ToolResult outside = await this.server.CallAsync("load", new { path = "/etc/passwd" });
		Assert.True(outside.IsError);
		Assert.Contains("outside", outside.Text);

		string doc = await this.NewBitmap(10, 10);
		ToolResult badColor = await this.server.CallAsync("draw", new { doc, ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 5, 5 }, fill = "notacolor" } } });
		Assert.True(badColor.IsError);
		Assert.Contains("notacolor", badColor.Text);

		ToolResult big = await this.server.CallAsync("create_bitmap", new { width = 100000, height = 100000 });
		Assert.True(big.IsError);

		ToolResult wmf = await this.server.CallAsync("save", new { doc, format = "wmf" });
		Assert.True(wmf.IsError);
	}

	[Fact]
	public async Task CompareAndDuplicate()
	{
		string a = await this.NewBitmap(20, 20, "red");
		string b = (await this.server.OkAsync("duplicate", new { doc = a })).Str("id");
		Assert.True((await this.server.OkAsync("compare", new { a, b })).Json.GetProperty("identical").GetBoolean());
		await this.server.OkAsync("set_pixels", new { doc = b, pixels = new[] { new { x = 0, y = 0, color = "blue" } } });
		ToolResult cmp = await this.server.OkAsync("compare", new { a, b, diff = true });
		Assert.Equal(1, cmp.Int("differingPixels"));
		Assert.Single(cmp.Images);
	}

	[Fact]
	public async Task CompareTellsWhatChanged()
	{
		string a = await this.NewBitmap(200, 100, "white");
		await this.server.OkAsync("draw", new { doc = a, ops = new object[] { new { op = "rectangle", rect = new[] { 20, 20, 60, 30 }, fill = "navy" } } });
		string b = await this.NewBitmap(200, 100, "white");
		await this.server.OkAsync("draw", new { doc = b, ops = new object[] { new { op = "rectangle", rect = new[] { 21, 20, 60, 30 }, fill = "navy" }, new { op = "rectangle", rect = new[] { 150, 60, 10, 5 }, fill = "red" } } });

		ToolResult cmp = await this.server.OkAsync("compare", new { a, b });
		Assert.Equal(30 + 30 + 50, cmp.Int("differingPixels"));
		Assert.Equal(3, cmp.Int("regionCount"));
		Assert.InRange(cmp.Json.GetProperty("structuralSimilarity").GetDouble(), 0.5, 0.99);

		// The rectangle that moved by a pixel is harmless, the new one is not.
		cmp = await this.server.OkAsync("compare", new { a, b, edgeTolerance = 1 });
		Assert.Equal(50, cmp.Int("differingPixels"));
		Assert.Equal(60, cmp.Int("harmlessPixels"));
		var region = Assert.Single(cmp.Json.GetProperty("regions").EnumerateArray());
		Assert.Equal(new[] { 150, 60, 10, 5, 50 }, new[] { "x", "y", "width", "height", "pixels" }.Select(n => region.GetProperty(n).GetInt32()));

		cmp = await this.server.OkAsync("compare", new { a, b, edgeTolerance = 1, ignore = new[] { new[] { 145, 55, 30, 20 } } });
		Assert.Equal(0, cmp.Int("differingPixels"));
		Assert.True((await this.server.CallAsync("compare", new { a, b, ignore = new[] { new[] { 1, 2 } } })).IsError);
		Assert.True((await this.server.CallAsync("compare", new { a, b, edgeTolerance = 9 })).IsError);

		// The tests share a server, which allows a number of open documents.
		foreach (string id in new[] { a, b })
		{
			await this.server.OkAsync("close", new { doc = id });
		}
	}

	[Fact]
	public async Task FindImageTellsWhereAPictureIs()
	{
		string doc = await this.NewBitmap(200, 100, "white");
		object[] ops = { new { op = "ellipse", rect = new[] { 2, 2, 12, 12 }, fill = "navy" } };
		string icon = await this.NewBitmap(16, 16, "white");
		await this.server.OkAsync("draw", new { doc = icon, ops });
		await this.server.OkAsync("draw", new { doc, ops = new object[] { new { op = "ellipse", rect = new[] { 52, 32, 12, 12 }, fill = "navy" }, new { op = "ellipse", rect = new[] { 152, 72, 12, 12 }, fill = "navy" } } });

		ToolResult found = await this.server.OkAsync("find_image", new { doc, picture = icon });
		Assert.Equal(2, found.Int("count"));
		Assert.Equal(new[] { 50, 150 }, found.Json.GetProperty("matches").EnumerateArray().Select(m => m.GetProperty("x").GetInt32()));
		Assert.Equal(1, (await this.server.OkAsync("find_image", new { doc, picture = icon, max = 1 })).Int("count"));
		Assert.Equal(0, (await this.server.OkAsync("find_image", new { doc = icon, picture = doc })).Int("count"));
		Assert.True((await this.server.CallAsync("find_image", new { doc, picture = icon, minSimilarity = 2 })).IsError);

		// The tests share a server, which allows a number of open documents.
		foreach (string id in new[] { doc, icon })
		{
			await this.server.OkAsync("close", new { doc = id });
		}
	}

	[Fact]
	public async Task GenerateRepeatsWithExpressions()
	{
		string doc = await this.NewBitmap(100, 20);
		await this.server.OkAsync("generate", new
		{
			doc,
			vars = new { size = 10 },
			ops = new object[]
			{
				new
				{
					op = "repeat",
					count = 10,
					ops = new object[]
					{
						new { op = "if", cond = "=i%2==0", ops = new object[] { new { op = "rectangle", rect = new object[] { "=i*size", 0, "=size", 20 }, fill = "hsl({{36*i}}, 100%, 50%)" } } },
					},
				},
			},
		});
		Assert.Equal("#ff0000ff", await this.Pixel(doc, 5, 10));
		Assert.Equal("#ffffffff", await this.Pixel(doc, 15, 10));
		Assert.Equal("#ccff00ff", await this.Pixel(doc, 25, 10));
	}

	[Fact]
	public async Task GenerateChartsData()
	{
		string doc = await this.NewBitmap(60, 100);
		await this.server.OkAsync("generate", new
		{
			doc,
			data = new { v = new[] { 10, 50, 100 } },
			ops = new object[]
			{
				new { op = "repeat", count = "=len(v)", ops = new object[] { new { op = "rectangle", rect = new object[] { "=i*20", "=100-v[i]*100/maxof(v)", 20, "=v[i]*100/maxof(v)" }, fill = "black" } } },
			},
		});
		Assert.Equal("#ffffffff", await this.Pixel(doc, 10, 85));
		Assert.Equal("#000000ff", await this.Pixel(doc, 10, 95));
		Assert.Equal("#000000ff", await this.Pixel(doc, 50, 5));
	}

	[Fact]
	public async Task GenerateAnimatesFramesIntoAGif()
	{
		string doc = await this.NewBitmap(40, 40, "white");
		ToolResult r = await this.server.OkAsync("generate", new
		{
			doc,
			frames = 8,
			delayMs = 50,
			ops = new object[] { new { op = "rectangle", rect = new object[] { "=frame*5", 0, 5, 40 }, fill = "blue" } },
		});
		Assert.Equal(8, r.Int("frames"));
		Assert.Single(r.Images);
		await this.server.OkAsync("save", new { doc, path = "generated.gif" });
		string id = (await this.server.OkAsync("load", new { path = "generated.gif" })).Str("id");
		JsonElement frames = (await this.server.OkAsync("list_frames", new { doc = id })).Json.GetProperty("frames");
		Assert.Equal(8, frames.GetArrayLength());
		Assert.Equal(50, frames[3].GetProperty("delayMs").GetInt32());
		await this.server.OkAsync("select_frame", new { doc = id, index = 3 });
		Assert.Equal("#0000ffff", await this.Pixel(id, 17, 20));
		Assert.Equal("#ffffffff", await this.Pixel(id, 2, 20));
	}

	[Fact]
	public async Task GenerateRecordsVectorsInAMetafile()
	{
		string mf = (await this.server.OkAsync("create_metafile", new { width = 100, height = 100 })).Str("id");
		await this.server.OkAsync("generate", new
		{
			doc = mf,
			ops = new object[] { new { op = "repeat", count = 5, ops = new object[] { new { op = "ellipse", rect = new object[] { "=i*20", 40, 20, 20 }, fill = "red" } } } },
		});
		Assert.Equal(5, (await this.server.OkAsync("info", new { doc = mf })).Int("operations"));
		Assert.Equal("#ff0000ff", await this.Pixel(mf, 50, 50));
	}

	[Fact]
	public async Task GenerateReportsTemplateErrors()
	{
		string doc = await this.NewBitmap(10, 10);
		ToolResult bad = await this.server.CallAsync("generate", new { doc, frames = 3, ops = new object[] { new { op = "rectangle", rect = new object[] { "=nope", 0, 5, 5 }, fill = "red" } } });
		Assert.True(bad.IsError);
		Assert.Contains("frame 0", bad.Text);
		Assert.Contains("nope", bad.Text);
		ToolResult syntax = await this.server.CallAsync("generate", new { doc, ops = new object[] { new { op = "rectangle", rect = new object[] { "=(1+", 0, 5, 5 }, fill = "red" } } });
		Assert.True(syntax.IsError);
		Assert.Equal(1, (await this.server.OkAsync("info", new { doc })).Int("frames"));
	}

	[Fact]
	public async Task SvgFramesAndContactSheet()
	{
		const string template = """<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><rect width="40" height="40" fill="hsl({{360*t}}, 100%, 50%)"/></svg>""";
		ToolResult r = await this.server.OkAsync("generate_svg_frames", new { source = template, frames = 4, delayMs = 80 });
		string id = r.Str("id");
		Assert.Equal(4, r.Int("frames"));
		Assert.Equal("#ff0000ff", await this.Pixel(id, 20, 20));
		await this.server.OkAsync("select_frame", new { doc = id, index = 2 });
		Assert.Equal("#00ffffff", await this.Pixel(id, 20, 20));

		ToolResult sheet = await this.server.OkAsync("contact_sheet", new { doc = id, columns = 4 });
		Assert.Equal(160, sheet.Int("width"));
		Assert.Equal(40, sheet.Int("height"));
		Assert.Equal("#80ff00ff", await this.Pixel(sheet.Str("id"), 60, 20));
	}

	[Fact]
	public async Task GifUsesASharedAdaptivePalette()
	{
		string doc = await this.NewBitmap(200, 60);
		await this.server.OkAsync("generate", new
		{
			doc,
			frames = 3,
			@base = "blank",
			ops = new object[] { new { op = "rectangle", rect = new[] { 0, 0, 200, 60 }, brush = new { type = "linear", start = new[] { 0, 0 }, end = new[] { 200, 0 }, colors = new[] { "#081020", "hsl({{120*t+20}}, 90%, 60%)" } } } },
		});

		ToolResult adaptive = await this.server.OkAsync("save", new { doc, path = "adaptive.gif" });
		JsonElement saved = adaptive.Json.GetProperty("saved");
		Assert.Equal(3, saved.GetProperty("frames").GetInt32());
		Assert.Equal("forever", saved.GetProperty("loops").GetString());
		Assert.Single(adaptive.Images);
		Assert.Contains("adaptive", adaptive.Json.GetProperty("notes")[0].GetString());
		await this.server.OkAsync("save", new { doc, path = "halftone.gif", palette = "halftone" });

		// the saved first frame against the original: the adaptive palette keeps the gradient, halftone bands it.
		string a = (await this.server.OkAsync("load", new { path = "adaptive.gif", preview = false })).Str("id");
		string h = (await this.server.OkAsync("load", new { path = "halftone.gif", preview = false })).Str("id");
		await this.server.OkAsync("select_frame", new { doc, index = 0, preview = false });
		double adaptiveError = (await this.server.OkAsync("compare", new { a = doc, b = a })).Json.GetProperty("meanChannelDifference").GetDouble();
		double halftoneError = (await this.server.OkAsync("compare", new { a = doc, b = h })).Json.GetProperty("meanChannelDifference").GetDouble();
		Assert.True(adaptiveError < 2, $"adaptive {adaptiveError}");
		Assert.True(halftoneError > 3 * adaptiveError, $"adaptive {adaptiveError}, halftone {halftoneError}");
	}

	[Fact]
	public async Task SaveVerifiesTheWrittenFile()
	{
		string doc = await this.NewBitmap(30, 20, "red");
		ToolResult r = await this.server.OkAsync("save", new { doc, path = "verify.jpg" });
		JsonElement saved = r.Json.GetProperty("saved");
		Assert.Equal("raster", saved.GetProperty("kind").GetString());
		Assert.Equal("jpeg", saved.GetProperty("format").GetString());
		Assert.Equal(30, saved.GetProperty("width").GetInt32());
		Assert.Single(r.Images);

		ToolResult quiet = await this.server.OkAsync("save", new { doc, path = "quiet.png", verify = false });
		Assert.False(quiet.Json.TryGetProperty("saved", out _));
		Assert.Empty(quiet.Images);
	}

	[Fact]
	public async Task GenerateAnimatesFramesIntoAVideo()
	{
		string doc = await this.NewBitmap(64, 48, "white");
		await this.server.OkAsync("generate", new
		{
			doc,
			frames = 12,
			delayMs = 40,
			ops = new object[] { new { op = "rectangle", rect = new object[] { "=frame*5", 0, 5, 48 }, fill = "blue" } },
		});
		ToolResult r = await this.server.OkAsync("save", new { doc, path = "generated.avi", quality = 90 });
		Assert.Equal("avi", r.Str("format"));
		JsonElement saved = r.Json.GetProperty("saved");
		Assert.Equal("video", saved.GetProperty("kind").GetString());
		Assert.Equal(64, saved.GetProperty("width").GetInt32());
		Assert.Equal(48, saved.GetProperty("height").GetInt32());
		Assert.Equal(12, saved.GetProperty("frames").GetInt32());
		Assert.Equal(25, saved.GetProperty("framesPerSecond").GetDouble());
		Assert.Equal(480, saved.GetProperty("durationMs").GetInt64());

		// The preview is the first picture of the file: the bar is at the left.
		using Bitmap first = new(new MemoryStream(Assert.Single(r.Images)));
		Assert.Equal(new Size(64, 48), first.Size);
		Assert.True(first.GetPixel(2, 24).B > 200 && first.GetPixel(2, 24).R < 60, first.GetPixel(2, 24).ToString());
		Assert.True(first.GetPixel(40, 24).R > 240, first.GetPixel(40, 24).ToString());

		byte[] file = File.ReadAllBytes(Path.Combine(this.server.Root, "generated.avi"));
		Assert.Equal("RIFF"u8.ToArray(), file.AsSpan(0, 4).ToArray());
		Assert.Equal("AVI "u8.ToArray(), file.AsSpan(8, 4).ToArray());
	}

	[Fact]
	public async Task AVideoShowsEachFrameForItsDelay()
	{
		// 200 ms and 300 ms: at 10 frames per second that is 2 frames and 3 frames.
		string doc = await this.NewBitmap(20, 20, "red");
		await this.server.OkAsync("add_frame", new { doc, background = "blue", delayMs = 300 });
		JsonElement frames = (await this.server.OkAsync("list_frames", new { doc })).Json.GetProperty("frames");
		int first = frames[0].GetProperty("delayMs").GetInt32();
		JsonElement saved = (await this.server.OkAsync("save", new { doc, format = "avi" })).Json.GetProperty("saved");
		Assert.Equal((first + 300) / 100, saved.GetProperty("frames").GetInt32());
		Assert.Equal(10, saved.GetProperty("framesPerSecond").GetDouble());
		Assert.Equal(first + 300, saved.GetProperty("durationMs").GetInt64());
	}

	[Fact]
	public async Task ADocumentIsSavedAsMp4WhereThereIsAnEncoder()
	{
		// 65 x 48 pixels: the video is one pixel wider, as H.264 takes even sizes. Windows takes no smaller one.
		string doc = await this.NewBitmap(65, 48, "red");
		await this.server.OkAsync("add_frame", new { doc, background = "blue", delayMs = 300 });
		if (!System.Drawing.Video.VideoWriter.IsSupported(System.Drawing.Video.VideoFormat.Mp4))
		{
			ToolResult refused = await this.server.CallAsync("save", new { doc, format = "mp4" });
			Assert.True(refused.IsError);
			Assert.Contains("avi", refused.Text);
			await this.server.OkAsync("close", new { doc });
			return;
		}

		JsonElement frames = (await this.server.OkAsync("list_frames", new { doc })).Json.GetProperty("frames");
		int first = frames[0].GetProperty("delayMs").GetInt32();
		ToolResult r = await this.server.OkAsync("save", new { doc, path = "small.mp4" });
		Assert.Equal("mp4", r.Str("format"));
		JsonElement saved = r.Json.GetProperty("saved");
		Assert.Equal("video", saved.GetProperty("kind").GetString());
		Assert.Equal(66, saved.GetProperty("width").GetInt32());
		Assert.Equal(48, saved.GetProperty("height").GetInt32());
		Assert.Equal(first + 300, saved.GetProperty("durationMs").GetInt64());
		byte[] file = File.ReadAllBytes(Path.Combine(this.server.Root, "small.mp4"));
		Assert.Equal("ftyp"u8.ToArray(), file.AsSpan(4, 4).ToArray());
		await this.server.OkAsync("close", new { doc });
	}

	[Fact]
	public async Task ResourcesAndPrompts()
	{
		var resources = await this.server.Client.ListResourcesAsync();
		Assert.Contains(resources, r => r.Uri == "sdm://formats");
		var prompts = await this.server.Client.ListPromptsAsync();
		Assert.Contains(prompts, p => p.Name == "icon_set");
	}

	private static string SourceFile([CallerFilePath] string path = "") => path;
}
