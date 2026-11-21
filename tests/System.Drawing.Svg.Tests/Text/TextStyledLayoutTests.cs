// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>
/// Layout of elements whose styles come from the real style resolver (specified values filled in as the CSS
/// cascade would), plus attribute handling that depends on other workstreams' parsers.
/// </summary>
public class TextStyledLayoutTests
{
	private static SvgElement Add(TextFixture f, string name, SvgElement parent, params (string Name, string Value)[] specified)
	{
		SvgElement element = f.Element(name, parent);
		foreach ((string n, string v) in specified)
		{
			element.Specified[n] = v;
		}

		return element;
	}

	private static void Resolve(TextFixture f)
	{
		f.Root.Specified["font-family"] = TextFixture.Font;
		f.Root.Specified["font-size"] = "100";
		StyleResolver.ResolveAll(f.Model, StyleDefaults.Default);
	}

	[Fact]
	public void SuperAndSubFromTheStyleResolver()
	{
		var f = new TextFixture();
		SvgElement text = f.Element("text", f.Root, null, ("x", "0"), ("y", "300"));
		TextFixture.Append(text, "I");
		TextFixture.Append(Add(f, "tspan", text, ("baseline-shift", "super")), "I");
		TextFixture.Append(Add(f, "tspan", text, ("baseline-shift", "sub")), "I");
		Resolve(f);

		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(300, glyphs[0].Bottom, 0);
		Assert.InRange(glyphs[1].Bottom, 300 - 60, 300 - 20); // super raises (about 0.4em)
		Assert.InRange(glyphs[2].Bottom, 300 + 10, 300 + 40); // sub lowers (about 0.2em)
	}

	[Fact]
	public void XmlSpacePreserveFromTheStyleResolver()
	{
		var f = new TextFixture();
		SvgElement collapsed = f.Element("text", f.Root, null, ("x", "0"));
		TextFixture.Append(collapsed, "a    b");
		SvgElement preserved = f.Element("text", f.Root, null, ("x", "0"), ("xml:space", "preserve"));
		TextFixture.Append(preserved, "a    b");
		Resolve(f);
		Assert.True(preserved.Style.PreserveWhiteSpace);

		float narrow = Geo.Bounds(f.Layout(collapsed)).Width;
		float wide = Geo.Bounds(f.Layout(preserved)).Width;
		Assert.True(wide > narrow + 50);
	}

	[Fact]
	public void PropagatedDecorationPaintedWithDeclaringStyle()
	{
		var f = new TextFixture();
		SvgElement text = f.Element("text", f.Root, null, ("x", "0"), ("y", "200"));
		text.Specified["text-decoration"] = "underline";
		text.Specified["fill"] = "blue";
		TextFixture.Append(text, "ab");
		SvgElement tspan = Add(f, "tspan", text, ("fill", "red"));
		TextFixture.Append(tspan, "cd");
		Resolve(f);

		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		Assert.Equal(2, runs.Count);
		Assert.NotNull(runs[1].Decorations);
		Assert.Same(text.Style, runs[1].DecorationStyle);
		Assert.Equal(Color.Red.ToArgb(), runs[1].Style.Fill.Color.ToArgb());
	}

	[Fact]
	public void StartOffsetUsesPathLengthUnits()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(0, 300, 1000, 300);
		SvgElement pathElement = f.Element("path", f.Root, null, ("id", "p"), ("pathLength", "100"));
		Assert.NotNull(pathElement);
		float lsb = Geo.Contours(f.Layout("I", null, ("x", "0")))[0].Left;

		// startOffset 20 in pathLength units = 200 user units.
		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#p"), ("startOffset", "20")), "I");
		Assert.Equal(200 + lsb, Geo.Contours(f.Layout(text))[0].Left, 0);
	}

	[Fact]
	public void EmLengthsInPositionListsUseTheElementFontSize()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle(50), ("x", "2em"), ("y", "4em"));
		TextFixture.Append(text, "I");
		RectangleF glyph = Geo.Contours(f.Layout(text))[0];
		Assert.InRange(glyph.Left, 100, 110);
		Assert.Equal(200, glyph.Bottom, 0);
	}

	[Fact]
	public void InvalidRotateIsIgnoredWithWarning()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("I", null, ("rotate", "90deg")));
		Assert.True(glyphs[0].Height > glyphs[0].Width);
		Assert.Contains(f.Warnings, w => w.Kind == SvgWarningKind.InvalidValue);
	}
}
