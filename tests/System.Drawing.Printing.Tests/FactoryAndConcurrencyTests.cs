// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>
/// <see cref="PrintingBackend.DefaultPrintControllerFactory"/> (asked on every print, per thread or async context),
/// and many threads printing at once to previews and PDFs.
/// </summary>
public class FactoryAndConcurrencyTests
{
	private static readonly AsyncLocal<PrintController?> CurrentController = new();

	[Fact]
	public void Factory_IsAskedOnEveryPrint_WhenNoControllerWasSet()
	{
		int calls = 0;
		List<string> log = [];
		PrintingBackend.DefaultPrintControllerFactory = document =>
		{
			calls++;
			return calls == 2 ? null : new LoggingController(log, preview: true);
		};
		try
		{
			using PrintDocument document = new();

			// The getter keeps its documented default.
			Assert.IsType<StandardPrintController>(document.PrintController);
			document.Print();
			Assert.Equal(1, calls);
			Assert.Equal("OnStartPrint:PrintToPreview", log[0]);

			// Null falls back to the built-in default: a StandardPrintController, with no printer.
			Assert.Throws<InvalidPrinterException>(document.Print);
			Assert.Equal(2, calls);

			document.Print();
			Assert.Equal(3, calls);

			// A controller that was set wins: the factory is not asked.
			PreviewPrintController preview = new();
			document.PrintController = preview;
			document.Print();
			Assert.Equal(3, calls);
			Assert.Single(preview.GetPreviewPageInfo());
		}
		finally
		{
			PrintingBackend.DefaultPrintControllerFactory = null;
		}
	}

	[Fact]
	public void Factory_ResolvesPerAsyncContext_TwoThreadsGetTheirOwnController()
	{
		PrintingBackend.DefaultPrintControllerFactory = _ => CurrentController.Value;
		try
		{
			using Barrier barrier = new(2);
			PreviewPrintController[] controllers = [new(), new()];
			int[] pages = [3, 5];
			Thread[] threads = new Thread[2];
			Exception?[] errors = new Exception?[2];
			for (int t = 0; t < 2; t++)
			{
				int index = t;
				threads[t] = new Thread(() =>
				{
					try
					{
						CurrentController.Value = controllers[index];
						using PrintDocument document = TestUtil.CreateDocument(pages[index]);
						barrier.SignalAndWait();
						document.Print();
					}
					catch (Exception e)
					{
						errors[index] = e;
					}
				});
				threads[t].Start();
			}

			foreach (Thread thread in threads)
			{
				thread.Join();
			}

			Assert.All(errors, Assert.Null);
			Assert.Equal(3, controllers[0].GetPreviewPageInfo().Length);
			Assert.Equal(5, controllers[1].GetPreviewPageInfo().Length);
		}
		finally
		{
			PrintingBackend.DefaultPrintControllerFactory = null;
		}
	}

	[Fact]
	public void SixteenThreads_PrintTheirOwnDocumentsToPreviewAndPdf_WithIdenticalResults()
	{
		const int Threads = 16;
		byte[][] pdfs = new byte[Threads][];
		int[][][] previews = new int[Threads][][];
		Exception?[] errors = new Exception?[Threads];
		using Barrier barrier = new(Threads);
		Thread[] threads = new Thread[Threads];
		for (int t = 0; t < Threads; t++)
		{
			int index = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					barrier.SignalAndWait();
					using PrintDocument document = TestUtil.CreateDocument(2);
					PreviewPrintController preview = new() { UseAntiAlias = true };
					document.PrintController = preview;
					document.Print();
					previews[index] = preview.GetPreviewPageInfo().Select(p =>
					{
						using Bitmap page = TestUtil.Render(p.Image);
						p.Image.Dispose();
						return TestUtil.Pixels(page);
					}).ToArray();

					using MemoryStream stream = new();
					document.PrintController = new PdfPrintController(stream) { Dpi = 96 };
					document.Print();
					pdfs[index] = stream.ToArray();
				}
				catch (Exception e)
				{
					errors[index] = e;
				}
			});
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.All(errors, Assert.Null);
		Assert.Equal(2, new PdfReader(pdfs[0]).Pages.Count);
		for (int t = 1; t < Threads; t++)
		{
			Assert.Equal(pdfs[0], pdfs[t]);
			Assert.Equal(previews[0].Length, previews[t].Length);
			for (int p = 0; p < previews[0].Length; p++)
			{
				Assert.Equal(previews[0][p], previews[t][p]);
			}
		}
	}
}
