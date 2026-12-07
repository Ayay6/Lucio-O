using System;
using Godot;

namespace LucioO.Core;

/// <summary>
/// The motion of one pushed desktop icon: an ease-out slide from where it was to where it lands.
/// Pure so the slide can be advanced on any thread at any rate and still look the same.
/// </summary>
public static class IconSlide
{
	/// <summary>Ease-out (quadratic): fast at first, settling gently. <paramref name="t"/> is clamped to [0, 1].</summary>
	public static float Ease(float t)
	{
		t = Math.Clamp(t, 0f, 1f);
		return 1f - (1f - t) * (1f - t);
	}

	/// <summary>Where the icon is <paramref name="elapsed"/> seconds into a slide of <paramref name="duration"/> seconds.</summary>
	public static Vector2 At(Vector2 from, Vector2 to, float elapsed, float duration)
	{
		if (duration <= 0f || elapsed >= duration)
		{
			return to;
		}
		return from.Lerp(to, Ease(elapsed / duration));
	}

	/// <summary>
	/// How many slide steps to send per second: the monitor's refresh rate, but no more than
	/// <paramref name="maxHz"/> (every step is a message explorer must handle and repaint), and
	/// <paramref name="fallbackHz"/> when the refresh rate is unknown (zero or negative).
	/// </summary>
	public static float StepRate(float refreshHz, float maxHz, float fallbackHz)
	{
		float rate = refreshHz > 0f ? refreshHz : fallbackHz;
		return Math.Max(1f, Math.Min(rate, maxHz));
	}

	/// <summary>
	/// Seconds between two rounds of slide steps (one step per sliding icon per round). Normally
	/// 1 / <paramref name="stepsPerSecond"/>, but never so short that the round's messages would exceed
	/// <paramref name="maxMessagesPerSecond"/> in total: every step makes explorer repaint the desktop, so
	/// with many icons sliding at once (the ultimate pushes all of them) each icon moves in coarser steps
	/// instead of flooding explorer.
	/// </summary>
	public static float RoundSeconds(float stepsPerSecond, int slidingIcons, float maxMessagesPerSecond)
	{
		float step = 1f / Math.Max(1f, stepsPerSecond);
		if (slidingIcons <= 0 || maxMessagesPerSecond <= 0f)
		{
			return step;
		}
		return Math.Max(step, slidingIcons / maxMessagesPerSecond);
	}
}
