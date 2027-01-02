// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Imaging
{
	/// <content>Metal, wood and other materials.</content>
	public static partial class ImageEffects
	{
		/// <summary>Draws a rounded plate of any material, with light on it and a shadow.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units; half of the height or more makes a capsule.</param>
		/// <param name="style">The material and how it looks.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawSurface(Graphics graphics, RectangleF bounds, float cornerRadius, SurfaceStyle style)
		{
			Arguments.ThrowIfNull(graphics);
			Arguments.ThrowIfNull(style);
			if (!(cornerRadius >= 0F))
			{
				throw new ArgumentOutOfRangeException(nameof(cornerRadius));
			}

			if (!(bounds.Width > 0F) || !(bounds.Height > 0F))
			{
				return;
			}

			GraphicsState state = graphics.Save();
			try
			{
				graphics.SmoothingMode = SmoothingMode.AntiAlias;
				graphics.CompositingMode = CompositingMode.SourceOver;
				style.Draw(graphics, bounds, cornerRadius);
			}
			finally
			{
				graphics.Restore(state);
			}
		}

		/// <summary>Draws a rounded plate of brushed or polished metal; steel by default.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawMetal(Graphics graphics, RectangleF bounds, float cornerRadius, MetalStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new MetalStyle());

		/// <summary>Draws a rounded plate of wood with its grain along it; oak by default.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawWood(Graphics graphics, RectangleF bounds, float cornerRadius, WoodStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new WoodStyle());

		/// <summary>Draws a rounded plate of woven carbon fiber under a clear coat.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawCarbonFiber(Graphics graphics, RectangleF bounds, float cornerRadius, CarbonFiberStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new CarbonFiberStyle());

		/// <summary>Draws a rounded plate of leather, with a seam on request; saddle brown by default.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawLeather(Graphics graphics, RectangleF bounds, float cornerRadius, LeatherStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new LeatherStyle());

		/// <summary>Draws a rounded plate of slightly rough, matte paper.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawPaper(Graphics graphics, RectangleF bounds, float cornerRadius, PaperStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new PaperStyle());

		/// <summary>Draws a rounded plate of marble, slate or concrete; white marble by default.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawStone(Graphics graphics, RectangleF bounds, float cornerRadius, StoneStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new StoneStyle());

		/// <summary>Draws a rounded plate of glossy or matte plastic; blue by default.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawPlastic(Graphics graphics, RectangleF bounds, float cornerRadius, PlasticStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new PlasticStyle());

		/// <summary>Draws a rounded plate of a soft surface of the colour of what it lies on, raised or pressed in.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawSoft(Graphics graphics, RectangleF bounds, float cornerRadius, SoftStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new SoftStyle());

		/// <summary>Draws a rounded plate of holographic foil that shines in all colours.</summary>
		/// <param name="graphics">The graphics to draw on.</param>
		/// <param name="bounds">The plate, in world coordinates.</param>
		/// <param name="cornerRadius">The radius of its corners, in world units.</param>
		/// <param name="style">How it looks; <see langword="null"/> for the default.</param>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="cornerRadius"/> is negative or not a number.</exception>
		public static void DrawHolographic(Graphics graphics, RectangleF bounds, float cornerRadius, HolographicStyle? style = null)
			=> DrawSurface(graphics, bounds, cornerRadius, style ?? new HolographicStyle());
	}
}
