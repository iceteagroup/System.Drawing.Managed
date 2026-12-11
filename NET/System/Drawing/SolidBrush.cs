// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Paint;
using System.Numerics;

namespace System.Drawing
{
	/// <summary>
	/// Defines a brush made up of a single color. Brushes are
	/// used to fill graphics shapes such as rectangles, ellipses, pies, polygons, and paths.
	/// </summary>
	public sealed class SolidBrush : Brush
	{
		private Color color;

		/// <summary>
		/// Initializes a new instance of the <see cref="SolidBrush"/> class.
		/// </summary>
		/// <param name="color">A <see cref="Color"/> structure that represents the color of this brush.</param>
		public SolidBrush(Color color)
			: this(color, false)
		{
		}

		internal SolidBrush(Color color, bool immutable)
			: base(BrushType.SolidColor, immutable)
		{
			this.color = color;
			if (immutable)
			{
				// Stock brushes (Brushes) are created on every access and never disposed: their finalizer holds no
				// resource, and skipping it keeps a server's finalizer queue and Gen1 collections small.
				GC.SuppressFinalize(this);
			}
		}

		/// <summary>
		/// Gets or sets the color of this <see cref="SolidBrush"/> object.
		/// </summary>
		public Color Color
		{
			get => this.color;

			set
			{
				this.CheckImmutable();
				if (this.color != value)
				{
					this.color = value;
				}
			}
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing) => base.Dispose(disposing);

		/// <inheritdoc/>
		/// <remarks>The copy is always mutable, also when this brush is a stock brush (GDI+ clones are not immutable).</remarks>
		public override object Clone()
			=> new SolidBrush(Color.FromArgb(this.Color.ToArgb()), false);

		/// <inheritdoc/>
		internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
		{
			solidArgb = (uint)this.color.ToArgb();
			return null;
		}
	}
}
