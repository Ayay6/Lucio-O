using Godot;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class IconSlideTests
{
	[Fact]
	public void EaseStartsAtZeroAndEndsAtOne()
	{
		Assert.Equal(0f, IconSlide.Ease(0f));
		Assert.Equal(1f, IconSlide.Ease(1f));
		Assert.Equal(0.75f, IconSlide.Ease(0.5f), 5);
	}

	[Fact]
	public void EaseClampsOutOfRangeTimes()
	{
		Assert.Equal(0f, IconSlide.Ease(-1f));
		Assert.Equal(1f, IconSlide.Ease(2f));
	}

	[Fact]
	public void AtFollowsTheEasedPathAndLandsExactly()
	{
		var from = new Vector2(100, 200);
		var to = new Vector2(300, 200);
		Assert.Equal(from, IconSlide.At(from, to, 0f, 0.3f));
		Assert.Equal(250f, IconSlide.At(from, to, 0.15f, 0.3f).X, 3);
		Assert.Equal(to, IconSlide.At(from, to, 0.3f, 0.3f));
		Assert.Equal(to, IconSlide.At(from, to, 5f, 0.3f));
	}

	[Fact]
	public void AtWithNoDurationJumpsToTheEnd()
	{
		Assert.Equal(new Vector2(5, 5), IconSlide.At(Vector2.Zero, new Vector2(5, 5), 0f, 0f));
	}

	[Theory]
	[InlineData(240f, 120f, 60f, 120f)]
	[InlineData(60f, 120f, 60f, 60f)]
	[InlineData(-1f, 120f, 60f, 60f)]
	[InlineData(0f, 120f, 60f, 60f)]
	[InlineData(144f, 0f, 60f, 1f)]
	public void StepRateFollowsTheMonitorUpToTheCap(float refresh, float max, float fallback, float expected)
	{
		Assert.Equal(expected, IconSlide.StepRate(refresh, max, fallback));
	}
}
