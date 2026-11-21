// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>Builds GSUB/GPOS/GDEF tables for the lookup engine tests, one subtable per lookup.</summary>
internal sealed class LayoutTableBuilder
{
	private readonly List<(int Type, int Flags, int MarkSet, Action<LabelWriter, string> Write)> lookups = new();
	private readonly List<(string Script, string Feature, int[] Lookups)> features = new();

	/// <summary>Gets the index the next lookup gets.</summary>
	public int Next => this.lookups.Count;

	/// <summary>Adds a lookup; <paramref name="write"/> writes its subtable at the label it gets.</summary>
	public int Add(int type, Action<LabelWriter, string> write, int flags = 0, int markSet = -1)
	{
		this.lookups.Add((type, flags, markSet, write));
		return this.lookups.Count - 1;
	}

	/// <summary>Adds a feature of a script (default language system).</summary>
	public LayoutTableBuilder Feature(string script, string feature, params int[] lookupIndices)
	{
		this.features.Add((script, feature, lookupIndices));
		return this;
	}

	/// <summary>Writes a format 1 coverage table at <paramref name="label"/>.</summary>
	public static void Coverage(LabelWriter l, string label, params int[] glyphs)
	{
		l.Label(label).W.U16(1).U16(glyphs.Length);
		foreach (int g in glyphs.Order())
		{
			l.W.U16(g);
		}
	}

	/// <summary>Writes a format 2 class definition (one range per glyph) at <paramref name="label"/>.</summary>
	public static void ClassDef(LabelWriter l, string label, params (int Glyph, int Class)[] classes)
	{
		l.Label(label).W.U16(2).U16(classes.Length);
		foreach ((int g, int c) in classes.OrderBy(x => x.Glyph))
		{
			l.W.U16(g).U16(g).U16(c);
		}
	}

	/// <summary>Writes an anchor (format 1).</summary>
	public static void Anchor(LabelWriter l, string label, int x, int y) => l.Label(label).W.U16(1).I16(x).I16(y);

	/// <summary>Builds a GDEF table: glyph classes, mark attachment classes and mark glyph sets.</summary>
	public static byte[] Gdef((int Glyph, int Class)[] glyphClasses, (int Glyph, int Class)[]? attachClasses = null, int[][]? markSets = null)
	{
		var l = new LabelWriter();
		l.Label("top").W.U16(1).U16(markSets is null ? 0 : 2);
		l.Off16("gcd", "top").W.U16(0).U16(0);
		if (attachClasses is null)
		{
			l.W.U16(0);
		}
		else
		{
			l.Off16("mac", "top");
		}

		if (markSets is not null)
		{
			l.Off16("sets", "top");
		}

		ClassDef(l, "gcd", glyphClasses);
		if (attachClasses is not null)
		{
			ClassDef(l, "mac", attachClasses);
		}

		if (markSets is not null)
		{
			l.Label("sets").W.U16(1).U16(markSets.Length);
			for (int i = 0; i < markSets.Length; i++)
			{
				l.Off32("set" + i, "sets");
			}

			for (int i = 0; i < markSets.Length; i++)
			{
				Coverage(l, "set" + i, markSets[i]);
			}
		}

		return l.ToArray();
	}

	/// <summary>Builds the table.</summary>
	public byte[] Build()
	{
		var l = new LabelWriter();
		l.Label("top").W.U16(1).U16(0);
		l.Off16("scripts", "top").Off16("features", "top").Off16("lookups", "top");

		string[] scripts = this.features.Select(f => f.Script).Append("DFLT").Distinct().Order(StringComparer.Ordinal).ToArray();
		l.Label("scripts").W.U16(scripts.Length);
		foreach (string s in scripts)
		{
			l.W.Tag(s);
			l.Off16("script_" + s, "scripts");
		}

		foreach (string s in scripts)
		{
			int[] indices = Enumerable.Range(0, this.features.Count).Where(i => this.features[i].Script == s).ToArray();
			l.Label("script_" + s).Off16("langsys_" + s, "script_" + s).W.U16(0);
			l.Label("langsys_" + s).W.U16(0).U16(0xFFFF).U16(indices.Length);
			foreach (int i in indices)
			{
				l.W.U16(i);
			}
		}

		l.Label("features").W.U16(this.features.Count);
		for (int i = 0; i < this.features.Count; i++)
		{
			l.W.Tag(this.features[i].Feature);
			l.Off16("feature" + i, "features");
		}

		for (int i = 0; i < this.features.Count; i++)
		{
			l.Label("feature" + i).W.U16(0).U16(this.features[i].Lookups.Length);
			foreach (int k in this.features[i].Lookups)
			{
				l.W.U16(k);
			}
		}

		l.Label("lookups").W.U16(this.lookups.Count);
		for (int i = 0; i < this.lookups.Count; i++)
		{
			l.Off16("lookup" + i, "lookups");
		}

		for (int i = 0; i < this.lookups.Count; i++)
		{
			(int type, int flags, int markSet, _) = this.lookups[i];
			l.Label("lookup" + i).W.U16(type).U16(flags | (markSet >= 0 ? 0x10 : 0)).U16(1);
			l.Off16("s" + i, "lookup" + i);
			if (markSet >= 0)
			{
				l.W.U16(markSet);
			}
		}

		for (int i = 0; i < this.lookups.Count; i++)
		{
			l.Label("s" + i);
			this.lookups[i].Write(l, "s" + i);
		}

		return l.ToArray();
	}
}
