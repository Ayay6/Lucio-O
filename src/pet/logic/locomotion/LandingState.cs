using LucioO.Config;

namespace LucioO.Pet.Logic.States;

/// <summary>
/// A short recovery after touching down: the squash spring plays out and the drive is weak,
/// so the pet visibly absorbs the impact before skating on. No jumping in this state.
/// </summary>
public sealed class LandingState : ILocomotionState
{
	private readonly MotionTuning _t;
	private float _remaining;

	public LandingState(MotionTuning tuning)
	{
		_t = tuning;
	}

	public void Enter(PetBody body)
	{
		_remaining = _t.LandDuration;
	}

	public Locomotion? Step(PetBody body, float dt)
	{
		if (!body.RideStep(dt, _t.LandingDriveScale))
		{
			return Locomotion.Airborne;
		}
		_remaining -= dt;
		return _remaining <= 0f ? Locomotion.WallRide : null;
	}
}
