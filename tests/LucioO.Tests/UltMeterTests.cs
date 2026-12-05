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
	public void FillsWithRidingTimeOnly()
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
}
