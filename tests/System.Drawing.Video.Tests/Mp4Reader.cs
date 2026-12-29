// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace System.Drawing.Video.Tests;

/// <summary>Reads the boxes of an MP4 file, and the samples of its tracks from the tables, for the tests.</summary>
internal sealed class Mp4Reader
{
	private static readonly string[] Containers = ["moov", "trak", "mdia", "minf", "stbl", "edts", "dinf"];

	public Mp4Reader(byte[] file)
	{
		this.File = file;
		List<Box> boxes = this.Read(0, file.Length);
		this.Boxes = boxes;
		foreach (Box track in boxes.Where(b => b.Type == "moov").SelectMany(b => b.Children).Where(b => b.Type == "trak"))
		{
			this.Tracks.Add(new Track(this, track));
		}
	}

	public byte[] File { get; }

	public List<Box> Boxes { get; }

	public List<Track> Tracks { get; } = [];

	public Track Video => this.Tracks.Single(t => t.Handler == "vide");

	public Track Sound => this.Tracks.Single(t => t.Handler == "soun");

	public uint U32(long at) => BinaryPrimitives.ReadUInt32BigEndian(this.File.AsSpan((int)at));

	public ulong U64(long at) => BinaryPrimitives.ReadUInt64BigEndian(this.File.AsSpan((int)at));

	private List<Box> Read(long start, long end)
	{
		List<Box> boxes = [];
		while (start < end)
		{
			Assert.True(end - start >= 8, "A box is cut off.");
			long size = this.U32(start), header = 8;
			string type = Encoding.ASCII.GetString(this.File, (int)start + 4, 4);
			if (size == 1)
			{
				size = (long)this.U64(start + 8);
				header = 16;
			}

			Assert.True(size >= header && size <= end - start, $"The box {type} at {start} has a wrong length: {size}.");
			boxes.Add(new Box(type, start + header, start + size, Containers.Contains(type) ? this.Read(start + header, start + size) : []));
			start += size;
		}

		return boxes;
	}

	internal sealed record Box(string Type, long Start, long End, List<Box> Children)
	{
		public Box? Find(string type) => this.Type == type ? this : this.Children.Select(c => c.Find(type)).FirstOrDefault(c => c != null);
	}

	internal sealed class Track
	{
		public Track(Mp4Reader file, Box track)
		{
			this.Box = track;
			this.Handler = Encoding.ASCII.GetString(file.File, (int)track.Find("hdlr")!.Start + 8, 4);
			this.Scale = file.U32(track.Find("mdhd")!.Start + (file.File[track.Find("mdhd")!.Start] == 1 ? 20 : 12));
			long entry = track.Find("stsd")!.Start + 8;
			this.Entry = Encoding.ASCII.GetString(file.File, (int)entry + 4, 4);

			long times = track.Find("stts")!.Start;
			for (int i = 0; i < file.U32(times + 4); i++)
			{
				this.Durations.AddRange(Enumerable.Repeat(file.U32(times + 8 + (i * 8) + 4), (int)file.U32(times + 8 + (i * 8))));
			}

			long sizes = track.Find("stsz")!.Start, chunks = track.Find("stsc")!.Start;
			Box offsets = track.Find("stco") ?? track.Find("co64")!;
			int chunkCount = (int)file.U32(offsets.Start + 4), runs = (int)file.U32(chunks + 4), sample = 0;
			for (int chunk = 0, run = 0; chunk < chunkCount; chunk++)
			{
				while (run + 1 < runs && file.U32(chunks + 8 + ((run + 1) * 12)) == chunk + 1)
				{
					run++;
				}

				long at = offsets.Type == "co64" ? (long)file.U64(offsets.Start + 8 + (chunk * 8)) : file.U32(offsets.Start + 8 + (chunk * 4));
				for (uint i = 0; i < file.U32(chunks + 8 + (run * 12) + 4); i++)
				{
					uint size = file.U32(sizes + 12 + (sample++ * 4));
					this.Samples.Add((at, size));
					at += size;
				}
			}

			Assert.Equal((int)file.U32(sizes + 8), sample);
			Assert.Equal(sample, this.Durations.Count);
			if (track.Find("stss") is { } keys)
			{
				this.Keys = Enumerable.Range(0, (int)file.U32(keys.Start + 4)).Select(i => (int)file.U32(keys.Start + 8 + (i * 4)) - 1).ToList();
			}
		}

		public Box Box { get; }

		public string Handler { get; }

		public string Entry { get; }

		public uint Scale { get; }

		public List<uint> Durations { get; } = [];

		public List<(long Offset, uint Size)> Samples { get; } = [];

		/// <summary>Gets the samples that decoding can start at, or null when it can start at each.</summary>
		public List<int>? Keys { get; }

		public double Seconds => this.Durations.Sum(d => (long)d) / (double)this.Scale;
	}
}
