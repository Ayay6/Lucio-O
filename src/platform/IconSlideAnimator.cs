using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Godot;
using LucioO.Core;
using LucioO.Platform.Win32;

namespace LucioO.Platform;

/// <summary>
/// Plays icon slides on a background thread. Each in-between step is a synchronous message to
/// explorer's list view; sent from the pet's frame they made the frame wait for explorer (many icons
/// sliding at once = a dropped frame) and capped the slide at the pet's 60 fps. Here they run at
/// their own rate and the pet never waits. The thread only sends LVM_SETITEMPOSITION (safe from any
/// thread); the finishing placement through explorer's COM view stays on the main thread, which
/// collects finished slides with <see cref="TryTakeFinished"/>. Sleeps while nothing slides.
/// </summary>
public sealed class IconSlideAnimator : IDisposable
{
	private const uint TimeoutMs = 100;
	private const int JoinTimeoutMs = 250;

	/// <summary>One slide, in the list view's client coordinates, timed with <see cref="Stopwatch"/> ticks.</summary>
	private readonly record struct Slide(IntPtr ListView, int Index, Vector2 From, Vector2 To, long Start, long Duration, int Generation);

	private readonly ConcurrentQueue<Slide> _incoming = new();
	private readonly ConcurrentQueue<int> _finished = new();
	private readonly List<Slide> _active = new();
	private readonly AutoResetEvent _wake = new(false);
	private readonly Thread _thread;
	private readonly float _stepsPerSecond;
	private readonly float _maxMessagesPerSecond;
	private volatile bool _stop;
	/// <summary>Bumped by <see cref="CancelAll"/>; slides started before the bump are dropped.</summary>
	private volatile int _generation;

	/// <param name="stepsPerSecond">Steps per second for each sliding icon when few are sliding.</param>
	/// <param name="maxMessagesPerSecond">Cap on all steps together (see <see cref="IconSlide.RoundSeconds"/>).</param>
	public IconSlideAnimator(float stepsPerSecond, float maxMessagesPerSecond)
	{
		_stepsPerSecond = stepsPerSecond;
		_maxMessagesPerSecond = maxMessagesPerSecond;
		_thread = new Thread(Run) { IsBackground = true, Name = "LucioO icon slides" };
		_thread.Start();
	}

	/// <summary>Starts a slide; one already running for the same icon is replaced (and never reported finished).</summary>
	public void Start(IntPtr listView, int index, Vector2 fromClient, Vector2 toClient, float seconds)
	{
		_incoming.Enqueue(new Slide(listView, index, fromClient, toClient, Stopwatch.GetTimestamp(), (long)(seconds * Stopwatch.Frequency), _generation));
		_wake.Set();
	}

	/// <summary>
	/// Drops every slide started so far, mid-way, without sending further steps or reporting them finished
	/// (e.g. before a restore puts icons somewhere else). At most one step already being sent still lands.
	/// </summary>
	public void CancelAll()
	{
		Interlocked.Increment(ref _generation);
		while (_finished.TryDequeue(out _))
		{
		}
		_wake.Set();
	}

	/// <summary>Index of an icon whose slide has reached its end (its last step already sent), if any.</summary>
	public bool TryTakeFinished(out int index) => _finished.TryDequeue(out index);

	public void Dispose()
	{
		_stop = true;
		_wake.Set();
		_thread.Join(JoinTimeoutMs);
		_wake.Dispose();
	}

	private void Run()
	{
		while (!_stop)
		{
			int generation = _generation;
			for (int i = _active.Count - 1; i >= 0; i--)
			{
				if (_active[i].Generation != generation)
				{
					_active.RemoveAt(i);
				}
			}
			while (_incoming.TryDequeue(out Slide slide))
			{
				if (slide.Generation != generation)
				{
					continue;
				}
				// A new slide for an icon already sliding takes over from where that one is.
				_active.RemoveAll(active => active.Index == slide.Index);
				_active.Add(slide);
			}
			if (_active.Count == 0)
			{
				_wake.WaitOne();
				continue;
			}

			long now = Stopwatch.GetTimestamp();
			int sent = _active.Count;
			for (int i = _active.Count - 1; i >= 0; i--)
			{
				Slide slide = _active[i];
				bool done = now - slide.Start >= slide.Duration;
				Vector2 at = done
					? slide.To
					: IconSlide.At(slide.From, slide.To, Seconds(now - slide.Start), Seconds(slide.Duration));
				Send(slide.ListView, slide.Index, at);
				if (done)
				{
					_active.RemoveAt(i);
					_finished.Enqueue(slide.Index);
				}
			}

			// Wait out the rest of this step; a new slide wakes the thread early.
			long roundTicks = (long)(IconSlide.RoundSeconds(_stepsPerSecond, sent, _maxMessagesPerSecond) * Stopwatch.Frequency);
			long remaining = roundTicks - (Stopwatch.GetTimestamp() - now);
			if (remaining > 0)
			{
				_wake.WaitOne(TimeSpan.FromTicks(remaining * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
			}
		}
	}

	private static float Seconds(long ticks) => (float)((double)ticks / Stopwatch.Frequency);

	private static void Send(IntPtr listView, int index, Vector2 client)
	{
		int x = Mathf.RoundToInt(client.X);
		int y = Mathf.RoundToInt(client.Y);
		// MAKELPARAM: two signed 16-bit coordinates.
		var lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
		NativeMethods.SendMessageTimeout(listView, NativeMethods.LvmSetItemPosition, (IntPtr)index, lParam,
			NativeMethods.SmtoAbortIfHung, TimeoutMs, out _);
	}
}
