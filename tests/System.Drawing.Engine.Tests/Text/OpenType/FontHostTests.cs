// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Reflection;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>The tests that change the installed-font index or its directories (process-wide) run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class FontHostCollection
{
	/// <summary>The collection name.</summary>
	public const string Name = "Font host";
}

/// <summary>
/// What a host (WPF NT) supplies: the installed-font index (a persistent cache), the font directories (a sandbox, the iOS
/// simulator).
/// </summary>
[Collection(FontHostCollection.Name)]
public sealed class FontHostTests : IDisposable
{
	private readonly string root = Path.Combine(Path.GetTempPath(), "sdm-fonthost-" + Guid.NewGuid().ToString("N"));

	public FontHostTests() => Directory.CreateDirectory(this.root);

	public void Dispose()
	{
		SystemFonts.Reset();
		SystemFonts.SetIndexFactory(null);
		FontDirectories.SetSystemDirectories(null);
		try
		{
			Directory.Delete(this.root, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	[Fact]
	public void TheFactoryBuildsTheIndexOnFirstUseAndAfterReset()
	{
		int calls = 0;
		FontCollectionIndex supplied = new();
		SystemFonts.Reset();
		SystemFonts.SetIndexFactory(() =>
		{
			calls++;
			return supplied;
		});
		Assert.Equal(0, calls);
		Assert.Same(supplied, SystemFonts.Index);
		Assert.Same(supplied, SystemFonts.Index);
		Assert.Equal(1, calls);

		// Once built, the factory can be changed only after Reset.
		Assert.Throws<InvalidOperationException>(() => SystemFonts.SetIndexFactory(null));
		SystemFonts.Reset();
		Assert.Same(supplied, SystemFonts.Index);
		Assert.Equal(2, calls);

		SystemFonts.Reset();
		SystemFonts.SetIndexFactory(null);
		Assert.NotSame(supplied, SystemFonts.Index);
	}

	[Fact]
	public void TheHostDirectoriesReplaceThoseOfTheOS()
	{
		FontDirectories.SetSystemDirectories([this.root]);
		Assert.Equal([this.root], FontDirectories.GetSystemDirectories());

		// The installed fonts are those of the host directories (none here; the Windows app packages aside).
		SystemFonts.Reset();
		if (!OperatingSystem.IsWindows())
		{
			Assert.False(SystemFonts.Index.ContainsFamily("Liberation Sans"));
		}

		FontDirectories.SetSystemDirectories(null);
		Assert.Equal(FontDirectories.GetOSDirectories(), FontDirectories.GetSystemDirectories());
	}

	[Fact]
	public void HostsThatSetTheFieldByReflectionStillFindIt()
	{
		// WPF NT replaced the private field before SetIndexFactory existed.
		FieldInfo? field = typeof(SystemFonts).GetField("index", BindingFlags.NonPublic | BindingFlags.Static);
		Assert.NotNull(field);
		Assert.Equal(typeof(Lazy<FontCollectionIndex>), field.FieldType);
	}

	[Fact]
	public void TheSimulatorRootHoldsTheSimulatedSystemsFonts()
	{
		string? iphone = Environment.GetEnvironmentVariable("IPHONE_SIMULATOR_ROOT");
		string? simulator = Environment.GetEnvironmentVariable("SIMULATOR_ROOT");
		try
		{
			Environment.SetEnvironmentVariable("IPHONE_SIMULATOR_ROOT", null);
			Environment.SetEnvironmentVariable("SIMULATOR_ROOT", null);
			Assert.Equal("/System/Library/Fonts", FontDirectories.SimulatorPath("/System/Library/Fonts"));

			// The simulator root without the folder: the path itself.
			Environment.SetEnvironmentVariable("SIMULATOR_ROOT", this.root);
			Assert.Equal("/System/Library/Fonts", FontDirectories.SimulatorPath("/System/Library/Fonts"));

			string fonts = Path.Combine(this.root, "System", "Library", "Fonts");
			Directory.CreateDirectory(fonts);
			Assert.Equal(fonts, FontDirectories.SimulatorPath("/System/Library/Fonts"));

			// IPHONE_SIMULATOR_ROOT comes first.
			string other = Path.Combine(this.root, "iphone");
			Directory.CreateDirectory(Path.Combine(other, "System", "Library", "Fonts"));
			Environment.SetEnvironmentVariable("IPHONE_SIMULATOR_ROOT", other);
			Assert.Equal(Path.Combine(other, "System", "Library", "Fonts"), FontDirectories.SimulatorPath("/System/Library/Fonts"));
		}
		finally
		{
			Environment.SetEnvironmentVariable("IPHONE_SIMULATOR_ROOT", iphone);
			Environment.SetEnvironmentVariable("SIMULATOR_ROOT", simulator);
		}
	}
}
