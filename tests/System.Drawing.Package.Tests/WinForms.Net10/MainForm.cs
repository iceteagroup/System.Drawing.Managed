// Copyright (c) Ice Tea Group LLC.

extern alias sdc;
extern alias sdm;

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PackageScenarios;

/// <summary>A form drawn with SDM objects.</summary>
public partial class MainForm : Form
{
	private readonly Bitmap tile;

	/// <summary>Initializes a new instance of the <see cref="MainForm"/> class.</summary>
	public MainForm()
	{
		this.InitializeComponent();

		this.tile = new Bitmap(32, 32);
		using (Graphics g = Graphics.FromImage(this.tile))
		using (Font font = new("Arial", 10, FontStyle.Bold))
		using (Pen pen = new(Color.Red, 2))
		using (StringFormat format = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.Clear(Color.White);
			g.DrawEllipse(pen, 2, 2, 28, 28);
			g.FillRectangle(Brushes.Blue, new Rectangle(12, 12, 8, 8));
			g.DrawString("A", font, Brushes.Black, new RectangleF(0, 0, 32, 32), format);

			// Plain names are SDM's.
			Graphics graphics = g;
			Font sdmFont = font;
			Pen sdmPen = pen;
			Brush brush = Brushes.Black;
			StringFormat sdmFormat = format;
			Exactly.Is<sdm::System.Drawing.Graphics>(ref graphics);
			Exactly.Is<sdm::System.Drawing.Font>(ref sdmFont);
			Exactly.Is<sdm::System.Drawing.Pen>(ref sdmPen);
			Exactly.Is<sdm::System.Drawing.Brush>(ref brush);
			Exactly.Is<sdm::System.Drawing.StringFormat>(ref sdmFormat);
		}

		Bitmap bitmap = this.tile;
		Exactly.Is<sdm::System.Drawing.Bitmap>(ref bitmap);

		// The structs are System.Drawing.Primitives', shared by SDM and Windows Forms.
		Point location = this.Location;
		Size size = this.ClientSize;
		Color color = this.BackColor;
		Exactly.Is<Point>(ref location);
		Exactly.Is<Size>(ref size);
		Exactly.Is<Color>(ref color);

		// SDM objects into Windows Forms properties: the implicit casts to System.Drawing.Common.
		this.pictureBox1.Image = this.tile;
		this.Font = new Font("Segoe UI", 9F);
		this.label1.Font = new Font("Arial", 12, FontStyle.Italic);

		// Windows Forms' objects are System.Drawing.Common's: var, the alias, or a cast back to SDM.
		var fromWinForms = this.pictureBox1.Image;
		Exactly.Is<sdc::System.Drawing.Image>(ref fromWinForms);
		sdc::System.Drawing.Font controlFont = this.Font;
		Font backToSdm = controlFont;
		Exactly.Is<sdm::System.Drawing.Font>(ref backToSdm);

		this.Paint += this.OnFormPaint;

		if (typeof(Bitmap).Assembly.GetName().Name != "System.Drawing.Managed")
		{
			throw new InvalidOperationException("Bitmap is not SDM's: " + typeof(Bitmap).AssemblyQualifiedName);
		}
	}

	private void OnFormPaint(object? sender, PaintEventArgs e)
	{
		// e.Graphics is System.Drawing.Common's Graphics: SDM images convert to its Image.
		var graphics = e.Graphics;
		Exactly.Is<sdc::System.Drawing.Graphics>(ref graphics);
		graphics.DrawImage(this.tile, 10, 10);
		graphics.DrawImage(this.tile, new Rectangle(50, 10, 64, 64));

		// Its pens and brushes are System.Drawing.Common's too.
		graphics.DrawRectangle(sdc::System.Drawing.Pens.Red, new Rectangle(8, 8, 36, 36));
	}
}
