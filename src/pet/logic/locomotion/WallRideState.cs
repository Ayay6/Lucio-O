namespace LucioO.Pet.Logic.States;

/// <summary>Riding along any edge or corner. Jumping out of this state is requested from outside.</summary>
public sealed class WallRideState : ILocomotionState
{
	public void Enter(PetBody body)
	{
	}

	public Locomotion? Step(PetBody body, float dt)
	{
		return body.RideStep(dt, 1f) ? null : Locomotion.Airborne;
	}
}
