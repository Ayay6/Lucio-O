using System;
using Godot;
using LucioO.Config;

namespace LucioO.Pet.Logic;

/// <summary>A decision to jump: either a plain kick-off or a hop aimed at a facing wall.</summary>
public readonly record struct JumpPlan(bool Aimed, float Distance, float Rise)
{
	public static JumpPlan Plain => new(false, 0f, 0f);
}

/// <summary>
/// Autonomous behavior: on random timers it jumps, turns around and changes pace, and from side walls
/// it chains aimed hops between facing walls (the zigzag). It only expresses intent; PetBody's
/// acceleration limits turn that into smooth motion, so a reversal brakes through zero instead of flipping.
/// </summary>
public sealed class WanderBrain
{
	private readonly MotionTuning _t;
	private readonly Random _random;
	private float _untilJump;
	private float _untilReverse;
	private float _untilSpeedChange;
	private int _hopsLeft;
	private float _onWallFor;
	private float _plantTime;
	private bool _wasOnSideWall;
	/// <summary>After a chain, arrivals do not start another one for a while, so zigzags stay a highlight.</summary>
	private float _zigzagCooldown;
	private float _untilModeSwitch;
	private float _restFor;
	private float _untilGroove;
	private float _grooveFor;

	public WanderBrain(MotionTuning tuning, int seed)
	{
		_t = tuning;
		_random = new Random(seed);
		_untilJump = Pick(_t.JumpInterval);
		_untilReverse = Pick(_t.ReverseInterval);
		_untilSpeedChange = Pick(_t.SpeedChangeInterval);
		_untilModeSwitch = Pick(_t.ModeSwitchInterval);
		_untilGroove = Pick(_t.GrooveInterval);
	}

	/// <summary>Listening to music with headphones on: cruising slowly, no jumps, turns or zigzags.</summary>
	public bool IsGrooving => _grooveFor > 0f;

	/// <summary>Being picked up (or anything else that interrupts) ends a groove; the next one waits a full interval.</summary>
	public void EndGroove()
	{
		_grooveFor = 0f;
		_untilGroove = Pick(_t.GrooveInterval);
	}

	/// <summary>Starts and ends grooves on a timer. Runs only while riding, so a groove never starts mid-air.</summary>
	private void StepGroove(bool onSurface, float dt)
	{
		if (_grooveFor > 0f)
		{
			_grooveFor -= dt;
			if (_grooveFor <= 0f)
			{
				EndGroove();
			}
			return;
		}
		if (!onSurface || _hopsLeft > 0)
		{
			return;
		}
		_untilGroove -= dt;
		if (_untilGroove <= 0f)
		{
			_grooveFor = Pick(_t.GrooveDuration);
		}
	}

	/// <summary>True when it is time to flip between speed and heal on its own.</summary>
	public bool ShouldSwitchMode(float dt)
	{
		_untilModeSwitch -= dt;
		if (_untilModeSwitch > 0f)
		{
			return false;
		}
		_untilModeSwitch = Pick(_t.ModeSwitchInterval);
		return true;
	}

	/// <summary>The mode changed for another reason (e.g. a double-click); restart the wait.</summary>
	public void NotifyModeChanged() => _untilModeSwitch = Pick(_t.ModeSwitchInterval);

	public bool IsResting => _restFor > 0f;

	/// <summary>Sit still for a while (after being put down): no riding, jumps, turns or zigzags.</summary>
	public void BeginRest(PetBody body)
	{
		EndGroove();
		body.GrooveSpeedFactor = 1f;
		_restFor = Pick(_t.RestAfterDrop);
		_hopsLeft = 0;
		body.Resting = true;
	}

	public void EndRest(PetBody body)
	{
		_restFor = 0f;
		body.Resting = false;
		// Don't hop the instant it wakes up.
		_untilJump = Pick(_t.JumpInterval);
	}

	/// <summary>Returns a jump to perform now, or null.</summary>
	public JumpPlan? Step(PetBody body, bool canJump, float dt)
	{
		if (_restFor > 0f)
		{
			_restFor -= dt;
			if (_restFor > 0f)
			{
				return null;
			}
			EndRest(body);
		}

		StepGroove(canJump, dt);
		body.GrooveSpeedFactor = IsGrooving ? _t.GrooveSpeedFactor : 1f;
		if (IsGrooving)
		{
			// Enjoying the music: no turns, jumps or zigzags until the song is over.
			_wasOnSideWall = body.OnSideWall;
			return null;
		}

		_untilReverse -= dt;
		if (_untilReverse <= 0f && _hopsLeft == 0)
		{
			body.Direction = -body.Direction;
			_untilReverse = Pick(_t.ReverseInterval);
		}

		_untilSpeedChange -= dt;
		if (_untilSpeedChange <= 0f)
		{
			body.SpeedMultiplier = Pick(_t.SpeedMultiplierRange);
			_untilSpeedChange = Pick(_t.SpeedChangeInterval);
		}

		_zigzagCooldown -= dt;
		if (!canJump)
		{
			_wasOnSideWall = false;
			return null;
		}

		// Arriving on a side wall (riding round a corner, onto a window, or landing) may start a zigzag.
		bool arrived = body.OnSideWall && !_wasOnSideWall;
		_wasOnSideWall = body.OnSideWall;
		if (arrived && _hopsLeft == 0 && _zigzagCooldown <= 0f && _random.NextDouble() < _t.ZigzagOnArrivalChance)
		{
			_hopsLeft = (int)MathF.Round(Pick(_t.ZigzagHops));
			_onWallFor = 0f;
			_plantTime = Pick(_t.ZigzagDelay);
		}

		if (_hopsLeft > 0)
		{
			return ContinueZigzag(body, dt);
		}

		// Hold the jump timer while airborne/landing so jumps are spaced from the last landing.
		_untilJump -= dt;
		if (_untilJump > 0f)
		{
			return null;
		}
		_untilJump = Pick(_t.JumpInterval);

		if (body.OnSideWall && _random.NextDouble() < _t.ZigzagStartChance && PlanHop(body) is { } firstHop)
		{
			_hopsLeft = (int)MathF.Round(Pick(_t.ZigzagHops)) - 1;
			if (_hopsLeft <= 0)
			{
				EndZigzag();
			}
			return firstHop;
		}
		return JumpPlan.Plain;
	}

	/// <summary>A click asked for a jump: from a side wall hop across if there is a wall to reach.</summary>
	public JumpPlan PlanForClick(PetBody body)
	{
		_untilJump = Pick(_t.JumpInterval);
		return body.OnSideWall && PlanHop(body) is { } hop ? hop : JumpPlan.Plain;
	}

	public void NotifyLanded()
	{
		_onWallFor = 0f;
		_plantTime = Pick(_t.ZigzagDelay);
	}

	private JumpPlan? ContinueZigzag(PetBody body, float dt)
	{
		// The chain only continues off side walls; landing on a floor or ceiling ends it.
		if (!body.OnSideWall)
		{
			EndZigzag();
			return null;
		}

		_onWallFor += dt;
		if (_onWallFor < _plantTime)
		{
			return null;
		}

		JumpPlan? hop = PlanHop(body);
		if (hop is null || --_hopsLeft == 0)
		{
			EndZigzag();
		}
		return hop;
	}

	private void EndZigzag()
	{
		_hopsLeft = 0;
		_zigzagCooldown = Pick(_t.ZigzagCooldown);
	}

	private JumpPlan? PlanHop(PetBody body)
	{
		// Near the ceiling the climb is over: let it ride up and round the corner instead.
		if (body.Position.Y - body.World.Room.Track.Position.Y < _t.CeilingMargin)
		{
			return null;
		}
		float rise = Pick(_t.ZigzagRise);

		int direction = body.Normal.X > 0f ? 1 : -1;
		float distance = body.World.CastHorizontal(body.Position + new Vector2(0f, -rise), direction, body.Surface);
		if (distance < _t.ZigzagDistance.X || distance > _t.ZigzagDistance.Y)
		{
			return null;
		}
		return new JumpPlan(true, distance, rise);
	}

	private float Pick(Vector2 range) => range.X + (float)_random.NextDouble() * (range.Y - range.X);
}
