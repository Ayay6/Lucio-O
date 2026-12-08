using Godot;
using LucioO.Config;
using LucioO.Core;

namespace LucioO.Pet.Logic;

/// <summary>
/// Companion mode's behaviour: ride home (the floor near the bottom-right corner) and stay there.
/// Like <see cref="WanderBrain"/> it only expresses intent (direction, a speed cap, resting); PetBody's
/// acceleration and braking turn that into smooth motion, so it eases into the stop instead of snapping.
/// No jumps, turns, casts or ultimate. It only sits on edges that face up (the floor, window tops): on a
/// wall it slides down, under a ceiling it drops. Put down anywhere, it stays on the first such edge (or
/// heads home after <see cref="MotionTuning.CompanionReturnHomeAfter"/> seconds).
/// </summary>
public sealed class CompanionBrain
{
	private readonly MotionTuning _t;
	private Vector2 _home;
	private Vector2 _center;
	private bool _goingHome;
	private bool _letGo;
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
	/// The user put the pet down and it landed: it stays wherever it can sit, a floor or a window top.
	/// On a wall it slides down, and from a ceiling it lets go and drops, until it is on one
	/// (see <see cref="Step"/>).
	/// </summary>
	public void NotifyDropped()
	{
		_goingHome = false;
		Settled = false;
		_untilReturn = _t.CompanionReturnHomeAfter;
	}

	/// <summary>The pet was let go next to a wall and caught it: slide down and ride home.</summary>
	public void GoHome()
	{
		_goingHome = true;
		Settled = false;
	}

	/// <summary>Set when the pet is under a ceiling: the controller should let it drop (then false again).</summary>
	public bool ConsumeLetGo()
	{
		bool letGo = _letGo;
		_letGo = false;
		return letGo;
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

		// Companion only sits on edges that face up. Under a ceiling it drops; on a wall it slides down
		// (round a window's bottom corner PetBody drops it, at the screen's floor it arrives).
		if (body.Normal.Y > _t.CompanionLetGoNormal)
		{
			_letGo = true;
			Settled = false;
			return;
		}
		if (body.Normal.Y > -_t.CompanionSitNormal)
		{
			SlideDown(body);
			return;
		}

		if (!_goingHome)
		{
			// Brake to a stop where it is.
			body.Resting = true;
			body.SpeedLimit = float.PositiveInfinity;
			if (!Settled && Mathf.Abs(body.SpeedAlongPath) < 1f)
			{
				Settled = true;
			}
			return;
		}

		body.Resting = false;
		if (body.Surface != body.World.Room)
		{
			// On a window top: ride toward home until it runs off the edge (or down the side, above).
			body.SpeedLimit = float.PositiveInfinity;
			float want = _home.X >= body.Position.X ? 1f : -1f;
			body.Direction = body.Tangent.X * want >= 0f ? 1 : -1;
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

	/// <summary>Rides downward along a wall (or a corner), keeping its way where the wall levels out.</summary>
	private static void SlideDown(PetBody body)
	{
		body.Resting = false;
		body.SpeedLimit = float.PositiveInfinity;
		if (Mathf.Abs(body.Tangent.Y) > 0.05f)
		{
			body.Direction = body.Tangent.Y > 0f ? 1 : -1;
		}
	}
}
