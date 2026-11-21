// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>The part of the EMF player tests' TestUtil that the linked scene builder needs (without xUnit).</summary>
internal static class TestUtil
{
	/// <summary>Builds an EMF+ file (see the EMF player tests).</summary>
	public static byte[] PlusFile(Action<EmfPlusWriter> records, int size = 100, bool dual = true, Action<EmfWriter>? emf = null)
	{
		EmfWriter w = new();
		EmfPlusWriter p = new();
		p.Header(dual);
		w.EmfPlus(p.Build());
		records(p);
		w.EmfPlus(p.Build());
		emf?.Invoke(w);
		p.EndOfFile();
		w.EmfPlus(p.Build());
		return w.Build(size, size);
	}
}
