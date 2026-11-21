// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents an adjustable arrow-shaped line cap. This class cannot be inherited.
/// </summary>
public sealed class AdjustableArrowCap : CustomLineCap
{
	private float width;
	private float height;
	private float middleInset;
	private bool filled;

	/// <summary>
	/// Initializes a new instance of the <see cref="AdjustableArrowCap"/> class with the specified width and height.
	/// The arrow end caps created with this constructor are always filled.
	/// </summary>
	/// <param name="width">The width of the arrow.</param>
	/// <param name="height">The height of the arrow.</param>
	public AdjustableArrowCap(float width, float height)
		: this(width, height, true)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AdjustableArrowCap"/> class with the specified width, height, and
	/// fill property.
	/// </summary>
	/// <param name="width">The width of the arrow.</param>
	/// <param name="height">The height of the arrow.</param>
	/// <param name="isFilled">Whether the arrow is filled.</param>
	public AdjustableArrowCap(float width, float height, bool isFilled)
	{
		this.width = width;
		this.height = height;
		this.filled = isFilled;
	}

	/// <summary>Gets or sets the height of the arrow cap.</summary>
	public float Height
	{
		get => this.height;
		set
		{
			this.height = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets or sets the width of the arrow cap.</summary>
	public float Width
	{
		get => this.width;
		set
		{
			this.width = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets or sets the number of units between the outline of the arrow cap and the fill.</summary>
	public float MiddleInset
	{
		get => this.middleInset;
		set
		{
			this.middleInset = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets or sets a value indicating whether the arrow cap is filled.</summary>
	public bool Filled
	{
		get => this.filled;
		set
		{
			this.filled = value;
			this.Invalidate();
		}
	}

	/// <inheritdoc/>
	private protected override CustomCapDescription CreateDescription()
	{
		CustomCapDescription cap = CustomCapDescription.AdjustableArrow(this.width, this.height, this.filled, this.middleInset);
		cap.WidthScale = this.WidthScale;
		cap.StrokeJoin = (JoinStyle)this.StrokeJoin;
		return cap;
	}

	/// <inheritdoc/>
	private protected override CustomLineCap CloneCore()
	{
		AdjustableArrowCap copy = new(this.width, this.height, this.filled) { middleInset = this.middleInset };
		this.CopyTo(copy);
		return copy;
	}
}
