namespace LucioO.Pet.Logic.States;

/// <summary>Ballistic flight with spin until touching any side of the room.</summary>
public sealed class AirborneState : ILocomotionState
{
	public void Enter(PetBody body)
	{
	}

	public Locomotion? Step(PetBody body, float dt)
	{
		return body.AirStep(dt) ? Locomotion.Landing : null;
	}
}
