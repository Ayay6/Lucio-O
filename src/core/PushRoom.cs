using System.Collections.Generic;
using Godot;

namespace LucioO.Core;

/// <summary>
/// Keeps a pushed icon from landing on top of another one. Explorer un-overlaps icons on its own the next
/// time the user drops an icon, so an overlap left by a push makes unrelated icons jump later, and those
/// icons were never pushed, so quitting does not put them back.
/// </summary>
public static class PushRoom
{
	/// <summary>
	/// The longest part of <paramref name="shift"/> (shortened in steps of <paramref name="step"/> px back
	/// toward zero) that moves <paramref name="bounds"/> onto a spot no other rectangle in
	/// <paramref name="occupied"/> overlaps; entry <paramref name="self"/> is the icon itself and is ignored.
	/// Zero when even a short push would overlap.
	/// </summary>
	public static Vector2 Fit(Rect2 bounds, Vector2 shift, IReadOnlyList<Rect2> occupied, int self, float step)
	{
		float length = shift.Length();
		if (length < 1e-3f || step <= 0f)
		{
			return Vector2.Zero;
		}
		Vector2 direction = shift / length;
		for (float distance = length; distance > 0f; distance -= step)
		{
			Vector2 candidate = direction * distance;
			if (IsFree(new Rect2(bounds.Position + candidate, bounds.Size), occupied, self))
			{
				return candidate;
			}
		}
		return Vector2.Zero;
	}

	private static bool IsFree(Rect2 spot, IReadOnlyList<Rect2> occupied, int self)
	{
		for (int i = 0; i < occupied.Count; i++)
		{
			if (i != self && spot.Intersects(occupied[i]))
			{
				return false;
			}
		}
		return true;
	}
}
