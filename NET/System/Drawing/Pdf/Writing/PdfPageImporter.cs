// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Pdf.Engine;
using System.Drawing.Pdf.Engine.Content;
using System.Drawing.Pdf.Engine.Objects;
using System.Globalization;
using System.Text;

namespace System.Drawing.Pdf.Writing;

/// <summary>
/// Copies pages of loaded PDF documents into a written file as form XObjects (8.10): the content stream and the
/// annotation appearances of the page, with every object they use (fonts, images, shadings, patterns, graphics states,
/// optional content groups) copied as it is, so that text stays text and transparency stays transparency. Each object
/// is copied once per file, so the pages of one document share their fonts.
/// </summary>
internal sealed class PdfPageImporter
{
	private readonly PdfObjectWriter writer;
	private readonly Dictionary<(PdfFile File, int Number, int Generation), int> objects = new();
	private readonly Dictionary<PdfPage, int> forms = new(Engine.ReferenceEqualityComparer.Instance);
	private readonly Queue<(object Value, int Id)> pending = new();
	private PdfFile? file;
	private OptionalContent? optionalContent;

	/// <summary>Initializes a new instance of the <see cref="PdfPageImporter"/> class.</summary>
	/// <param name="writer">The writer of the file.</param>
	public PdfPageImporter(PdfObjectWriter writer) => this.writer = writer;

	/// <summary>
	/// Returns the form XObject of a page, written on first use: its coordinates are the default user space of the page
	/// and its bounding box is the crop box (the user unit and the rotation are left to the caller).
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The object number of the form.</returns>
	public int ImportPage(PdfPage page)
	{
		if (this.forms.TryGetValue(page, out int id))
		{
			return id;
		}

		this.file = page.Document.File;
		this.optionalContent = OptionalContent.Get(page.Document);

		using MemoryStream content = new();
		Append(content, "q\n");
		byte[] bytes = page.GetContentBytes();
		content.Write(bytes, 0, bytes.Length);
		Append(content, "\nQ\n");

		// The normal appearances of the annotations that are displayed, fitted to their rectangles (12.5.5).
		List<(string Name, int Id)> appearances = [];
		if (page.Dictionary.GetArray(PdfNames.Annots) is { } annotations)
		{
			for (int i = 0; i < annotations.Count; i++)
			{
				if (annotations.GetDictionary(i) is { } annotation && this.AnnotationAppearance(annotation, out PdfStream? appearance, out Matrix fit))
				{
					string name = "SDMAnnot" + appearances.Count.ToString(CultureInfo.InvariantCulture);
					appearances.Add((name, this.Import(appearance!)));
					Append(content, "q " + Num(fit.A) + " " + Num(fit.B) + " " + Num(fit.C) + " " + Num(fit.D) + " " + Num(fit.E) + " " + Num(fit.F) + " cm " + PdfObjectWriter.Name(name) + " Do Q\n");
				}
			}
		}

		// The page resources, with the appearances added to the XObjects.
		StringBuilder resources = new("<<");
		bool hasXObjects = false;
		foreach (KeyValuePair<PdfName, object> entry in page.Resources)
		{
			resources.Append(' ').Append(PdfObjectWriter.Name(entry.Key.Value)).Append(' ');
			if (entry.Key.Value == "XObject" && page.Resources.Resolve(entry.Key) is PdfDictionary xobjects)
			{
				hasXObjects = true;
				resources.Append("<<");
				foreach (KeyValuePair<PdfName, object> x in xobjects)
				{
					resources.Append(' ').Append(PdfObjectWriter.Name(x.Key.Value)).Append(' ');
					this.Serialize(x.Value, resources);
				}

				AppendAppearances(resources, appearances);
				resources.Append(" >>");
			}
			else
			{
				this.Serialize(entry.Value, resources);
			}
		}

		if (!hasXObjects && appearances.Count > 0)
		{
			resources.Append(" /XObject <<");
			AppendAppearances(resources, appearances);
			resources.Append(" >>");
		}

		resources.Append(" >>");

		PdfRect crop = page.CropBox;
		StringBuilder entries = new("/Type /XObject /Subtype /Form /BBox [");
		entries.Append(Num(crop.Left)).Append(" ").Append(Num(crop.Top)).Append(" ").Append(Num(crop.Right)).Append(" ").Append(Num(crop.Bottom)).Append("] /Resources ").Append(resources);
		if (page.Dictionary.TryGetValue(PdfName.Get("Group"), out object? group))
		{
			entries.Append(" /Group ");
			this.Serialize(group, entries);
		}

		id = this.writer.Allocate();
		this.Drain();
		this.writer.WriteStream(id, entries.ToString(), content.ToArray());
		this.forms[page] = id;
		return id;

		static void AppendAppearances(StringBuilder text, List<(string Name, int Id)> list)
		{
			foreach ((string name, int formId) in list)
			{
				text.Append(' ').Append(PdfObjectWriter.Name(name)).Append(' ').Append(PdfObjectWriter.Reference(formId));
			}
		}
	}

	private static void Append(MemoryStream stream, string text)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(text);
		stream.Write(bytes, 0, bytes.Length);
	}

	private static string Num(double value) => PdfObjectWriter.Number(value);

	/// <summary>The normal appearance of an annotation that is displayed, and the matrix that fits it to its rectangle (Algorithm 8.1).</summary>
	private bool AnnotationAppearance(PdfDictionary annotation, out PdfStream? appearance, out Matrix fit)
	{
		appearance = null;
		fit = Matrix.Identity;
		if (annotation.GetNameValue(PdfNames.Subtype) == "Popup")
		{
			return false;
		}

		// Hidden (2) and no-view (32) annotations are not displayed.
		int flags = annotation.GetInt(PdfNames.F);
		if ((flags & 2) != 0 || (flags & 32) != 0 || this.optionalContent?.IsVisible(annotation.Resolve(PdfNames.OC)) == false)
		{
			return false;
		}

		object? normal = annotation.GetDictionary(PdfNames.AP)?.Resolve(PdfNames.N);
		appearance = normal as PdfStream;
		if (appearance == null && normal is PdfDictionary states && annotation.GetName("AS") is { } state)
		{
			appearance = states.GetStream(state);
		}

		double[]? rect = annotation.GetArray(PdfNames.Rect)?.ToNumbers();
		double[]? bbox = appearance?.GetArray(PdfNames.BBox)?.ToNumbers();
		if (appearance == null || rect == null || rect.Length < 4 || bbox == null || bbox.Length < 4)
		{
			return false;
		}

		Matrix matrix = Matrix.FromArray(appearance.GetArray(PdfNames.Matrix)?.ToNumbers());
		matrix.TransformBounds(bbox[0], bbox[1], bbox[2], bbox[3], out double bx0, out double by0, out double bx1, out double by1);
		double bw = bx1 - bx0, bh = by1 - by0;
		if (bw <= 0 || bh <= 0)
		{
			return false;
		}

		double x0 = Math.Min(rect[0], rect[2]), y0 = Math.Min(rect[1], rect[3]), x1 = Math.Max(rect[0], rect[2]), y1 = Math.Max(rect[1], rect[3]);
		fit = new Matrix((x1 - x0) / bw, 0, 0, (y1 - y0) / bh, x0 - (bx0 * (x1 - x0) / bw), y0 - (by0 * (y1 - y0) / bh));
		return true;
	}

	/// <summary>Returns the number of the copy of a stream object (indirect, or written as a new object).</summary>
	private int Import(PdfStream stream)
	{
		if (stream.Reference is { } reference)
		{
			return this.Import(reference);
		}

		int id = this.writer.Allocate();
		this.pending.Enqueue((stream, id));
		return id;
	}

	/// <summary>Returns the number of the copy of an indirect object, queued for writing on first use.</summary>
	private int Import(PdfReference reference)
	{
		var key = (this.file!, reference.Number, reference.Generation);
		if (this.objects.TryGetValue(key, out int id))
		{
			return id;
		}

		id = this.writer.Allocate();
		this.objects[key] = id;
		object? value;
		try
		{
			value = this.file!.GetObject(reference);
		}
		catch (Exception e) when (e is PdfException or FormatException or InvalidDataException or EndOfStreamException or IndexOutOfRangeException)
		{
			value = null;
		}

		// The page tree is not copied: a reference to a page (an annotation's /P, a destination) becomes null.
		if (value is PdfDictionary d && (d.IsType("Page") || d.IsType("Pages")))
		{
			value = null;
		}

		// Optional content groups keep the state they have in the document (8.11.4).
		if (value is PdfDictionary ocg && ocg.IsType("OCG"))
		{
			this.writer.OptionalContentGroups.Add((id, this.optionalContent?.IsVisible(ocg) != false));
		}

		this.pending.Enqueue((value!, id));
		return id;
	}

	/// <summary>Writes the queued objects (and those they reference).</summary>
	private void Drain()
	{
		while (this.pending.Count > 0)
		{
			(object value, int id) = this.pending.Dequeue();
			if (value is PdfStream stream)
			{
				StringBuilder entries = new();
				bool filtered = false;
				foreach (KeyValuePair<PdfName, object> entry in stream)
				{
					if (entry.Key.Value == "Length")
					{
						continue;
					}

					filtered |= entry.Key.Value == "Filter";
					entries.Append(entries.Length > 0 ? " " : string.Empty).Append(PdfObjectWriter.Name(entry.Key.Value)).Append(' ');
					this.Serialize(entry.Value, entries);
				}

				byte[] data = stream.RawData ?? [];
				if (filtered)
				{
					this.writer.WriteRawStream(id, entries.ToString(), data);
				}
				else
				{
					this.writer.WriteStream(id, entries.ToString(), data);
				}
			}
			else
			{
				StringBuilder text = new();
				this.Serialize(value, text);
				this.writer.WriteObject(id, text.ToString());
			}
		}
	}

	/// <summary>Writes an object in PDF syntax; indirect objects become references to their copies.</summary>
	private void Serialize(object? value, StringBuilder text)
	{
		switch (value)
		{
			case null:
			case PdfNull:
				text.Append("null");
				break;
			case bool b:
				text.Append(b ? "true" : "false");
				break;
			case int i:
				text.Append(i.ToString(CultureInfo.InvariantCulture));
				break;
			case long l:
				text.Append(l.ToString(CultureInfo.InvariantCulture));
				break;
			case double d:
				text.Append(Num(d));
				break;
			case float f:
				text.Append(Num(f));
				break;
			case PdfName name:
				text.Append(PdfObjectWriter.Name(name.Value));
				break;
			case PdfString s:
				text.Append(PdfObjectWriter.HexString(s.Bytes));
				break;
			case PdfReference reference:
				text.Append(PdfObjectWriter.Reference(this.Import(reference)));
				break;
			case PdfStream stream:
				text.Append(PdfObjectWriter.Reference(this.Import(stream)));
				break;
			case PdfArray array:
				text.Append('[');
				for (int k = 0; k < array.Count; k++)
				{
					if (k > 0)
					{
						text.Append(' ');
					}

					this.Serialize(array[k], text);
				}

				text.Append(']');
				break;
			case PdfDictionary dictionary:
				text.Append("<<");
				foreach (KeyValuePair<PdfName, object> entry in dictionary)
				{
					text.Append(' ').Append(PdfObjectWriter.Name(entry.Key.Value)).Append(' ');
					this.Serialize(entry.Value, text);
				}

				text.Append(" >>");
				break;
			default:
				text.Append("null");
				break;
		}
	}
}
