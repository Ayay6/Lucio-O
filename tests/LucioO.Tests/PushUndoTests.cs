using System;
using System.Collections.Generic;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class PushUndoTests
{
	private static readonly IconSnapshot Startup = new(new DateTime(2026, 12, 5, 9, 0, 0), new List<IconPlacement>
	{
		new(@"C:\Desk\a.txt", "a", 10, 10),
		new(@"C:\Desk\b.txt", "b", 100, 10),
		new(@"C:\Desk\c.txt", "c", 200, 10),
	});

	private static Dictionary<string, IconPlacement> Pushed(params IconPlacement[] icons)
	{
		var map = new Dictionary<string, IconPlacement>();
		foreach (IconPlacement icon in icons)
		{
			map[icon.Id] = icon;
		}
		return map;
	}

	[Fact]
	public void PutsBackAnIconThePetPushed()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 300, 10), new(@"C:\Desk\b.txt", "b", 100, 10) };
		var plan = PushUndo.Plan(Startup, current, Pushed(new IconPlacement(@"C:\Desk\a.txt", "a", 300, 10)), tolerance: 2);

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\a.txt", "a", 10, 10) }, plan);
	}

	[Fact]
	public void LeavesIconsThePetNeverPushed()
	{
		// b was moved by the user only: not the pet's doing, so it stays.
		var current = new List<IconPlacement> { new(@"C:\Desk\b.txt", "b", 500, 500) };
		Assert.Empty(PushUndo.Plan(Startup, current, Pushed(), tolerance: 2));
	}

	[Fact]
	public void LeavesAPushedIconTheUserMovedAfterwards()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 600, 400) };
		var plan = PushUndo.Plan(Startup, current, Pushed(new IconPlacement(@"C:\Desk\a.txt", "a", 300, 10)), tolerance: 2);

		Assert.Empty(plan);
	}

	[Fact]
	public void AllowsExplorersSmallNudge()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 302, 9) };
		var plan = PushUndo.Plan(Startup, current, Pushed(new IconPlacement(@"C:\Desk\a.txt", "a", 300, 10)), tolerance: 2);

		Assert.Single(plan);
	}

	[Fact]
	public void LeavesIconsAddedSinceStartup()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\new.txt", "new", 300, 10) };
		var plan = PushUndo.Plan(Startup, current, Pushed(new IconPlacement(@"C:\Desk\new.txt", "new", 300, 10)), tolerance: 2);

		Assert.Empty(plan);
	}

	[Fact]
	public void SkipsIconsAlreadyHomeAndMatchesIdsIgnoringCase()
	{
		var current = new List<IconPlacement>
		{
			new(@"C:\Desk\b.txt", "b", 100, 10),
			new(@"c:\desk\C.TXT", "c", 250, 60),
		};
		var plan = PushUndo.Plan(Startup, current, Pushed(
			new IconPlacement(@"C:\Desk\b.txt", "b", 100, 10),
			new IconPlacement(@"C:\Desk\c.txt", "c", 250, 60)), tolerance: 2);

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\c.txt", "c", 200, 10) }, plan);
	}
}
