using Godot;

namespace LucioO.Core;

/// <summary>
/// Riding to a fixed spot on a closed path (Companion mode's "home"): which way round is shorter, and how
/// fast it may still go so that ordinary braking stops it right on the spot.
/// </summary>
public static class Homing
{
	/// <summary>
	/// The shorter signed way along a closed path of length <paramref name="length"/> from
	/// <paramref name="from"/> to <paramref name="to"/>: positive = with increasing s. In (-length/2, length/2].
	/// </summary>
	public static float SignedPathDistance(float from, float to, float length)
	{
		if (length <= 0f)
		{
			return 0f;
		}
		float d = Mathf.PosMod(to - from, length);
		return d > length / 2f ? d - length : d;
	}

	/// <summary>
	/// The highest speed from which <paramref name="braking"/> (speed lost per second) still stops within
	/// <paramref name="distance"/>: v = sqrt(2 a d). Riding no faster than this eases into the stop.
	/// </summary>
	public static float ArrivalSpeed(float distance, float braking) =>
		Mathf.Sqrt(2f * Mathf.Max(0f, braking) * Mathf.Max(0f, distance));
}
