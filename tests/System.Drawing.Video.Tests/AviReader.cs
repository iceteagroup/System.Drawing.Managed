// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace System.Drawing.Video.Tests;

/// <summary>
/// Reads an AVI file back for the tests, chunk by chunk, and checks on the way that every size adds up: the RIFF form,
/// the lists, the chunks at even offsets and the index entries against the chunks they point to.
/// </summary>
internal sealed class AviReader
{
	public AviReader(byte[] file)
	{
		this.File = file;
		Assert.Equal("RIFF", Tag(0));
		Assert.Equal((uint)file.Length - 8, U32(4));
		Assert.Equal("AVI ", Tag(8));
		int at = 12;
		while (at < file.Length)
		{
			string id = Tag(at);
			int size = (int)U32(at + 4);
			Assert.True(at + 8 + size <= file.Length, $"The chunk {id} at {at} ends after the file.");
			if (id == "LIST" && Tag(at + 8) == "hdrl")
			{
				this.ReadHeaders(at + 12, at + 8 + size);
			}
			else if (id == "LIST" && Tag(at + 8) == "movi")
			{
				this.MoviType = at + 8;
				this.ReadMovie(at + 12, at + 8 + size);
			}
			else if (id == "idx1")
			{
				this.ReadIndex(at + 8, size);
			}
			else
			{
				Assert.Fail($"Unexpected chunk {id} at {at}.");
			}

			at += 8 + size + (size & 1);
		}

		Assert.Equal(file.Length, at);
	}

	public byte[] File { get; }

	public uint[] MainHeader { get; private set; } = [];

	/// <summary>The stream headers: their two type codes, then their numbers.</summary>
	public List<(string Type, string Handler, uint[] Fields)> Streams { get; } = [];

	public List<byte[]> Formats { get; } = [];

	/// <summary>The chunks of the 'movi' list: the id, the offset of the chunk header and the size of the data.</summary>
	public List<(string Id, int Offset, int Size)> Chunks { get; } = [];

	public int MoviType { get; private set; }

	public bool HasIndex { get; private set; }

	public IEnumerable<byte[]> Frames => this.Chunks.Where(c => c.Id == "00dc").Select(c => this.File.AsSpan(c.Offset + 8, c.Size).ToArray());

	public byte[] Audio => this.Chunks.Where(c => c.Id == "01wb").SelectMany(c => this.File.AsSpan(c.Offset + 8, c.Size).ToArray()).ToArray();

	private string Tag(int at) => Encoding.ASCII.GetString(this.File, at, 4);

	private uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(this.File.AsSpan(at));

	private uint[] Numbers(int at, int count) => Enumerable.Range(0, count).Select(i => this.U32(at + (i * 4))).ToArray();

	private void ReadHeaders(int at, int end)
	{
		Assert.Equal("avih", Tag(at));
		Assert.Equal(56u, U32(at + 4));
		this.MainHeader = this.Numbers(at + 8, 14);
		at += 64;
		while (at < end)
		{
			Assert.Equal("LIST", Tag(at));
			int listEnd = at + 8 + (int)U32(at + 4);
			Assert.Equal("strl", Tag(at + 8));
			Assert.Equal("strh", Tag(at + 12));
			Assert.Equal(56u, U32(at + 16));
			this.Streams.Add((Tag(at + 20), Tag(at + 24), this.Numbers(at + 28, 12)));
			Assert.Equal("strf", Tag(at + 76));
			int format = (int)U32(at + 80);
			this.Formats.Add(this.File.AsSpan(at + 84, format).ToArray());
			Assert.Equal(listEnd, at + 84 + format + (format & 1));
			at = listEnd;
		}

		Assert.Equal(end, at);
	}

	private void ReadMovie(int at, int end)
	{
		while (at < end)
		{
			int size = (int)U32(at + 4);
			Assert.Equal(0, at & 1);
			this.Chunks.Add((Tag(at), at, size));
			at += 8 + size + (size & 1);
		}

		Assert.Equal(end, at);
	}

	private void ReadIndex(int at, int size)
	{
		this.HasIndex = true;
		Assert.Equal(this.Chunks.Count * 16, size);
		for (int i = 0; i < this.Chunks.Count; i++, at += 16)
		{
			(string id, int offset, int chunkSize) = this.Chunks[i];
			Assert.Equal(id, Tag(at));
			Assert.Equal(id == "00dc" && chunkSize == 0 ? 0u : 0x10u, U32(at + 4));
			Assert.Equal((uint)(offset - this.MoviType), U32(at + 8));
			Assert.Equal((uint)chunkSize, U32(at + 12));
		}
	}
}
