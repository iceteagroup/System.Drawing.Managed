// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging
{
	/// <summary>
	/// How a piece of glass looks that <see cref="ImageEffects.DrawGlass"/> lays over a picture. All lengths are in the world
	/// units of the graphics.
	/// </summary>
	public sealed class GlassStyle
	{
		private float blurRadius = 3F;
		private float edgeWidth = 15F;
		private float refraction = 26F;
		private float saturation = 1.35F;
		private float highlight = 0.85F;
		private float shadowRadius = 8F;

		/// <summary>Gets a new style for dark symbols, over something bright.</summary>
		public static GlassStyle Light => new() { Tint = Color.FromArgb(118, 251, 252, 255) };

		/// <summary>Gets a new style for white symbols, over something dark.</summary>
		public static GlassStyle Dark => new() { Tint = Color.FromArgb(84, 42, 48, 64) };

		/// <summary>Gets or sets the standard deviation of the blur of what is behind the glass. 0 is clear glass.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float BlurRadius
		{
			get => this.blurRadius;
			set => this.blurRadius = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the width of the rounded edge, which bends the picture.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float EdgeWidth
		{
			get => this.edgeWidth;
			set => this.edgeWidth = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the thickness of the glass: the thicker, the further the edge bends the picture. 0 does not bend it.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float Refraction
		{
			get => this.refraction;
			set => this.refraction = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the colour of the glass; its alpha is the strength. An alpha of 255 hides what is behind.</summary>
		public Color Tint { get; set; } = Color.FromArgb(118, 251, 252, 255);

		/// <summary>Gets or sets the saturation of what is behind the glass: 1 keeps it, 0 is gray.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float Saturation
		{
			get => this.saturation;
			set => this.saturation = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the strength of the light on the rim, from 0 to 1. It comes from the upper left.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float Highlight
		{
			get => this.highlight;
			set => this.highlight = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the colour of the shadow; its alpha is the strength, and 0 draws none.</summary>
		public Color ShadowColor { get; set; } = Color.FromArgb(56, 0, 0, 20);

		/// <summary>Gets or sets the standard deviation of the blur of the shadow.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
		public float ShadowRadius
		{
			get => this.shadowRadius;
			set => this.shadowRadius = Check(value, nameof(value));
		}

		/// <summary>Gets or sets the offset of the shadow.</summary>
		public PointF ShadowOffset { get; set; } = new(0F, 4F);

		/// <summary>
		/// Gets how far around its bounds the glass reads the picture or draws: what changes there changes the glass, so a
		/// window that redraws only parts of itself includes this margin.
		/// </summary>
		public float Margin
			=> Math.Max(
				(3F * this.blurRadius) + 2F,
				this.ShadowColor.A == 0 ? 0F : (3F * this.shadowRadius) + 2F + Math.Max(Math.Abs(this.ShadowOffset.X), Math.Abs(this.ShadowOffset.Y)));

		private static float Check(float value, string name) => value >= 0F && !float.IsPositiveInfinity(value) ? value : throw new ArgumentOutOfRangeException(name);
	}
}
