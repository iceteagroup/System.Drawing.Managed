// Copyright (c) Ice Tea Group LLC.

#if NETFRAMEWORK
extern alias sdc;
#endif

namespace System.Drawing;

/// <summary>
/// Allows you to specify an icon to represent a control in a container, such as the Microsoft Visual Studio Form Designer.
/// </summary>
/// <remarks>
/// On .NET Framework it is the framework's attribute, which the Windows Forms designer reads.
/// </remarks>
public class ToolboxBitmapAttribute
#if NETFRAMEWORK
	: sdc::System.Drawing.ToolboxBitmapAttribute
#else
	: Attribute
#endif
{
	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class with an image file.</summary>
	/// <param name="imageFile">The path of a 16 by 16 bitmap.</param>
	public ToolboxBitmapAttribute(string imageFile)
#if NETFRAMEWORK
		: base(imageFile)
#endif
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class from a type.</summary>
	/// <param name="t">The type whose assembly contains a 16 by 16 bitmap named after it.</param>
	public ToolboxBitmapAttribute(Type t)
#if NETFRAMEWORK
		: base(t)
#endif
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ToolboxBitmapAttribute"/> class from a type and a resource name.</summary>
	/// <param name="t">The type whose assembly contains the bitmap.</param>
	/// <param name="name">The name of the bitmap resource.</param>
	public ToolboxBitmapAttribute(Type t, string name)
#if NETFRAMEWORK
		: base(t, name)
#endif
	{
	}
}
