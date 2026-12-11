// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Memory;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>
/// The player state of one <c>Graphics.EnumerateMetafile</c> call: the WMF or EMF/EMF+ player (object tables, device
/// context, transforms, EMF+ state) that <see cref="Metafile.PlayRecord"/> plays records into, and the records to
/// report. Each enumeration has its own state; the active enumerations of a thread are found by
/// <see cref="Find"/>, the innermost first, so enumerations can nest and run on several threads at once.
/// </summary>
/// <remarks>
/// Playing every reported record in order draws what <c>Graphics.DrawImage</c> draws: the players are the same, the
/// cursor follows their validation and the records the players skip in an EMF+ dual metafile are not reported.
/// </remarks>
internal sealed class MetafileEnumeration : IDisposable
{
	[ThreadStatic]
	private static MetafileEnumeration? innermost;

	private MetafileEnumeration? outer;
	private readonly Metafile owner;
	private readonly byte[] data;
	private readonly int recordsOffset;
	private readonly bool isWmf;
	private readonly bool isEmfPlus;
	private readonly Graphics? graphics;
	private readonly GraphicsState? state;
	private WmfPlayback? wmf;
	private EmfPlayback? emf;
	private int recordCount;
	private bool stopped;
	private bool disposed;

	private MetafileEnumeration(Metafile owner, Graphics? graphics, RectangleF destination)
	{
		this.owner = owner;
		this.outer = innermost;
		this.graphics = graphics;
		WmfHeader? wmfHeader = null;
		EmfHeader? emfHeader = owner.EnhancedHeader;
		byte[] bytes = owner.Bytes;
		if (emfHeader is null)
		{
			if (owner.GetEmbeddedEmf() is (byte[] embedded, EmfHeader embeddedHeader))
			{
				// GDI+ plays the EMF a WMF embeds (META_ESCAPE_ENHANCED_METAFILE) instead of its WMF records.
				bytes = embedded;
				emfHeader = embeddedHeader;
			}
			else
			{
				wmfHeader = owner.Header;
			}
		}

		this.data = bytes;
		this.isWmf = wmfHeader is not null;
		this.isEmfPlus = emfHeader?.IsEmfPlus == true;
		this.recordsOffset = wmfHeader?.RecordsOffset ?? 0;
		if (graphics is not null)
		{
			RectangleF frame = default;
			bool playable = wmfHeader is not null
				? WmfPlayback.TryGetFrame(bytes, wmfHeader, destination, out frame)
				: EmfPlayback.CanPlay(emfHeader!, destination, owner.NestingDepth, out _);
			if (playable)
			{
				this.state = graphics.Save();
				try
				{
					if (wmfHeader is not null)
					{
						this.wmf = new WmfPlayback(graphics, frame, wmfHeader.UnitsPerInch, destination, new WmfPlaybackReport());
					}
					else
					{
						this.emf = new EmfPlayback(graphics, emfHeader!, destination, new EmfPlaybackReport(owner.ParentReport), owner.NestingDepth);
						this.emf.Begin();
					}
				}
				catch (Exception e) when (e is not OutOfMemoryException)
				{
					// Like Graphics.DrawImage: a metafile that cannot be set up draws nothing.
					this.emf?.Dispose();
					this.emf = null;
					this.wmf = null;
				}
			}
		}

		innermost = this;
	}

	/// <summary>Gets the metafile being enumerated.</summary>
	public Metafile Owner => this.owner;

	/// <summary>Gets the bytes whose records are enumerated (the EMF a WMF embeds, when it is played instead).</summary>
	public byte[] Data => this.data;

	/// <summary>
	/// Starts an enumeration of <paramref name="metafile"/> whose frame maps onto <paramref name="destination"/> of
	/// <paramref name="graphics"/>, and makes it the innermost active enumeration of the current thread. The graphics
	/// state is saved and restored by <see cref="Dispose"/>.
	/// </summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="graphics">The target, or <see langword="null"/> when nothing can be drawn (records are still enumerated).</param>
	/// <param name="destination">The destination of the frame, in the world coordinates of <paramref name="graphics"/>.</param>
	/// <returns>The enumeration; dispose it on the same thread.</returns>
	public static MetafileEnumeration Begin(Metafile metafile, Graphics? graphics, RectangleF destination)
	{
		Arguments.ThrowIfNull(metafile);
		return new MetafileEnumeration(metafile, graphics, destination);
	}

	/// <summary>Returns the innermost active enumeration of <paramref name="metafile"/> on the current thread.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <returns>The enumeration, or <see langword="null"/> when the metafile is not being enumerated on this thread.</returns>
	public static MetafileEnumeration? Find(Metafile metafile)
	{
		for (MetafileEnumeration? e = innermost; e is not null; e = e.outer)
		{
			if (ReferenceEquals(e.owner, metafile))
			{
				return e;
			}
		}

		return null;
	}

	/// <summary>Creates a cursor over the records to report.</summary>
	/// <returns>The cursor.</returns>
	public MetafileRecordCursor CreateCursor() => new(this.data, this.recordsOffset, this.isWmf, this.isEmfPlus);

	/// <summary>
	/// Plays one record into the target of the enumeration, with the player state of the enumeration. Records of the
	/// other format (EMF or EMF+ records in a WMF, WMF records in an EMF) are ignored; after a record that fails, or
	/// after the end-of-file record, nothing is played, as in <c>Graphics.DrawImage</c>.
	/// </summary>
	/// <param name="type">The record type, as <see cref="EmfPlusRecordType"/> reports it.</param>
	/// <param name="flags">The record flags (EMF+ records).</param>
	/// <param name="recordData">The record data, without the record header.</param>
	public void Play(int type, int flags, ReadOnlySpan<byte> recordData)
	{
		if (this.stopped || this.disposed)
		{
			return;
		}

		if (this.wmf is not null)
		{
			this.PlayWmf(type, recordData);
		}
		else if (this.emf is not null)
		{
			this.PlayEmf(type, flags, recordData);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (this.disposed)
		{
			return;
		}

		this.disposed = true;
		try
		{
			this.wmf?.Dispose();
			this.emf?.Dispose();
		}
		finally
		{
			this.wmf = null;
			this.emf = null;
			if (this.state is not null)
			{
				this.graphics!.Restore(this.state);
			}

			// Unlink from the active enumerations of this thread (normally the innermost one).
			if (ReferenceEquals(innermost, this))
			{
				innermost = this.outer;
			}
			else
			{
				for (MetafileEnumeration? e = innermost; e is not null; e = e.outer)
				{
					if (ReferenceEquals(e.outer, this))
					{
						e.outer = this.outer;
						break;
					}
				}
			}
		}
	}

	private void PlayWmf(int type, ReadOnlySpan<byte> recordData)
	{
		if ((type & ~0xFFFF) != (int)EmfPlusRecordType.WmfRecordBase)
		{
			return;
		}

		ushort function = (ushort)type;
		if ((WmfRecordType)function == WmfRecordType.Eof || this.recordCount >= WmfLimits.MaxRecords)
		{
			this.stopped = true;
			return;
		}

		this.recordCount++;
		if (!this.wmf!.PlaySingle(function, recordData, -1))
		{
			this.stopped = true;
		}
	}

	private void PlayEmf(int type, int flags, ReadOnlySpan<byte> recordData)
	{
		if (type is >= (int)EmfPlusRecordType.EmfPlusRecordBase and <= 0xFFFF)
		{
			if (!this.emf!.PlayPlusRecord((ushort)type, unchecked((ushort)flags), recordData))
			{
				this.stopped = true;
			}

			return;
		}

		if (type is <= 0 or >= (int)EmfPlusRecordType.EmfPlusRecordBase)
		{
			return;
		}

		if ((EmfRecordType)type == EmfRecordType.Eof || this.recordCount >= EmfLimits.MaxRecords)
		{
			this.stopped = true;
			return;
		}

		this.recordCount++;

		// The EMF players read the fields at their offsets in the record ([MS-EMF] 2.3), Type and Size included.
		int length = checked(recordData.Length + 8);
		byte[] buffer = ArrayBuffers<byte>.Rent(length);
		try
		{
			BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)type);
			BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), (uint)length);
			recordData.CopyTo(buffer.AsSpan(8));
			if (!this.emf!.PlaySingle(new EmfRecord((uint)type, buffer.AsSpan(0, length)), -1))
			{
				this.stopped = true;
			}
		}
		finally
		{
			Array.Clear(buffer, 0, length);
			ArrayBuffers<byte>.Return(buffer);
		}
	}
}
