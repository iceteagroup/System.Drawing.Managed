// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;

namespace System.Drawing.Printing;

/// <content>
/// The collections of <see cref="PrinterSettings"/>.
/// </content>
public partial class PrinterSettings
{
	/// <summary>
	/// Contains a collection of <see cref="PaperSize"/> objects.
	/// </summary>
	public class PaperSizeCollection : ICollection
	{
		private readonly List<PaperSize> items;

		/// <summary>
		/// Initializes a new instance of the <see cref="PaperSizeCollection"/> class.
		/// </summary>
		/// <param name="array">An array of type <see cref="PaperSize"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
		public PaperSizeCollection(PaperSize[] array)
			=> this.items = new List<PaperSize>(array ?? throw new ArgumentNullException(nameof(array)));

		/// <summary>
		/// Gets the number of different paper sizes in the collection.
		/// </summary>
		public int Count => this.items.Count;

		/// <inheritdoc/>
		int ICollection.Count => this.items.Count;

		/// <inheritdoc/>
		bool ICollection.IsSynchronized => false;

		/// <inheritdoc/>
		object ICollection.SyncRoot => this;

		/// <summary>
		/// Gets the <see cref="PaperSize"/> at a specified index.
		/// </summary>
		/// <param name="index">The index of the <see cref="PaperSize"/> to get.</param>
		/// <returns>The <see cref="PaperSize"/> at the specified index.</returns>
		public virtual PaperSize this[int index] => this.items[index];

		/// <summary>
		/// Adds a <see cref="PaperSize"/> to the end of the collection.
		/// </summary>
		/// <param name="paperSize">The item to add to the collection.</param>
		/// <returns>The zero-based index of the newly added item.</returns>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public int Add(PaperSize paperSize)
		{
			this.items.Add(paperSize);
			return this.items.Count - 1;
		}

		/// <summary>
		/// Copies the contents of the collection to the specified array, starting at the specified index.
		/// </summary>
		/// <param name="paperSizes">A zero-based array that receives the items copied from the collection.</param>
		/// <param name="index">The index at which to start copying items.</param>
		public void CopyTo(PaperSize[] paperSizes, int index) => this.items.CopyTo(paperSizes, index);

		/// <summary>
		/// Returns an enumerator that can iterate through the collection.
		/// </summary>
		/// <returns>An <see cref="IEnumerator"/> for the collection.</returns>
		public IEnumerator GetEnumerator() => this.items.GetEnumerator();

		/// <inheritdoc/>
		void ICollection.CopyTo(Array array, int index) => ((ICollection)this.items).CopyTo(array, index);

		/// <inheritdoc/>
		IEnumerator IEnumerable.GetEnumerator() => this.items.GetEnumerator();
	}

	/// <summary>
	/// Contains a collection of <see cref="PaperSource"/> objects.
	/// </summary>
	public class PaperSourceCollection : ICollection
	{
		private readonly List<PaperSource> items;

		/// <summary>
		/// Initializes a new instance of the <see cref="PaperSourceCollection"/> class.
		/// </summary>
		/// <param name="array">An array of type <see cref="PaperSource"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
		public PaperSourceCollection(PaperSource[] array)
			=> this.items = new List<PaperSource>(array ?? throw new ArgumentNullException(nameof(array)));

		/// <summary>
		/// Gets the number of different paper sources in the collection.
		/// </summary>
		public int Count => this.items.Count;

		/// <inheritdoc/>
		int ICollection.Count => this.items.Count;

		/// <inheritdoc/>
		bool ICollection.IsSynchronized => false;

		/// <inheritdoc/>
		object ICollection.SyncRoot => this;

		/// <summary>
		/// Gets the <see cref="PaperSource"/> at a specified index.
		/// </summary>
		/// <param name="index">The index of the <see cref="PaperSource"/> to get.</param>
		/// <returns>The <see cref="PaperSource"/> at the specified index.</returns>
		public virtual PaperSource this[int index] => this.items[index];

		/// <summary>
		/// Adds a <see cref="PaperSource"/> to the end of the collection.
		/// </summary>
		/// <param name="paperSource">The item to add to the collection.</param>
		/// <returns>The zero-based index of the newly added item.</returns>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public int Add(PaperSource paperSource)
		{
			this.items.Add(paperSource);
			return this.items.Count - 1;
		}

		/// <summary>
		/// Copies the contents of the collection to the specified array, starting at the specified index.
		/// </summary>
		/// <param name="paperSources">A zero-based array that receives the items copied from the collection.</param>
		/// <param name="index">The index at which to start copying items.</param>
		public void CopyTo(PaperSource[] paperSources, int index) => this.items.CopyTo(paperSources, index);

		/// <summary>
		/// Returns an enumerator that can iterate through the collection.
		/// </summary>
		/// <returns>An <see cref="IEnumerator"/> for the collection.</returns>
		public IEnumerator GetEnumerator() => this.items.GetEnumerator();

		/// <inheritdoc/>
		void ICollection.CopyTo(Array array, int index) => ((ICollection)this.items).CopyTo(array, index);

		/// <inheritdoc/>
		IEnumerator IEnumerable.GetEnumerator() => this.items.GetEnumerator();
	}

	/// <summary>
	/// Contains a collection of <see cref="PrinterResolution"/> objects.
	/// </summary>
	public class PrinterResolutionCollection : ICollection
	{
		private readonly List<PrinterResolution> items;

		/// <summary>
		/// Initializes a new instance of the <see cref="PrinterResolutionCollection"/> class.
		/// </summary>
		/// <param name="array">An array of type <see cref="PrinterResolution"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
		public PrinterResolutionCollection(PrinterResolution[] array)
			=> this.items = new List<PrinterResolution>(array ?? throw new ArgumentNullException(nameof(array)));

		/// <summary>
		/// Gets the number of available printer resolutions in the collection.
		/// </summary>
		public int Count => this.items.Count;

		/// <inheritdoc/>
		int ICollection.Count => this.items.Count;

		/// <inheritdoc/>
		bool ICollection.IsSynchronized => false;

		/// <inheritdoc/>
		object ICollection.SyncRoot => this;

		/// <summary>
		/// Gets the <see cref="PrinterResolution"/> at a specified index.
		/// </summary>
		/// <param name="index">The index of the <see cref="PrinterResolution"/> to get.</param>
		/// <returns>The <see cref="PrinterResolution"/> at the specified index.</returns>
		public virtual PrinterResolution this[int index] => this.items[index];

		/// <summary>
		/// Adds a <see cref="PrinterResolution"/> to the end of the collection.
		/// </summary>
		/// <param name="printerResolution">The item to add to the collection.</param>
		/// <returns>The zero-based index of the newly added item.</returns>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public int Add(PrinterResolution printerResolution)
		{
			this.items.Add(printerResolution);
			return this.items.Count - 1;
		}

		/// <summary>
		/// Copies the contents of the collection to the specified array, starting at the specified index.
		/// </summary>
		/// <param name="printerResolutions">A zero-based array that receives the items copied from the collection.</param>
		/// <param name="index">The index at which to start copying items.</param>
		public void CopyTo(PrinterResolution[] printerResolutions, int index) => this.items.CopyTo(printerResolutions, index);

		/// <summary>
		/// Returns an enumerator that can iterate through the collection.
		/// </summary>
		/// <returns>An <see cref="IEnumerator"/> for the collection.</returns>
		public IEnumerator GetEnumerator() => this.items.GetEnumerator();

		/// <inheritdoc/>
		void ICollection.CopyTo(Array array, int index) => ((ICollection)this.items).CopyTo(array, index);

		/// <inheritdoc/>
		IEnumerator IEnumerable.GetEnumerator() => this.items.GetEnumerator();
	}

	/// <summary>
	/// Contains a collection of <see cref="string"/> objects.
	/// </summary>
#if NET9_0_OR_GREATER
	public class StringCollection : ICollection, IEnumerable<string>
#else
	public class StringCollection : ICollection
#endif
	{
		private readonly List<string> items;

		/// <summary>
		/// Initializes a new instance of the <see cref="StringCollection"/> class.
		/// </summary>
		/// <param name="array">An array of type <see cref="string"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
		public StringCollection(string[] array)
			=> this.items = new List<string>(array ?? throw new ArgumentNullException(nameof(array)));

		/// <summary>
		/// Gets the number of strings in the collection.
		/// </summary>
		public int Count => this.items.Count;

		/// <inheritdoc/>
		int ICollection.Count => this.items.Count;

		/// <inheritdoc/>
		bool ICollection.IsSynchronized => false;

		/// <inheritdoc/>
		object ICollection.SyncRoot => this;

		/// <summary>
		/// Gets the <see cref="string"/> at a specified index.
		/// </summary>
		/// <param name="index">The index of the <see cref="string"/> to get.</param>
		/// <returns>The <see cref="string"/> at the specified index.</returns>
		public virtual string this[int index] => this.items[index];

		/// <summary>
		/// Adds a string to the end of the collection.
		/// </summary>
		/// <param name="value">The item to add to the collection.</param>
		/// <returns>The zero-based index of the newly added item.</returns>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public int Add(string value)
		{
			this.items.Add(value);
			return this.items.Count - 1;
		}

		/// <summary>
		/// Copies the contents of the collection to the specified array, starting at the specified index.
		/// </summary>
		/// <param name="strings">A zero-based array that receives the items copied from the collection.</param>
		/// <param name="index">The index at which to start copying items.</param>
		public void CopyTo(string[] strings, int index) => this.items.CopyTo(strings, index);

		/// <summary>
		/// Returns an enumerator that can iterate through the collection.
		/// </summary>
		/// <returns>An <see cref="IEnumerator"/> for the collection.</returns>
		public IEnumerator GetEnumerator() => this.items.GetEnumerator();

		/// <inheritdoc/>
		void ICollection.CopyTo(Array array, int index) => ((ICollection)this.items).CopyTo(array, index);

		/// <inheritdoc/>
		IEnumerator IEnumerable.GetEnumerator() => this.items.GetEnumerator();

#if NET9_0_OR_GREATER
		/// <inheritdoc/>
		IEnumerator<string> IEnumerable<string>.GetEnumerator() => this.items.GetEnumerator();
#endif
	}
}
