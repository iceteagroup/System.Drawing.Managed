// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;

namespace System.Drawing;

/// <summary>
/// The handles SDM hands out where the platform has no GDI handle (not Windows, or Windows without
/// System.Drawing.Common): <see cref="Bitmap.GetHbitmap()"/>, <see cref="Font.ToHfont"/>, <see cref="Region.GetHrgn"/>.
/// SDM resolves them again (<see cref="Image.FromHbitmap(IntPtr)"/>, <see cref="Font.FromHfont"/>,
/// <see cref="Region.FromHrgn"/>); native code cannot use them.
/// </summary>
/// <remarks>
/// Applications free GDI handles with the Windows <c>DeleteObject</c> function, which never reaches SDM, so the table
/// keeps only the most recent <see cref="Capacity"/> handles: an older one is no longer valid (its object is disposed).
/// <see cref="Region.ReleaseHrgn"/> frees a region handle at once.
/// </remarks>
internal static class StandInHandles
{
	/// <summary>How many handles stay valid.</summary>
	internal const int Capacity = 256;

	// Values that are not kernel or GDI handles: GDI handles are below 2^32 and carry a type in bits 16 to 22; these
	// are 4-aligned values above 2^40 on 64-bit processes, in a window of 2^16 values above 0x5D4D0000 on 32-bit ones.
	private static readonly long Base = IntPtr.Size == 8 ? 0x5D4D_0000_0000L : 0x5D4D_0000L;
	private static readonly object Sync = new();
	private static readonly Dictionary<long, object> Objects = [];
	private static readonly Queue<long> Order = new();
	private static long next;

	/// <summary>Gets the stand-in of the halftone palette (<see cref="Graphics.GetHalftonePalette"/>): always valid.</summary>
	internal static IntPtr HalftonePalette { get; } = new(Base);

	/// <summary>Registers <paramref name="value"/> and returns its new handle.</summary>
	/// <param name="value">The object the handle stands for; disposed when the handle is evicted or released.</param>
	/// <returns>The handle.</returns>
	internal static IntPtr Add(object value)
	{
		lock (Sync)
		{
			next = (next % 0x3FFF) + 1;
			long handle = Base + (next * 4);
			if (Objects.TryGetValue(handle, out object? old))
			{
				(old as IDisposable)?.Dispose();
			}

			Objects[handle] = value;
			Order.Enqueue(handle);
			while (Objects.Count > Capacity && Order.Count > 0)
			{
				long oldest = Order.Dequeue();
				if (Objects.TryGetValue(oldest, out object? evicted))
				{
					Objects.Remove(oldest);
					(evicted as IDisposable)?.Dispose();
				}
			}

			return new IntPtr(handle);
		}
	}

	/// <summary>Returns the object of a stand-in handle.</summary>
	/// <typeparam name="T">The type of the object.</typeparam>
	/// <param name="handle">The handle.</param>
	/// <param name="value">The object, when <paramref name="handle"/> is a valid stand-in for a <typeparamref name="T"/>.</param>
	/// <returns>True when it is.</returns>
	internal static bool TryGet<T>(IntPtr handle, [MaybeNullWhen(false)] out T value)
		where T : class
	{
		lock (Sync)
		{
			if (Objects.TryGetValue(handle.ToInt64(), out object? o) && o is T t)
			{
				value = t;
				return true;
			}
		}

		value = null;
		return false;
	}

	/// <summary>Frees a stand-in handle (its object is disposed).</summary>
	/// <param name="handle">The handle.</param>
	/// <returns>True when <paramref name="handle"/> was a valid stand-in handle.</returns>
	internal static bool Remove(IntPtr handle)
	{
		object? value;
		lock (Sync)
		{
			if (!Objects.TryGetValue(handle.ToInt64(), out value))
			{
				return false;
			}

			Objects.Remove(handle.ToInt64());
		}

		(value as IDisposable)?.Dispose();
		return true;
	}

	/// <summary>Returns whether <paramref name="handle"/> has the form of a stand-in handle (valid or not).</summary>
	/// <param name="handle">The handle.</param>
	/// <returns>True when it does.</returns>
	internal static bool IsStandIn(IntPtr handle)
	{
		long h = handle.ToInt64();
		return h >= Base && h <= Base + (0x3FFF * 4) && (h & 3) == 0;
	}
}
