namespace LucioO.Pet.Logic.States;

/// <summary>Held by the cursor. Leaving this state is requested from outside (release).</summary>
public sealed class DraggedState : ILocomotionState
{
	public void Enter(PetBody body)
	{
	}

	public Locomotion? Step(PetBody body, float dt)
	{
		body.DragStep(dt);
		return null;
	}
}
