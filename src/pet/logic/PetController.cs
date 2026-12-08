using System;
using System.Collections.Generic;
using Godot;
using LucioO.Config;
using LucioO.Core;
using LucioO.Pet.Logic.States;

namespace LucioO.Pet.Logic;

/// <summary>
/// Runs the pet's motion: owns the body, the locomotion state machine and the wander brain,
/// and publishes a snapshot plus one-shot events each physics tick. Draws nothing.
/// </summary>
public partial class PetController : Node
{
	[Export] public MotionTuning? Tuning { get; set; }

	/// <summary>Fired every physics tick after motion is integrated.</summary>
	public event Action<PetSnapshot>? Ticked;
	/// <summary>Argument: the normal of the surface jumped from.</summary>
	public event Action<Vector2>? Jumped;
	/// <summary>Arguments: impact speed into the surface, the surface normal.</summary>
	public event Action<float, Vector2>? Landed;
	public event Action? Grabbed;
	/// <summary>Argument: the throw velocity.</summary>
	public event Action<Vector2>? Thrown;
	public event Action<PetMode>? ModeChanged;
	/// <summary>The speaker sprays its skill (sound waves in speed mode, healing waves in heal mode).</summary>
	public event Action<PetMode>? SkillCast;
	/// <summary>The ultimate fires (its charge is full and the wind-up flash is over). Argument: the current mode.</summary>
	public event Action<PetMode>? UltCast;
	/// <summary>Companion mode landed after a long drop. Arguments: the feet (window-local), the surface normal.</summary>
	public event Action<Vector2, Vector2>? DustLanding;

	/// <summary>Fire the ultimate on its own when charged. Off: a full charge waits until this is turned back on.</summary>
	public bool AutoUlt { get; set; } = true;

	public PetSnapshot Snapshot { get; private set; }
	public Locomotion Locomotion { get; private set; }
	public PetMode Mode { get; private set; } = PetMode.Speed;
	public PlayStyle PlayStyle { get; private set; } = PlayStyle.Dynamic;

	private PetBody? _body;
	private WanderBrain? _brain;
	private CompanionBrain? _companion;
	private Rect2 _room;
	/// <summary>Height the current flight started from (window-local y), for the dust puff after a long drop.</summary>
	private float _airborneFromY;
	private Dictionary<Locomotion, ILocomotionState> _states = new();
	private ILocomotionState? _state;
	private Locomotion _beforeGrab;
	/// <summary>Set by a throw/drop: the next landing starts a rest, so a pet put on a window stays there a while.</summary>
	private bool _restOnLanding;
	/// <summary>Companion was let go beside a wall and is hopping onto it: on landing it heads home.</summary>
	private bool _snapToWall;
	private bool _log;
	private float _untilCast;
	private float _sinceCast;
	private readonly UltMeter _ult = new();
	private float _ultChargeSeconds;
	private float? _ultSecondsOverride;
	private readonly Random _ultRandom = new();

	public MotionTuning RequireTuning() =>
		Tuning ?? throw new InvalidOperationException($"{Name} needs a MotionTuning resource assigned.");

	/// <summary>Starts the pet inside <paramref name="room"/> (window-local), standing mid-floor.</summary>
	public void Start(Rect2 room)
	{
		MotionTuning t = RequireTuning();
		Rect2 track = room.Grow(-t.BodyRadius);
		if (Mathf.Min(track.Size.X, track.Size.Y) < 2f * t.CornerRadius)
		{
			// Happens under --headless, where there is no real screen.
			GD.PushWarning($"Room {room.Size} is too small for the pet; not starting.");
			return;
		}
		var world = new SurfaceWorld(room, t.BodyRadius, t.CornerRadius);

		_body = new PetBody(t, world);
		_body.PlaceOn(world.Room, world.Room.Project(new Vector2(room.GetCenter().X, room.End.Y)));
		_brain = new WanderBrain(t, seed: (int)Time.GetTicksUsec());
		_companion = new CompanionBrain(t);
		_room = room;
		_states = new Dictionary<Locomotion, ILocomotionState>
		{
			[Locomotion.WallRide] = new WallRideState(),
			[Locomotion.Airborne] = new AirborneState(),
			[Locomotion.Landing] = new LandingState(t),
			[Locomotion.Dragged] = new DraggedState(),
		};
		ChangeState(Locomotion.WallRide);
		Snapshot = _body.ToSnapshot(Locomotion, Mode);
		// First cast comes sooner than the full interval, so the skill shows right after start.
		_untilCast = t.SkillInterval * 0.3f;
		// Run with `-- --debug-motion` to print jumps and landings.
		_log = Array.IndexOf(OS.GetCmdlineUserArgs(), "--debug-motion") >= 0;
		_ultSecondsOverride = UltSecondsOverride();
		RollUltSeconds();
		// `-- --start-heal` starts in heal mode, to check heal visuals without waiting for a switch.
		if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--start-heal") >= 0)
		{
			SetMode(PetMode.Heal);
		}
	}

	/// <summary>Jump intent from input. Ignored unless the pet is riding a surface.</summary>
	public void RequestJump()
	{
		if (_body is null || _brain is null || !IsOnSurface)
		{
			return;
		}
		if (PlayStyle == PlayStyle.Companion)
		{
			// A little hop on the spot: lose the momentum first so it comes down where it was.
			_body.SpeedAlongPath = 0f;
			_body.Resting = false;
			Jump(_body, JumpPlan.Plain);
			return;
		}
		if (_brain.IsResting)
		{
			_brain.EndRest(_body);
		}
		Jump(_body, _brain.PlanForClick(_body));
	}

	/// <summary>
	/// Switches between riding around (Dynamic) and keeping the user company at home (Companion). Takes
	/// effect smoothly: Companion rides home through the normal acceleration and braking.
	/// </summary>
	public void SetPlayStyle(PlayStyle style)
	{
		if (_body is null || _brain is null || _companion is null || style == PlayStyle)
		{
			return;
		}
		PlayStyle = style;
		if (style == PlayStyle.Companion)
		{
			if (_brain.IsResting)
			{
				_brain.EndRest(_body);
			}
			_restOnLanding = false;
			_companion.Begin(_room);
			if (_log)
			{
				GD.Print($"[companion] heading home from={_body.Position}");
			}
		}
		else
		{
			_companion.End(_body);
			// Don't spray the instant it sets off again.
			_untilCast = RequireTuning().SkillInterval * 0.3f;
		}
	}

	/// <summary>
	/// Other apps' windows moved, opened or closed (window-local rectangles). A pet riding a window
	/// follows it, and falls if that window is gone.
	/// </summary>
	public void UpdateObstacles(IReadOnlyList<ObstacleRect> windows)
	{
		if (_body is null)
		{
			return;
		}
		_body.World.SetObstacles(windows);
		if (IsOnSurface && !_body.RefreshSurface())
		{
			ChangeState(Locomotion.Airborne);
		}
	}

	/// <summary>The cursor picked the pet up at <paramref name="cursor"/> (window-local).</summary>
	public void Grab(Vector2 cursor)
	{
		if (_body is null || Locomotion == Locomotion.Dragged)
		{
			return;
		}
		_beforeGrab = Locomotion;
		_body.BeginDrag(cursor);
		ChangeState(Locomotion.Dragged);
		Grabbed?.Invoke();
	}

	public void DragTo(Vector2 cursor)
	{
		if (_body is not null && Locomotion == Locomotion.Dragged)
		{
			_body.DragCursor = cursor;
		}
	}

	public void ToggleMode() => SetMode(Mode == PetMode.Speed ? PetMode.Heal : PetMode.Speed);

	public void SetMode(PetMode mode)
	{
		if (_body is null || mode == Mode)
		{
			return;
		}
		Mode = mode;
		_body.ModeSpeedFactor = mode == PetMode.Heal ? RequireTuning().HealSpeedFactor : 1f;
		_brain?.NotifyModeChanged();
		ModeChanged?.Invoke(mode);
	}

	/// <summary>
	/// Lets go. A click on a riding pet puts it back where it was (and jumps if <paramref name="jump"/>);
	/// anything else is a throw with the hand's recent velocity (a slow release simply drops it).
	/// </summary>
	public void Release(bool wasClick, bool jump = true)
	{
		if (_body is null || Locomotion != Locomotion.Dragged)
		{
			return;
		}

		if (wasClick && _beforeGrab is Locomotion.WallRide or Locomotion.Landing)
		{
			// Barely moved: put it back where it was riding and jump from there.
			_body.ReturnToSurface();
			ChangeState(Locomotion.WallRide);
			if (jump)
			{
				RequestJump();
			}
			return;
		}

		if (PlayStyle == PlayStyle.Companion)
		{
			// Companion is not tossed around. Next to a wall (a window side or a screen edge) it hops onto
			// it and slides down it home; with nothing beside it, it drops straight down.
			_body.Velocity = Vector2.Zero;
			_snapToWall = false;
			MotionTuning t = RequireTuning();
			float left = _body.World.CastHorizontal(_body.Position, -1, null);
			float right = _body.World.CastHorizontal(_body.Position, 1, null);
			int side = left <= right ? -1 : 1;
			if (Mathf.Min(left, right) <= t.CompanionWallSnapDistance)
			{
				_body.Velocity = new Vector2(side * t.CompanionWallSnapSpeed, 0f);
				_snapToWall = true;
				if (_log)
				{
					GD.Print($"[companion] let go beside a wall: side={side} gap={Mathf.Min(left, right):F0}");
				}
			}
		}
		_body.Throw();
		_restOnLanding = true;
		ChangeState(Locomotion.Airborne);
		Thrown?.Invoke(_body.Velocity);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_body is null || _brain is null || _state is null)
		{
			return;
		}

		float dt = (float)delta;
		bool companion = PlayStyle == PlayStyle.Companion;
		if (companion)
		{
			// No wandering, mode flips, casts or ultimate: it just goes home and stays.
			bool wasSettled = _companion!.Settled;
			_companion.Step(_body, IsOnSurface, dt);
			if (_companion.ConsumeLetGo() && IsOnSurface)
			{
				_body.LetGo();
				ChangeState(Locomotion.Airborne);
			}
			if (_log && !wasSettled && _companion.Settled)
			{
				GD.Print($"[companion] settled at={_body.Position} surface={_body.Surface.Id} facing={_body.Facing}");
			}
		}
		else
		{
			if (_brain.ShouldSwitchMode(dt))
			{
				ToggleMode();
			}
			if (_brain.Step(_body, IsOnSurface, dt) is { } plan)
			{
				Jump(_body, plan);
			}

			// Waits (rather than skips) while resting or held, so a cast follows soon after it moves again.
			_untilCast -= dt;
			_sinceCast += dt;
			if (_untilCast <= 0f && Locomotion != Locomotion.Dragged && !_brain.IsResting)
			{
				_untilCast = RequireTuning().SkillInterval;
				_sinceCast = 0f;
				SkillCast?.Invoke(Mode);
			}
		}

		if (_state.Step(_body, dt) is { } next)
		{
			ChangeState(next);
			if (next == Locomotion.Landing)
			{
				_brain.NotifyLanded();
				if (_restOnLanding)
				{
					_restOnLanding = false;
					bool snapped = _snapToWall;
					_snapToWall = false;
					if (companion && snapped)
					{
						_companion!.GoHome();
					}
					else if (companion)
					{
						_companion!.NotifyDropped();
					}
					else
					{
						_brain.BeginRest(_body);
					}
				}
				if (_log)
				{
					GD.Print($"[land] surface={_body.Surface.Id} normal={_body.Normal} at={_body.Position} impact={_body.LastImpactSpeed:F0}");
				}
				Landed?.Invoke(_body.LastImpactSpeed, _body.Normal);
				if (companion && _body.Position.Y - _airborneFromY > RequireTuning().CompanionDustDropShare * _room.Size.Y)
				{
					DustLanding?.Invoke(_body.Position - _body.Normal * RequireTuning().BodyRadius, _body.Normal);
				}
			}
		}

		if (!companion)
		{
			StepUlt(dt);
		}

		_body.SquashStep(dt);
		MotionTuning tuning = RequireTuning();
		Snapshot = _body.ToSnapshot(Locomotion, Mode) with
		{
			UltCharge = _ult.Charge,
			UltWindUp = _ult.WindUpProgress(tuning.UltWindUpSeconds),
			PlayStyle = PlayStyle,
		};
		Ticked?.Invoke(Snapshot);
	}

	private bool IsOnSurface => Locomotion is Locomotion.WallRide or Locomotion.Landing;

	/// <summary>
	/// Speeds up the ultimate: every icon a skill pushed adds <see cref="MotionTuning.UltSecondsPerPushedIcon"/>
	/// seconds' worth of charge. Called by the composition root, so logic never references the effects.
	/// </summary>
	public void FeedUlt(int pushedIcons)
	{
		_ult.AddSeconds(pushedIcons * RequireTuning().UltSecondsPerPushedIcon, _ultChargeSeconds);
	}

	/// <summary>Draws this cycle's charge time from [UltMinSeconds, UltMaxSeconds] (or uses `--ult-seconds`).</summary>
	private void RollUltSeconds()
	{
		MotionTuning t = RequireTuning();
		_ultChargeSeconds = _ultSecondsOverride ?? UltMeter.RollSecondsToFull(t.UltMinSeconds, t.UltMaxSeconds, (float)_ultRandom.NextDouble());
		if (_log)
		{
			GD.Print($"[ult] next charge in {_ultChargeSeconds:0} s");
		}
	}

	/// <summary>Charges with time; when full (and AutoUlt is on) flashes briefly, then fires.</summary>
	private void StepUlt(float dt)
	{
		bool resting = _brain!.IsResting;
		// Time-based: the charge fills on every tick, whatever the pet is doing.
		const bool charging = true;
		bool canRelease = Locomotion != Locomotion.Dragged && !resting;
		bool wasFull = _ult.IsFull;
		if (_ult.Step(dt, charging, canRelease, AutoUlt, _ultChargeSeconds, RequireTuning().UltWindUpSeconds))
		{
			if (_log)
			{
				GD.Print($"[ult] cast mode={Mode} at={_body!.Position}");
			}
			UltCast?.Invoke(Mode);
			RollUltSeconds();
		}
		else if (_log && !wasFull && _ult.IsFull)
		{
			GD.Print("[ult] charged");
		}
	}

	/// <summary>`-- --ult-seconds N` fills the ultimate in N seconds instead, to try it without riding for minutes.</summary>
	private static float? UltSecondsOverride()
	{
		string[] args = OS.GetCmdlineUserArgs();
		int flag = Array.IndexOf(args, "--ult-seconds");
		return flag >= 0 && flag + 1 < args.Length
			&& float.TryParse(args[flag + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds)
			&& seconds > 0f
				? seconds
				: null;
	}

	private void Jump(PetBody body, JumpPlan plan)
	{
		Vector2 from = body.Normal;
		if (_log)
		{
			GD.Print($"[jump] {(plan.Aimed ? $"hop d={plan.Distance:F0} rise={plan.Rise:F0}" : "plain")} from surface={body.Surface.Id} normal={from} at={body.Position}");
		}
		if (plan.Aimed)
		{
			body.JumpAcross(plan.Distance, plan.Rise);
		}
		else
		{
			body.Jump();
		}
		ChangeState(Locomotion.Airborne);
		Jumped?.Invoke(from);

		// Spraying mid-jump is the fun part: bring the next cast forward if the last one was a while ago.
		MotionTuning t = RequireTuning();
		if (_sinceCast >= t.JumpCastMinGap)
		{
			_untilCast = Mathf.Min(_untilCast, t.JumpCastDelay);
		}
	}

	private void ChangeState(Locomotion next)
	{
		if (next == Locomotion.Airborne && _body is not null)
		{
			_airborneFromY = _body.Position.Y;
		}
		Locomotion = next;
		_state = _states[next];
		_state.Enter(_body!);
	}
}
