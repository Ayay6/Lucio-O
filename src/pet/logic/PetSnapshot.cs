using Godot;

namespace LucioO.Pet.Logic;

public enum Locomotion
{
	WallRide,
	Airborne,
	Landing,
	Dragged,
}

public enum PetMode
{
	Speed,
	Heal,
}

/// <summary>
/// How the pet behaves overall (picked in the menu); not to be confused with <see cref="PetMode"/>
/// (speed / heal), which only changes its color and pace.
/// </summary>
public enum PlayStyle
{
	/// <summary>Rides the edges, jumps, sprays waves, pushes icons, charges the ultimate.</summary>
	Dynamic,
	/// <summary>Goes home to the floor near the bottom-right corner and keeps the user company there.</summary>
	Companion,
}

/// <summary>
/// Everything a view may know about the pet, produced once per physics tick. Views read this and
/// never touch the logic, which is what lets art be swapped without changing motion code.
/// </summary>
/// <param name="Position">Body center, window-local pixels.</param>
/// <param name="SurfaceNormal">The surface's "up" while on a surface; zero while airborne.</param>
/// <param name="Rotation">Final body rotation (surface alignment + lean + air spin). 0 = upright on the floor.</param>
/// <param name="Facing">+1 = moving toward the body's local +X (its right), -1 = toward local -X.</param>
/// <param name="Lean">Lean toward the travel direction, already included in Rotation; for art that wants a lean pose.</param>
/// <param name="Squash">0 = rest, &gt; 0 squashed along the body's up axis, &lt; 0 stretched.</param>
/// <param name="SpeedRatio">0..1, current speed relative to the fastest cruise speed; drives effect intensity.</param>
/// <param name="Resting">Sitting still after being put down.</param>
/// <param name="UltCharge">0..1, the ultimate's charge.</param>
/// <param name="UltWindUp">0 normally; rises 0..1 during the short warning before the ultimate fires.</param>
/// <param name="Grooving">Listening to music: art can put headphones on. The body cruises slowly meanwhile.</param>
/// <param name="PlayStyle">Dynamic or Companion.</param>
public readonly record struct PetSnapshot(
	Vector2 Position,
	Vector2 Velocity,
	Vector2 SurfaceNormal,
	float Rotation,
	int Facing,
	float Lean,
	float Squash,
	Locomotion Locomotion,
	PetMode Mode,
	float SpeedRatio,
	bool Resting,
	float UltCharge = 0f,
	float UltWindUp = 0f,
	bool Grooving = false,
	PlayStyle PlayStyle = PlayStyle.Dynamic);
