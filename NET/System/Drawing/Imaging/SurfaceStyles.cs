// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Imaging
{
	/// <summary>A plate of metal, brushed or polished; steel by default.</summary>
	public sealed class MetalStyle : SurfaceStyle
	{
		/// <summary>
		/// Gets or sets whether the metal is polished, with the reflection of a horizon, and not brushed, with fine horizontal
		/// scratches and a soft light.
		/// </summary>
		public bool Polished { get; set; }

		private protected override Color DefaultColor => Color.FromArgb(196, 200, 206);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			if (this.Polished)
			{
				Gradient(g, shape, bounds, 90F, [0F, 0.3F, 0.49F, 0.51F, 1F], [Lit(color, 0.55F * light), Lit(color, 0.18F * light), Lit(color, 0.05F), Lit(color, -0.14F), Lit(color, 0.22F * light)]);
			}
			else
			{
				Gradient(g, shape, bounds, 90F, [0F, 0.35F, 1F], [Lit(color, 0.22F * light), color, Lit(color, -0.1F)]);
				Texture(g, shape, bounds, SurfaceTile.Brushed);

				// The light lies across the grain.
				Sheen(g, shape, bounds, 0.275F * light);
			}

			Rim(g, bounds, radius, 0.275F, 0.824F * light, 0.157F * light);
		}
	}

	/// <summary>A board of wood with its grain along it; oak by default.</summary>
	public sealed class WoodStyle : SurfaceStyle
	{
		private protected override Color DefaultColor => Color.FromArgb(200, 152, 100);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			Gradient(g, shape, bounds, 90F, [0F, 0.4F, 1F], [Lit(color, 0.1F * light), color, Lit(color, -0.1F)]);
			Texture(g, shape, bounds, SurfaceTile.Wood);
			Sheen(g, shape, bounds, 0.12F * light);
			Rim(g, bounds, radius, 0.35F, 0.4F * light, 0.06F * light);
		}
	}

	/// <summary>Woven carbon fiber under a clear coat; dark gray by default.</summary>
	public sealed class CarbonFiberStyle : SurfaceStyle
	{
		private protected override Color DefaultColor => Color.FromArgb(44, 47, 52);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			Gradient(g, shape, bounds, 90F, [0F, 1F], [Lit(color, 0.08F * light), Lit(color, -0.12F)]);
			Texture(g, shape, bounds, this.IsDark ? SurfaceTile.Carbon : SurfaceTile.LightCarbon);

			// The clear coat reflects a window.
			Gradient(g, shape, bounds, 62F, [0F, 0.3F, 0.46F, 0.47F, 1F], [White(0.2F * light), White(0.05F * light), White(0.13F * light), None, None]);
			Rim(g, bounds, radius, 0.5F, 0.5F * light, 0.1F * light);
		}
	}

	/// <summary>Leather with a fine grain, and a seam along its edge on request; saddle brown by default.</summary>
	public sealed class LeatherStyle : SurfaceStyle
	{
		/// <summary>Gets or sets whether a seam runs along the edge.</summary>
		public bool Stitched { get; set; }

		private protected override Color DefaultColor => Color.FromArgb(150, 88, 52);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			Gradient(g, shape, bounds, 90F, [0F, 0.4F, 1F], [Lit(color, 0.1F * light), color, Lit(color, -0.14F)]);
			Texture(g, shape, bounds, SurfaceTile.Leather);
			Sheen(g, shape, bounds, 0.1F * light);

			// The edge is rounded off.
			for (int i = 0; i < 3; i++)
			{
				using GraphicsPath round = Plate(RectangleF.Inflate(bounds, -i - 0.5F, -i - 0.5F), radius - i - 0.5F);
				using Pen dark = new(Black(0.24F - (0.07F * i)));
				g.DrawPath(dark, round);
			}

			const float Inset = 7F;
			if (!this.Stitched || Math.Min(bounds.Width, bounds.Height) < 4F * Inset)
			{
				return;
			}

			using GraphicsPath seam = Plate(RectangleF.Inflate(bounds, -Inset, -Inset), Math.Max(radius - Inset, 2F));
			using Pen groove = new(Black(0.28F), 3F);
			g.DrawPath(groove, seam);
			using GraphicsPath lower = Plate(new RectangleF(bounds.X + Inset, bounds.Y + Inset + 0.7F, bounds.Width - (2F * Inset), bounds.Height - (2F * Inset)), Math.Max(radius - Inset, 2F));
			float[] stitches = [3.6F, 2.2F];
			using Pen under = new(Black(0.4F), 1.7F) { DashPattern = stitches };
			g.DrawPath(under, lower);
			using Pen thread = new(Lit(color, 0.62F), 1.7F) { DashPattern = stitches };
			g.DrawPath(thread, seam);
		}
	}

	/// <summary>A sheet of slightly rough, matte paper; warm white by default.</summary>
	public sealed class PaperStyle : SurfaceStyle
	{
		/// <summary>Initializes a new instance of the <see cref="PaperStyle"/> class.</summary>
		public PaperStyle()
		{
			this.ShadowRadius = 4F;
			this.ShadowOffset = new PointF(0F, 2F);
		}

		private protected override Color DefaultColor => Color.FromArgb(250, 246, 237);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			using (SolidBrush body = new(this.Color))
			{
				g.FillPath(body, shape);
			}

			Texture(g, shape, bounds, SurfaceTile.Paper);
			Rim(g, bounds, radius, 0.1F, 0.6F * this.Light, 0.2F * this.Light);
		}
	}

	/// <summary>The stone of a <see cref="StoneStyle"/>.</summary>
	public enum StonePattern
	{
		/// <summary>Polished, with veins; white by default.</summary>
		Marble,

		/// <summary>Split, with fine layers; dark gray by default.</summary>
		Slate,

		/// <summary>Cast, with pores and stains; gray by default.</summary>
		Concrete,
	}

	/// <summary>A slab of marble, slate or concrete.</summary>
	public sealed class StoneStyle : SurfaceStyle
	{
		private StonePattern pattern;

		/// <summary>Gets or sets which stone it is.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration.</exception>
		public StonePattern Pattern
		{
			get => this.pattern;
			set => this.pattern = value is >= StonePattern.Marble and <= StonePattern.Concrete ? value : throw new ArgumentOutOfRangeException(nameof(value));
		}

		private protected override Color DefaultColor => this.pattern switch
		{
			StonePattern.Slate => Color.FromArgb(72, 80, 89),
			StonePattern.Concrete => Color.FromArgb(182, 181, 177),
			_ => Color.FromArgb(240, 239, 237),
		};

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			bool marble = this.pattern == StonePattern.Marble;
			Gradient(g, shape, bounds, 90F, [0F, 1F], [Lit(color, 0.06F * light), Lit(color, -0.07F)]);
			Texture(g, shape, bounds, this.pattern switch { StonePattern.Slate => SurfaceTile.Slate, StonePattern.Concrete => SurfaceTile.Concrete, _ => this.IsDark ? SurfaceTile.DarkMarble : SurfaceTile.Marble });
			if (marble)
			{
				Sheen(g, shape, bounds, (this.IsDark ? 0.14F : 0.35F) * light);
			}

			Rim(g, bounds, radius, 0.22F, (marble ? 0.9F : 0.35F) * light, 0.08F * light);
		}
	}

	/// <summary>A piece of glossy or matte plastic; blue by default.</summary>
	public sealed class PlasticStyle : SurfaceStyle
	{
		/// <summary>Gets or sets whether it is matte, without a reflection.</summary>
		public bool Matte { get; set; }

		private protected override Color DefaultColor => Color.FromArgb(36, 112, 224);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			if (this.Matte)
			{
				Gradient(g, shape, bounds, 90F, [0F, 0.5F, 1F], [Lit(color, 0.14F * light), color, Lit(color, -0.12F)]);
				Rim(g, bounds, radius, 0.2F, 0.35F * light, 0F);
				return;
			}

			// Light shines through at the bottom, and a lamp is reflected at the top.
			Gradient(g, shape, bounds, 90F, [0F, 0.45F, 1F], [Lit(color, 0.1F * light), Lit(color, -0.1F), Lit(color, 0.24F * light)]);
			float inset = Math.Min(3F, Math.Min(bounds.Width, bounds.Height) / 8F), height = Math.Min(bounds.Height * 0.46F, 34F);
			RectangleF lamp = new(bounds.X + inset, bounds.Y + inset, bounds.Width - (2F * inset), height - inset);
			if (lamp.Width > 0F && lamp.Height > 0F)
			{
				using GraphicsPath reflection = Plate(lamp, radius - inset);
				Gradient(g, reflection, lamp, 90F, [0F, 1F], [White((this.IsDark ? 0.55F : 0.72F) * light), White(0.08F * light)]);
			}

			Rim(g, bounds, radius, 0.28F, 0.5F * light, 0.45F * light);
		}
	}

	/// <summary>
	/// A soft surface of the colour of what it lies on, raised or pressed in: only light from the upper left and shadow at
	/// the lower right show it. Set <see cref="SurfaceStyle.Color"/> to the colour of the background.
	/// </summary>
	public sealed class SoftStyle : SurfaceStyle
	{
		/// <summary>Initializes a new instance of the <see cref="SoftStyle"/> class.</summary>
		public SoftStyle()
		{
			this.ShadowColor = Color.FromArgb(64, 20, 30, 60);
			this.ShadowOffset = new PointF(5F, 5F);
		}

		/// <summary>Gets or sets whether it is pressed in, and not raised.</summary>
		public bool Pressed { get; set; }

		private protected override Color DefaultColor => Color.FromArgb(232, 236, 242);

		// White on white shows nothing, and is too much on a dark color.
		private Color Glow => White((this.IsDark ? 0.09F : 0.95F) * this.Light);

		internal override void Draw(Graphics g, RectangleF bounds, float radius)
		{
			using GraphicsPath shape = Plate(bounds, radius);
			PointF back = new(-this.ShadowOffset.X, -this.ShadowOffset.Y);
			if (!this.Pressed && this.ShadowColor.A != 0)
			{
				ImageEffects.DropShadow(g, shape, this.Glow, this.ShadowRadius, back);
				ImageEffects.DropShadow(g, shape, this.Shade, this.ShadowRadius, this.ShadowOffset);
			}

			this.Paint(g, shape, bounds, radius);
			if (this.Pressed && this.ShadowColor.A != 0)
			{
				// The shadow of everything around the plate falls into it.
				GraphicsState state = g.Save();
				g.SetClip(shape, CombineMode.Intersect);
				using GraphicsPath around = new(FillMode.Alternate);
				around.AddRectangle(RectangleF.Inflate(bounds, this.Margin * 2F, this.Margin * 2F));
				around.AddPath(shape, false);
				ImageEffects.DropShadow(g, around, this.Glow, this.ShadowRadius * 0.7F, new PointF(back.X * 0.7F, back.Y * 0.7F));
				ImageEffects.DropShadow(g, around, this.Shade, this.ShadowRadius * 0.7F, new PointF(this.ShadowOffset.X * 0.7F, this.ShadowOffset.Y * 0.7F));
				g.Restore(state);
			}
		}

		private Color Shade => this.IsDark ? Color.FromArgb(Math.Min(255, this.ShadowColor.A * 2), this.ShadowColor) : this.ShadowColor;

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			if (this.Pressed)
			{
				using SolidBrush body = new(color);
				g.FillPath(body, shape);
			}
			else
			{
				float light = this.Light;
				Gradient(g, shape, bounds, 45F, [0F, 1F], [Lit(color, (this.IsDark ? 0.05F : 0.3F) * light), Lit(color, -0.03F)]);
			}
		}
	}

	/// <summary>A holographic foil that shines in all colours; silver by default.</summary>
	public sealed class HolographicStyle : SurfaceStyle
	{
		private protected override Color DefaultColor => Color.FromArgb(214, 218, 228);

		private protected override void Paint(Graphics g, GraphicsPath shape, RectangleF bounds, float radius)
		{
			Color color = this.Color;
			float light = this.Light;
			Gradient(g, shape, bounds, 90F, [0F, 0.5F, 1F], [Lit(color, 0.3F * light), color, Lit(color, 0.1F * light)]);

			// Less of it where the text is white.
			int strength = this.IsDark ? 88 : 118;
			Color Hue(int rgb) => Color.FromArgb(strength, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
			Gradient(
				g,
				shape,
				bounds,
				32F,
				[0F, 0.14F, 0.28F, 0.42F, 0.56F, 0.7F, 0.85F, 1F],
				[Hue(0xFF7AC8), Hue(0xFFC46B), Hue(0xF4F77A), Hue(0x74F2B0), Hue(0x66D4FF), Hue(0x8C8CFF), Hue(0xE07CFF), Hue(0xFF8AB0)]);
			Texture(g, shape, bounds, SurfaceTile.Foil);

			// Streaks of light cross the colours.
			light *= this.IsDark ? 0.5F : 1F;
			Gradient(g, shape, bounds, 118F, [0F, 0.18F, 0.26F, 0.34F, 0.58F, 0.64F, 0.7F, 1F], [None, None, White(0.55F * light), None, None, White(0.38F * light), None, None]);
			Rim(g, bounds, radius, 0.2F, 0.9F * light, 0.5F * light);
		}
	}
}
