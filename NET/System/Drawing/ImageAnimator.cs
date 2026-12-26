// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Imaging;

namespace System.Drawing;

/// <summary>
/// Animates an image that has time-based frames (an animated GIF, PNG, WebP or JPEG XL).
/// </summary>
/// <remarks>
/// <para><see cref="Animate(Image, EventHandler)"/> registers an image; a timer raises the handler (with the image as
/// the sender) when the image's next frame is due, and <see cref="UpdateFrames()"/> or
/// <see cref="UpdateFrames(Image)"/>, called by the code that draws the image, selects that frame
/// (<see cref="Image.SelectActiveFrame(FrameDimension, int)"/>) on the caller's thread. The timer never changes an
/// image itself.</para>
/// <para><b>Timing.</b> Frame delays come from the image's <c>PropertyTagFrameDelay</c> (0x5100) item, in 1/100 s.
/// Delays under 20 ms (0 or 1) are played as 100 ms, as browsers do, so that animations written without delays do
/// not spin (GDI+ parity: unverified). The loop count comes from <c>PropertyTagLoopCount</c> (0x5101): 0 or no item
/// loops forever; n &gt; 0 plays the animation n times and stops on the last frame, after which the image is no
/// longer animated (no more events).</para>
/// <para><b>Server use.</b> One process-wide <see cref="Threading.Timer"/> serves every animated image (no thread of
/// its own; the callback runs on the thread pool without the caller's execution context). It exists only while at
/// least one image is animated and is rescheduled for the next due frame, at most every 10 ms. Animate, StopAnimate and
/// UpdateFrames are thread-safe. An image stays referenced until <see cref="StopAnimate(Image, EventHandler)"/> removes
/// its last handler, its animation ends, or it is disposed (a disposed image is dropped at the next tick). An exception
/// thrown by a handler is caught (so it cannot terminate the process from the timer thread) and does not stop the
/// other handlers. <see cref="UpdateFrames()"/> advances every animated image of the process whose frame changed; in a
/// server where several requests animate their own images, prefer <see cref="UpdateFrames(Image)"/> for the image the
/// caller draws. Changing an image's frame never recycles the previous frame's memory, so a thread still drawing the
/// image sees a complete frame.</para>
/// </remarks>
public sealed class ImageAnimator
{
	private ImageAnimator()
	{
	}

	/// <summary>
	/// Displays a multiple-frame image as an animation.
	/// </summary>
	/// <param name="image">The <see cref="Image"/> object to animate.</param>
	/// <param name="onFrameChangedHandler">An <see cref="EventHandler"/> object that specifies the method that is called when the animation frame changes.</param>
	/// <remarks>An image that cannot be animated (see <see cref="CanAnimate(Image?)"/>) or <see langword="null"/> is ignored. Animating an image again adds the handler.</remarks>
	public static void Animate(Image image, EventHandler onFrameChangedHandler)
		=> AnimatorCore.Shared.Animate(image, onFrameChangedHandler);

	/// <summary>
	/// Returns a Boolean value indicating whether the specified image contains time-based frames.
	/// </summary>
	/// <param name="image">The <see cref="Image"/> object to test.</param>
	/// <returns><see langword="true"/> if the specified image contains time-based frames (more than one); otherwise, <see langword="false"/>.</returns>
	public static bool CanAnimate([NotNullWhen(true)] Image? image) => AnimatorCore.CanAnimate(image);

	/// <summary>
	/// Terminates a running animation.
	/// </summary>
	/// <param name="image">The <see cref="Image"/> object to stop animating.</param>
	/// <param name="onFrameChangedHandler">An <see cref="EventHandler"/> object that specifies the method that is called when the animation frame changes.</param>
	/// <remarks>Removes the handler; the image stops animating when it has no handler left.</remarks>
	public static void StopAnimate(Image image, EventHandler onFrameChangedHandler)
		=> AnimatorCore.Shared.StopAnimate(image, onFrameChangedHandler);

	/// <summary>
	/// Advances the frame in all images currently being animated. The new frame is drawn the next time the image is rendered.
	/// </summary>
	public static void UpdateFrames() => AnimatorCore.Shared.UpdateFrames();

	/// <summary>
	/// Advances the frame in the specified image. The new frame is drawn the next time the image is rendered. This method applies only to images with time-based frames.
	/// </summary>
	/// <param name="image">The <see cref="Image"/> object for which to update frames.</param>
	public static void UpdateFrames(Image? image) => AnimatorCore.Shared.UpdateFrames(image);
}

/// <summary>
/// The state and timer behind <see cref="ImageAnimator"/>: the animated images, their frame clocks, and one timer that
/// raises the handlers. Instances other than <see cref="Shared"/> exist for tests (an injected clock and manual ticks).
/// </summary>
internal sealed class AnimatorCore
{
	/// <summary>The delay used for frames whose delay is under <see cref="MinimumDelayMilliseconds"/>.</summary>
	internal const int DefaultDelayMilliseconds = 100;

	/// <summary>The shortest frame delay played as written.</summary>
	internal const int MinimumDelayMilliseconds = 20;

	/// <summary>The shortest timer interval: frames due within it are handled by the same tick.</summary>
	internal const int TimerResolutionMilliseconds = 10;

	private readonly object sync = new();
	private readonly Dictionary<Image, Entry> entries = new(ReferenceEqualityComparer.Instance);
	private readonly Func<long> clock;
	private readonly bool useTimer;
	private Timer? timer;

	/// <summary>Initializes a new instance of the <see cref="AnimatorCore"/> class.</summary>
	/// <param name="clock">The clock in milliseconds.</param>
	/// <param name="useTimer"><see langword="false"/> to drive the animation with <see cref="Tick"/> only (tests).</param>
	internal AnimatorCore(Func<long> clock, bool useTimer)
	{
		this.clock = clock;
		this.useTimer = useTimer;
	}

	/// <summary>Gets the instance behind <see cref="ImageAnimator"/>.</summary>
	internal static AnimatorCore Shared { get; } = new(() => RuntimeCompat.TickCount64, useTimer: true);

	/// <summary>Gets the number of animated images.</summary>
	internal int Count
	{
		get
		{
			lock (this.sync)
			{
				return this.entries.Count;
			}
		}
	}

	/// <summary>Gets a value indicating whether the timer exists (an image is animated).</summary>
	internal bool TimerRunning
	{
		get
		{
			lock (this.sync)
			{
				return this.timer != null;
			}
		}
	}

	/// <summary>Returns whether an image has more than one frame in the time dimension.</summary>
	/// <param name="image">The image, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for an animation.</returns>
	internal static bool CanAnimate([NotNullWhen(true)] Image? image)
	{
		return image != null && Array.IndexOf(image.FrameDimensionsList, FrameDimension.Time.Guid) >= 0 && image.FrameCount > 1;
	}

	/// <summary>Returns the frame delays of an image in milliseconds, with the minimum-delay rule applied.</summary>
	/// <param name="properties">The image's property items.</param>
	/// <param name="frameCount">The number of frames.</param>
	/// <returns>One delay per frame.</returns>
	internal static int[] ReadDelays(IReadOnlyList<PropertyEntry> properties, int frameCount)
	{
		int[] delays = new int[frameCount];
		byte[]? value = null;
		foreach (PropertyEntry entry in properties)
		{
			if (entry.Id == PropertyTags.FrameDelay)
			{
				value = entry.Value;
				break;
			}
		}

		for (int i = 0; i < frameCount; i++)
		{
			long ms = value != null && value.Length >= (i + 1) * 4 ? BinaryPrimitives.ReadInt32LittleEndian(value.AsSpan(i * 4)) * 10L : 0;
			delays[i] = ms < MinimumDelayMilliseconds ? DefaultDelayMilliseconds : (int)Math.Min(ms, int.MaxValue / 2);
		}

		return delays;
	}

	/// <summary>Returns the loop count of an image (0 = forever).</summary>
	/// <param name="properties">The image's property items.</param>
	/// <returns>The loop count.</returns>
	internal static int ReadLoopCount(IReadOnlyList<PropertyEntry> properties)
	{
		foreach (PropertyEntry entry in properties)
		{
			if (entry.Id == PropertyTags.LoopCount && entry.Value.Length >= 2)
			{
				return BinaryPrimitives.ReadUInt16LittleEndian(entry.Value);
			}
		}

		return 0;
	}

	/// <summary>Starts animating an image (see <see cref="ImageAnimator.Animate(Image, EventHandler)"/>).</summary>
	/// <param name="image">The image.</param>
	/// <param name="handler">The handler, or <see langword="null"/>.</param>
	internal void Animate(Image? image, EventHandler? handler)
	{
		if (image == null || !CanAnimate(image))
		{
			return;
		}

		lock (this.sync)
		{
			if (this.entries.TryGetValue(image, out Entry? existing))
			{
				existing.Handler += handler;
				return;
			}
		}

		// Read the image outside the animator's lock (a slow image must not block every other animation).
		int frameCount = image.FrameCount;
		int start = MathCompat.Clamp(image.ActiveFrameIndex, 0, frameCount - 1);
		IReadOnlyList<PropertyEntry> properties = image.PropertyEntries.ToArray();
		int[] delays = ReadDelays(properties, frameCount);
		int loops = ReadLoopCount(properties);

		lock (this.sync)
		{
			if (this.entries.TryGetValue(image, out Entry? existing))
			{
				existing.Handler += handler;
				return;
			}

			var entry = new Entry(image, delays, loops)
			{
				Handler = handler,
				Frame = start,
				NextChange = this.clock() + delays[start],
			};
			this.entries.Add(image, entry);
			this.Reschedule();
		}
	}

	/// <summary>Removes a handler (see <see cref="ImageAnimator.StopAnimate(Image, EventHandler)"/>).</summary>
	/// <param name="image">The image.</param>
	/// <param name="handler">The handler, or <see langword="null"/>.</param>
	internal void StopAnimate(Image? image, EventHandler? handler)
	{
		if (image == null)
		{
			return;
		}

		lock (this.sync)
		{
			if (!this.entries.TryGetValue(image, out Entry? entry))
			{
				return;
			}

			entry.Handler -= handler;
			if (entry.Handler == null)
			{
				this.entries.Remove(image);
				this.Reschedule();
			}
		}
	}

	/// <summary>Selects the due frame of every animated image whose frame changed.</summary>
	internal void UpdateFrames()
	{
		List<Entry> due;
		lock (this.sync)
		{
			if (this.entries.Count == 0)
			{
				return;
			}

			due = new List<Entry>();
			foreach (Entry entry in this.entries.Values)
			{
				if (entry.Dirty)
				{
					due.Add(entry);
				}
			}
		}

		foreach (Entry entry in due)
		{
			this.Apply(entry);
		}
	}

	/// <summary>Selects the due frame of one image.</summary>
	/// <param name="image">The image, or <see langword="null"/>.</param>
	internal void UpdateFrames(Image? image)
	{
		if (image == null)
		{
			return;
		}

		Entry? entry;
		lock (this.sync)
		{
			if (!this.entries.TryGetValue(image, out entry) || !entry.Dirty)
			{
				return;
			}
		}

		this.Apply(entry);
	}

	/// <summary>Advances the frame clocks to now and raises the handlers of the images whose frame changed.</summary>
	/// <remarks>Called by the timer; tests call it directly with an injected clock.</remarks>
	internal void Tick()
	{
		List<(Image Image, EventHandler Handler)>? raise = null;
		lock (this.sync)
		{
			long now = this.clock();
			List<Image>? removed = null;
			foreach (Entry entry in this.entries.Values)
			{
				if (entry.Image.IsDisposed)
				{
					(removed ??= new List<Image>()).Add(entry.Image);
					continue;
				}

				if (entry.Finished)
				{
					if (!entry.Dirty)
					{
						// The last frame is shown: nothing more to do for this image.
						(removed ??= new List<Image>()).Add(entry.Image);
					}

					continue;
				}

				if (now < entry.NextChange)
				{
					continue;
				}

				// Advance by as many frames as are due; after a long stall, restart the clock instead of catching up.
				bool changed = false;
				int steps = 0;
				while (now >= entry.NextChange && !entry.Finished && steps < entry.Delays.Length)
				{
					changed |= entry.Advance();
					steps++;
				}

				if (!entry.Finished && now >= entry.NextChange)
				{
					entry.NextChange = now + entry.Delays[entry.Frame];
				}

				if (changed && entry.Handler != null)
				{
					(raise ??= new List<(Image, EventHandler)>()).Add((entry.Image, entry.Handler));
				}
			}

			if (removed != null)
			{
				foreach (Image image in removed)
				{
					this.entries.Remove(image);
				}
			}

			this.Reschedule();
		}

		if (raise == null)
		{
			return;
		}

		foreach ((Image image, EventHandler handler) in raise)
		{
			foreach (Delegate single in handler.GetInvocationList())
			{
				try
				{
					((EventHandler)single)(image, EventArgs.Empty);
				}
				catch (Exception)
				{
					// A failing handler must not terminate the process (it runs on a thread pool thread) or starve the others.
				}
			}
		}
	}

	/// <summary>Selects the pending frame of an entry on the calling thread.</summary>
	/// <param name="entry">The entry.</param>
	private void Apply(Entry entry)
	{
		// One frame change at a time per image (two threads updating the same image).
		lock (entry)
		{
			int frame;
			lock (this.sync)
			{
				if (!entry.Dirty)
				{
					return;
				}

				entry.Dirty = false;
				frame = entry.Frame;
				if (entry.Finished)
				{
					// The last frame is shown: the animation needs nothing more.
					this.entries.Remove(entry.Image);
					this.Reschedule();
				}
			}

			if (entry.Image.IsDisposed)
			{
				this.StopAll(entry.Image);
				return;
			}

			entry.Image.SelectActiveFrame(FrameDimension.Time, frame);
		}
	}

	/// <summary>Removes an image whatever its handlers.</summary>
	/// <param name="image">The image.</param>
	private void StopAll(Image image)
	{
		lock (this.sync)
		{
			if (this.entries.Remove(image))
			{
				this.Reschedule();
			}
		}
	}

	/// <summary>Creates, reschedules or removes the timer for the next due frame. Called under the lock.</summary>
	private void Reschedule()
	{
		if (!this.useTimer)
		{
			return;
		}

		long next = long.MaxValue;
		foreach (Entry entry in this.entries.Values)
		{
			if (!entry.Finished && entry.NextChange < next)
			{
				next = entry.NextChange;
			}
		}

		if (this.entries.Count == 0)
		{
			this.timer?.Dispose();
			this.timer = null;
			return;
		}

		// A finished animation waiting for its last UpdateFrames needs no tick, but disposed images are found by ticks:
		// check at least every second.
		long due = next == long.MaxValue ? 1000 : MathCompat.Clamp(next - this.clock(), TimerResolutionMilliseconds, 1000);
		if (this.timer == null)
		{
			using (ExecutionContext.SuppressFlow())
			{
				this.timer = new Timer(static state => ((AnimatorCore)state!).Tick(), this, due, Timeout.Infinite);
			}
		}
		else
		{
			this.timer.Change(due, Timeout.Infinite);
		}
	}

	/// <summary>The animation state of one image.</summary>
	private sealed class Entry
	{
		/// <summary>Initializes a new instance of the <see cref="Entry"/> class.</summary>
		/// <param name="image">The image.</param>
		/// <param name="delays">The frame delays in milliseconds.</param>
		/// <param name="loops">The loop count (0 = forever).</param>
		public Entry(Image image, int[] delays, int loops)
		{
			this.Image = image;
			this.Delays = delays;
			this.Loops = loops;
		}

		/// <summary>Gets the image.</summary>
		public Image Image { get; }

		/// <summary>Gets the frame delays in milliseconds.</summary>
		public int[] Delays { get; }

		/// <summary>Gets the loop count (0 = forever).</summary>
		public int Loops { get; }

		/// <summary>Gets or sets the handlers.</summary>
		public EventHandler? Handler { get; set; }

		/// <summary>Gets or sets the frame the image should show.</summary>
		public int Frame { get; set; }

		/// <summary>Gets or sets a value indicating whether <see cref="Frame"/> changed since the last UpdateFrames.</summary>
		public bool Dirty { get; set; }

		/// <summary>Gets or sets the clock time at which the frame changes next.</summary>
		public long NextChange { get; set; }

		/// <summary>Gets a value indicating whether the last loop ended (the last frame stays).</summary>
		public bool Finished { get; private set; }

		/// <summary>Gets the number of completed loops.</summary>
		public int CompletedLoops { get; private set; }

		/// <summary>Moves to the next frame, or ends the animation after its last loop.</summary>
		/// <returns><see langword="true"/> when the frame changed.</returns>
		public bool Advance()
		{
			int next = this.Frame + 1;
			if (next >= this.Delays.Length)
			{
				this.CompletedLoops++;
				if (this.Loops > 0 && this.CompletedLoops >= this.Loops)
				{
					this.Finished = true;
					return false;
				}

				next = 0;
			}

			this.Frame = next;
			this.Dirty = true;
			this.NextChange += this.Delays[next];
			return true;
		}
	}
}
