using System;
using System.Collections.Generic;

namespace LucioO.Core;

/// <summary>
/// Which icons to put back when the pet quits with "Restore icons on quit" on: every icon the pet itself
/// pushed this run, wherever it is now. Where the pet left an icon is not a reliable "untouched" test:
/// explorer re-flows icons that land on top of each other (and snaps them with "Align icons to grid"), so
/// comparing against that spot left many pushed icons out of place. Icons the pet never pushed, icons
/// added since the pet started, and icons already home are left alone.
/// </summary>
public static class PushUndo
{
	/// <summary>
	/// The startup placements to apply. <paramref name="pushed"/> holds the ids of the icons the pet pushed;
	/// <paramref name="current"/> is the desktop now. Positions are in the desktop view's coordinates.
	/// Ids compare ignoring case, like Windows paths.
	/// </summary>
	public static List<IconPlacement> Plan(
		IconSnapshot startup,
		IReadOnlyList<IconPlacement> current,
		IEnumerable<string> pushed)
	{
		var before = new Dictionary<string, IconPlacement>(StringComparer.OrdinalIgnoreCase);
		foreach (IconPlacement icon in startup.Icons)
		{
			before.TryAdd(icon.Id, icon);
		}
		var pushedIds = new HashSet<string>(pushed, StringComparer.OrdinalIgnoreCase);

		var plan = new List<IconPlacement>();
		foreach (IconPlacement now in current)
		{
			if (!pushedIds.Contains(now.Id) || !before.TryGetValue(now.Id, out IconPlacement? original))
			{
				continue;
			}
			if (now.X != original.X || now.Y != original.Y)
			{
				plan.Add(original);
			}
		}
		return plan;
	}
}
