using Godot;
using LucioO.Config;
using LucioO.Core;

namespace LucioO.Pet.Logic;

/// <summary>
/// Companion mode's behaviour: ride home (the floor near the bottom-right corner) and stay there.
/// Like <see cref="WanderBrain"/> it only expresses intent (direction, a speed cap, resting); PetBody's
/// acceleration and braking turn that into smooth motion, so it eases into the stop instead of snapping.
/// No jumps, turns, casts or ultimate. Put down on a floor or window top, it stays there (or heads home
/// after <see cref="MotionTuning.CompanionReturnHomeAfter"/> seconds).
/// </summary>
public sealed class CompanionBrain
{
	private readonly MotionTuning _t;
	private Vector2 _home;
	private Vector2 _center;
	private bool _goingHome;
	private float _untilReturn;

	public CompanionBrain(MotionTuning tuning)
	{
		_t = tuning;
	}

	/// <summary>At rest (home or where it was put), as opposed to on its way.</summary>
	public bool Settled { get; private set; }

	/// <summary>Companion mode began: head home from wherever the pet is. Arguments are window-local.</summary>
	public void Begin(Rect2 room)
	{
		_home = new Vector2(room.End.X - _t.CompanionHomeFromRight * room.Size.X, room.End.Y);
		_center = room.GetCenter();
		_goingHome = true;
		Settled = false;
	}

	/// <summary>Companion mode ended: hand the body back with no caps or rest left over.</summary>
	public void End(PetBody body)
	{
		body.SpeedLimit = float.PositiveInfinity;
		body.SpeedMultiplier = 1f;
		body.Resting = false;
		Settled = false;
	}

	/// <summary>
	/// The user put the pet down and it landed: stay there (see the class summary) if that is something
	/// to sit on, a floor or a window top. Thrown onto a wall or the ceiling it heads home instead of
	/// clinging there.
	/// </summary>
	public void NotifyDropped(PetBody body)
	{
		if (body.Normal.Y > -0.7f)
		{
			_goingHome = true;
			Settled = false;
			return;
		}
		_goingHome = false;
		Settled = false;
		_untilReturn = _t.CompanionReturnHomeAfter;
	}

	public void Step(PetBody body, bool onSurface, float dt)
	{
		body.SpeedMultiplier = _t.CompanionSpeedFactor;
		if (!_goingHome && _t.CompanionReturnHomeAfter > 0f && Settled)
		{
			_untilReturn -= dt;
			if (_untilReturn <= 0f)
			{
				_goingHome = true;
				Settled = false;
			}
		}
		if (!onSurface)
		{
			return;
		}

		if (!_goingHome)
		{
			// Brake to a stop where it is.
			body.Resting = true;
			if (!Settled && Mathf.Abs(body.SpeedAlongPath) < 1f)
			{
				Settled = true;
			}
			return;
		}

		body.Resting = false;
		if (body.Surface != body.World.Room)
		{
			LeaveWindow(body);
			return;
		}

		float d = Homing.SignedPathDistance(body.S, body.Surface.Project(_home), body.Surface.Path.Length);
		if (Mathf.Abs(d) <= _t.CompanionArriveTolerance && Mathf.Abs(body.SpeedAlongPath) < 10f)
		{
			_goingHome = false;
			Settled = true;
			body.Resting = true;
			body.SpeedLimit = float.PositiveInfinity;
			body.FaceToward(_center);
			return;
		}
		if (Mathf.Abs(d) > _t.CompanionArriveTolerance)
		{
			body.Direction = d > 0f ? 1 : -1;
		}
		body.SpeedLimit = Homing.ArrivalSpeed(Mathf.Abs(d), _t.Braking * _t.CompanionArriveBraking);
	}

	/// <summary>
	/// On a window: ride toward home along its top, or down its side; rounding its bottom corner drops it
	/// off (PetBody never rides under a window), and it lands on whatever is below.
	/// </summary>
	private void LeaveWindow(PetBody body)
	{
		body.SpeedLimit = float.PositiveInfinity;
		if (Mathf.Abs(body.Normal.Y) > 0.7f)
		{
			float want = _home.X >= body.Position.X ? 1f : -1f;
			body.Direction = body.Tangent.X * want >= 0f ? 1 : -1;
		}
		else
		{
			body.Direction = body.Tangent.Y >= 0f ? 1 : -1;
		}
	}
}
