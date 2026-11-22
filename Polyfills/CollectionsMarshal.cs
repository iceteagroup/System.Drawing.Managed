// Copyright (c) Ice Tea Group LLC.

using System.Linq.Expressions;
using System.Reflection;

namespace System.Runtime.InteropServices;

/// <summary><c>CollectionsMarshal.AsSpan</c> of .NET for .NET Framework, over the list's own array.</summary>
internal static class CollectionsMarshal
{
	/// <summary>Returns a span over the items of <paramref name="list"/>: valid until the list grows or shrinks.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="list">The list, or <see langword="null"/>.</param>
	/// <returns>The span.</returns>
	public static Span<T> AsSpan<T>(List<T>? list) => list is null ? default : new Span<T>(Items<T>.Get(list), 0, list.Count);

	private static class Items<T>
	{
		// The private array of the .NET Framework's List<T> (the field is named _items).
		public static readonly Func<List<T>, T[]> Get = Create();

		private static Func<List<T>, T[]> Create()
		{
			FieldInfo field = typeof(List<T>).GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)
				?? throw new PlatformNotSupportedException("List<T>._items not found.");
			ParameterExpression list = Expression.Parameter(typeof(List<T>), "list");
			return Expression.Lambda<Func<List<T>, T[]>>(Expression.Field(list, field), list).Compile();
		}
	}
}
