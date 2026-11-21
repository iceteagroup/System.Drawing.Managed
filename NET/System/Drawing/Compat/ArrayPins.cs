// Copyright (c) Ice Tea Group LLC.

#if !NET
using System.Runtime.InteropServices;
#endif

namespace System.Drawing;

/// <summary>
/// The pins of the arrays one operation (a JPEG decode) keeps raw pointers to, released together by
/// <see cref="Dispose"/> when the operation ends.
/// </summary>
/// <remarks>
/// <para>
/// On .NET the arrays come from the pinned object heap (<c>GC.AllocateArray(pinned: true)</c>, or pooled arrays of
/// that heap) and there is nothing to release: the GC frees them when they are no longer referenced.
/// </para>
/// <para>
/// .NET Framework has no pinned object heap: each array is pinned with a
/// <see cref="System.Runtime.InteropServices.GCHandle"/> that this object owns, and <see cref="Dispose"/> frees them
/// all. The owner disposes it on every exit path (a <c>finally</c>) after the last use of the pointers and never uses
/// the arrays through a pointer again; a disposed instance refuses new pins. The handles live in this object, not in a process-wide table, so concurrent operations share no lock. A
/// finalizer frees the handles of an instance that was never disposed (a safety net only: the handle would otherwise
/// keep the array pinned, and alive, for the life of the process).
/// </para>
/// <para>Not thread-safe: one operation, one thread at a time.</para>
/// </remarks>
internal sealed class ArrayPins : IDisposable
{
	[ThreadStatic]
	private static int liveOnThread;

#if !NET
	private GCHandle[]? handles;
#endif
	private int count;
	private bool disposed;

#if !NET
	/// <summary>
	/// Finalizes an instance of the <see cref="ArrayPins"/> class. Frees the handles of an instance that was never
	/// disposed.
	/// </summary>
	~ArrayPins()
	{
		this.FreeHandles();
	}
#endif

	/// <summary>
	/// Gets the number of pins taken on the current thread and not released yet, over all instances (tests: a decode
	/// leaves it as it found it).
	/// </summary>
	internal static int LiveOnThread => liveOnThread;

	/// <summary>Gets the number of arrays pinned by this instance and not released yet.</summary>
	internal int Count => this.count;

	/// <summary>Allocates a cleared array that stays at its address until <see cref="Dispose"/>.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="length">The length.</param>
	/// <returns>The array.</returns>
	public T[] Allocate<T>(int length)
		where T : unmanaged
	{
#if NET
		return this.Pin(GC.AllocateArray<T>(length, pinned: true));
#else
		return this.Pin(new T[length]);
#endif
	}

	/// <summary>
	/// Keeps <paramref name="array"/> at its address until <see cref="Dispose"/>. On .NET the array must come from the
	/// pinned object heap (<see cref="Allocate{T}"/>, <c>LargeArrayPool.RentPinned</c>).
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="array">The array.</param>
	/// <returns><paramref name="array"/>.</returns>
	public T[] Pin<T>(T[] array)
		where T : unmanaged
	{
		Arguments.ThrowIfDisposed(this.disposed, this);
#if !NET
		GCHandle[] list = this.handles ??= new GCHandle[8];
		if (this.count == list.Length)
		{
			Array.Resize(ref this.handles, list.Length * 2);
		}

		this.handles![this.count] = GCHandle.Alloc(array, GCHandleType.Pinned);
#endif
		this.count++;
		liveOnThread++;
		return array;
	}

	/// <summary>Releases every pin: the arrays must not be used through pointers any more.</summary>
	public void Dispose()
	{
		if (this.disposed)
		{
			return;
		}

		this.disposed = true;
		liveOnThread -= this.count;
#if !NET
		this.FreeHandles();
		GC.SuppressFinalize(this);
#endif
		this.count = 0;
	}

#if !NET
	private void FreeHandles()
	{
		if (this.handles is GCHandle[] list)
		{
			for (int i = 0; i < this.count; i++)
			{
				list[i].Free();
			}

			this.handles = null;
		}
	}
#endif
}
