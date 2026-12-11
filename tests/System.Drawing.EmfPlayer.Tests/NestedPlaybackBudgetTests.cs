// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Emf;
using Xunit;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>The record budget is shared by a metafile and everything nested in it (EMF+ image objects).</summary>
public class NestedPlaybackBudgetTests
{
	[Fact]
	public void NestedMetafilesShareOneRecordBudget()
	{
		// 50,000 records per leaf, drawn 20 times by each of 3 levels: 20 x 20 x 50,000 = 20 million records if every
		// level had its own budget of 2 million.
		EmfWriter leaf = new();
		for (int i = 0; i < 50_000; i++)
		{
			leaf.SetTextColor(i);
		}

		byte[] current = leaf.Build(100, 100);
		for (int level = 0; level < 2; level++)
		{
			byte[] inner = current;
			current = PlusFile(p =>
			{
				p.Object(0, 5, EmfPlusWriter.MetafileImage(3, inner));
				for (int i = 0; i < 20; i++)
				{
					p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(0, 0, 100, 100));
				}
			});
		}

		byte[] outer = current;
		EmfPlaybackReport report = RenderWithBackstop(outer);

		// The record count is the deterministic proof: the tree stops at the budget, never at the 20 million records.
		Assert.True(report.TreeRecordCount <= EmfLimits.MaxRecords, "The tree played " + report.TreeRecordCount + " records.");
		Assert.True(report.TreeRecordCount > EmfLimits.MaxRecords / 2, "The budget was not used: " + report.TreeRecordCount);
		Assert.NotNull(report.StopReason);
	}

	[Fact]
	public void NestedWmfPlaybackChargesTheSharedRecordBudget()
	{
		// A WMF of 50,000 records, drawn 100 times by an EMF+ image object: 5 million records if every playback of the
		// WMF had a budget of its own (2 million records each).
		WmfPlayer.Tests.WmfWriter wmf = new();
		for (int i = 0; i < 50_000; i++)
		{
			wmf.SetTextColor(i);
		}

		(byte[] wmfBytes, _) = wmf.Build(new Rectangle(0, 0, 100, 100));
		byte[] file = PlusFile(p =>
		{
			// MetafileType 2: a placeable WMF.
			p.Object(0, 5, EmfPlusWriter.MetafileImage(2, wmfBytes));
			for (int i = 0; i < 100; i++)
			{
				p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(0, 0, 100, 100));
			}
		});

		EmfPlaybackReport report = RenderWithBackstop(file);

		Assert.True(report.TreeRecordCount <= EmfLimits.MaxRecords, "The tree played " + report.TreeRecordCount + " records.");
		Assert.True(report.TreeRecordCount > EmfLimits.MaxRecords - 200, "The WMF records were not charged to the budget: " + report.TreeRecordCount);
		Assert.NotNull(report.StopReason);
	}

	[Fact]
	public void SmallNestedWmfPlaybackIsNotAffected()
	{
		WmfPlayer.Tests.WmfWriter wmf = new();
		wmf.Select(wmf.CreatePen(5, 0, 0));
		wmf.Select(wmf.CreateBrush(0, WmfPlayer.Tests.WmfWriter.Rgb(255, 0, 0)));
		wmf.Rectangle(0, 0, 100, 100);
		(byte[] wmfBytes, _) = wmf.Build(new Rectangle(0, 0, 100, 100));
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 5, EmfPlusWriter.MetafileImage(2, wmfBytes));
				p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(0, 0, 100, 100));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 255, 0, 0);
		Assert.True(report.TreeRecordCount > report.RecordCount);
	}

	/// <summary>
	/// Plays a metafile and returns its report. The assertions on the record counts are what the tests prove; the
	/// wait of five minutes is only a backstop against a playback that does not stop.
	/// </summary>
	private static EmfPlaybackReport RenderWithBackstop(byte[] data)
	{
		EmfPlaybackReport? report = null;
		Task task = Task.Run(() =>
		{
			using Bitmap b = Render(data, 100, 100, out EmfPlaybackReport r);
			report = r;
		});
		Assert.True(task.Wait(TimeSpan.FromMinutes(5)), "The playback did not stop.");
		return report!;
	}

	[Fact]
	public void SmallNestedPlaybackIsNotAffected()
	{
		EmfWriter inner = new();
		inner.Select(inner.CreatePen(5, 0, 0));
		inner.Select(inner.CreateBrush(0, EmfWriter.Rgb(255, 0, 0)));
		inner.Rectangle(0, 0, 100, 100);
		byte[] innerEmf = inner.Build(100, 100);
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 5, EmfPlusWriter.MetafileImage(3, innerEmf));
				for (int i = 0; i < 5; i++)
				{
					p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(25, 25, 50, 50));
				}
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 255, 0, 0);
		Assert.True(report.TreeRecordCount > report.RecordCount);
	}
}
