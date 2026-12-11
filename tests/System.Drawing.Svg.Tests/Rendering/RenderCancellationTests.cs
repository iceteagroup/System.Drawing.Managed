// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Globalization;
using System.Text;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary><see cref="SvgRenderOptions.CancellationToken"/> abandons a render at element boundaries.</summary>
public class RenderCancellationTests
{
	[Fact]
	public void CancelledTokenStopsTheRender()
	{
		using var cts = new CancellationTokenSource();
		cts.Cancel();
		var options = new SvgRenderOptions { CancellationToken = cts.Token };
		SvgDocumentModel model = Load("<svg width='10' height='10'><rect width='5' height='5' fill='red'/></svg>");

		Assert.Throws<OperationCanceledException>(() => { Render(model, 10, 10, options).Bitmap.Dispose(); });
	}

	[Fact]
	public void TokenThatIsNotCancelledChangesNothing()
	{
		using var cts = new CancellationTokenSource();
		var options = new SvgRenderOptions { CancellationToken = cts.Token };
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><rect width='10' height='10' fill='lime'/></svg>"), 10, 10, options);
		using (b)
		{
			AssertPixel(b, 5, 5, Rgb(0, 255, 0));
			Assert.Empty(result.Warnings);
		}
	}

	[Fact]
	public void TimeoutAbandonsAHostileDocumentEvenWithoutWorkLimits()
	{
		// The work limits are lifted: only the token stops the 40^8 marker instances.
		var sb = new StringBuilder("<svg width='100' height='100'><defs>");
		const int Levels = 8;
		for (int i = 0; i < Levels; i++)
		{
			string next = i + 1 < Levels ? $" marker-mid='url(#m{i + 1})'" : string.Empty;
			sb.Append(CultureInfo.InvariantCulture, $"<marker id='m{i}' markerWidth='10' markerHeight='10' overflow='visible'><path d='{PathData()}' stroke='black' fill='none'{next}/></marker>");
		}

		sb.Append(CultureInfo.InvariantCulture, $"</defs><path d='{PathData()}' stroke='black' fill='none' marker-mid='url(#m0)'/></svg>");
		var limits = new SvgLimits { MaxReferenceInstances = int.MaxValue, MaxRenderedElements = int.MaxValue };
		SvgDocumentModel model = Load(sb.ToString(), new SvgLoadOptions { Limits = limits });

		// The timer only cancels the token; what the test asserts is that the render observed the cancellation (it would
		// otherwise run 40^8 marker instances).
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
		var options = new SvgRenderOptions { CancellationToken = cts.Token };
		OperationCanceledException cancelled = Assert.Throws<OperationCanceledException>(() => WithBackstop(() =>
		{
			Render(model, 100, 100, options).Bitmap.Dispose();
			return 0;
		}));
		Assert.True(cts.IsCancellationRequested);
		Assert.Equal(cts.Token, cancelled.CancellationToken);
	}

	private static string PathData()
	{
		var sb = new StringBuilder("M0 0");
		for (int i = 1; i < 40; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $" L{i} {i % 3}");
		}

		return sb.ToString();
	}
}
