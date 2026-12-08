using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class HomingTests
{
	[Theory]
	[InlineData(10f, 30f, 100f, 20f)]
	[InlineData(30f, 10f, 100f, -20f)]
	[InlineData(90f, 10f, 100f, 20f)]  // shorter across the wrap
	[InlineData(10f, 90f, 100f, -20f)]
	[InlineData(0f, 50f, 100f, 50f)]   // exactly half way: positive
	[InlineData(42f, 42f, 100f, 0f)]
	[InlineData(5f, 7f, 0f, 0f)]       // degenerate path
	public void TakesTheShorterWayRound(float from, float to, float length, float expected) =>
		Assert.Equal(expected, Homing.SignedPathDistance(from, to, length), 3);

	[Fact]
	public void ArrivalSpeedStopsExactlyOnTheSpot()
	{
		// From v = sqrt(2 a d), braking at a covers v^2 / 2a = d.
		float v = Homing.ArrivalSpeed(200f, 400f);
		Assert.Equal(400f, v, 3);
		Assert.Equal(200f, v * v / (2f * 400f), 3);
	}

	[Fact]
	public void ArrivalSpeedIsZeroAtOrPastTheSpot()
	{
		Assert.Equal(0f, Homing.ArrivalSpeed(0f, 400f));
		Assert.Equal(0f, Homing.ArrivalSpeed(-5f, 400f));
		Assert.Equal(0f, Homing.ArrivalSpeed(10f, -1f));
	}
}
