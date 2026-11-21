// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <content>
/// The print mode of a page graphics (System.Drawing.Printing).
/// </content>
public sealed partial class Graphics
{
	/// <summary>
	/// Makes this graphics a page graphics: <see cref="GraphicsUnit.Display"/> is a hundredth of an inch, as on a GDI+
	/// printer, and the page unit is reset to it.
	/// </summary>
	/// <remarks>
	/// A recording graphics writes the equivalent page transformation (inches with a scale of 0.01), because EMF+
	/// players read the Display unit as a pixel of the reference display.
	/// </remarks>
	internal void SetPrintPageMode()
	{
		this.GraphicsType = GraphicsType.Print;
		this.pageUnit = GraphicsUnit.Display;
		this.pageScale = 1F;
		this.SettingRecorder?.SetPageTransform(GraphicsUnit.Inch, 0.01F);
	}

	/// <summary>
	/// Records a change of the page transformation: the Display unit of a page graphics is written as inches with a
	/// scale of 0.01 (SDM ignores the page scale with the Display unit).
	/// </summary>
	/// <param name="unit">The page unit.</param>
	/// <param name="scale">The page scale.</param>
	private void RecordPageTransform(GraphicsUnit unit, float scale)
	{
		if (unit == GraphicsUnit.Display && this.GraphicsType == GraphicsType.Print)
		{
			this.SettingRecorder?.SetPageTransform(GraphicsUnit.Inch, 0.01F);
		}
		else
		{
			this.SettingRecorder?.SetPageTransform(unit, scale);
		}
	}
}
