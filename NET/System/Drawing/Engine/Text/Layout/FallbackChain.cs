// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// A font fallback chain whose faces are loaded only when they are used: the layout asks each candidate whether it
/// may have a character (<see cref="MayHave"/>, answered from the face's <c>cmap</c> without loading its file) and
/// loads it (<see cref="Load"/>) only when it does.
/// </summary>
/// <remarks>
/// <para>
/// A chain names tens of families (the fonts for the scripts of the text, the generic and last-resort lists, and every
/// family the application registered). Loading all of them when the chain was built read every font file of the chain
/// into memory at the first text with a character outside ASCII, and kept them: with hundreds of registered fonts,
/// hundreds of megabytes. Now a face is loaded when it draws a character, and a character no font has loads none.
/// </para>
/// <para>
/// As an <see cref="IReadOnlyList{T}"/> the chain is the list of its distinct loadable faces, in order: that view loads
/// every face, for callers that need them all (tests, tools); the layout uses <see cref="CandidateCount"/>,
/// <see cref="MayHave"/> and <see cref="Load"/> instead.
/// </para>
/// <para>Thread-safe: chains are cached and shared by the layouts of all threads.</para>
/// </remarks>
internal sealed class FallbackChain : IReadOnlyList<LayoutFace>
{
	private const byte NotLoaded = 0, Loaded = 1, Skipped = 2;

	private readonly FontMatch[] candidates;
	private readonly OpenTypeFace primary;
	private readonly Func<FontMatch, LayoutFace?> load;
	private readonly LayoutFace?[] faces;
	private readonly byte[] states;
	private LayoutFace[]? all;

	/// <summary>Initializes a new instance of the <see cref="FallbackChain"/> class.</summary>
	/// <param name="candidates">The matched faces, in order, without duplicates.</param>
	/// <param name="primary">The face of the font of the text, which the chain never returns.</param>
	/// <param name="load">Loads the layout face of a match, or returns null when its file cannot be loaded.</param>
	public FallbackChain(FontMatch[] candidates, OpenTypeFace primary, Func<FontMatch, LayoutFace?> load)
	{
		this.candidates = candidates;
		this.primary = primary;
		this.load = load;
		this.faces = new LayoutFace?[candidates.Length];
		this.states = new byte[candidates.Length];
	}

	/// <summary>Gets the number of candidates (loadable or not).</summary>
	public int CandidateCount => this.candidates.Length;

	/// <summary>Gets the number of distinct loadable faces (loads every candidate).</summary>
	public int Count => this.All.Length;

	private LayoutFace[] All
	{
		get
		{
			LayoutFace[]? list = Volatile.Read(ref this.all);
			if (list is null)
			{
				List<LayoutFace> loaded = new(this.candidates.Length);
				for (int i = 0; i < this.candidates.Length; i++)
				{
					if (this.Load(i) is { } face && !loaded.Contains(face))
					{
						loaded.Add(face);
					}
				}

				list = loaded.ToArray();
				Volatile.Write(ref this.all, list);
			}

			return list;
		}
	}

	/// <summary>Gets a distinct loadable face (loads every candidate).</summary>
	/// <param name="index">The index.</param>
	public LayoutFace this[int index] => this.All[index];

	/// <summary>
	/// Returns whether candidate <paramref name="index"/> may have a glyph for <paramref name="codePoint"/>, without
	/// loading its file (see <see cref="FontFaceInfo.MayHaveGlyph"/>). A false answer is certain.
	/// </summary>
	/// <param name="index">The candidate.</param>
	/// <param name="codePoint">The code point.</param>
	/// <returns>Whether to load the candidate to look for the glyph.</returns>
	public bool MayHave(int index, int codePoint)
	{
		byte state = Volatile.Read(ref this.states[index]);
		return state switch
		{
			Skipped => false,
			Loaded => this.faces[index]!.GetGlyph(codePoint) != 0,
			_ => this.candidates[index].Face.MayHaveGlyph(codePoint),
		};
	}

	/// <summary>
	/// Returns the layout face of candidate <paramref name="index"/>, loading it the first time, or null when its file
	/// cannot be loaded or it is the face of the font of the text.
	/// </summary>
	/// <param name="index">The candidate.</param>
	/// <returns>The face, or null.</returns>
	public LayoutFace? Load(int index)
	{
		byte state = Volatile.Read(ref this.states[index]);
		if (state == NotLoaded)
		{
			// Racing threads load the same face: InstalledFonts caches layout faces, so they get the same object.
			LayoutFace? face = this.load(this.candidates[index]);
			if (face is null || face.Face == this.primary)
			{
				Volatile.Write(ref this.states[index], Skipped);
				return null;
			}

			this.faces[index] = face;
			Volatile.Write(ref this.states[index], Loaded);
			return face;
		}

		return state == Loaded ? this.faces[index] : null;
	}

	/// <inheritdoc/>
	public IEnumerator<LayoutFace> GetEnumerator() => ((IEnumerable<LayoutFace>)this.All).GetEnumerator();

	/// <inheritdoc/>
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
}
