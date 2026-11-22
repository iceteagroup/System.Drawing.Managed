// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Specifies the attributes of a bitmap image.
	/// </summary>
	public sealed class BitmapData : IDisposable
	{
		/// <summary>
		/// Gets or sets the engine lock that <see cref="Bitmap.UnlockBits(BitmapData)"/> releases.
		/// </summary>
		internal PixelLock? Lock { get; set; }

		/// <summary>
		/// Gets or sets the bitmap that holds the lock.
		/// </summary>
		internal Bitmap? Owner { get; set; }

		/// <summary>
		/// Gets or sets the pixel width of the <see cref='Bitmap'/>.
		/// </summary>
		public int Width { get; set; }

		/// <summary>
		/// Gets or sets the pixel height of the <see cref='Bitmap'/>.
		/// </summary>
		public int Height { get; set; }

		/// <summary>
		/// Gets or sets the stride width of the <see cref='Bitmap'/>.
		/// </summary>
		public int Stride { get; set; }

		/// <summary>
		/// Gets or sets the format of the pixel information in this <see cref='Bitmap'/>.
		/// </summary>
		public PixelFormat PixelFormat { get; set; }

		/// <summary>
		/// Gets or sets specifies the address of the pixel data.
		/// </summary>
		public IntPtr Scan0 { get; set; }

		/// <summary>
		/// Gets or sets the reserved value. Not used.
		/// </summary>
		public int Reserved { get; set; }

		/// <summary>
		/// Releases the lock without writing the pixels back (SDM extension; <see cref="Bitmap.UnlockBits(BitmapData)"/>
		/// is the GDI+ way to release a lock).
		/// </summary>
		/// <remarks>
		/// <note type="warning">
		/// Use this method only if you are not calling <see cref="Bitmap.UnlockBits(BitmapData)"/>: a lock that views
		/// the bitmap's memory directly has already changed the bitmap.
		/// </note>
		/// </remarks>
		public void Dispose()
		{
			PixelLock? l = this.Lock;
			this.Lock = null;
			l?.Abandon();
		}
	}
}
