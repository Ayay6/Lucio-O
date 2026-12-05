namespace LucioO.Pet.Logic.States;

public interface ILocomotionState
{
	void Enter(PetBody body);

	/// <summary>Advances one physics tick. Returns the next state, or null to stay.</summary>
	Locomotion? Step(PetBody body, float dt);
}
