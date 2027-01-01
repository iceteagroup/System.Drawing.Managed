// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>The shapes of a picture that the GPU has not drawn yet.</summary>
internal sealed class GpuRecording
{
	private const int MaxKept = 2;
	private const int MaxKeptBytes = 1 << 26;
	private static readonly Stack<GpuRecording> Kept = new();

	// Scratch memory of GroupAdded.
	private readonly GpuList<GpuInstance> grouped = new();
	private readonly GpuList<GpuDraw> runs = new();

	public GpuList<GpuInstance> Instances { get; } = new();

	public GpuList<GpuPaint> Paints { get; } = new();

	/// <summary>Gets the coverage, the texels and the tables.</summary>
	public GpuList<byte> Data { get; } = new();

	public GpuList<GpuDraw> Draws { get; } = new();

	public GpuList<GpuBlur> Blurs { get; } = new();

	/// <summary>Gets the images to reduce first.</summary>
	public GpuList<GpuReduced> Reduced { get; } = new();

	/// <summary>Gets the passes that reduce them.</summary>
	public GpuList<GpuStep> Steps { get; } = new();

	/// <summary>Gets the weights of these passes.</summary>
	public GpuList<float> Numbers { get; } = new();

	/// <summary>Gets or sets the rows of the texture that <see cref="Blurs"/> take.</summary>
	public int BlurRows { get; set; }

	/// <summary>Gets or sets its columns that they take.</summary>
	public int BlurColumns { get; set; }

	/// <summary>Gets or sets where the next blur goes: right of the last one, or below this row of blurs.</summary>
	public Point NextBlur { get; set; }

	/// <summary>Gets the offsets of the tables in <see cref="Data"/>.</summary>
	public Dictionary<object, uint> Tables { get; } = new();

	/// <summary>Gets or sets the pixels the shapes may change.</summary>
	public Rectangle Bounds { get; set; }

	/// <summary>Gets or sets the colour of all pixels before the shapes, when that is known.</summary>
	public uint? Clear { get; set; }

	/// <summary>Gets or sets the highest <see cref="GpuDraw.Level"/>.</summary>
	public int MaxLevel { get; set; }

	/// <summary>Gets a value indicating whether there is nothing to draw.</summary>
	public bool IsEmpty => this.Draws.Count == 0 && this.Clear is null;

	public static GpuRecording Rent()
	{
		lock (Kept)
		{
			return Kept.Count > 0 ? Kept.Pop() : new GpuRecording();
		}
	}

	/// <summary>Frees the memory of the recordings that nobody uses.</summary>
	public static void ReleaseKept()
	{
		lock (Kept)
		{
			Kept.Clear();
		}
	}

	/// <summary>Gives an empty recording back.</summary>
	public void Return()
	{
		lock (Kept)
		{
			if (Kept.Count < MaxKept && this.Data.Items.Length <= MaxKeptBytes)
			{
				Kept.Push(this);
			}
		}
	}

	/// <summary>Adds bytes at an offset the shaders can read words from.</summary>
	public int AddData(int bytes)
	{
		this.Data.Extend(-this.Data.Count & 3);
		return this.Data.Extend(bytes);
	}

	/// <summary>Adds colours.</summary>
	/// <returns>The index of the first, in words, and the place to write them.</returns>
	public uint AddColors(int count, out Span<uint> colors)
	{
		int first = this.AddData(checked(count * 4));
		colors = MemoryMarshal.Cast<byte, uint>(this.Data.Items.AsSpan(first, count * 4));
		return (uint)first / 4;
	}

	/// <summary>
	/// Draws the shapes that are added to the pixels by program, whatever their order: the sum is the same. The sparks of a
	/// firework have several shapes each, and every change of the program costs time.
	/// </summary>
	public void GroupAdded()
	{
		GpuDraw[] draws = this.Draws.Items;
		int to = 0;
		for (int i = 0; i < this.Draws.Count;)
		{
			int end = i;
			ulong programs = 0;
			while (end < this.Draws.Count && IsAdded(draws[end]) && draws[end].Level == draws[i].Level
				&& (end == i || draws[end].First == draws[end - 1].First + draws[end - 1].Count))
			{
				programs |= 1UL << (int)draws[end].Program;
				end++;
			}

			if (end - i <= 2)
			{
				end = Math.Max(end, i + 1);
				for (; i < end; i++)
				{
					draws[to++] = draws[i];
				}

				continue;
			}

			// There is at most one draw for every program: they fit where the draws were.
			GpuInstance[] items = this.Instances.Items;
			int first = draws[i].First, level = draws[i].Level, count = draws[end - 1].First + draws[end - 1].Count - first, next = first;
			this.grouped.Count = 0;
			this.grouped.Extend(count);
			items.AsSpan(first, count).CopyTo(this.grouped.Items);
			this.runs.Count = 0;
			this.runs.Extend(end - i);
			Array.Copy(draws, i, this.runs.Items, 0, end - i);
			for (int program = 0; programs >> program != 0; program++)
			{
				int start = next;
				for (int k = 0; k < this.runs.Count; k++)
				{
					GpuDraw run = this.runs.Items[k];
					if ((int)run.Program == program)
					{
						this.grouped.Items.AsSpan(run.First - first, run.Count).CopyTo(items.AsSpan(next));
						next += run.Count;
					}
				}

				if (next > start)
				{
					draws[to++] = new GpuDraw { First = start, Count = next - start, Level = level, Program = (GpuProgram)program };
				}
			}

			i = end;
		}

		this.Draws.Count = to;
	}

	/// <summary>Forgets everything.</summary>
	/// <param name="gpu">The device that gets the textures back.</param>
	public void Reset(GpuDevice gpu)
	{
		for (int i = 0; i < this.Draws.Count; i++)
		{
			ref GpuDraw draw = ref this.Draws.Items[i];
			if (draw.Image is { } image)
			{
				gpu.Return(image);
				draw.Image = null;
			}
		}

		for (int i = 0; i < this.Reduced.Count; i++)
		{
			ref GpuReduced image = ref this.Reduced.Items[i];
			gpu.Return(image.Source);
			gpu.Return(image.Target);
			image = default;
		}

		this.Reduced.Count = 0;
		this.Steps.Count = 0;
		this.Numbers.Count = 0;
		this.Instances.Count = 0;
		this.Paints.Count = 0;
		this.Data.Count = 0;
		this.Draws.Count = 0;
		this.Blurs.Count = 0;
		this.BlurRows = 0;
		this.BlurColumns = 0;
		this.NextBlur = Point.Empty;
		this.Tables.Clear();
		this.Bounds = Rectangle.Empty;
		this.Clear = null;
		this.MaxLevel = 0;
	}

	private static bool IsAdded(in GpuDraw draw) => draw.Image is null && draw.Program is GpuProgram.AddBlend or GpuProgram.AddShape or GpuProgram.AddSolidShape
		or GpuProgram.GradientAdd or GpuProgram.RadialAdd or GpuProgram.RadialSlopeAdd or GpuProgram.AddGradientShape or GpuProgram.AddRadialShape;
}
