// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>How an emoji sequence is presented (UTS #51).</summary>
internal enum EmojiPresentation : byte
{
	/// <summary>Not an emoji sequence.</summary>
	None,

	/// <summary>A text presentation sequence: a character followed by U+FE0E (VS15).</summary>
	Text,

	/// <summary>
	/// An emoji presentation: a character that is an emoji by default (Emoji_Presentation), a modifier, flag, keycap,
	/// tag or zero-width-joiner sequence, or a character followed by U+FE0F (VS16).
	/// </summary>
	Emoji,
}
