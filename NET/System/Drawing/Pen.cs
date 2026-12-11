// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Numerics;

namespace System.Drawing
{
	/// <summary>
	/// Defines an object used to draw lines and curves. This class cannot be inherited.
	/// </summary>
	public sealed class Pen : MarshalByRefObject, ICloneable, IDisposable
	{
		private static readonly float[] Dot = [1f, 1f];
		private static readonly float[] Dash = [3f, 1f];
		private static readonly float[] DashDot = [3f, 1f, 1f, 1f];
		private static readonly float[] DashDotDot = [3f, 1f, 1f, 1f, 1f, 1f];

		private PenAlignment alignment;
		private Brush brush;
		private Color color;
		private float dashOffset;
		private float[] dashPattern = [];
		private DashStyle dashStyle;
		private DashCap dashCap;
		private LineCap startCap;
		private LineCap endCap;
		private LineJoin lineJoin;
		private Matrix transform;
		private float width;
		private float miterLimit = 10F;
		private float[] compoundArray = [];
		private CustomLineCap? customStartCap;
		private CustomLineCap? customEndCap;

		private bool immutable;
		private bool isDisposed;

		/// <summary>
		/// Initializes a new instance of the <see cref="Pen"/> class with the specified Brush.
		/// </summary>
		/// <param name="brush">A <see cref="Brush"/> that determines the characteristics of this <see cref="Pen"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="brush"/> is null.</exception>
		public Pen(Brush brush)
			: this(brush, 1F)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Pen"/> class with the specified Brush.
		/// </summary>
		/// <param name="color">A <see cref="Color"/> structure that indicates the color of this <see cref="Pen"/>.</param>
		public Pen(Color color)
			: this(color, 1F)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Pen"/> class with the specified.<see cref="Color"/>.
		/// </summary>
		/// <param name="brush">A <see cref="Brush"/> that determines the fill properties of this <see cref="Pen"/>.</param>
		/// <param name="width">The width of the <see cref="Pen"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="brush"/> is null.</exception>
		public Pen(Brush brush, float width)
		{
			Arguments.ThrowIfNull(brush);
			if (brush.IsDisposed)
			{
				throw new ArgumentException("Brush is disposed.");
			}

			this.width = width;
			this.brush = (Brush)brush.Clone();
			if (this.brush is SolidBrush solid)
			{
				this.color = solid.Color;
			}

			this.transform = new Matrix();
			this.immutable = false;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Pen"/> class with the specified.<see cref="Color"/>.
		/// </summary>
		/// <param name="color">The color of this pen.</param>
		/// <param name="width">The width of the <see cref="Pen"/>.</param>
		public Pen(Color color, float width)
		{
			this.color = color;
			this.width = width;
			this.brush = new SolidBrush(color);
			this.transform = new Matrix();
			this.immutable = false;
		}

		/// <summary>The brush this pen strokes with: the pen's own object, also for a stock pen (see <see cref="Brush"/>).</summary>
		internal Brush StrokeBrush => this.brush;

		internal Pen(Color color, bool immutable)
		{
			this.color = color;
			this.width = 1F;
			this.brush = new SolidBrush(color);
			this.transform = new Matrix();
			this.immutable = immutable;
			if (immutable)
			{
				// Stock pens (Pens, SystemPens) are created on every access and never disposed: their finalizers hold
				// no resource, and skipping them keeps a server's finalizer queue and Gen1 collections small.
				GC.SuppressFinalize(this.brush);
				GC.SuppressFinalize(this.transform);
				GC.SuppressFinalize(this);
			}
		}


		/// <summary>
		/// Gets or sets a <see cref="PenAlignment"/> that represents the alignment for this <see cref="Pen"/>.
		/// </summary>
		public PenAlignment Alignment
		{
			get => this.alignment;
			set
			{
				this.CheckImmutable();
				this.alignment = value;
			}
		}

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> that determines attributes of this <see cref="Pen"/>.
		/// </summary>
		public Brush Brush
		{
			// A stock pen (Pens, SystemPens) is one object for the whole process, and its own brush can be changed and
			// disposed: the caller gets a copy, as from GDI+, so that neither reaches the other users of the pen.
			get => this.immutable ? (Brush)this.brush.Clone() : this.brush;

			set
			{
				Arguments.ThrowIfNull(value);
				this.CheckImmutable();

				// GDI+ stores a copy of the brush, and a solid brush also sets the pen color.
				this.brush = (Brush)value.Clone();
				if (this.brush is SolidBrush solid)
				{
					this.color = solid.Color;
				}
			}
		}

		/// <summary>
		///  Gets or sets the color of this <see cref="Pen"/>.
		///  </summary>
		public Color Color
		{
			get
			{
				return this.color;
			}

			set
			{
				if (this.color != value)
				{
					this.CheckImmutable();
					this.color = value;

					// Setting the color turns the pen into a solid color pen (GDI+).
					this.brush = new SolidBrush(value);
				}
			}
		}

		/// <summary>
		/// Gets or sets the distance from the start of a line to the beginning of a dash pattern.
		/// </summary>
		public float DashOffset
		{
			get => this.dashOffset;
			set
			{
				if (this.dashOffset != value)
				{
					this.CheckImmutable();
					this.dashOffset = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets an array of custom dashes and spaces.
		/// </summary>
		/// <remarks>
		/// As in GDI+, the getter returns a copy and the setter copies the array: the pattern of a dash style is shared by
		/// every pen of the process, so changing the returned array must not change other pens (or other threads).
		/// </remarks>
		/// <exception cref="ArgumentException">The array is null or empty (GDI+ InvalidParameter).</exception>
		/// <exception cref="OutOfMemoryException">The pen is solid (.NET 8: System.Drawing.Common 8.0).</exception>
		/// <exception cref="InvalidOperationException">The pen is solid (.NET 9: System.Drawing.Common 9.0).</exception>
		public float[] DashPattern
		{
			get
			{
				if (this.dashPattern is not { Length: > 0 })
				{
					// A solid pen has no dashes: GDI+ reports a dash count of 0. System.Drawing.Common 8.0 then fails
					// with GDI+ OutOfMemory, 9.0 with InvalidOperationException (goldens strokes/dash-pattern-of-preset).
#if NET9_0_OR_GREATER
					throw new InvalidOperationException("The pen has no dash pattern: its DashStyle is Solid.");
#else
					throw new OutOfMemoryException("Out of memory.");
#endif
				}

				return (float[])this.dashPattern.Clone();
			}

			set
			{
				if (value is null || value.Length == 0)
				{
					throw new ArgumentException("Parameter is not valid.", nameof(value));
				}

				this.CheckImmutable();
				this.dashStyle = DashStyle.Custom;
				this.dashPattern = (float[])value.Clone();
			}
		}

		/// <summary>
		/// Gets or sets the style used for dashed lines drawn with this Pen.
		/// </summary>
		public DashStyle DashStyle
		{
			get => this.dashStyle;

			set
			{
				if (this.dashStyle != value)
				{
					this.CheckImmutable();
					this.dashStyle = value;
					switch (this.dashStyle)
					{
						case DashStyle.Dash:
							this.dashPattern = Dash;
							break;
						case DashStyle.DashDot:
							this.dashPattern = DashDot;
							break;
						case DashStyle.DashDotDot:
							this.dashPattern = DashDotDot;
							break;
						case DashStyle.Dot:
							this.dashPattern = Dot;
							break;
						case DashStyle.Solid:
							this.dashPattern = [];
							break;
						case DashStyle.Custom:
						default:
							break;
					}
				}
			}
		}

		/// <summary>
		/// Gets or sets the cap style used at the end of the dashes that make up dashed lines drawn with this <see cref="Pen"/>.
		/// </summary>
		/// <exception cref="InvalidEnumArgumentException">The specified value is not a member of <see cref="Drawing2D.DashCap"/>.</exception>
		public DashCap DashCap
		{
			get => this.dashCap;
			set
			{
				if (value is not (DashCap.Flat or DashCap.Round or DashCap.Triangle))
				{
					throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DashCap));
				}

				if (this.dashCap != value)
				{
					this.CheckImmutable();
					this.dashCap = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets the cap style used at the beginning of lines drawn with this <see cref="Pen"/>.
		/// </summary>
		public LineCap StartCap
		{
			get => this.startCap;
			set
			{
				if (this.startCap != value)
				{
					this.CheckImmutable();
					this.startCap = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets the cap style used at the end of lines drawn with this <see cref="Pen"/>.
		/// </summary>
		public LineCap EndCap
		{
			get
			{
				return this.endCap;
			}

			set
			{
				if (this.endCap != value)
				{
					this.CheckImmutable();
					this.endCap = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets the join style for the ends of two overlapping lines drawn with this <see cref="Pen"/>.
		/// </summary>
		public LineJoin LineJoin
		{
			get
			{
				return this.lineJoin;
			}

			set
			{
				if (this.lineJoin != value)
				{
					this.CheckImmutable();
					this.lineJoin = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets the limit of the thickness of the join on a mitered corner.
		/// </summary>
		public float MiterLimit
		{
			get => this.miterLimit;
			set
			{
				// GDI+ clamps the miter limit to 1.
				value = Math.Max(1F, value);
				if (this.miterLimit != value)
				{
					this.CheckImmutable();
					this.miterLimit = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets a copy of the geometric transformation for this <see cref="Pen"/>.
		/// </summary>
		public Matrix Transform
		{
			get => new(this.transform.MatrixElements);
			set
			{
				Arguments.ThrowIfNull(value);
				this.CheckImmutable();
				if (!value.IsInvertible)
				{
					throw new ArgumentException("Parameter is not valid.");
				}

				this.transform = new Matrix(value.MatrixElements);
			}
		}

		/// <summary>
		/// Gets or sets the width of this <see cref="Pen"/>, in units of the <see cref="Graphics"/> object used for drawing.
		/// </summary>
		public float Width
		{
			get
			{
				return this.width;
			}

			set
			{
				if (this.width != value)
				{
					this.CheckImmutable();
					this.width = value;
				}
			}
		}

		/// <summary>Gets the custom start cap (not a copy), or <see langword="null"/>.</summary>
		internal CustomLineCap? CustomStartCapOrNull => this.startCap == LineCap.Custom ? this.customStartCap : null;

		/// <summary>Gets the custom end cap (not a copy), or <see langword="null"/>.</summary>
		internal CustomLineCap? CustomEndCapOrNull => this.endCap == LineCap.Custom ? this.customEndCap : null;

		/// <summary>Gets the compound array (not a copy), empty when the pen is not compound.</summary>
		internal float[] CompoundArrayOrEmpty => this.compoundArray;

		/// <summary>Gets the dash pattern (not a copy), empty for a solid pen.</summary>
		internal float[] DashPatternOrEmpty => this.dashPattern ?? [];

		/// <summary>Gets the transform elements of the pen.</summary>
		internal System.Numerics.Matrix3x2 TransformElements => this.transform.MatrixElements;

		/// <summary>
		///  Gets the style of lines drawn with this <see cref="Pen"/>.
		/// </summary>
		public PenType PenType => (PenType)this.brush.BrushType;

		/// <summary>
		/// Gets or sets an array of values that specifies a compound pen. A compound pen draws a compound line made up
		/// of parallel lines and spaces.
		/// </summary>
		/// <remarks>
		/// The values are increasing positions from 0 to 1 across the width of the pen, in pairs: each pair is a line.
		/// </remarks>
		/// <exception cref="ArgumentException">The array has fewer than two or an odd number of values, or values that
		/// are not increasing between 0 and 1.</exception>
		public float[] CompoundArray
		{
			get => (float[])this.compoundArray.Clone();
			set
			{
				Arguments.ThrowIfNull(value);
				this.CheckImmutable();
				if (value.Length < 2 || value.Length % 2 != 0)
				{
					throw new ArgumentException("Parameter is not valid.");
				}

				for (int i = 0; i < value.Length; i++)
				{
					if (!(value[i] >= 0F && value[i] <= 1F) || (i > 0 && value[i] < value[i - 1]))
					{
						throw new ArgumentException("Parameter is not valid.");
					}
				}

				this.compoundArray = (float[])value.Clone();
			}
		}

		/// <summary>
		/// Gets or sets a custom cap to use at the beginning of lines drawn with this <see cref="Pen"/>.
		/// </summary>
		/// <remarks>Setting a custom cap sets <see cref="StartCap"/> to <see cref="LineCap.Custom"/>.</remarks>
		public CustomLineCap CustomStartCap
		{
			get => (CustomLineCap?)this.customStartCap?.Clone() ?? throw new ArgumentException("Parameter is not valid.");
			set
			{
				Arguments.ThrowIfNull(value);
				this.CheckImmutable();
				this.customStartCap = (CustomLineCap)value.Clone();
				this.startCap = LineCap.Custom;
			}
		}

		/// <summary>
		/// Gets or sets a custom cap to use at the end of lines drawn with this <see cref="Pen"/>.
		/// </summary>
		/// <remarks>Setting a custom cap sets <see cref="EndCap"/> to <see cref="LineCap.Custom"/>.</remarks>
		public CustomLineCap CustomEndCap
		{
			get => (CustomLineCap?)this.customEndCap?.Clone() ?? throw new ArgumentException("Parameter is not valid.");
			set
			{
				Arguments.ThrowIfNull(value);
				this.CheckImmutable();
				this.customEndCap = (CustomLineCap)value.Clone();
				this.endCap = LineCap.Custom;
			}
		}

		/// <summary>
		/// Sets the values that determine the style of cap used to end lines drawn by this <see cref="Pen"/>.
		/// </summary>
		/// <param name="startCap">A <see cref="LineCap"/> that represents the cap style to use at the beginning of lines drawn with this <see cref="Pen"/>.</param>
		/// <param name="endCap">A <see cref="LineCap"/> that represents the cap style to use at the end of lines drawn with this <see cref="Pen"/>.</param>
		/// <param name="dashCap">A <see cref="Drawing2D.DashCap"/> that represents the cap style to use at the beginning or end of dashed lines drawn with this <see cref="Pen"/>.</param>
		public void SetLineCap(LineCap startCap, LineCap endCap, DashCap dashCap)
		{
			this.CheckImmutable();
			this.StartCap = startCap;
			this.EndCap = endCap;
			this.DashCap = dashCap;
		}

		/// <inheritdoc/>
		/// <remarks>The copy is always mutable, also when this pen is a stock pen (GDI+ clones are not immutable).</remarks>
		public object Clone()
		{
			return new Pen(this.brush, this.width)
			{
				Alignment = this.Alignment,
				color = this.color,
				dashOffset = this.dashOffset,
				dashPattern = this.dashPattern,
				dashStyle = this.dashStyle,
				dashCap = this.dashCap,
				startCap = this.startCap,
				endCap = this.endCap,
				lineJoin = this.lineJoin,
				miterLimit = this.miterLimit,
				transform = new Matrix(this.transform.MatrixElements),
				compoundArray = this.compoundArray,
				customStartCap = (CustomLineCap?)this.customStartCap?.Clone(),
				customEndCap = (CustomLineCap?)this.customEndCap?.Clone()
			};
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			this.Dispose(true);
			GC.SuppressFinalize(this);
		}

		private void Dispose(bool disposing)
		{
			if (this.isDisposed)
			{
				return;
			}

			if (!disposing)
			{
				// The finalizer of a stock pen must not throw.
				this.immutable = false;
			}
			else if (this.immutable)
			{
				// GDI+ (System.Drawing.Common) refuses to dispose a stock pen.
				throw GdiPlusStatus.ImmutableObject("Pen");
			}

			this.isDisposed = true;
		}

		/// <summary>
		/// Multiplies the transformation matrix for this <see cref="Pen"/> by the specified <see cref="Matrix"/>.
		/// </summary>
		/// <param name="matrix">The <see cref="Matrix"/> by which to multiply the transformation matrix.</param>
		public void MultiplyTransform(Matrix matrix)
			=> this.MultiplyTransform(matrix, MatrixOrder.Prepend);

		/// <summary>
		/// Multiplies the transformation matrix for this <see cref="Pen"/> by the specified <see cref="Matrix"/> in the
		/// specified order.
		/// </summary>
		/// <param name="matrix">The <see cref="Matrix"/> by which to multiply the transformation matrix.</param>
		/// <param name="order">The order in which to perform the multiplication operation.</param>
		public void MultiplyTransform(Matrix matrix, MatrixOrder order)
		{
			Arguments.ThrowIfNull(matrix);
			if (!matrix.IsInvertible)
			{
				throw new ArgumentException("Parameter is not valid.");
			}

			this.CheckImmutable();
			this.transform.Multiply(matrix, order);
		}

		/// <summary>
		/// Resets the geometric transformation matrix for this <see cref="Pen"/> to identity.
		/// </summary>
		public void ResetTransform()
		{
			this.CheckImmutable();
			this.transform.Reset();
		}

		/// <summary>
		/// Rotates the local geometric transformation by the specified angle.
		/// </summary>
		/// <param name="angle">The angle of rotation, in degrees.</param>
		public void RotateTransform(float angle)
			=> this.RotateTransform(angle, MatrixOrder.Prepend);

		/// <summary>
		/// Rotates the local geometric transformation by the specified angle in the specified order.
		/// </summary>
		/// <param name="angle">The angle of rotation, in degrees.</param>
		/// <param name="order">Whether to append or prepend the rotation matrix.</param>
		public void RotateTransform(float angle, MatrixOrder order)
		{
			this.CheckImmutable();
			this.transform.Rotate(angle, order);
		}

		/// <summary>
		/// Scales the local geometric transformation by the specified factors.
		/// </summary>
		/// <param name="sx">The factor by which to scale the transformation in the x-axis direction.</param>
		/// <param name="sy">The factor by which to scale the transformation in the y-axis direction.</param>
		public void ScaleTransform(float sx, float sy)
			=> this.ScaleTransform(sx, sy, MatrixOrder.Prepend);

		/// <summary>
		/// Scales the local geometric transformation by the specified factors in the specified order.
		/// </summary>
		/// <param name="sx">The factor by which to scale the transformation in the x-axis direction.</param>
		/// <param name="sy">The factor by which to scale the transformation in the y-axis direction.</param>
		/// <param name="order">Whether to append or prepend the scaling matrix.</param>
		public void ScaleTransform(float sx, float sy, MatrixOrder order)
		{
			this.CheckImmutable();
			this.transform.Scale(sx, sy, order);
		}

		/// <summary>
		/// Translates the local geometric transformation by the specified dimensions.
		/// </summary>
		/// <param name="dx">The value of the translation in x.</param>
		/// <param name="dy">The value of the translation in y.</param>
		public void TranslateTransform(float dx, float dy)
			=> this.TranslateTransform(dx, dy, MatrixOrder.Prepend);

		/// <summary>
		/// Translates the local geometric transformation by the specified dimensions in the specified order.
		/// </summary>
		/// <param name="dx">The value of the translation in x.</param>
		/// <param name="dy">The value of the translation in y.</param>
		/// <param name="order">The order (prepend or append) in which to apply the translation.</param>
		public void TranslateTransform(float dx, float dy, MatrixOrder order)
		{
			this.CheckImmutable();
			this.transform.Translate(dx, dy, order);
		}

		/// <summary>
		/// Fills <paramref name="description"/> with the geometry of this pen for the engine stroker.
		/// </summary>
		/// <param name="description">The description to fill (owned by the caller, e.g. one per <see cref="Graphics"/>).</param>
		internal void FillDescription(PenDescription description)
		{
			description.Width = this.width;
			description.LineJoin = (JoinStyle)this.lineJoin;
			description.MiterLimit = this.miterLimit;
			description.StartCap = (CapStyle)this.startCap;
			description.EndCap = (CapStyle)this.endCap;
			description.CustomStartCap = this.startCap == LineCap.Custom ? this.customStartCap?.GetDescription() : null;
			description.CustomEndCap = this.endCap == LineCap.Custom ? this.customEndCap?.GetDescription() : null;
			description.DashCap = (DashCapStyle)this.dashCap;
			description.DashStyle = this.dashStyle == DashStyle.Custom ? DashPatternStyle.Custom : (DashPatternStyle)this.dashStyle;
			description.DashPattern = this.dashStyle == DashStyle.Custom ? this.dashPattern : null;
			description.DashOffset = this.dashOffset;
			description.CompoundArray = this.compoundArray.Length >= 2 ? this.compoundArray : null;
			description.Alignment = (PenAlign)this.alignment;
			description.Transform = this.transform.MatrixElements;
		}

		private void CheckImmutable()
		{
			if (!this.immutable)
			{
				return;
			}

			throw GdiPlusStatus.ImmutableObject("Pen");
		}
	}
}
