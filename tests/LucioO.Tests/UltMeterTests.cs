using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class UltMeterTests
{
	private const float Dt = 1f / 120f;
	private const float ToFull = 10f;
	private const float WindUp = 1f;

	private static int StepFor(UltMeter meter, float seconds, bool charging = true, bool canRelease = true, bool auto = true)
	{
		int fired = 0;
		int ticks = (int)System.MathF.Round(seconds / Dt);
		for (int i = 0; i < ticks; i++)
		{
			if (meter.Step(Dt, charging, canRelease, auto, ToFull, WindUp))
			{
				fired++;
			}
		}
		return fired;
	}

	[Fact]
	public void FillsOnlyWhileCharging()
	{
		var meter = new UltMeter();
		StepFor(meter, 5f);
		Assert.Equal(0.5f, meter.Charge, 2);

		StepFor(meter, 5f, charging: false);
		Assert.Equal(0.5f, meter.Charge, 2);
	}

	[Fact]
	public void FiresOnceAfterFullPlusWindUp()
	{
		var meter = new UltMeter();
		Assert.Equal(0, StepFor(meter, ToFull - 0.1f));
		Assert.Equal(0, StepFor(meter, 0.1f + WindUp - 0.1f));
		Assert.True(meter.IsWindingUp);

		Assert.Equal(1, StepFor(meter, 0.2f));
		Assert.False(meter.IsWindingUp);
		Assert.True(meter.Charge < 0.05f);
	}

	[Fact]
	public void FullMeterWaitsWhenAutoReleaseIsOff()
	{
		var meter = new UltMeter();
		Assert.Equal(0, StepFor(meter, ToFull * 3f, auto: false));
		Assert.True(meter.IsFull);
		Assert.False(meter.IsWindingUp);

		Assert.Equal(1, StepFor(meter, WindUp + 0.1f));
	}

	[Fact]
	public void WindUpPausesWhileHeldAndResumesAfter()
	{
		var meter = new UltMeter();
		StepFor(meter, ToFull + 0.5f * WindUp);
		Assert.True(meter.IsWindingUp);
		float left = meter.WindUpLeft;

		Assert.Equal(0, StepFor(meter, 5f, charging: false, canRelease: false));
		Assert.Equal(left, meter.WindUpLeft, 4);

		Assert.Equal(1, StepFor(meter, left + 0.05f));
	}

	[Fact]
	public void DoesNotStartWindUpWhileItCannotRelease()
	{
		var meter = new UltMeter();
		StepFor(meter, ToFull + 1f, canRelease: false);
		Assert.True(meter.IsFull);
		Assert.False(meter.IsWindingUp);
	}

	[Fact]
	public void WindUpProgressRisesToOne()
	{
		var meter = new UltMeter();
		StepFor(meter, ToFull + 0.5f * WindUp);
		Assert.InRange(meter.WindUpProgress(WindUp), 0.4f, 0.6f);
		Assert.Equal(0f, new UltMeter().WindUpProgress(WindUp));
	}

	[Fact]
	public void ZeroWindUpFiresImmediately()
	{
		var meter = new UltMeter();
		bool fired = false;
		for (int i = 0; i < 2000 && !fired; i++)
		{
			fired = meter.Step(Dt, true, true, true, 1f, 0f);
		}
		Assert.True(fired);
		Assert.Equal(0f, meter.Charge);
	}

	[Fact]
	public void BonusSecondsFillAtTheCurrentRate()
	{
		var meter = new UltMeter();
		meter.AddSeconds(2.5f, ToFull);
		Assert.Equal(0.25f, meter.Charge, 4);
		meter.AddSeconds(100f, ToFull);
		Assert.Equal(1f, meter.Charge);
	}

	[Fact]
	public void BonusIsIgnoredDuringWindUp()
	{
		var meter = new UltMeter();
		StepFor(meter, ToFull + 0.5f * WindUp);
		Assert.True(meter.IsWindingUp);
		float left = meter.WindUpLeft;
		meter.AddSeconds(5f, ToFull);
		Assert.Equal(left, meter.WindUpLeft);
	}

	[Fact]
	public void BonusShortensTheWait()
	{
		var meter = new UltMeter();
		meter.AddSeconds(4f, ToFull);
		// 6 s of time + the 4 s bonus fills it; the wind-up then fires it.
		Assert.Equal(0, StepFor(meter, 6f - 0.1f));
		Assert.Equal(1, StepFor(meter, 0.2f + WindUp));
	}

	[Theory]
	[InlineData(0f, 120f)]
	[InlineData(0.5f, 150f)]
	[InlineData(0.999f, 179.94f)]
	public void RollIsUniformBetweenMinAndMax(float unit, float expected)
	{
		Assert.Equal(expected, UltMeter.RollSecondsToFull(120f, 180f, unit), 2);
	}

	[Fact]
	public void RollWithMaxBelowMinUsesMin()
	{
		Assert.Equal(120f, UltMeter.RollSecondsToFull(120f, 60f, 0.7f));
	}
}
