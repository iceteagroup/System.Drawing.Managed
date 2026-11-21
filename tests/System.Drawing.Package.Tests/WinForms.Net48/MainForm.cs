// Copyright (c) Ice Tea Group LLC.

extern alias sdc;
extern alias sdm;

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PackageScenarios;

/// <summary>A form drawn with SDM objects.</summary>
public class MainForm : Form
{
	private readonly Bitmap tile;
	private readonly PictureBox pictureBox1 = new();

	/// <summary>Initializes a new instance of the <see cref="MainForm"/> class.</summary>
	public MainForm()
	{
		this.tile = new Bitmap(32, 32);
		using (Graphics g = Graphics.FromImage(this.tile))
		using (Font font = new("Arial", 10, FontStyle.Bold))
		using (Pen pen = new(Color.Red, 2))
		using (StringFormat format = new() { Alignment = StringAlignment.Center })
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.Clear(Color.White);
			g.DrawEllipse(pen, 2, 2, 28, 28);
			g.FillRectangle(Brushes.Blue, new Rectangle(12, 12, 8, 8));
			g.DrawString("A", font, Brushes.Black, new RectangleF(0, 0, 32, 32), format);

			Graphics graphics = g;
			Font sdmFont = font;
			Pen sdmPen = pen;
			StringFormat sdmFormat = format;
			Exactly.Is<sdm::System.Drawing.Graphics>(ref graphics);
			Exactly.Is<sdm::System.Drawing.Font>(ref sdmFont);
			Exactly.Is<sdm::System.Drawing.Pen>(ref sdmPen);
			Exactly.Is<sdm::System.Drawing.StringFormat>(ref sdmFormat);
		}

		Bitmap bitmap = this.tile;
		Exactly.Is<sdm::System.Drawing.Bitmap>(ref bitmap);

		// The structs are the framework's System.Drawing ones (global using aliases), shared with Windows Forms.
		Point location = this.Location;
		Size size = this.ClientSize;
		Color color = this.BackColor;
		Exactly.Is<sdc::System.Drawing.Point>(ref location);
		Exactly.Is<sdc::System.Drawing.Size>(ref size);
		Exactly.Is<sdc::System.Drawing.Color>(ref color);
		this.pictureBox1.Location = new Point(12, 12);
		this.pictureBox1.BackColor = SystemColors.Control;

		// SDM objects into Windows Forms properties: the implicit casts.
		this.pictureBox1.Image = this.tile;
		this.Font = new Font("Segoe UI", 9F);
		var fromWinForms = this.pictureBox1.Image;
		Exactly.Is<sdc::System.Drawing.Image>(ref fromWinForms);

		this.Controls.Add(this.pictureBox1);
		this.Paint += this.OnFormPaint;

		if (typeof(Bitmap).Assembly.GetName().Name != "System.Drawing.Managed")
		{
			throw new InvalidOperationException("Bitmap is not SDM's: " + typeof(Bitmap).AssemblyQualifiedName);
		}
	}

	private void OnFormPaint(object? sender, PaintEventArgs e)
	{
		var graphics = e.Graphics;
		Exactly.Is<sdc::System.Drawing.Graphics>(ref graphics);
		graphics.DrawImage(this.tile, 10, 10);
		graphics.DrawRectangle(sdc::System.Drawing.Pens.Red, new Rectangle(8, 8, 36, 36));
	}

	[STAThread]
	private static void Main() => Application.Run(new MainForm());
}
