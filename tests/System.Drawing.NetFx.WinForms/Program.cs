// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System;
using System.CodeDom;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.CSharp;
using Color = sdc::System.Drawing.Color;
using Gdi = sdc::System.Drawing;

namespace System.Drawing.NetFx.WinForms;

/// <summary>
/// net48 WinForms and designer smoke test of System.Drawing.Managed: WinForms works with the framework's System.Drawing
/// classes, SDM's convert to them implicitly, and the structs (Point, Rectangle, Color, ...) are the same types.
/// </summary>
internal static class Program
{
	private static readonly List<string> Failures = new();
	private static int passed;

	[STAThread]
	private static int Main()
	{
		Application.EnableVisualStyles();
		Run("Paint: an SDM Bitmap and an SDM Font drawn on a control's GDI+ Graphics", PaintWithCasts);
		Run("Paint: an SDM Bitmap drawn through a GDI+ Graphics on the control's device context", PaintThroughHdc);
		Run("PictureBox.Image from an SDM Bitmap, Control.Font from an SDM Font", PictureBoxAndFont);
		Run("Designer: DesignSurface hosts a Form with controls set from SDM objects", DesignerHost);
		Run("Designer: the hosted form serializes to code (CodeDom)", DesignerSerialize);
		Run("Designer: a control with a property of SDM's Image type", DesignerSdmProperty);
		Run("Designer: SvgImage.TintColor in the property grid (new instance, component changed) and a resx round trip", DesignerSvgTint);

		Console.WriteLine();
		Console.WriteLine($"{passed} passed, {Failures.Count} failed");
		foreach (string failure in Failures)
		{
			Console.WriteLine("FAILED: " + failure);
		}

		return Failures.Count == 0 ? 0 : 1;
	}

	private static Bitmap CreateSdmBitmap(int width, int height, Color color)
	{
		Bitmap bitmap = new(width, height);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(color);
		return bitmap;
	}

	private static Gdi.Bitmap Capture(Control control)
	{
		Gdi.Bitmap capture = new(control.Width, control.Height);
		control.DrawToBitmap(capture, new Gdi.Rectangle(0, 0, control.Width, control.Height));
		return capture;
	}

	private static void PaintWithCasts()
	{
		using Bitmap tile = CreateSdmBitmap(20, 20, Color.Red);
		using Font font = new("Arial", 12, FontStyle.Bold);
		using Panel panel = new() { Width = 100, Height = 60, BackColor = Color.White };
		panel.Paint += (_, e) =>
		{
			e.Graphics.DrawImage(tile, 5, 5);
			e.Graphics.DrawString("Ab", font, Gdi.Brushes.Black, new Gdi.PointF(40, 5));
		};

		using Gdi.Bitmap capture = Capture(panel);
		Check(capture.GetPixel(15, 15).ToArgb() == Color.Red.ToArgb(), $"tile pixel {capture.GetPixel(15, 15)}");
		Check(capture.GetPixel(90, 50).ToArgb() == Color.White.ToArgb(), $"background pixel {capture.GetPixel(90, 50)}");
		Check(CountDark(capture, 40, 0, 100, 40) > 20, "text not drawn");
	}

	private static void PaintThroughHdc()
	{
		using Panel panel = new() { Width = 80, Height = 40, BackColor = Color.White };
		panel.Paint += (_, e) =>
		{
			// The device context of the paint event, as GDI-based WinForms code (TextRenderer, ControlPaint) uses it.
			IntPtr hdc = e.Graphics.GetHdc();
			try
			{
				using Bitmap bitmap = CreateSdmBitmap(80, 40, Color.Blue);
				using Gdi.Graphics native = Gdi.Graphics.FromHdc(hdc);
				native.DrawImage(bitmap, 0, 0);
			}
			finally
			{
				e.Graphics.ReleaseHdc(hdc);
			}
		};

		using Gdi.Bitmap capture = Capture(panel);
		Check(capture.GetPixel(40, 20).ToArgb() == Color.Blue.ToArgb(), $"pixel {capture.GetPixel(40, 20)}");
	}

	private static void PictureBoxAndFont()
	{
		using Bitmap bitmap = CreateSdmBitmap(30, 20, Color.Lime);
		using PictureBox box = new() { Width = 30, Height = 20, Image = bitmap };
		using Gdi.Bitmap capture = Capture(box);
		Check(capture.GetPixel(15, 10).ToArgb() == Color.Lime.ToArgb(), $"PictureBox pixel {capture.GetPixel(15, 10)}");

		using Font font = new("Times New Roman", 14, FontStyle.Italic);
		using Label label = new() { Text = "Font", AutoSize = true, Font = font };
		Check(label.Font.Name == "Times New Roman" && label.Font.Italic && label.Font.SizeInPoints == 14, $"label font {label.Font}");
		Check(label.PreferredSize.Width > 20, $"label size {label.PreferredSize}");
	}

	private static DesignSurface CreateSurface(out IDesignerHost host, out Form root)
	{
		DesignSurface surface = new();
		surface.BeginLoad(typeof(Form));
		Check(surface.IsLoaded, "surface not loaded: " + string.Join("; ", Errors(surface)));
		host = (IDesignerHost)surface.GetService(typeof(IDesignerHost))!;
		root = (Form)host.RootComponent;
		root.Text = "SDM";
		root.ClientSize = new Gdi.Size(300, 200);
		return surface;
	}

	private static IEnumerable<string> Errors(DesignSurface surface)
	{
		foreach (object error in surface.LoadErrors)
		{
			yield return error.ToString() ?? string.Empty;
		}
	}

	private static void DesignerHost()
	{
		using DesignSurface surface = CreateSurface(out IDesignerHost host, out Form root);
		using Font font = new("Arial", 11, FontStyle.Bold);
		using Bitmap image = CreateSdmBitmap(16, 16, Color.Orange);

		Button button = (Button)host.CreateComponent(typeof(Button), "button1");
		button.Text = "OK";
		button.Font = font;
		button.Location = new Gdi.Point(10, 10);
		button.Image = image;
		root.Controls.Add(button);

		PictureBox picture = (PictureBox)host.CreateComponent(typeof(PictureBox), "pictureBox1");
		picture.Image = image;
		picture.Bounds = new Gdi.Rectangle(10, 50, 16, 16);
		root.Controls.Add(picture);

		Check(host.Container.Components.Count == 3, $"{host.Container.Components.Count} components");
		Check(button.Font.Bold && button.Font.Name == "Arial", $"button font {button.Font}");

		// The designer view: a control that paints the designed form.
		Control view = (Control)surface.View;
		view.Size = new Gdi.Size(400, 300);
		using Gdi.Bitmap capture = Capture(view);
		Check(capture.Width == 400, "designer view not drawn");
	}

	private static void DesignerSerialize()
	{
		using DesignSurface surface = CreateSurface(out IDesignerHost host, out Form root);
		using Font font = new("Arial", 11, FontStyle.Bold);
		Button button = (Button)host.CreateComponent(typeof(Button), "button1");
		button.Text = "OK";
		button.Font = font;
		button.BackColor = Color.LightGreen;
		root.Controls.Add(button);

		string code = Serialize(host, root);
		Console.WriteLine(Indent(code));
		Check(code.Contains("this.button1 = new System.Windows.Forms.Button()"), "button1 not created in the code");
		Check(code.Contains("new System.Drawing.Font(\"Arial\""), "font not serialized");
		Check(code.Contains("System.Drawing.Color.LightGreen"), "color not serialized");
	}

	private static void DesignerSdmProperty()
	{
		using DesignSurface surface = CreateSurface(out IDesignerHost host, out Form root);
		SdmImageControl control = (SdmImageControl)host.CreateComponent(typeof(SdmImageControl), "sdmImageControl1");
		using Bitmap image = CreateSdmBitmap(8, 8, Color.Purple);
		control.Picture = image;
		root.Controls.Add(control);

		PropertyDescriptor property = TypeDescriptor.GetProperties(control)["Picture"]!;
		TypeConverter converter = property.Converter;
		Console.WriteLine($"      Picture: converter {converter.GetType().FullName}, value text '{converter.ConvertToString(control.Picture)}'");
		Check(converter.CanConvertTo(typeof(byte[])), "SDM ImageConverter cannot convert to byte[]");

		string code = Serialize(host, root);
		Console.WriteLine(Indent(code));
		Check(code.Contains("sdmImageControl1"), "control not serialized");
	}

	private static void DesignerSvgTint()
	{
		const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><rect width='16' height='16' fill='black'/></svg>";
		Color tint = Color.FromArgb(255, 0x33, 0x66, 0xCC);
		using DesignSurface surface = CreateSurface(out IDesignerHost host, out Form root);
		SdmImageControl control = (SdmImageControl)host.CreateComponent(typeof(SdmImageControl), "svgImageControl1");
		using System.Drawing.Svg.SvgImage image = new(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg)));
		control.Picture = image;
		root.Controls.Add(control);

		// What the property grid does: the converter's sub-properties, then CreateInstance and an assignment.
		PropertyDescriptor property = TypeDescriptor.GetProperties(control)["Picture"]!;
		TypeConverter converter = property.Converter;
		DesignerContext context = new(host, control, property);
		PropertyDescriptorCollection? properties = converter.GetProperties(context, control.Picture);
		Check(properties?.Find("TintColor", false) != null, "no TintColor sub-property");
		Check(converter.GetCreateInstanceSupported(context), "GetCreateInstanceSupported is false");
		IComponentChangeService changes = (IComponentChangeService)host.GetService(typeof(IComponentChangeService))!;
		bool changed = false;
		changes.ComponentChanged += (_, e) => changed |= e.Component == control;
		object? created = converter.CreateInstance(context, new System.Collections.Hashtable { ["TintColor"] = tint });
		Check(created is System.Drawing.Svg.SvgImage { } s && !ReferenceEquals(s, image) && s.TintColor == tint, "CreateInstance");
		property.SetValue(control, created);
		Check(changed, "the designer did not see the component change");
		Check(control.Picture is System.Drawing.Svg.SvgImage { } assigned && assigned.TintColor == tint, "new image not assigned");

		// resx: the WinForms resource writer stores the image through the converter, the reader gives it back.
		using MemoryStream resx = new();
		using (System.Resources.ResXResourceWriter writer = new(resx))
		{
			writer.AddResource("svgImageControl1.Picture", control.Picture);
			writer.Generate();
			resx.Position = 0;
			string text = new StreamReader(new MemoryStream(resx.ToArray())).ReadToEnd();
			Check(text.Contains("System.Drawing.Svg.SvgImage"), "resx type");
			using System.Resources.ResXResourceReader reader = new(resx);
			System.Collections.IDictionaryEnumerator entries = reader.GetEnumerator();
			Check(entries.MoveNext(), "resx entry");
			Check(entries.Value is System.Drawing.Svg.SvgImage { } back && back.TintColor.ToArgb() == tint.ToArgb(), $"resx round trip: {entries.Value?.GetType().FullName}");
			((IDisposable)entries.Value!).Dispose();
		}

		((IDisposable)created!).Dispose();
	}

	/// <summary>The context a property grid passes to the converter of a component's property.</summary>
	private sealed class DesignerContext : ITypeDescriptorContext
	{
		private readonly IServiceProvider services;

		public DesignerContext(IServiceProvider services, object instance, PropertyDescriptor property)
		{
			this.services = services;
			this.Instance = instance;
			this.PropertyDescriptor = property;
		}

		public IContainer? Container => null;

		public object Instance { get; }

		public PropertyDescriptor PropertyDescriptor { get; }

		public object? GetService(Type serviceType) => this.services.GetService(serviceType);

		public void OnComponentChanged()
		{
		}

		public bool OnComponentChanging() => true;
	}

	private static string Serialize(IDesignerHost host, IComponent root)
	{
		DesignerSerializationManager manager = new(host);
		using (manager.CreateSession())
		{
			TypeCodeDomSerializer serializer = (TypeCodeDomSerializer)manager.GetSerializer(root.GetType(), typeof(TypeCodeDomSerializer))!;
			CodeTypeDeclaration type = serializer.Serialize(manager, root, host.Container.Components);
			foreach (object error in manager.Errors)
			{
				Console.WriteLine("      serialization error: " + error);
			}

			using StringWriter writer = new();
			using CSharpCodeProvider provider = new();
			provider.GenerateCodeFromType(type, writer, new CodeGeneratorOptions { BracingStyle = "C" });
			return writer.ToString();
		}
	}

	private static string Indent(string text) => "      | " + text.Replace("\n", "\n      | ");

	private static int CountDark(Gdi.Bitmap bitmap, int left, int top, int right, int bottom)
	{
		int count = 0;
		for (int y = top; y < Math.Min(bottom, bitmap.Height); y++)
		{
			for (int x = left; x < Math.Min(right, bitmap.Width); x++)
			{
				if (bitmap.GetPixel(x, y).R < 100)
				{
					count++;
				}
			}
		}

		return count;
	}

	private static void Run(string name, Action check)
	{
		try
		{
			check();
			passed++;
			Console.WriteLine("ok    " + name);
		}
		catch (Exception ex)
		{
			Failures.Add($"{name}: {ex.GetType().Name}: {ex.Message}");
			Console.WriteLine("FAIL  " + name + ": " + ex);
		}
	}

	private static void Check(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}

/// <summary>A control with a property of SDM's <see cref="Image"/> type, as a user control library would have.</summary>
public class SdmImageControl : Control
{
	/// <summary>Gets or sets the picture drawn by the control.</summary>
	public Image? Picture { get; set; }

	/// <inheritdoc/>
	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (this.Picture != null)
		{
			e.Graphics.DrawImage(this.Picture, 0, 0);
		}
	}
}
