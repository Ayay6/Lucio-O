using System;
using System.Collections.Generic;

namespace LucioO.Core;

/// <summary>
/// What to put back when the pet quits with "Restore icons on quit" on: the whole desktop as this run's
/// startup snapshot has it. Only putting back the icons the pet pushed left others out of place: explorer
/// un-overlaps and re-flows icons by itself, so icons the pet never touched could move too, and the user
/// expects the desktop they started with. Icons added since the pet started, and icons already home, are
/// left alone.
/// </summary>
public static class PushUndo
{
	/// <summary>
	/// The startup placements to apply, for every icon in <paramref name="current"/> (the desktop now) that
	/// the startup snapshot has somewhere else. Positions are in the desktop view's coordinates. Ids compare
	/// ignoring case, like Windows paths.
	/// </summary>
	public static List<IconPlacement> Plan(IconSnapshot startup, IReadOnlyList<IconPlacement> current)
	{
		var before = new Dictionary<string, IconPlacement>(StringComparer.OrdinalIgnoreCase);
		foreach (IconPlacement icon in startup.Icons)
		{
			before.TryAdd(icon.Id, icon);
		}

		var plan = new List<IconPlacement>();
		foreach (IconPlacement now in current)
		{
			if (before.TryGetValue(now.Id, out IconPlacement? original) && (now.X != original.X || now.Y != original.Y))
			{
				plan.Add(original);
			}
		}
		return plan;
	}
}
