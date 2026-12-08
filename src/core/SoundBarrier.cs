using System;
using System.Collections.Generic;
using Godot;

namespace LucioO.Core;

/// <summary>
/// Geometry of the ultimate's sound barrier: a full ring that grows from where the pet stood until it
/// has crossed the whole screen, pushing every icon it reaches straight away from its origin. Pure, so
/// the hit test and the push are unit tested without the engine.
/// </summary>
public static class SoundBarrier
{
	/// <summary>Radius at which a ring from <paramref name="origin"/> has covered all of <paramref name="area"/>.</summary>
	public static float CoverRadius(Vector2 origin, Rect2 area)
	{
		float dx = Mathf.Max(Mathf.Abs(origin.X - area.Position.X), Mathf.Abs(area.End.X - origin.X));
		float dy = Mathf.Max(Mathf.Abs(origin.Y - area.Position.Y), Mathf.Abs(area.End.Y - origin.Y));
		return Mathf.Sqrt(dx * dx + dy * dy);
	}

	/// <summary>True once a ring of <paramref name="radius"/> touches any part of <paramref name="bounds"/>.</summary>
	public static bool Reaches(Vector2 origin, float radius, Rect2 bounds)
	{
		Vector2 nearest = origin.Clamp(bounds.Position, bounds.End);
		return nearest.DistanceSquaredTo(origin) <= radius * radius;
	}

	/// <summary>
	/// How far to move an icon with <paramref name="bounds"/>: <paramref name="distance"/> straight away
	/// from <paramref name="origin"/> (upward if the icon sits right on it), shortened so the whole icon
	/// stays inside <paramref name="area"/>.
	/// </summary>
	public static Vector2 Shift(Vector2 origin, Rect2 bounds, float distance, Rect2 area)
	{
		Vector2 away = bounds.GetCenter() - origin;
		Vector2 direction = away.LengthSquared() > 1e-6f ? away.Normalized() : Vector2.Up;
		Vector2 target = (bounds.Position + direction * distance).Clamp(area.Position, area.End - bounds.Size);
		return target - bounds.Position;
	}

	/// <summary>
	/// Marks in <paramref name="skip"/> every icon except the <paramref name="keep"/> the ring reaches first
	/// (nearest edge to <paramref name="origin"/>; ties keep list order). Pushing every icon on the desktop at
	/// once made explorer re-lay them out for seconds and stalled the pet. Entries already true stay true;
	/// <paramref name="keep"/> of zero or less keeps everything.
	/// </summary>
	public static void SkipAllButNearest(Vector2 origin, IReadOnlyList<Rect2> bounds, int keep, IList<bool> skip)
	{
		if (keep <= 0 || bounds.Count <= keep)
		{
			return;
		}
		var order = new int[bounds.Count];
		var distance = new float[bounds.Count];
		for (int i = 0; i < bounds.Count; i++)
		{
			order[i] = i;
			distance[i] = origin.Clamp(bounds[i].Position, bounds[i].End).DistanceSquaredTo(origin);
		}
		Array.Sort(order, (a, b) => distance[a] != distance[b] ? distance[a].CompareTo(distance[b]) : a.CompareTo(b));
		for (int rank = keep; rank < order.Length; rank++)
		{
			skip[order[rank]] = true;
		}
	}
}
