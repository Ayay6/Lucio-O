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
	public void PutsBackAnIconThePetPushed()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 300, 10), new(@"C:\Desk\b.txt", "b", 100, 10) };
		var plan = PushUndo.Plan(Startup, current, new[] { @"C:\Desk\a.txt" });

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\a.txt", "a", 10, 10) }, plan);
	}

	[Fact]
	public void LeavesIconsThePetNeverPushed()
	{
		// b was moved by the user only: not the pet's doing, so it stays.
		var current = new List<IconPlacement> { new(@"C:\Desk\b.txt", "b", 500, 500) };
		Assert.Empty(PushUndo.Plan(Startup, current, Array.Empty<string>()));
	}

	[Fact]
	public void PutsBackAPushedIconThatMovedAgainAfterThePush()
	{
		// Explorer re-flows icons that pile up at the screen edge, so a pushed icon is often not where the pet left it.
		var current = new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 600, 400) };
		var plan = PushUndo.Plan(Startup, current, new[] { @"C:\Desk\a.txt" });

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\a.txt", "a", 10, 10) }, plan);
	}

	[Fact]
	public void LeavesIconsAddedSinceStartup()
	{
		var current = new List<IconPlacement> { new(@"C:\Desk\new.txt", "new", 300, 10) };
		Assert.Empty(PushUndo.Plan(Startup, current, new[] { @"C:\Desk\new.txt" }));
	}

	[Fact]
	public void SkipsIconsAlreadyHomeAndMatchesIdsIgnoringCase()
	{
		var current = new List<IconPlacement>
		{
			new(@"C:\Desk\b.txt", "b", 100, 10),
			new(@"c:\desk\C.TXT", "c", 250, 60),
		};
		var plan = PushUndo.Plan(Startup, current, new[] { @"C:\Desk\b.txt", @"C:\Desk\c.txt" });

		Assert.Equal(new[] { new IconPlacement(@"C:\Desk\c.txt", "c", 200, 10) }, plan);
	}
}
