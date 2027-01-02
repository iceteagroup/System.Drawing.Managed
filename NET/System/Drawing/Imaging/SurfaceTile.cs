// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Imaging
{
	/// <summary>
	/// The pattern of a material: translucent black and white that goes over any colour and continues at the sides. It is
	/// computed when it is first drawn.
	/// </summary>
	internal sealed class SurfaceTile
	{
		internal static readonly SurfaceTile Brushed = new(256, 128, 1F, Scratches);
		internal static readonly SurfaceTile Wood = new(1024, 512, 0.5F, Grain);
		internal static readonly SurfaceTile Carbon = new(32, 32, 0.5F, (values, width, height) => Weave(values, width, height, 1F));
		internal static readonly SurfaceTile LightCarbon = new(32, 32, 0.5F, (values, width, height) => Weave(values, width, height, 0.45F));
		internal static readonly SurfaceTile Leather = new(384, 384, 0.5F, Hide);
		internal static readonly SurfaceTile Paper = new(384, 384, 0.5F, Fibers);
		internal static readonly SurfaceTile Marble = new(512, 512, 1F, (values, width, height) => Veins(values, width, height, -1F));
		internal static readonly SurfaceTile DarkMarble = new(512, 512, 1F, (values, width, height) => Veins(values, width, height, 1F));
		internal static readonly SurfaceTile Slate = new(512, 512, 0.5F, Layers);
		internal static readonly SurfaceTile Concrete = new(512, 512, 0.5F, Pores);
		internal static readonly SurfaceTile Foil = new(16, 16, 0.5F, Lines);

		private readonly int width;
		private readonly int height;
		private readonly Action<float[], int, int> create;
		private Bitmap? bitmap;

		private SurfaceTile(int width, int height, float scale, Action<float[], int, int> create)
		{
			this.width = width;
			this.height = height;
			this.Scale = scale;
			this.create = create;
		}

		/// <summary>Gets the size of its pixels, in units.</summary>
		internal float Scale { get; }

		/// <summary>Gets the bitmap. The caller holds the lock of the tile while it uses it.</summary>
		internal Bitmap Bitmap => this.bitmap ??= this.Create();

		// From -1 (black) to 1 (white); 0 is clear.
		private Bitmap Create()
		{
			float[] values = new float[this.width * this.height];
			this.create(values, this.width, this.height);
			int[] pixels = new int[values.Length];
			for (int i = 0; i < pixels.Length; i++)
			{
				int alpha = (int)((Math.Min(Math.Abs(values[i]), 1F) * 255F) + 0.5F);

				// Premultiplied: white has its alpha in every channel.
				pixels[i] = values[i] > 0F ? unchecked(alpha * 0x01010101) : alpha << 24;
			}

			Bitmap result = new(this.width, this.height, PixelFormat.Format32bppPArgb);
			BitmapData data = result.LockBits(new Rectangle(0, 0, this.width, this.height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
			for (int y = 0; y < this.height; y++)
			{
				Marshal.Copy(pixels, y * this.width, IntPtr.Add(data.Scan0, y * data.Stride), this.width);
			}

			result.UnlockBits(data);
			return result;
		}

		/// <summary>Fine horizontal scratches, lighter and darker.</summary>
		private static void Scratches(float[] values, int width, int height)
		{
			Random random = new(7);
			float[] noise = new float[width];
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					noise[x] = (float)random.NextDouble() - 0.5F;
				}

				int length = 24 + random.Next(72);
				float row = ((float)random.NextDouble() - 0.5F) * 16F, sum = 0F;
				for (int x = 0; x < length; x++)
				{
					sum += noise[x];
				}

				for (int x = 0; x < width; x++)
				{
					float value = row + (sum / MathF.Sqrt(length) * 40F);
					values[(y * width) + x] = Math.Min(Math.Max(value, -40F), 40F) / 255F;
					sum += noise[(x + length) % width] - noise[x];
				}
			}
		}

		/// <summary>The rings of a tree, cut along it, and its pores.</summary>
		private static void Grain(float[] values, int width, int height)
		{
			Noise noise = new(11);
			for (int y = 0; y < height; y++)
			{
				float v = y / (float)height;
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width;
					float warp = (0.62F * noise.Sum(u, v, 2, 2, 3)) + (0.12F * noise.At(u, v, 5, 40));
					float ring = (v * 13F) + warp;
					ring -= MathF.Floor(ring);

					// Wood grows slowly darker in a ring, and starts again.
					float line = ring < 0.86F ? (float)Math.Pow(ring / 0.86F, 2.6F) : (1F - ring) / 0.14F;
					float fiber = noise.At(u, v, 10, 256) * 0.07F, broad = noise.Sum(u, v, 2, 9, 2) * 0.1F;
					values[(y * width) + x] = (line * -0.24F) + fiber + broad + 0.03F;
				}
			}

			Random random = new(5);
			for (int i = 0; i < 2600; i++)
			{
				int left = random.Next(width), y = random.Next(height), length = 8 + random.Next(34);
				float strength = 0.05F + (0.16F * (float)random.NextDouble());
				for (int x = 0; x < length; x++)
				{
					values[(y * width) + ((left + x) % width)] -= strength * MathF.Sin(MathF.PI * (x + 0.5F) / length);
				}
			}
		}

		/// <summary>A twill of two threads over two.</summary>
		private static void Weave(float[] values, int width, int height, float strength)
		{
			int thread = width / 4;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int column = x / thread, row = y / thread;
					bool across = ((column + row) & 3) < 2;

					// Along the thread it bends under its neighbours, across it is round.
					int start = across ? (4 - row) & 3 : (6 - column) & 3;
					float along = (((across ? x : y) - (start * thread) + (4 * thread)) % (4 * thread)) / (2F * thread);
					float over = ((across ? y : x) % thread + 0.5F) / thread;
					float bend = MathF.Sin(MathF.PI * Math.Min(Math.Max(along, 0F), 1F)), round = MathF.Sin(MathF.PI * over);
					float strand = ((across ? y : x) & 1) == 0 ? 0.02F : -0.02F;
					values[(y * width) + x] = strength * ((across ? -0.36F : -0.1F) + ((across ? 0.2F : 0.26F) * bend * (0.4F + (0.6F * round))) - (0.22F * (1F - round)) + strand);
				}
			}
		}

		/// <summary>Small cushions with creases between them, lit from above.</summary>
		private static void Hide(float[] values, int width, int height)
		{
			const int Cells = 30;
			Random random = new(3);
			(float X, float Y)[] points = new (float X, float Y)[Cells * Cells];
			for (int i = 0; i < points.Length; i++)
			{
				points[i] = ((float)random.NextDouble(), (float)random.NextDouble());
			}

			Noise noise = new(4);
			float[] relief = new float[values.Length];
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width, v = y / (float)height;
					float px = (u * Cells) + (0.5F * noise.At(u, v, 24, 24)), py = (v * Cells) + (0.5F * noise.At(v, u, 24, 24));
					int cx = (int)MathF.Floor(px), cy = (int)MathF.Floor(py);
					float first = 9F, second = 9F;
					for (int j = cy - 1; j <= cy + 1; j++)
					{
						for (int i = cx - 1; i <= cx + 1; i++)
						{
							(float dx, float dy) = points[((((j % Cells) + Cells) % Cells) * Cells) + (((i % Cells) + Cells) % Cells)];
							dx += i - px;
							dy += j - py;
							float distance = MathF.Sqrt((dx * dx) + (dy * dy));
							if (distance < first)
							{
								second = first;
								first = distance;
							}
							else if (distance < second)
							{
								second = distance;
							}
						}
					}

					relief[(y * width) + x] = Math.Min((second - first) * 2.6F, 1F);
				}
			}

			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float here = relief[(y * width) + x], above = relief[(((y + height - 2) % height) * width) + ((x + width - 1) % width)];
					values[(y * width) + x] = ((here - above) * 0.17F) - ((1F - here) * 0.17F) + (0.05F * noise.Sum(x / (float)width, y / (float)height, 4, 4, 2));
				}
			}
		}

		/// <summary>Short fibers in all directions on a fine roughness.</summary>
		private static void Fibers(float[] values, int width, int height)
		{
			Noise noise = new(8);
			Random random = new(8);
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width, v = y / (float)height;
					values[(y * width) + x] = (0.035F * noise.Sum(u, v, 48, 48, 2)) + (0.025F * noise.Sum(u, v, 3, 3, 3)) + (0.02F * ((float)random.NextDouble() - 0.5F)) - 0.008F;
				}
			}

			for (int i = 0; i < 700; i++)
			{
				float x = random.Next(width), y = random.Next(height), angle = (float)random.NextDouble() * 6.283F, strength = ((float)random.NextDouble() - 0.6F) * 0.09F;
				for (int n = 6 + random.Next(22); n > 0; n--)
				{
					values[((((int)y + height) % height) * width) + (((int)x + width) % width)] += strength;
					angle += ((float)random.NextDouble() - 0.5F) * 0.5F;
					x = (x + MathF.Cos(angle) + width) % width;
					y = (y + MathF.Sin(angle) + height) % height;
				}
			}
		}

		/// <summary>Veins that branch and fade, white (1) or black (-1), in clouds.</summary>
		private static void Veins(float[] values, int width, int height, float color)
		{
			Noise noise = new(21);
			for (int y = 0; y < height; y++)
			{
				float v = y / (float)height;
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width;
					float wu = u + (0.09F * noise.Sum(u, v, 3, 3, 4)), wv = v + (0.09F * noise.Sum(v, u, 3, 3, 4));

					// A vein is where the noise crosses zero.
					float large = MathF.Abs(noise.At(wu + wv, wv, 3, 2)), small = MathF.Abs(noise.At(wu, wv - wu, 6, 5)), fade = noise.At(u, v, 4, 4) + 0.5F;
					float vein = ((0.1F + (0.28F * Math.Max(fade, 0F))) * (float)Math.Exp(-large * 46F)) + (0.09F * (float)Math.Exp(-large * 7F)) + (0.2F * Math.Max(fade, 0F) * (float)Math.Exp(-small * 40F));
					values[(y * width) + x] = (0.05F * noise.Sum(u, v, 3, 3, 4)) + (color * vein);
				}
			}
		}

		/// <summary>Thin layers that broke off at uneven edges.</summary>
		private static void Layers(float[] values, int width, int height)
		{
			Noise noise = new(31);
			float[] relief = new float[values.Length];
			for (int y = 0; y < height; y++)
			{
				float v = y / (float)height;
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width;
					float level = (noise.Sum(u, v, 2, 4, 5) * 5F) + 20F, step = level - MathF.Floor(level);
					relief[(y * width) + x] = MathF.Floor(level) + Math.Min(step * 7F, 1F) + (0.35F * noise.Sum(u, v, 24, 40, 3));
				}
			}

			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float slope = relief[(y * width) + x] - relief[(((y + height - 2) % height) * width) + ((x + width - 1) % width)];
					values[(y * width) + x] = Math.Min(Math.Max(slope * 0.26F, -0.3F), 0.2F) + (0.09F * noise.Sum(x / (float)width, y / (float)height, 3, 5, 4));
				}
			}
		}

		/// <summary>Stains, a fine roughness, and holes of air.</summary>
		private static void Pores(float[] values, int width, int height)
		{
			Noise noise = new(41);
			Random random = new(41);
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float u = x / (float)width, v = y / (float)height;
					values[(y * width) + x] = (0.13F * noise.Sum(u, v, 3, 3, 5)) + (0.05F * noise.At(u, v, 128, 128)) + (0.05F * ((float)random.NextDouble() - 0.5F));
				}
			}

			for (int i = 0; i < 150; i++)
			{
				int cx = random.Next(width), cy = random.Next(height);
				float size = 0.8F + (3.2F * (float)Math.Pow((float)random.NextDouble(), 4F));
				int reach = (int)size + 2;
				for (int dy = -reach; dy <= reach; dy++)
				{
					for (int dx = -reach; dx <= reach; dx++)
					{
						float distance = MathF.Sqrt((dx * dx) + (dy * dy)), inside = Math.Min(Math.Max(size - distance + 0.5F, 0F), 1F);
						float rim = Math.Min(Math.Max(1F - MathF.Abs(distance - size - 0.8F), 0F), 1F) * (dy > 0 ? 0.12F : 0F);
						values[(((cy + dy + height) % height) * width) + ((cx + dx + width) % width)] += rim - (inside * 0.3F);
					}
				}
			}
		}

		/// <summary>The fine lines of a foil.</summary>
		private static void Lines(float[] values, int width, int height)
		{
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					values[(y * width) + x] = 0.07F * MathF.Sin(2F * MathF.PI * ((2 * x) + y) / width) * MathF.Cos(2F * MathF.PI * (x - (2 * y)) / width);
				}
			}
		}

		/// <summary>Smooth noise from about -0.7 to 0.7 that repeats at whole numbers.</summary>
		private sealed class Noise
		{
			private readonly byte[] order = new byte[512];

			internal Noise(int seed)
			{
				Random random = new(seed);
				for (int i = 0; i < 256; i++)
				{
					this.order[i] = (byte)i;
				}

				for (int i = 255; i > 0; i--)
				{
					int j = random.Next(i + 1);
					(this.order[i], this.order[j]) = (this.order[j], this.order[i]);
				}

				Array.Copy(this.order, 0, this.order, 256, 256);
			}

			/// <summary>The noise with a number of waves in each direction, 256 at most.</summary>
			internal float At(float u, float v, int across, int down)
			{
				float x = u * across, y = v * down;
				int left = (int)MathF.Floor(x), top = (int)MathF.Floor(y);
				x -= left;
				y -= top;
				int x0 = Wrap(left, across), x1 = Wrap(left + 1, across), y0 = Wrap(top, down), y1 = Wrap(top + 1, down);
				float sx = x * x * x * ((x * ((x * 6F) - 15F)) + 10F), sy = y * y * y * ((y * ((y * 6F) - 15F)) + 10F);
				float upper = Slope(x0, y0, x, y) + (sx * (Slope(x1, y0, x - 1F, y) - Slope(x0, y0, x, y)));
				float lower = Slope(x0, y1, x, y - 1F) + (sx * (Slope(x1, y1, x - 1F, y - 1F) - Slope(x0, y1, x, y - 1F)));
				return upper + (sy * (lower - upper));
			}

			/// <summary>Several sizes of it on top of each other.</summary>
			internal float Sum(float u, float v, int across, int down, int octaves)
			{
				float sum = 0F, strength = 1F;
				for (int i = 0; i < octaves && across <= 256 && down <= 256; i++, across *= 2, down *= 2, strength *= 0.5F)
				{
					sum += strength * this.At(u, v, across, down);
				}

				return sum;
			}

			private static int Wrap(int value, int count) => ((value % count) + count) % count;

			private float Slope(int column, int row, float x, float y)
			{
				int corner = this.order[this.order[column & 255] + (row & 255)];
				return (corner & 7) switch
				{
					0 => x + y,
					1 => x - y,
					2 => y - x,
					3 => -x - y,
					4 => 1.414F * x,
					5 => -1.414F * x,
					6 => 1.414F * y,
					_ => -1.414F * y,
				};
			}
		}
	}
}
