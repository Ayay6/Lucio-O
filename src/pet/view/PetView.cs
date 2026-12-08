using System;
using Godot;
using LucioO.Pet.Logic;

namespace LucioO.Pet.View;

/// <summary>
/// Base for anything that shows the pet. It receives snapshots, interpolates between the last two
/// physics ticks (physics runs at a fixed rate, the display may not), and reports the clickable
/// region. Subclasses only implement <see cref="Render"/>: a sprite-sequence or Spine view
/// replaces the default frog without touching motion code.
/// </summary>
public partial class PetView : Node2D
{
	/// <summary>Clickable radius relative to the body radius; a bit larger so a moving pet is easy to hit.</summary>
	[Export] public float HitRadiusScale { get; set; } = 1.4f;
	[Export] public float RegionUpdateThreshold { get; set; } = 0.5f;

	/// <summary>Window-local polygon that should receive mouse input.</summary>
	public event Action<Vector2[]>? RegionChanged;

	public float BodyRadius { get; private set; }
	/// <summary>Rotation used for the last rendered frame (interpolated), for effects that copy the pose.</summary>
	public float RenderedRotation { get; private set; }
	/// <summary>Where the held weapon emits, in window coordinates, for this frame.</summary>
	public Vector2 MuzzlePosition { get; private set; }
	/// <summary>Unit direction the weapon points, in window coordinates.</summary>
	public Vector2 MuzzleDirection { get; private set; } = Vector2.Right;
	/// <summary>The top of the head in window coordinates, for effects that rise from it (music notes).</summary>
	public Vector2 HeadTopPosition { get; private set; }
	/// <summary>
	/// How far the pet has its headphones on, 0 (off) to 1 (on, grooving). Art without headphones leaves it 0;
	/// effects use it to make notes pulse around the ears.
	/// </summary>
	public float Headphones { get; protected set; }
	/// <summary>Where the ears are in window coordinates (the headphone cups), for effects around them.</summary>
	public Vector2 LeftEarPosition { get; private set; }
	public Vector2 RightEarPosition { get; private set; }

	private const int RegionSegments = 16;
	private readonly Vector2[] _region = new Vector2[RegionSegments];
	private Vector2 _lastRegionCenter = new(float.NaN, float.NaN);
	private PetController? _controller;
	private PetSnapshot _previous;
	private PetSnapshot _current;
	private bool _hasSnapshot;

	public void Bind(PetController controller)
	{
		_controller = controller;
		BodyRadius = controller.RequireTuning().BodyRadius;
		controller.Ticked += OnTicked;
		controller.SkillCast += OnSkillCast;
	}

	public override void _ExitTree()
	{
		if (_controller is not null)
		{
			_controller.Ticked -= OnTicked;
			_controller.SkillCast -= OnSkillCast;
		}
	}

	public override void _Process(double delta)
	{
		if (!_hasSnapshot)
		{
			return;
		}

		float blend = (float)Engine.GetPhysicsInterpolationFraction();
		Position = _previous.Position.Lerp(_current.Position, blend);
		RenderedRotation = Mathf.LerpAngle(_previous.Rotation, _current.Rotation, blend);
		Render(_current, RenderedRotation);

		Vector2 muzzle = MuzzleLocal;
		var flip = new Vector2(_current.Facing, 1f);
		MuzzlePosition = Position + (muzzle * flip).Rotated(RenderedRotation);
		MuzzleDirection = (Vector2.FromAngle(MuzzleAngleLocal) * flip).Rotated(RenderedRotation);
		HeadTopPosition = Position + (HeadTopLocal * flip).Rotated(RenderedRotation);
		LeftEarPosition = Position + (EarLocal * new Vector2(-1f, 1f)).Rotated(RenderedRotation);
		RightEarPosition = Position + EarLocal.Rotated(RenderedRotation);

		(Vector2 hitCenter, float hitRadius) = HitCircle();
		Vector2 center = Position + hitCenter.Rotated(RenderedRotation);
		if (!(center.DistanceTo(_lastRegionCenter) < RegionUpdateThreshold))
		{
			UpdateRegion(center, hitRadius);
		}
	}

	/// <summary>Reports the clickable region again on the next frame, even if the pet has not moved (e.g. after being hidden).</summary>
	public void ResendRegion() => _lastRegionCenter = new Vector2(float.NaN, float.NaN);

	/// <summary>The pet just sprayed its skill; art can play a cast pose. Default: nothing.</summary>
	protected virtual void OnSkillCast(PetMode mode)
	{
	}

	/// <summary>Called every frame after Position is set to the interpolated body center.</summary>
	protected virtual void Render(in PetSnapshot snapshot, float rotation)
	{
	}

	/// <summary>
	/// The clickable circle in the pet's local (unrotated) frame. Art that extends beyond the body
	/// circle (e.g. a tall sprite) overrides this so the whole figure can be grabbed.
	/// </summary>
	protected virtual (Vector2 Center, float Radius) HitCircle() => (Vector2.Zero, BodyRadius * HitRadiusScale);

	/// <summary>The top of the head in the pet's local frame before the facing flip. Default: the top of the body circle.</summary>
	protected virtual Vector2 HeadTopLocal => new(0f, -BodyRadius);

	/// <summary>The right ear in the pet's local frame (the left one mirrors it). Default: the side of the body circle.</summary>
	protected virtual Vector2 EarLocal => new(BodyRadius, 0f);

	/// <summary>
	/// Where the held weapon emits, in the pet's local frame before the facing flip (travel is +X).
	/// Skill effects spray from here. Default: the front of the body.
	/// </summary>
	protected virtual Vector2 MuzzleLocal => new(BodyRadius, 0f);

	/// <summary>Direction the weapon points, as an angle in the same frame as <see cref="MuzzleLocal"/> (0 = +X, positive = down).</summary>
	protected virtual float MuzzleAngleLocal => 0f;

	private void OnTicked(PetSnapshot snapshot)
	{
		_previous = _hasSnapshot ? _current : snapshot;
		_current = snapshot;
		_hasSnapshot = true;
	}

	private void UpdateRegion(Vector2 center, float radius)
	{
		for (int i = 0; i < RegionSegments; i++)
		{
			float angle = Mathf.Tau * i / RegionSegments;
			_region[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
		}
		_lastRegionCenter = center;
		RegionChanged?.Invoke(_region);
	}
}
