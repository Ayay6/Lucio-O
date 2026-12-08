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

	[Fact]
	public void PutsEveryMovedIconBackWhoeverMovedIt()
	{
		// a was pushed by the pet, b was dragged by the user or re-flowed by explorer: both go back.
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 300, 10), new(@"C:\Desk\b.txt", "b", 500, 500) };
		var plan = PushUndo.Plan(Startup, current);

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\a.txt", "a", 10, 10), new IconPlacement(@"C:\Desk\b.txt", "b", 100, 10) }, plan);
	}

	[Fact]
	public void LeavesIconsAddedSinceStartup()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\new.txt", "new", 300, 10) };
		Assert.Empty(PushUndo.Plan(Startup, current));
	}

	[Fact]
	public void SkipsIconsAlreadyHomeAndMatchesIdsIgnoringCase()
	{
		var current = new List<IconPlacement>
		{
			new(@"C:\Desk\b.txt", "b", 100, 10),
			new(@"c:\desk\C.TXT", "c", 250, 60),
		};
		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\c.txt", "c", 200, 10) }, PushUndo.Plan(Startup, current));
	}
}
