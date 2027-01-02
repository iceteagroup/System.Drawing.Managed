// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Imaging
{
	/// <summary>
	/// How a plate of a material looks that <see cref="ImageEffects.DrawSurface"/> draws: metal, wood, carbon fiber, leather,
	/// paper, stone, plastic, a soft or a holographic surface. All lengths are in the world units of the graphics.
	/// </summary>
	public abstract class SurfaceStyle
	{
		private protected static readonly Color None = Color.FromArgb(0, 255, 255, 255);

		private Color color;
		private float highlight = 0.85F;
		private float shadowRadius = 6F;

		private protected SurfaceStyle()
		{
		}

		/// <summary>Gets or sets the colour of the material; <see cref="Color.Empty"/> gives it its own. The alpha is not used.</summary>
		public Color Color
		{
			get => this.color.IsEmpty ? this.DefaultColor : this.color;
			set => this.color = value.IsEmpty ? value : Color.FromArgb(255, value);
		}

		/// <summary>Gets or sets the strength of the light on the material, from 0 to 1.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float Highlight
		{
			get => this.highlight;
			set => this.highlight = GlassStyle.Check(value, nameof(value));
		}

		/// <summary>Gets or sets the colour of the shadow; its alpha is the strength, and 0 draws none.</summary>
		public Color ShadowColor { get; set; } = Color.FromArgb(56, 0, 0, 20);

		/// <summary>Gets or sets the standard deviation of the blur of the shadow.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float ShadowRadius
		{
			get => this.shadowRadius;
			set => this.shadowRadius = GlassStyle.Check(value, nameof(value));
		}

		/// <summary>Gets or sets the offset of the shadow.</summary>
		public PointF ShadowOffset { get; set; } = new(0F, 3F);

		/// <summary>Gets how far around its bounds the material draws: its shadow.</summary>
		public float Margin
			=> this.ShadowColor.A == 0 ? 0F : (3F * this.shadowRadius) + 2F + Math.Max(Math.Abs(this.ShadowOffset.X), Math.Abs(this.ShadowOffset.Y));

		/// <summary>Gets whether white text is easier to read on the material than black text.</summary>
		public bool IsDark
		{
			get
			{
				static double Linear(byte value) => value <= 10 ? value / 3294.6 : Math.Pow(((value / 255.0) + 0.055) / 1.055, 2.4);
				Color c = this.Color;
				return (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B)) < 0.2;
			}
		}

		private protected abstract Color DefaultColor { get; }

		/// <summary>The light on the material, at most 1.</summary>
		private protected float Light => Math.Min(this.highlight, 1F);

		internal virtual void Draw(Graphics g, RectangleF bounds, float radius)
		{
			using GraphicsPath shape = Plate(bounds, radius);
			if (this.ShadowColor.A != 0)
			{
				ImageEffects.DropShadow(g, shape, this.ShadowColor, this.ShadowRadius, this.ShadowOffset);
			}

			this.Paint(g, shape, bounds, radius);
		}

		/// <summary>Paints the plate over its shadow.</summary>
		private protected abstract void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius);

		/// <summary>The colour, lighter (to white, 1) or darker (to black, -1).</summary>
		private protected static Color Lit(Color color, float amount)
		{
			float to = amount > 0F ? 255F : 0F, part = Math.Abs(amount);
			int Mix(int value) => (int)MathF.Round(value + ((to - value) * part));
			return Color.FromArgb(Mix(color.R), Mix(color.G), Mix(color.B));
		}

		private protected static Color White(float alpha) => Color.FromArgb((int)(Math.Min(Math.Max(alpha, 0F), 1F) * 255F), Color.White);

		private protected static Color Black(float alpha) => Color.FromArgb((int)(Math.Min(Math.Max(alpha, 0F), 1F) * 255F), Color.Black);

		private protected static GraphicsPath Plate(RectangleF bounds, float radius)
		{
			GraphicsPath path = new();
			bounds = new RectangleF(bounds.X, bounds.Y, Math.Max(bounds.Width, 0.1F), Math.Max(bounds.Height, 0.1F));
			radius = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2F);
			if (radius > 0F)
			{
				path.AddRoundedRectangle(bounds, new SizeF(2F * radius, 2F * radius));
			}
			else
			{
				path.AddRectangle(bounds);
			}

			return path;
		}

		/// <summary>Fills the shape from the top down, or at an angle.</summary>
		private protected static void Gradient(Graphics g, GraphicsPath shape, RectangleF bounds, float angle, float[] positions, Color[] colors)
		{
			using LinearGradientBrush brush = new(RectangleF.Inflate(bounds, 1F, 1F), Color.Empty, Color.Empty, angle);
			brush.InterpolationColors = new ColorBlend { Positions = positions, Colors = colors };
			g.FillPath(brush, shape);
		}

		/// <summary>A soft band of light across the plate.</summary>
		private protected static void Sheen(Graphics g, GraphicsPath shape, RectangleF bounds, float strength)
			=> Gradient(g, shape, bounds, 20F, [0F, 0.15F, 0.4F, 0.65F, 1F], [None, None, White(strength), None, None]);

		/// <summary>Fills the shape with a tile of a pattern, which starts at the corner of the plate.</summary>
		private protected static void Texture(Graphics g, GraphicsPath shape, RectangleF bounds, SurfaceTile tile)
		{
			lock (tile)
			{
				using TextureBrush brush = new(tile.Bitmap, WrapMode.Tile);
				brush.TranslateTransform(bounds.X, bounds.Y);
				brush.ScaleTransform(tile.Scale, tile.Scale);
				g.FillPath(brush, shape);
			}
		}

		/// <summary>A dark line around the plate and the light on its rim.</summary>
		private protected static void Rim(Graphics g, RectangleF bounds, float radius, float darkness, float top, float bottom)
		{
			using GraphicsPath edge = Plate(RectangleF.Inflate(bounds, -0.5F, -0.5F), radius - 0.5F);
			using Pen dark = new(Black(darkness));
			g.DrawPath(dark, edge);
			using GraphicsPath rim = Plate(RectangleF.Inflate(bounds, -1.5F, -1.5F), radius - 1.5F);
			using LinearGradientBrush light = new(RectangleF.Inflate(bounds, 1F, 1F), White(top), White(bottom), LinearGradientMode.Vertical);
			using Pen lit = new(light);
			g.DrawPath(lit, rim);
		}
	}
}
