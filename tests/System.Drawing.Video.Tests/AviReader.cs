// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace System.Drawing.Video.Tests;

/// <summary>
/// Reads an AVI file back for the tests, chunk by chunk, and checks on the way that everything adds up: the RIFF forms
/// ('AVI ', then 'AVIX' for a long file), the lists, the chunks at even offsets, and the three kinds of index against
/// the chunks they point to: 'idx1' of the first form, the 'ix00' and 'ix01' chunks that end each 'movi' list, and
/// the 'indx' chunks of the stream headers that point to those.
/// </summary>
internal sealed class AviReader
{
	private readonly List<(string Id, long Offset, uint Size, uint Duration)> formIndexes = [];

	public AviReader(byte[] file)
	{
		this.File = file;
		int at = 0;
		while (at < file.Length)
		{
			Assert.Equal("RIFF", Tag(at));
			int end = at + 8 + (int)U32(at + 4);
			Assert.True(end <= file.Length, $"The form at {at} ends after the file.");
			Assert.Equal(this.Forms == 0 ? "AVI " : "AVIX", Tag(at + 8));
			this.Forms++;
			this.FormLengths.Add(end - at);
			at += 12;
			while (at < end)
			{
				string id = Tag(at);
				int size = (int)U32(at + 4);
				Assert.True(at + 8 + size <= end, $"The chunk {id} at {at} ends after its form.");
				if (id == "LIST" && Tag(at + 8) == "hdrl" && this.Forms == 1)
				{
					this.ReadHeaders(at + 12, at + 8 + size);
				}
				else if (id == "LIST" && Tag(at + 8) == "movi")
				{
					this.ReadMovie(at, at + 8 + size);
				}
				else if (id == "idx1" && this.Forms == 1)
				{
					this.ReadOldIndex(at + 8, size);
				}
				else
				{
					Assert.Fail($"Unexpected chunk {id} at {at}.");
				}

				at += 8 + size + (size & 1);
			}

			Assert.Equal(end, at);
		}

		// The index of indexes of each stream lists the index chunks of that stream, in the order of the forms.
		Assert.True(this.HasOldIndex);
		for (int s = 0; s < this.Streams.Count; s++)
		{
			string id = s == 0 ? "ix00" : "ix01";
			Assert.Equal(this.formIndexes.Where(f => f.Id == id).Select(f => (f.Offset, f.Size, f.Duration)), this.SuperIndexes[s]);
		}

		Assert.Equal((uint)this.Chunks.Count(c => c.Id == "00dc"), this.TotalFrames);
	}

	public byte[] File { get; }

	public int Forms { get; private set; }

	public List<int> FormLengths { get; } = [];

	public uint[] MainHeader { get; private set; } = [];

	/// <summary>The stream headers: their two type codes, then their numbers.</summary>
	public List<(string Type, string Handler, uint[] Fields)> Streams { get; } = [];

	public List<byte[]> Formats { get; } = [];

	public List<List<(long Offset, uint Size, uint Duration)>> SuperIndexes { get; } = [];

	/// <summary>The number of frames of all forms, from the extended header.</summary>
	public uint TotalFrames { get; private set; }

	/// <summary>The picture and sound chunks of all forms: the id, the offset of the chunk header, the size of the data and the form.</summary>
	public List<(string Id, int Offset, int Size, int Form)> Chunks { get; } = [];

	public bool HasOldIndex { get; private set; }

	public IEnumerable<byte[]> Frames => this.Chunks.Where(c => c.Id == "00dc").Select(c => this.File.AsSpan(c.Offset + 8, c.Size).ToArray());

	public byte[] Audio => this.Chunks.Where(c => c.Id == "01wb").SelectMany(c => this.File.AsSpan(c.Offset + 8, c.Size).ToArray()).ToArray();

	private string Tag(int at) => Encoding.ASCII.GetString(this.File, at, 4);

	private uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(this.File.AsSpan(at));

	private long U64(int at) => BinaryPrimitives.ReadInt64LittleEndian(this.File.AsSpan(at));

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
			if (Tag(at + 8) == "odml")
			{
				Assert.Equal("dmlh", Tag(at + 12));
				Assert.Equal(4u, U32(at + 16));
				this.TotalFrames = U32(at + 20);
				Assert.Equal(listEnd, at + 24);
				at = listEnd;
				continue;
			}

			Assert.Equal("strl", Tag(at + 8));
			Assert.Equal("strh", Tag(at + 12));
			Assert.Equal(56u, U32(at + 16));
			this.Streams.Add((Tag(at + 20), Tag(at + 24), this.Numbers(at + 28, 12)));
			Assert.Equal("strf", Tag(at + 76));
			int format = (int)U32(at + 80);
			this.Formats.Add(this.File.AsSpan(at + 84, format).ToArray());
			int index = at + 84 + format + (format & 1);

			// AVISUPERINDEX: entries of four numbers, an index of indexes.
			Assert.Equal("indx", Tag(index));
			int indexSize = (int)U32(index + 4);
			Assert.Equal(new byte[] { 4, 0, 0, 0 }, this.File.AsSpan(index + 8, 4).ToArray());
			int used = (int)U32(index + 12);
			Assert.Equal(this.Streams.Count == 1 ? "00dc" : "01wb", Tag(index + 16));
			Assert.True(24 + (used * 16) <= indexSize);
			this.SuperIndexes.Add(Enumerable.Range(0, used).Select(i => (U64(index + 32 + (i * 16)), U32(index + 40 + (i * 16)), U32(index + 44 + (i * 16)))).ToList());
			Assert.All(this.File.AsSpan(index + 32 + (used * 16), indexSize - 24 - (used * 16)).ToArray(), b => Assert.Equal(0, b));
			Assert.Equal(listEnd, index + 8 + indexSize);
			at = listEnd;
		}

		Assert.Equal(end, at);
	}

	private void ReadMovie(int list, int end)
	{
		int first = this.Chunks.Count;
		int at = list + 12;
		while (at < end)
		{
			string id = Tag(at);
			int size = (int)U32(at + 4);
			Assert.Equal(0, at & 1);
			if (id is "ix00" or "ix01")
			{
				// AVISTDINDEX: entries of two numbers, an index of the chunks of this form for one stream.
				string stream = id == "ix00" ? "00dc" : "01wb";
				(string Id, int Offset, int Size, int Form)[] chunks = this.Chunks.Skip(first).Where(c => c.Id == stream).ToArray();
				Assert.Equal(new byte[] { 2, 0, 0, 1 }, this.File.AsSpan(at + 8, 4).ToArray());
				Assert.Equal((uint)chunks.Length, U32(at + 12));
				Assert.Equal(stream, Tag(at + 16));
				long from = U64(at + 20);
				Assert.Equal(24 + (chunks.Length * 8), size);
				for (int i = 0; i < chunks.Length; i++)
				{
					Assert.Equal(chunks[i].Offset + 8, from + U32(at + 32 + (i * 8)));
					Assert.Equal((uint)chunks[i].Size | (stream == "00dc" && chunks[i].Size == 0 ? 0x80000000 : 0), U32(at + 36 + (i * 8)));
				}

				// The time of the index: frames, or samples of all channels.
				uint duration = stream == "00dc" ? (uint)chunks.Length : (uint)(chunks.Sum(c => (long)c.Size) / this.Streams[1].Fields[9]);
				this.formIndexes.Add((id, at, (uint)size + 8, duration));
			}
			else
			{
				Assert.True(id is "00dc" or "01wb", $"Unexpected chunk {id} at {at}.");
				Assert.DoesNotContain(this.formIndexes, f => f.Offset > list);
				this.Chunks.Add((id, at, size, this.Forms));
			}

			at += 8 + size + (size & 1);
		}

		Assert.Equal(end, at);
		if (this.Forms == 1)
		{
			this.FirstMovieType = list + 8;
		}
	}

	private int FirstMovieType { get; set; }

	private void ReadOldIndex(int at, int size)
	{
		this.HasOldIndex = true;
		(string Id, int Offset, int Size, int Form)[] chunks = this.Chunks.Where(c => c.Form == 1).ToArray();
		Assert.Equal(chunks.Length * 16, size);
		Assert.Equal((uint)chunks.Count(c => c.Id == "00dc"), this.MainHeader[4]);
		for (int i = 0; i < chunks.Length; i++, at += 16)
		{
			Assert.Equal(chunks[i].Id, Tag(at));
			Assert.Equal(chunks[i].Id == "00dc" && chunks[i].Size == 0 ? 0u : 0x10u, U32(at + 4));
			Assert.Equal((uint)(chunks[i].Offset - this.FirstMovieType), U32(at + 8));
			Assert.Equal((uint)chunks[i].Size, U32(at + 12));
		}
	}
}
