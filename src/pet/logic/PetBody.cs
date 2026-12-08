using Godot;
using LucioO.Config;
using LucioO.Core;

namespace LucioO.Pet.Logic;

/// <summary>
/// The pet's kinematic state and the integration steps the locomotion states share.
/// Plain C#, no node: states decide *when* to call these, this class decides *how* motion integrates.
/// Works on any <see cref="Surface"/> (screen inside or window outside) through generic normal/tangent math.
/// </summary>
public sealed class PetBody
{
	private readonly MotionTuning _t;

	public PetBody(MotionTuning tuning, SurfaceWorld world)
	{
		_t = tuning;
		World = world;
		Surface = world.Room;
	}

	public SurfaceWorld World { get; }
	/// <summary>The surface being ridden, or the last one touched while airborne/held.</summary>
	public Surface Surface { get; private set; }

	// Surface state
	public float S;
	/// <summary>Signed speed along the surface; positive = clockwise.</summary>
	public float SpeedAlongPath;
	/// <summary>Direction the pet *wants* to ride (±1). Actual speed follows it through braking/acceleration.</summary>
	public int Direction = 1;
	public float SpeedMultiplier = 1f;
	/// <summary>Set by the mode (speed = 1, heal &lt; 1). Riding speed eases to the new target through normal braking.</summary>
	public float ModeSpeedFactor = 1f;
	/// <summary>Slower while grooving to music (see WanderBrain); 1 otherwise.</summary>
	public float GrooveSpeedFactor = 1f;
	/// <summary>Resting: the ride target drops to zero, so the pet brakes to a stop where it is.</summary>
	public bool Resting;
	/// <summary>Cap on the riding speed (px/s); Companion mode lowers it near home so braking eases into the stop.</summary>
	public float SpeedLimit = float.PositiveInfinity;

	// World state
	public Vector2 Position;
	public Vector2 Velocity;
	/// <summary>The surface's "up" while on it; zero while airborne or held.</summary>
	public Vector2 Normal;
	public Vector2 Tangent;
	public float Rotation;
	public int Facing = 1;

	// Springs
	public float Lean;
	public float LeanVelocity;
	public float Squash;
	public float SquashVelocity;

	public float LastImpactSpeed;

	/// <summary>True while touching a side wall (screen edge or window side), the take-off point for zigzags.</summary>
	public bool OnSideWall => Mathf.Abs(Normal.X) > 0.7f;

	public static float RotationForNormal(Vector2 normal) => normal.Angle() + Mathf.Pi / 2f;

	public void PlaceOn(Surface surface, float s)
	{
		Surface = surface;
		S = surface.Path.Wrap(s);
		ApplySurfacePoint(surface.Sample(S));
		Rotation = RotationForNormal(Normal);
	}

	/// <summary>
	/// Riding along the surface. <paramref name="driveScale"/> &lt; 1 weakens acceleration, e.g. while
	/// recovering from a landing. Returns false if the pet fell off (it does not hang under windows).
	/// </summary>
	public bool RideStep(float dt, float driveScale)
	{
		SurfacePoint here = Surface.Sample(S);

		// Moving direction's vertical component: negative while climbing.
		float slope = here.Tangent.Y * Direction;
		float target = Resting ? 0f
			: Direction * Mathf.Min(_t.CruiseSpeed * SpeedMultiplier * ModeSpeedFactor * GrooveSpeedFactor * (1f + _t.SlopeSpeedFactor * slope), SpeedLimit);

		bool speedingUp = SpeedAlongPath == 0f
			|| (Mathf.Sign(target) == Mathf.Sign(SpeedAlongPath) && Mathf.Abs(target) > Mathf.Abs(SpeedAlongPath));
		float rate = (speedingUp ? _t.Acceleration : _t.Braking) * driveScale;

		float previousSpeed = SpeedAlongPath;
		SpeedAlongPath = Mathf.MoveToward(SpeedAlongPath, target, rate * dt);
		float acceleration = (SpeedAlongPath - previousSpeed) / dt;

		Vector2 previousPosition = Position;
		S = Surface.Path.Wrap(S + SpeedAlongPath * dt);
		SurfacePoint next = Surface.Sample(S);
		if (World.FindBlocker(Surface, previousPosition, next.Position) is { } blocker)
		{
			next = TransferTo(blocker, next);
		}
		ApplySurfacePoint(next);
		Velocity = Tangent * SpeedAlongPath;
		if (Surface.Outside && Normal.Y > _t.UndersideFallThreshold)
		{
			// Rounding a window's bottom corner: drop off instead of riding upside down under it.
			Normal = Vector2.Zero;
			return false;
		}
		UpdateFacing();

		// Lean toward the travel direction when accelerating that way, like a skater leaning into a push.
		float leanTarget = Mathf.Clamp(
			acceleration * _t.LeanPerAcceleration + SpeedAlongPath * _t.LeanPerSpeed,
			-_t.MaxLean, _t.MaxLean);
		Smoothing.SpringStep(ref Lean, ref LeanVelocity, leanTarget, _t.LeanStiffness, _t.LeanDamping, dt);

		float targetRotation = RotationForNormal(Normal) + Lean * LeanSign(Normal, Tangent);
		Rotation = Smoothing.WrapAngle(Smoothing.ExpDecayAngle(Rotation, targetRotation, _t.AlignRate, dt));
		return true;
	}

	/// <summary>A plain jump: kick off along the normal, carrying some of the riding speed.</summary>
	public void Jump()
	{
		SurfacePoint here = Surface.Sample(S);
		float floorness = Mathf.Abs(here.Normal.Y);
		float kick = Mathf.Lerp(_t.WallJumpSpeed, _t.FloorJumpSpeed, floorness);

		Velocity = here.Normal * kick
			+ here.Tangent * SpeedAlongPath * _t.JumpTangentKeep
			+ Vector2.Up * _t.WallJumpLift * (1f - floorness);
		LeaveSurface(here);
	}

	/// <summary>
	/// A wall-to-wall hop aimed to land <paramref name="distance"/> away horizontally and
	/// <paramref name="rise"/> higher (negative = lower). Chaining these off facing walls makes the zigzag.
	/// </summary>
	public void JumpAcross(float distance, float rise)
	{
		SurfacePoint here = Surface.Sample(S);
		float time = Mathf.Max(distance / _t.WallJumpSpeed, _t.MinHopTime);
		float vertical = Mathf.Max(-(rise / time + _t.Gravity * time / 2f), -_t.MaxAimedLift);

		Velocity = new Vector2(Mathf.Sign(here.Normal.X) * distance / time, vertical);
		LeaveSurface(here);
	}

	/// <summary>Ballistic flight. Returns true on touching a surface; the body is then already placed on it.</summary>
	public bool AirStep(float dt)
	{
		Vector2 previous = Position;
		Velocity += new Vector2(0f, _t.Gravity * dt);
		Position += Velocity * dt;
		// Ease toward upright, leaning into horizontal travel (moving right tips the top right = positive rotation).
		float airPose = Mathf.Clamp(Velocity.X * _t.AirTiltPerSpeed, -_t.MaxAirTilt, _t.MaxAirTilt);
		Rotation = Smoothing.WrapAngle(Smoothing.ExpDecayAngle(Rotation, airPose, _t.AirAlignRate, dt));

		if (World.FindContact(previous, Position, Velocity) is not { } hit)
		{
			return false;
		}

		Surface = hit;
		S = hit.Project(Position);
		SurfacePoint contact = hit.Sample(S);
		LastImpactSpeed = Mathf.Max(0f, -Velocity.Dot(contact.Normal));
		SpeedAlongPath = Velocity.Dot(contact.Tangent);
		if (SpeedAlongPath != 0f)
		{
			Direction = SpeedAlongPath > 0f ? 1 : -1;
		}
		ApplySurfacePoint(contact);
		Velocity = Tangent * SpeedAlongPath;
		UpdateFacing();
		SquashVelocity += LastImpactSpeed * _t.SquashPerImpact;
		return true;
	}

	/// <summary>
	/// Call after the world's obstacles changed while riding. Follows a moved window; returns false
	/// if the ridden window is gone (the caller should switch to airborne).
	/// </summary>
	public bool RefreshSurface()
	{
		if (Surface == World.Room)
		{
			return true;
		}
		if (World.Find(Surface.Id) is not { } updated)
		{
			Normal = Vector2.Zero;
			return false;
		}
		if (updated != Surface)
		{
			Vector2 moved = updated.Source.Position - Surface.Source.Position;
			Surface = updated;
			S = updated.Project(Position + moved);
			ApplySurfacePoint(updated.Sample(S));
		}
		return true;
	}

	/// <summary>Window-local cursor position while held.</summary>
	public Vector2 DragCursor;
	private Vector2 _grabOffset;

	public void BeginDrag(Vector2 cursor)
	{
		DragCursor = cursor;
		// Keep the grabbed point under the cursor instead of snapping the center to it.
		_grabOffset = Position - cursor;
		Normal = Vector2.Zero;
		Velocity = Vector2.Zero;
		SquashVelocity -= _t.GrabStretchImpulse;
	}

	public void DragStep(float dt)
	{
		Rect2 room = World.Room.Track;
		Vector2 target = (DragCursor + _grabOffset).Clamp(room.Position, room.End);
		Vector2 previous = Position;
		Position = new Vector2(
			Smoothing.ExpDecay(Position.X, target.X, _t.DragFollowRate, dt),
			Smoothing.ExpDecay(Position.Y, target.Y, _t.DragFollowRate, dt));

		Vector2 measured = (Position - previous) / dt;
		Velocity = new Vector2(
			Smoothing.ExpDecay(Velocity.X, measured.X, _t.ThrowVelocitySmoothing, dt),
			Smoothing.ExpDecay(Velocity.Y, measured.Y, _t.ThrowVelocitySmoothing, dt));

		// Moving the hand right swings the body's top to the right (positive rotation).
		float dangle = Mathf.Clamp(Velocity.X * _t.DangleFactor, -_t.MaxDangle, _t.MaxDangle);
		Rotation = Smoothing.WrapAngle(Smoothing.ExpDecayAngle(Rotation, dangle, _t.DangleRate, dt));
	}

	/// <summary>Turns the hand's recent velocity into flight. Call before switching to Airborne.</summary>
	public void Throw()
	{
		Velocity = Velocity.LimitLength(_t.MaxThrowSpeed);
	}

	/// <summary>Snaps back onto the nearest point of the surface last touched (after a click-grab).</summary>
	public void ReturnToSurface()
	{
		PlaceOn(Surface, Surface.Project(Position));
	}

	public void SquashStep(float dt)
	{
		Smoothing.SpringStep(ref Squash, ref SquashVelocity, 0f, _t.SquashStiffness, _t.SquashDamping, dt);
		Squash = Mathf.Clamp(Squash, -_t.MaxSquash, _t.MaxSquash);
	}

	public PetSnapshot ToSnapshot(Locomotion locomotion, PetMode mode)
	{
		float fastest = _t.CruiseSpeed * _t.SpeedMultiplierRange.Y * (1f + _t.SlopeSpeedFactor);
		return new PetSnapshot(
			Position, Velocity, Normal, Rotation, Facing, Lean, Squash, locomotion, mode,
			Mathf.Clamp(Velocity.Length() / fastest, 0f, 1f),
			Resting);
	}

	/// <summary>
	/// Ran into another surface while riding (e.g. floor into a window's side, or a window's top off the
	/// screen edge). Continue on the new surface, turning away from the one just left so an inner corner
	/// becomes a climb rather than a dead stop.
	/// </summary>
	private SurfacePoint TransferTo(Surface blocker, SurfacePoint from)
	{
		float speed = Mathf.Abs(SpeedAlongPath) * _t.TransferSpeedKeep;
		S = blocker.Project(from.Position);
		SurfacePoint onto = blocker.Sample(S);

		float away = onto.Tangent.Dot(from.Normal);
		float sign = Mathf.Abs(away) > 0.1f
			? Mathf.Sign(away)
			: Mathf.Sign(onto.Tangent.Dot(from.Tangent * SpeedAlongPath));
		if (sign == 0f)
		{
			sign = 1f;
		}

		Surface = blocker;
		SpeedAlongPath = sign * speed;
		Direction = (int)sign;
		return onto;
	}

	private void LeaveSurface(SurfacePoint here)
	{
		// Nudge off the surface so the first air step is not already "touching".
		Position = here.Position + here.Normal;
		Normal = Vector2.Zero;
		SquashVelocity -= _t.JumpStretchImpulse;
	}

	/// <summary>Drops off the surface with no kick, keeping the riding speed (gravity takes over).</summary>
	public void LetGo()
	{
		SurfacePoint here = Surface.Sample(S);
		Velocity = here.Tangent * SpeedAlongPath;
		Position = here.Position + here.Normal;
		Normal = Vector2.Zero;
	}

	/// <summary>Turns to face <paramref name="point"/> (e.g. the screen center when settling at home).</summary>
	public void FaceToward(Vector2 point)
	{
		var localRight = new Vector2(-Normal.Y, Normal.X);
		if (localRight != Vector2.Zero)
		{
			Facing = localRight.Dot(point - Position) >= 0f ? 1 : -1;
		}
	}

	private void UpdateFacing()
	{
		if (Mathf.Abs(SpeedAlongPath) <= 1f)
		{
			return;
		}
		// The body's local +X is its normal turned 90° clockwise on screen.
		var localRight = new Vector2(-Normal.Y, Normal.X);
		Facing = localRight.Dot(Tangent) * SpeedAlongPath > 0f ? 1 : -1;
	}

	/// <summary>
	/// Rotation sign that tilts "up" toward +tangent. It is -1 on the inside of the room and +1 around
	/// the outside of a window, because the normal flips while the tangent still runs clockwise.
	/// </summary>
	private static float LeanSign(Vector2 normal, Vector2 tangent) =>
		Mathf.Sign(normal.X * tangent.Y - normal.Y * tangent.X);

	private void ApplySurfacePoint(SurfacePoint point)
	{
		Position = point.Position;
		Normal = point.Normal;
		Tangent = point.Tangent;
	}
}
