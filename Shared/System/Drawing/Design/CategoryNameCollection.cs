// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

using System.Collections;

namespace System.Drawing.Design;

/// <summary>A read-only collection of category names.</summary>
public sealed class CategoryNameCollection : ReadOnlyCollectionBase
{
	/// <summary>Initializes a new instance of the <see cref="CategoryNameCollection"/> class with the names of another collection.</summary>
	/// <param name="value">The collection whose names are copied.</param>
	public CategoryNameCollection(CategoryNameCollection value) => this.InnerList.AddRange(value);

	/// <summary>Initializes a new instance of the <see cref="CategoryNameCollection"/> class with an array of names.</summary>
	/// <param name="value">The names.</param>
	public CategoryNameCollection(string[] value) => this.InnerList.AddRange(value);

	/// <summary>Gets the name at the specified index.</summary>
	/// <param name="index">The index.</param>
	/// <returns>The name.</returns>
	public string this[int index] => (string)this.InnerList[index]!;

	/// <summary>Returns whether the collection contains a name.</summary>
	/// <param name="value">The name.</param>
	/// <returns>True when it does.</returns>
	public bool Contains(string value) => this.InnerList.Contains(value);

	/// <summary>Copies the names to an array.</summary>
	/// <param name="array">The array.</param>
	/// <param name="index">The index of the array where the copy starts.</param>
	public void CopyTo(string[] array, int index) => this.InnerList.CopyTo(array, index);

	/// <summary>Returns the index of a name.</summary>
	/// <param name="value">The name.</param>
	/// <returns>The index, or -1.</returns>
	public int IndexOf(string value) => this.InnerList.IndexOf(value);
}
