using Godot;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class SmoothingTests
{
	[Fact]
	public void ExpDecay_IsFrameRateIndependent()
	{
		float oneStep = Smoothing.ExpDecay(0f, 10f, 5f, 1f / 30f);
		float twoSteps = Smoothing.ExpDecay(Smoothing.ExpDecay(0f, 10f, 5f, 1f / 60f), 10f, 5f, 1f / 60f);
		Assert.Equal(oneStep, twoSteps, 4);
	}

	[Fact]
	public void ExpDecay_ApproachesButNeverOvershoots()
	{
		float v = 0f;
		for (int i = 0; i < 1000; i++)
		{
			v = Smoothing.ExpDecay(v, 10f, 5f, 1f / 60f);
			Assert.True(v <= 10f);
		}
		Assert.Equal(10f, v, 3);
	}

	[Fact]
	public void ExpDecayAngle_TurnsTheShortWayAcrossPi()
	{
		float from = Mathf.Pi - 0.1f;
		float to = -Mathf.Pi + 0.1f;
		float next = Smoothing.ExpDecayAngle(from, to, 10f, 1f / 60f);
		Assert.True(next > from, "Should increase through +π instead of sweeping back through 0.");
	}

	[Fact]
	public void WrapAngle_MapsIntoMinusPiToPi()
	{
		Assert.Equal(0.5f, Smoothing.WrapAngle(0.5f + Mathf.Tau * 3f), 4);
		Assert.Equal(-0.5f, Smoothing.WrapAngle(-0.5f - Mathf.Tau), 4);
	}

	[Fact]
	public void SpringStep_Underdamped_OvershootsThenSettles()
	{
		float x = 1f, v = 0f;
		float minimum = x;
		for (int i = 0; i < 1200; i++)
		{
			Smoothing.SpringStep(ref x, ref v, 0f, 500f, 16f, 1f / 120f);
			minimum = Mathf.Min(minimum, x);
		}
		Assert.True(minimum < 0f, "Underdamped spring should overshoot past the target.");
		Assert.Equal(0f, x, 3);
	}
}
