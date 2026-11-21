// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Paint;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// The SVG renderer under concurrent load: the per-render scratch (scratch paths, engine drawing state, pooled
/// coverage and filter buffers, pooled loader input) and the per-element caches written by renders
/// (<see cref="SvgElement.PaintServerInfo"/>) must give every thread exactly the single-threaded result, whether the
/// threads share one document or each load their own.
/// </summary>
public class SvgRenderConcurrencyTests
{

	/// <summary>The render variants: natural size, magnified (fills are flattened), and rotated and scaled.</summary>
	private static readonly (float Scale, float Angle)[] Variants = [(1f, 0f), (1.5f, 0f), (0.8f, 17f)];

	/// <summary>Gets the documents: the repository samples (when found) and <see cref="WorkloadInputs.FeatureSvg"/>.</summary>
	public static TheoryData<string> Documents
	{
		get
		{
			var data = new TheoryData<string>();
			foreach (string name in DocumentNames())
			{
				data.Add(name);
			}

			return data;
		}
	}

	[Theory]
	[MemberData(nameof(Documents))]
	public void SixteenThreadsRenderingOneDocumentMatchTheSingleThreadedResult(string name)
	{
		byte[] bytes = Read(name);
		SvgDocument shared = SvgDocument.Load(new MemoryStream(bytes, writable: false));
		ulong[] reference = Variants.Select(v => Render(shared, v)).ToArray();

		// The reference of a fresh document: what renders write on the shared one never changes its output.
		SvgDocument fresh = SvgDocument.Load(new MemoryStream(bytes, writable: false));
		Assert.Equal(reference, Variants.Select(v => Render(fresh, v)).ToArray());

		// The 900 KB stress sample once per thread (each variant on several threads at once), the others six times.
		int renders = name.StartsWith("4-", StringComparison.Ordinal) ? 1 : 2 * Variants.Length;
		TestInputs.OnThreads(16, t =>
		{
			for (int i = 0; i < renders; i++)
			{
				int v = (t + i) % Variants.Length;
				Assert.Equal(reference[v], Render(shared, Variants[v]));
			}
		});
	}

	[Theory]
	[MemberData(nameof(Documents))]
	public void SixteenThreadsEachLoadingTheirOwnDocumentMatchTheSingleThreadedResult(string name)
	{
		byte[] bytes = Read(name);
		ulong[] reference = Variants.Select(v => Render(SvgDocument.Load(new MemoryStream(bytes, writable: false)), v)).ToArray();
		TestInputs.OnThreads(16, t =>
		{
			int v = t % Variants.Length;
			SvgDocument own = SvgDocument.Load(new MemoryStream(bytes, writable: false));
			Assert.Equal(reference[v], Render(own, Variants[v]));
		});
	}

	[Fact]
	public void SixteenThreadsRenderingDifferentDocumentsAtOnceMatchTheSingleThreadedResult()
	{
		string[] names = DocumentNames();
		byte[][] files = names.Select(Read).ToArray();
		ulong[] reference = files.Select(f => Render(SvgDocument.Load(new MemoryStream(f, writable: false)), Variants[0])).ToArray();
		SvgDocument[] shared = files.Select(f => SvgDocument.Load(new MemoryStream(f, writable: false))).ToArray();
		TestInputs.OnThreads(16, t =>
		{
			// Half of the threads share the documents, the other half load their own: both kinds of state at once.
			int d = t % files.Length;
			SvgDocument document = t % 2 == 0 ? shared[d] : SvgDocument.Load(new MemoryStream(files[d], writable: false));
			Assert.Equal(reference[d], Render(document, Variants[0]));
		});
	}

	[Fact]
	public void PaintServerAnswersAreCachedOnTheElementAndClearedByTheLoader()
	{
		SvgDocument document = SvgDocument.Load(new MemoryStream(Read("features"), writable: false));
		SvgElement gradient = document.Model.GetElementById("r")!;
		Assert.Null(gradient.PaintServerInfo);
		Assert.True(SvgPaintServer.TryGetSolidColor(gradient, out Color solid, out bool nothing));
		Assert.True(solid.IsEmpty);
		Assert.False(nothing);
		object? cached = gradient.PaintServerInfo;
		Assert.NotNull(cached);
		Assert.True(SvgPaintServer.TryGetSolidColor(gradient, out _, out _));
		Assert.Same(cached, gradient.PaintServerInfo);

		gradient.SetAttribute("gradientUnits", "userSpaceOnUse");
		Assert.Null(gradient.PaintServerInfo);
	}

	private static string[] DocumentNames()
	{
		var names = new List<string> { "features" };
		if (TestInputs.SvgDirectory is { } directory)
		{
			names.AddRange(Directory.GetFiles(directory, "*.svg").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal)!);
		}

		return names.ToArray();
	}

	private static byte[] Read(string name)
		=> name == "features" ? global::System.Text.Encoding.UTF8.GetBytes(WorkloadInputs.FeatureSvg) : File.ReadAllBytes(Path.Combine(TestInputs.SvgDirectory!, name));

	private static ulong Render(SvgDocument document, (float Scale, float Angle) variant)
	{
		int width = Math.Max(1, (int)Math.Ceiling(document.Size.Width * variant.Scale));
		int height = Math.Max(1, (int)Math.Ceiling(document.Size.Height * variant.Scale));
		using var bitmap = new Bitmap(width, height);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.White);
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			if (variant.Angle != 0f)
			{
				graphics.TranslateTransform(width / 2f, height / 2f);
				graphics.RotateTransform(variant.Angle);
				graphics.TranslateTransform(-width / 2f, -height / 2f);
			}

			document.Render(graphics, new RectangleF(0, 0, width, height));
		}

		return WorkloadInputs.HashPixels(bitmap);
	}
}
