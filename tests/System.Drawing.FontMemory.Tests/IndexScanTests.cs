// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Text.OpenType;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.FontMemory.Tests;

/// <summary>The index of the installed fonts is the same whether their files are read on one thread or several.</summary>
[Collection(InstalledFontsCollection.Name)]
public sealed class IndexScanTests
{
	private readonly ITestOutputHelper output;

	public IndexScanTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void ParallelScanBuildsTheSameIndex()
	{
		IReadOnlyList<string> directories = FontDirectories.GetOSDirectories();
		Stopwatch watch = Stopwatch.StartNew();
		FontCollectionIndex sequential = Engine.Text.OpenType.SystemFonts.Build(directories, [], parallel: false);
		long sequentialMs = watch.ElapsedMilliseconds;
		watch.Restart();
		FontCollectionIndex parallel = Engine.Text.OpenType.SystemFonts.Build(directories, [], parallel: true);
		this.output.WriteLine($"{sequential.Faces.Count} faces: {sequentialMs} ms on one thread, {watch.ElapsedMilliseconds} ms in parallel (warm)");

		Assert.Equal(Describe(sequential), Describe(parallel));
		Assert.Equal(sequential.FamilyNames, parallel.FamilyNames);
	}

	private static string[] Describe(FontCollectionIndex index) => index.Faces
		.Select(f => $"{f.Path}#{f.FaceIndex} {f.FamilyName}|{f.SubfamilyName}|{f.Weight}|{f.WidthClass}|{f.IsBold}|{f.IsItalic}|{f.Metrics?.LineSpacing}|{string.Join(",", f.Coordinates ?? [])}")
		.ToArray();
}
