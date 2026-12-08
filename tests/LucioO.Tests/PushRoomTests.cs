using System.Collections.Generic;
using Godot;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class PushRoomTests
{
	private static readonly Rect2 Icon = new(0, 0, 90, 90);

	[Fact]
	public void KeepsTheFullPushWhenTheSpotIsFree()
	{
		var occupied = new List<Rect2> { Icon, new(500, 0, 90, 90) };
		Assert.Equal(new Vector2(200, 0), PushRoom.Fit(Icon, new Vector2(200, 0), occupied, 0, 10f));
	}

	[Fact]
	public void StopsShortOfAnIconInTheWay()
	{
		var occupied = new List<Rect2> { Icon, new(250, 0, 90, 90) };
		Vector2 fit = PushRoom.Fit(Icon, new Vector2(300, 0), occupied, 0, 10f);

		Assert.True(fit.X <= 160f && fit.X > 140f, $"got {fit}");
		Assert.Equal(0f, fit.Y);
	}

	[Fact]
	public void GivesUpWhenThereIsNoRoomAtAll()
	{
		var occupied = new List<Rect2> { Icon, new(91, 0, 90, 90) };
		Assert.Equal(Vector2.Zero, PushRoom.Fit(Icon, new Vector2(50, 0), occupied, 0, 10f));
	}

	[Fact]
	public void IgnoresItself()
	{
		var occupied = new List<Rect2> { Icon };
		Assert.Equal(new Vector2(0, 40), PushRoom.Fit(Icon, new Vector2(0, 40), occupied, 0, 10f));
	}
}
