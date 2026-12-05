using System;
using System.Collections.Generic;

namespace LucioO.Core;

/// <summary>
/// Which icons to put back when the pet quits with "Restore icons on quit" on: only icons the pet
/// itself pushed this run, and only while they still sit where the pet left them. An icon the user
/// dragged somewhere else afterwards, or one added since the pet started, is left alone.
/// </summary>
public static class PushUndo
{
	/// <summary>
	/// The startup placements to apply. <paramref name="pushedTo"/> maps each icon the pet pushed (by id)
	/// to where it last put it; <paramref name="current"/> is the desktop now. All positions are in the
	/// desktop view's coordinates; an icon counts as untouched within <paramref name="tolerance"/> pixels
	/// (explorer may nudge a placed icon slightly). Ids compare ignoring case, like Windows paths.
	/// </summary>
	public static List<IconPlacement> Plan(
		IconSnapshot startup,
		IReadOnlyList<IconPlacement> current,
		IReadOnlyDictionary<string, IconPlacement> pushedTo,
		int tolerance)
	{
		var before = new Dictionary<string, IconPlacement>(StringComparer.OrdinalIgnoreCase);
		foreach (IconPlacement icon in startup.Icons)
		{
			before.TryAdd(icon.Id, icon);
		}
		var pushed = new Dictionary<string, IconPlacement>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, IconPlacement> entry in pushedTo)
		{
			pushed[entry.Key] = entry.Value;
		}

		var plan = new List<IconPlacement>();
		foreach (IconPlacement now in current)
		{
			if (!pushed.TryGetValue(now.Id, out IconPlacement? left)
				|| !before.TryGetValue(now.Id, out IconPlacement? original))
			{
				continue;
			}
			bool untouched = Math.Abs(now.X - left.X) <= tolerance && Math.Abs(now.Y - left.Y) <= tolerance;
			bool alreadyHome = now.X == original.X && now.Y == original.Y;
			if (untouched && !alreadyHome)
			{
				plan.Add(original);
			}
		}
		return plan;
	}
}
