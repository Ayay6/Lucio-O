using System;
using Godot;
using LucioO.Core;
using LucioO.Pet.Logic;

namespace LucioO.Pet.View.Frog;

/// <summary>
/// Default art drawn with primitives: a little frog (wide head with bulging eyes, round body, thin
/// limbs) on white skate shoes, holding a speaker whose horn points the way it travels.
/// It is animated procedurally from the snapshot: alternating skate pushes with a body bob, a swinging
/// free arm, blinking, a pose and face per motion state, and a raise-and-shout when the skill fires.
/// The mode color shows only on the speaker and as a glow under the skates.
/// All proportions are multiples of the body radius, with the feet at local (0, R) so squash
/// pivots on the ground. The frog travels toward local +X; Facing flips it.
/// </summary>
public partial class FrogView : PetView
{
	[ExportGroup("Colors")]
	[Export] public Color SkinColor { get; set; } = new(0.55f, 0.79f, 0.42f);
	[Export] public Color SkinShadeColor { get; set; } = new(0.43f, 0.66f, 0.34f);
	[Export] public Color SkinLightColor { get; set; } = new(0.72f, 0.89f, 0.58f);
	[Export] public Color OutlineColor { get; set; } = new(0.22f, 0.36f, 0.2f);
	[Export] public Color BellyColor { get; set; } = new(0.96f, 0.94f, 0.8f);
	[Export] public Color CheekColor { get; set; } = new(1f, 0.7f, 0.56f);
	/// <summary>Pale mint eyeball around the iris.</summary>
	[Export] public Color EyeWhiteColor { get; set; } = new(0.86f, 0.96f, 0.92f);
	/// <summary>Iris ring and upper iris; the lower half uses <see cref="IrisLightColor"/>. No pure black.</summary>
	[Export] public Color IrisColor { get; set; } = new(0.2f, 0.33f, 0.6f);
	[Export] public Color IrisLightColor { get; set; } = new(0.36f, 0.56f, 0.88f);
	[Export] public Color EyeShineColor { get; set; } = Colors.White;
	[Export] public Color MouthColor { get; set; } = new(0.55f, 0.22f, 0.26f);
	[Export] public Color ShoeColor { get; set; } = new(0.97f, 0.97f, 0.98f);
	[Export] public Color WheelColor { get; set; } = new(0.36f, 0.38f, 0.42f);
	/// <summary>The speaker's casing: dark so the mode color on it stands apart from the green skin.</summary>
	[Export] public Color SpeakerColor { get; set; } = new(0.24f, 0.26f, 0.3f);
	/// <summary>Mode color for the speaker and the skate glow.</summary>
	[Export] public Color SpeedAccent { get; set; } = new(0.3f, 0.95f, 0.45f);
	[Export] public Color HealAccent { get; set; } = new(1f, 0.82f, 0.2f);

	[ExportGroup("Ultimate light")]
	/// <summary>How lit the speaker light is with an empty charge (0 = speaker color, 1 = full accent).</summary>
	[Export] public float UltLightMinBrightness { get; set; } = 0.25f;
	/// <summary>Halo strength reached just before full (the full light breathes above it).</summary>
	[Export] public float UltChargeGlow { get; set; } = 0.6f;
	/// <summary>Halo radius at full glow, in light radii beyond the light itself.</summary>
	[Export] public float UltHaloScale { get; set; } = 2.2f;
	[Export] public float UltHaloAlpha { get; set; } = 0.55f;
	/// <summary>Breaths per second of the full, waiting light.</summary>
	[Export] public float UltBreatheRate { get; set; } = 0.6f;
	/// <summary>Flashes per second at the start of the wind-up (three times this at the end).</summary>
	[Export] public float UltFlashRate { get; set; } = 3f;

	[ExportGroup("Animation")]
	/// <summary>How much a squash widens the body (volume roughly preserved).</summary>
	[Export] public float SquashWidening { get; set; } = 0.5f;
	/// <summary>Distance covered per skate push, in body radii.</summary>
	[Export] public float StrideLength { get; set; } = 1.6f;
	/// <summary>Seconds between blinks (min, max).</summary>
	[Export] public Vector2 BlinkInterval { get; set; } = new(1.8f, 4.5f);
	[Export] public float BlinkDuration { get; set; } = 0.13f;
	/// <summary>How long the raise-and-shout pose lasts after a skill cast (s).</summary>
	[Export] public float CastPoseDuration { get; set; } = 0.55f;
	/// <summary>Breaths per second while resting.</summary>
	[Export] public float BreathRate { get; set; } = 1.2f;
	/// <summary>Leg swing per unit of hand speed while held (rad per px/s), and its spring.</summary>
	[Export] public float DanglePerSpeed { get; set; } = 0.0012f;
	[Export] public float DangleStiffness { get; set; } = 70f;
	[Export] public float DangleDamping { get; set; } = 5f;
	/// <summary>In the air the speaker tips down-forward by a random angle in this range (rad), so waves spray downward.</summary>
	[Export] public Vector2 AirAimRange { get; set; } = new(0.35f, 1.2f);
	[Export] public float AimRate { get; set; } = 10f;

	[ExportGroup("Headphones")]
	/// <summary>Seconds to put them on or take them off (eased both ways). When is decided by the logic (snapshot.Grooving).</summary>
	[Export] public float HeadphonesTransition { get; set; } = 0.4f;
	/// <summary>Seconds for the free arm to reach up to the ear (and back down) when it puts them on or takes them off.</summary>
	[Export] public float HeadphonesReachTime { get; set; } = 0.18f;
	/// <summary>Seconds the hand stays at the ear after the headphones have settled.</summary>
	[Export] public float HeadphonesReachHold { get; set; } = 0.12f;
	/// <summary>Free-arm angle (radians, from the shoulder) with the hand at the ear.</summary>
	[Export] public float HeadphonesReachAngle { get; set; } = -2.25f;
	/// <summary>Beats per second the cups pulse to while on.</summary>
	[Export] public float HeadphonesBeatRate { get; set; } = 2f;
	/// <summary>How far the head nods to the beat while grooving, in body radii.</summary>
	[Export] public float GrooveNod { get; set; } = 0.035f;
	/// <summary>Soft off-white with a light grey rim and cushions, so it reads on dark and light backgrounds.</summary>
	[Export] public Color HeadphonesColor { get; set; } = new(0.96f, 0.96f, 0.95f);
	[Export] public Color HeadphonesRimColor { get; set; } = new(0.68f, 0.7f, 0.74f);
	[Export] public Color HeadphonesCushionColor { get; set; } = new(0.84f, 0.85f, 0.88f);

	[ExportGroup("Skate glow")]
	/// <summary>Length of the glow streak behind the skates at full speed, in body radii.</summary>
	[Export] public float GlowTrailLength { get; set; } = 2.1f;
	/// <summary>Glow strength when slow or in the air; full speed on a wall reaches 1.</summary>
	[Export] public float GlowIdleStrength { get; set; } = 0.35f;
	[Export] public float GlowAlpha { get; set; } = 0.16f;
	/// <summary>
	/// How fast (1/s) the glow turns to lie flat along the surface under the skates. The body leans into
	/// speed, but the glow stays parallel to the floor or window edge, and turns smoothly round corners.
	/// </summary>
	[Export] public float GlowAlignRate { get; set; } = 14f;
	/// <summary>Seconds for the glow to fade out on takeoff (no shadow in the air) and back in on landing.</summary>
	[Export] public float GlowGroundFade { get; set; } = 0.15f;
	/// <summary>How far the glow reaches ahead of and behind the skates when slow, in body radii.</summary>
	[Export] public float GlowHalfLength { get; set; } = 0.45f;
	/// <summary>Thickness of the glow's core across the surface, in body radii (the two softer layers are wider).</summary>
	[Export] public float GlowThickness { get; set; } = 0.1f;
	/// <summary>How much of the mode color the glow's core adds at full strength (the softer layers add less).</summary>
	[Export] public float GlowBrightness { get; set; } = 0.9f;

	private const int EllipseSegments = 28;
	private const float Outline = 0.05f;
	// Reused for every polygon: Godot copies the points on draw, so nothing is allocated per frame.
	private readonly Vector2[] _ellipse = new Vector2[EllipseSegments];
	private readonly Vector2[] _horn = new Vector2[4];
	private readonly Random _random = new();

	private PetSnapshot _snap;
	private Color _accent;
	private float _time;
	private float _stridePhase;
	private float _blinkIn = 2f;
	private float _blinkLeft;
	private float _castLeft;
	/// <summary>Pendulum swing of the dangling legs while held (rad).</summary>
	private float _dangle;
	private float _dangleVelocity;
	private Vector2 _muzzleLocal;
	private float _muzzleAngle;
	private float _aim;
	private float _aimTarget;
	private bool _wasAirborne;
	/// <summary>World angle the skate glow is drawn at; eases toward the surface's angle.</summary>
	private float _glowAngle;
	private bool _glowAngleSet;
	/// <summary>0..1: on a surface 1, in the air or held 0, eased so the glow fades instead of popping.</summary>
	private float _glowGround;
	/// <summary>
	/// Where the skates touched the surface recently (window coordinates), newest last. The glow is drawn
	/// along this path, so it bends round a corner the way the skates went instead of sticking out straight.
	/// </summary>
	private readonly Vector2[] _contacts = new Vector2[96];
	private int _contactCount;
	private const int GlowPoints = 20;
	private readonly Vector2[] _glowPath = new Vector2[100];
	private readonly float[] _glowPathLength = new float[100];
	private readonly Vector2[] _glowStrip = new Vector2[GlowPoints];
	private readonly Color[] _glowColors = new Color[GlowPoints];
	/// <summary>0..1, eased toward 1 while the headphones should be on and 0 otherwise.</summary>
	private float _phones;
	private float _reach;
	private float _reachHold;

	protected override Vector2 MuzzleLocal => _muzzleLocal;
	protected override float MuzzleAngleLocal => _muzzleAngle;
	/// <summary>Just above the crown, between the eyes.</summary>
	protected override Vector2 HeadTopLocal => new(0f, -0.8f * BodyRadius);
	protected override Vector2 EarLocal => new(0.7f * BodyRadius, -0.35f * BodyRadius);

	public override void _Ready()
	{
		// See FxLayer: keeps the translucent skate glow bright on the transparent window.
		Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
	}

	protected override void OnSkillCast(PetMode mode) => _castLeft = CastPoseDuration;

	protected override void Render(in PetSnapshot snapshot, float rotation)
	{
		float dt = (float)GetProcessDeltaTime();
		float r = BodyRadius;
		_snap = snapshot;
		_time += dt;
		Rotation = rotation;
		_accent = snapshot.Mode == PetMode.Speed ? SpeedAccent : HealAccent;

		if (IsSkating && r > 0f)
		{
			_stridePhase += snapshot.Velocity.Length() * dt / (StrideLength * r) * Mathf.Pi;
		}

		_blinkLeft -= dt;
		_blinkIn -= dt;
		if (_blinkIn <= 0f)
		{
			_blinkLeft = BlinkDuration;
			_blinkIn = BlinkInterval.X + (float)_random.NextDouble() * (BlinkInterval.Y - BlinkInterval.X);
		}
		_castLeft -= dt;

		// Legs swing like a pendulum against the hand's motion while held, and settle otherwise.
		float dangleTarget = snapshot.Locomotion == Locomotion.Dragged
			? Mathf.Clamp(-snapshot.Velocity.X * DanglePerSpeed * snapshot.Facing, -0.7f, 0.7f)
			: 0f;
		Smoothing.SpringStep(ref _dangle, ref _dangleVelocity, dangleTarget, DangleStiffness, DangleDamping, dt);

		// Each jump picks a new downward aim for the speaker; on a surface it points along the travel direction.
		bool airborne = snapshot.Locomotion == Locomotion.Airborne;
		if (airborne && !_wasAirborne)
		{
			_aimTarget = AirAimRange.X + (float)_random.NextDouble() * (AirAimRange.Y - AirAimRange.X);
		}
		else if (!airborne)
		{
			_aimTarget = 0f;
		}
		_wasAirborne = airborne;
		_aim = Smoothing.ExpDecay(_aim, _aimTarget, AimRate, dt);
		StepHeadphones(snapshot, dt);

		// Off a surface (in the air, held) there is no floor to lie along: follow the body.
		float glowTarget = snapshot.SurfaceNormal == Vector2.Zero ? rotation : PetBody.RotationForNormal(snapshot.SurfaceNormal);
		_glowAngle = _glowAngleSet
			? Smoothing.WrapAngle(Smoothing.ExpDecayAngle(_glowAngle, glowTarget, GlowAlignRate, dt))
			: glowTarget;
		_glowAngleSet = true;

		bool grounded = snapshot.SurfaceNormal != Vector2.Zero && snapshot.Locomotion != Locomotion.Dragged;
		_glowGround = Mathf.MoveToward(_glowGround, grounded ? 1f : 0f, GlowGroundFade > 0f ? dt / GlowGroundFade : 1f);
		if (grounded)
		{
			RecordContact(Position + new Vector2(0f, 0.96f * r).Rotated(_glowAngle), r);
		}
		else if (_glowGround <= 0f)
		{
			_contactCount = 0;
		}

		QueueRedraw();
	}

	private bool IsSkating => _snap.Locomotion == Locomotion.WallRide && !_snap.Resting;
	private bool IsResting => _snap.Resting && _snap.Locomotion is Locomotion.WallRide or Locomotion.Landing;

	public override void _Draw()
	{
		float r = BodyRadius;
		if (r <= 0f)
		{
			return;
		}

		Locomotion loco = _snap.Locomotion;
		bool air = loco == Locomotion.Airborne;
		bool held = loco == Locomotion.Dragged;
		bool resting = IsResting;
		float push = IsSkating ? _snap.SpeedRatio : 0f;
		float stride = Mathf.Sin(_stridePhase);
		float cast = Mathf.Clamp(_castLeft / CastPoseDuration, 0f, 1f);

		// Whole figure: squash about the feet (plus breathing while resting), flipped to face travel.
		float breath = resting ? 0.025f * Mathf.Sin(_time * Mathf.Tau * BreathRate) : 0f;
		float scaleY = 1f - _snap.Squash + breath;
		float scaleX = (1f + _snap.Squash * SquashWidening) * _snap.Facing;
		var figure = new Transform2D(0f, new Vector2(scaleX, scaleY), 0f, new Vector2(0f, r * (1f - scaleY)));

		// Upper body (head, torso, arms): bobs down on each push, leans into speed, tilts while held.
		var hip = new Vector2(0f, 0.58f * r);
		// Grooving: a gentle nod on every beat, faded in and out with the headphones.
		float nod = GrooveNod * Headphones * Mathf.Max(0f, Mathf.Sin(_time * HeadphonesBeatRate * Mathf.Tau));
		float bob = (0.05f * Mathf.Abs(stride) * push + (resting ? 0.05f : 0f) + 0.04f * cast + nod) * r;
		float tilt = 0.1f * push + 0.04f * stride * push - 0.12f * cast + (held ? 0.35f * _dangle : 0f) + (air ? -0.06f : 0f);
		Transform2D upper = new Transform2D(0f, hip) * Transform2D.Identity.Rotated(tilt) * new Transform2D(0f, new Vector2(0f, bob) - hip);

		// The glow is drawn in window coordinates along the path the skates took (see RecordContact).
		DrawSetTransformMatrix(Transform.AffineInverse());
		DrawSkateGlow(r, resting ? 0f : Mathf.Lerp(GlowIdleStrength, 1f, push) * Mathf.SmoothStep(0f, 1f, _glowGround), push);

		// Back arm sits behind everything else on the upper body.
		DrawSetTransformMatrix(figure * upper);
		float backArmAngle = air ? -2.2f
			: held ? -1.9f + 0.5f * Mathf.Sin(_time * 11f)
			: resting ? 1.9f
			: 1.95f - 0.6f * stride * push;
		// Reaching up to put the headphones on or take them off; LerpAngle swings it out round the back.
		backArmAngle = Mathf.LerpAngle(backArmAngle, HeadphonesReachAngle, Mathf.SmoothStep(0f, 1f, _reach));
		DrawArm(new Vector2(-0.28f * r, 0.2f * r), backArmAngle, 0.26f * r, r);

		// Legs and skates. Hips ride with the upper body; feet stay on the ground (or tuck/dangle).
		DrawSetTransformMatrix(figure);
		for (int side = -1; side <= 1; side += 2)
		{
			Vector2 hipPoint = upper * new Vector2(0.17f * r * side, 0.52f * r);
			// Alternate legs: one pushes back and lifts while the other plants.
			float phase = stride * side;
			var foot = new Vector2(
				(0.22f * side + 0.03f) * r + 0.16f * r * phase * push,
				0.74f * r - 0.08f * r * Mathf.Max(0f, -phase) * push);
			float footAngle = 0f;
			if (air)
			{
				foot = new Vector2(0.18f * r * side, 0.6f * r);
				footAngle = -0.25f * side;
			}
			else if (held)
			{
				foot = hipPoint + new Vector2(0f, 0.32f * r).Rotated(_dangle + 0.15f * side);
				footAngle = _dangle;
			}
			else if (resting)
			{
				foot = new Vector2(0.28f * r * side + 0.04f * r, 0.74f * r);
			}
			DrawLeg(hipPoint, foot, r);
			DrawSkate(figure, foot, footAngle, r);
		}

		DrawSetTransformMatrix(figure * upper);
		DrawBody(r);
		DrawFace(r, air, held, resting, cast);
		DrawHeadphones(r);
		DrawSpeakerArm(r, cast, held, figure, upper, tilt);

		DrawSetTransformMatrix(Transform2D.Identity);
	}

	/// <summary>
	/// Headphones go on while the logic says the pet is grooving (it also cruises slowly then). The 0..1
	/// amount is eased, so putting them on and taking them off are both smooth.
	/// </summary>
	private void StepHeadphones(in PetSnapshot snapshot, float dt)
	{
		bool on = snapshot.Grooving && snapshot.Locomotion != Locomotion.Dragged;
		float target = on ? 1f : 0f;
		bool changing = _phones != target;
		// The free hand goes up first, the headphones move only once it is at the ear, and it lingers a
		// moment before dropping back into the swing. Being picked up skips the wait.
		if (changing)
		{
			_reachHold = HeadphonesReachHold;
		}
		else
		{
			_reachHold = Mathf.Max(0f, _reachHold - dt);
		}
		float reachStep = HeadphonesReachTime > 0f ? dt / HeadphonesReachTime : 1f;
		_reach = Mathf.MoveToward(_reach, changing || _reachHold > 0f ? 1f : 0f, reachStep);
		bool handReady = _reach >= 0.95f || snapshot.Locomotion == Locomotion.Dragged;
		if (handReady)
		{
			float step = HeadphonesTransition > 0f ? dt / HeadphonesTransition : 1f;
			_phones = Mathf.MoveToward(_phones, target, step);
		}
		Headphones = Mathf.SmoothStep(0f, 1f, _phones);
	}

	/// <summary>A band over the head and a cup on each side; they drop in from above as they go on.</summary>
	private void DrawHeadphones(float r)
	{
		float amount = Headphones;
		if (amount <= 0.001f)
		{
			return;
		}
		float beat = amount >= 0.999f ? Mathf.Max(0f, Mathf.Sin(_time * HeadphonesBeatRate * Mathf.Tau)) : 0f;
		var lift = new Vector2(0f, -0.7f * r * (1f - amount) + 0.015f * r * beat);
		Color band = Fade(HeadphonesColor, amount);
		Color rim = Fade(HeadphonesRimColor, amount);
		Color cushion = Fade(HeadphonesCushionColor, amount);
		var center = new Vector2(0.02f * r, -0.35f * r) + lift;
		float o = 0.025f * r;
		DrawArc(center, 0.72f * r, Mathf.Pi + 0.12f, Mathf.Tau - 0.12f, 24, rim, 0.09f * r + 2f * o, true);
		DrawArc(center, 0.72f * r, Mathf.Pi + 0.12f, Mathf.Tau - 0.12f, 24, band, 0.09f * r, true);
		float pulse = 1f + 0.08f * beat;
		for (int side = -1; side <= 1; side += 2)
		{
			var cup = new Vector2(0.7f * r * side + 0.02f * r, -0.33f * r) + lift;
			Ellipse(cup, new Vector2(0.13f, 0.2f) * r * pulse + new Vector2(o, o), rim);
			Ellipse(cup, new Vector2(0.13f, 0.2f) * r * pulse, band);
			Ellipse(cup + new Vector2(-0.03f * r * side, 0f), new Vector2(0.06f, 0.13f) * r * pulse, cushion);
		}
	}

	/// <summary>Premultiplied, for the PremultAlpha material.</summary>
	private static Color Fade(Color color, float alpha) => new(color.R * alpha, color.G * alpha, color.B * alpha, alpha);

	private void DrawBody(float r)
	{
		float o = Outline * r;
		var head = new Vector2(0f, -0.3f * r);
		var headRadii = new Vector2(0.6f, 0.4f) * r;
		var body = new Vector2(0f, 0.3f * r);
		var bodyRadii = new Vector2(0.4f, 0.34f) * r;
		var leftBump = new Vector2(-0.32f * r, -0.6f * r);
		var rightBump = new Vector2(0.36f * r, -0.6f * r);
		float bumpRadius = 0.2f * r;

		// Outline pass, then fills, so overlapping shapes read as one character.
		Ellipse(body, bodyRadii + new Vector2(o, o), OutlineColor);
		Ellipse(head, headRadii + new Vector2(o, o), OutlineColor);
		DrawCircle(leftBump, bumpRadius + o, OutlineColor, true, -1f, true);
		DrawCircle(rightBump, bumpRadius + o, OutlineColor, true, -1f, true);

		Ellipse(body, bodyRadii, SkinColor);
		Ellipse(body + new Vector2(0f, 0.12f * r), new Vector2(0.36f, 0.2f) * r, SkinShadeColor);
		Ellipse(body + new Vector2(0.04f * r, 0.04f * r), new Vector2(0.26f, 0.24f) * r, BellyColor);

		Ellipse(head, headRadii, SkinColor);
		DrawCircle(leftBump, bumpRadius, SkinColor, true, -1f, true);
		DrawCircle(rightBump, bumpRadius, SkinColor, true, -1f, true);
		// Soft shading under the jaw and a highlight on the crown give the head some volume.
		Ellipse(head + new Vector2(0f, 0.25f * r), new Vector2(0.5f, 0.12f) * r, SkinShadeColor);
		Ellipse(head + new Vector2(0f, 0.18f * r), new Vector2(0.54f, 0.13f) * r, SkinColor);
		Ellipse(head + new Vector2(-0.12f * r, -0.2f * r), new Vector2(0.2f, 0.07f) * r, SkinLightColor);
	}

	private void DrawFace(float r, bool air, bool held, bool resting, float cast)
	{
		var leftEye = new Vector2(-0.32f * r, -0.6f * r);
		var rightEye = new Vector2(0.36f * r, -0.6f * r);
		bool squint = _snap.Locomotion == Locomotion.Landing && _snap.Squash > 0.12f;
		// Resting: catching its breath with eyes closed, opening between breaths.
		bool closed = _blinkLeft > 0f || (resting && Mathf.Sin(_time * Mathf.Tau * BreathRate) > -0.3f);
		bool wide = air || held || cast > 0f;

		DrawEye(leftEye, r, -1, squint, closed, wide);
		DrawEye(rightEye, r, 1, squint, closed, wide);

		DrawCircle(new Vector2(-0.4f * r, -0.28f * r), 0.075f * r, CheekColor with { A = 0.7f }, true, -1f, true);
		DrawCircle(new Vector2(0.46f * r, -0.28f * r), 0.075f * r, CheekColor with { A = 0.7f }, true, -1f, true);

		var mouth = new Vector2(0.04f * r, -0.21f * r);
		if (cast > 0f || held || air || resting)
		{
			// Open mouth: a shout when casting, a surprised "o" when flying or picked up, panting when resting.
			Vector2 radii = cast > 0f ? new Vector2(0.11f, 0.08f + 0.04f * cast) * r
				: resting ? new Vector2(0.05f, 0.035f + 0.015f * Mathf.Sin(_time * Mathf.Tau * BreathRate)) * r
				: new Vector2(0.06f, 0.07f) * r;
			Ellipse(mouth, radii + new Vector2(0.03f, 0.03f) * r, OutlineColor);
			Ellipse(mouth, radii, MouthColor);
		}
		else
		{
			DrawArc(mouth + new Vector2(0f, -0.08f * r), 0.1f * r, 0.5f, Mathf.Pi - 0.5f, 10, OutlineColor, 0.04f * r, true);
		}
	}

	private void DrawEye(Vector2 center, float r, int side, bool squint, bool closed, bool wide)
	{
		float w = 0.04f * r;
		if (squint)
		{
			// > <  squeezed shut on a hard landing
			float s = 0.08f * r;
			Vector2 tip = center + new Vector2(-0.05f * r * side, 0f);
			DrawLine(tip, center + new Vector2(s * side, -s), OutlineColor, w, true);
			DrawLine(tip, center + new Vector2(s * side, s), OutlineColor, w, true);
			return;
		}
		if (closed)
		{
			DrawArc(center + new Vector2(0f, -0.05f * r), 0.11f * r, 0.6f, Mathf.Pi - 0.6f, 10, OutlineColor, w, true);
			return;
		}
		float grow = wide ? 1.12f : 1f;
		DrawCircle(center, 0.165f * r * grow, EyeWhiteColor, true, -1f, true);
		// The iris looks the way it is going: blue, lighter toward the bottom, with a big soft shine.
		Vector2 iris = center + new Vector2(0.025f * r, 0.005f * r);
		float radius = 0.12f * r * grow;
		DrawCircle(iris, radius, IrisColor, true, -1f, true);
		Ellipse(iris + new Vector2(0f, 0.04f * r * grow), new Vector2(0.09f, 0.065f) * r * grow, IrisLightColor);
		Ellipse(iris + new Vector2(-0.01f * r, -0.025f * r) * grow, new Vector2(0.065f, 0.055f) * r * grow, EyeShineColor);
		DrawCircle(iris + new Vector2(0.06f, 0.06f) * r * grow, 0.02f * r * grow, EyeShineColor with { A = 0.85f }, true, -1f, true);
	}

	private void DrawArm(Vector2 shoulder, float angle, float length, float r)
	{
		Vector2 hand = shoulder + Vector2.FromAngle(angle) * length;
		DrawLine(shoulder, hand, OutlineColor, 0.13f * r, true);
		DrawLine(shoulder, hand, SkinColor, 0.08f * r, true);
		DrawCircle(hand, 0.07f * r, OutlineColor, true, -1f, true);
		DrawCircle(hand, 0.05f * r, SkinColor, true, -1f, true);
	}

	private void DrawLeg(Vector2 hip, Vector2 foot, float r)
	{
		DrawLine(hip, foot, OutlineColor, 0.15f * r, true);
		DrawLine(hip, foot, SkinColor, 0.1f * r, true);
	}

	/// <summary>A white skate shoe at <paramref name="ankle"/>; its wheels touch y = R when the ankle is at 0.74 R.</summary>
	private void DrawSkate(Transform2D figure, Vector2 ankle, float angle, float r)
	{
		DrawSetTransformMatrix(figure * new Transform2D(angle, ankle));
		float o = Outline * r;
		var shoe = new Vector2(0.05f * r, 0.03f * r);
		Ellipse(shoe, new Vector2(0.17f * r + o, 0.09f * r + o), OutlineColor);
		Ellipse(shoe, new Vector2(0.17f * r, 0.09f * r), ShoeColor);
		DrawLine(new Vector2(-0.1f * r, 0.1f * r), new Vector2(0.21f * r, 0.1f * r), OutlineColor, 0.035f * r, true);
		for (int i = 0; i < 2; i++)
		{
			var wheel = new Vector2((i == 0 ? -0.05f : 0.15f) * r, 0.19f * r);
			DrawCircle(wheel, 0.065f * r + o * 0.5f, OutlineColor, true, -1f, true);
			DrawCircle(wheel, 0.065f * r, WheelColor, true, -1f, true);
		}
		DrawSetTransformMatrix(figure);
	}

	/// <summary>The front arm holds the speaker out, raises it and kicks back on a cast.</summary>
	private void DrawSpeakerArm(float r, float cast, bool lifted, Transform2D figure, Transform2D upper, float tilt)
	{
		var shoulder = new Vector2(0.3f * r, 0.18f * r);
		// The whole arm and speaker swing about the shoulder to aim.
		Transform2D aim = new Transform2D(0f, shoulder) * Transform2D.Identity.Rotated(_aim) * new Transform2D(0f, -shoulder);
		DrawSetTransformMatrix(figure * upper * aim);
		var hand = new Vector2(0.58f * r, 0.26f * r);
		if (lifted)
		{
			hand += new Vector2(0.02f * r, -0.1f * r);
		}
		// Raise, then a short recoil toward the body as it fires.
		float recoil = Mathf.Sin(Mathf.Pi * cast) * cast;
		hand += new Vector2(-0.06f * r * recoil, -0.16f * r * cast);

		DrawLine(shoulder, hand, OutlineColor, 0.13f * r, true);
		DrawLine(shoulder, hand, SkinColor, 0.08f * r, true);

		var box = new Rect2(hand + new Vector2(0f, -0.17f * r), new Vector2(0.27f * r, 0.34f * r));
		DrawRect(box.Grow(Outline * r), OutlineColor);
		DrawRect(box, SpeakerColor);
		float x0 = box.End.X;
		float cy = box.GetCenter().Y;
		_horn[0] = new Vector2(x0, cy - 0.09f * r);
		_horn[1] = new Vector2(x0 + 0.15f * r, cy - 0.19f * r);
		_horn[2] = new Vector2(x0 + 0.15f * r, cy + 0.19f * r);
		_horn[3] = new Vector2(x0, cy + 0.09f * r);
		DrawColoredPolygon(_horn, SpeakerColor);
		DrawLine(_horn[1], _horn[2], _accent, 0.06f * r, true);
		var cone = new Vector2(box.GetCenter().X, cy + 0.05f * r);
		DrawCircle(cone, 0.085f * r, _accent, true, -1f, true);
		DrawCircle(cone, 0.045f * r, SpeakerColor, true, -1f, true);
		DrawUltLight(new Vector2(cone.X, box.Position.Y + 0.06f * r), r);
		// Fingers over the handle
		DrawCircle(hand, 0.07f * r, OutlineColor, true, -1f, true);
		DrawCircle(hand, 0.05f * r, SkinColor, true, -1f, true);

		// Effects spray from the horn's mouth (pet frame before the facing flip; squash ignored).
		_muzzleLocal = upper * aim * new Vector2(x0 + 0.15f * r, cy);
		_muzzleAngle = tilt + _aim;
	}

	/// <summary>
	/// The speaker's indicator light shows the ultimate's charge: dim when empty, brighter with a growing
	/// halo as it fills, a slow breathing glow when full, and a fast flash during the wind-up.
	/// </summary>
	private void DrawUltLight(Vector2 center, float r)
	{
		float charge = _snap.UltCharge;
		float glow;
		if (_snap.UltWindUp > 0f)
		{
			// Flashes faster as the moment of firing comes closer.
			float rate = UltFlashRate * (1f + 2f * _snap.UltWindUp);
			glow = 0.5f + 0.5f * Mathf.Sin(_time * rate * Mathf.Tau);
		}
		else if (charge >= 1f)
		{
			glow = 0.75f + 0.25f * Mathf.Sin(_time * UltBreatheRate * Mathf.Tau);
		}
		else
		{
			glow = charge * UltChargeGlow;
		}

		float radius = 0.03f * r;
		Color core = SpeakerColor.Lerp(_accent, UltLightMinBrightness + (1f - UltLightMinBrightness) * Mathf.Max(charge, glow));
		DrawCircle(center, radius * (1f + UltHaloScale * glow), _accent with { A = UltHaloAlpha * glow }, true, -1f, true);
		DrawCircle(center, radius, core, true, -1f, true);
	}

	/// <summary>Mode-colored light under the wheels that streaks backward with speed.</summary>
	/// <summary>Adds the current contact point to the path, a few pixels apart, dropping the oldest.</summary>
	private void RecordContact(Vector2 contact, float r)
	{
		if (_contactCount > 0 && _contacts[_contactCount - 1].DistanceTo(contact) < 0.04f * r)
		{
			_contacts[_contactCount - 1] = contact;
			return;
		}
		if (_contactCount == _contacts.Length)
		{
			Array.Copy(_contacts, 1, _contacts, 0, _contacts.Length - 1);
			_contactCount--;
		}
		_contacts[_contactCount++] = contact;
	}

	/// <summary>
	/// A soft strip along the surface: a little ahead of the skates, then back along the recorded contact
	/// path (longer with speed), fading toward both ends. Three widths stand in for a blur.
	/// </summary>
	private void DrawSkateGlow(float r, float strength, float push)
	{
		if (strength <= 0.002f || _contactCount == 0)
		{
			return;
		}
		// Path from the front tip back through the contacts, newest first.
		Vector2 contact = _contacts[_contactCount - 1];
		Vector2 forward = Vector2.FromAngle(_glowAngle) * _snap.Facing;
		float ahead = GlowHalfLength * r;
		float behind = (GlowHalfLength + GlowTrailLength * push) * r;
		int n = 0;
		_glowPath[n] = contact + forward * ahead;
		_glowPathLength[n++] = 0f;
		_glowPath[n] = contact;
		_glowPathLength[n] = ahead;
		n++;
		for (int i = _contactCount - 2; i >= 0 && n < _glowPath.Length && _glowPathLength[n - 1] < ahead + behind; i--)
		{
			_glowPath[n] = _contacts[i];
			_glowPathLength[n] = _glowPathLength[n - 1] + _contacts[i].DistanceTo(_glowPath[n - 1]);
			n++;
		}
		// Too little history yet (just landed): extend straight back along the surface.
		if (_glowPathLength[n - 1] < ahead + behind && n < _glowPath.Length)
		{
			float missing = ahead + behind - _glowPathLength[n - 1];
			_glowPath[n] = _glowPath[n - 1] - forward * missing;
			_glowPathLength[n] = _glowPathLength[n - 1] + missing;
			n++;
		}
		float total = Mathf.Min(_glowPathLength[n - 1], ahead + behind);

		for (int layer = 2; layer >= 0; layer--)
		{
			float alpha = GlowAlpha * strength / (layer + 1.5f);
			float width = GlowThickness * r * (1f + layer);
			int segment = 1;
			for (int k = 0; k < GlowPoints; k++)
			{
				float d = total * k / (GlowPoints - 1);
				while (segment < n - 1 && _glowPathLength[segment] < d)
				{
					segment++;
				}
				float span = _glowPathLength[segment] - _glowPathLength[segment - 1];
				float f = span > 1e-4f ? (d - _glowPathLength[segment - 1]) / span : 0f;
				_glowStrip[k] = _glowPath[segment - 1].Lerp(_glowPath[segment], Mathf.Clamp(f, 0f, 1f));
				// Brightest at the skates, soft at the front tip, a long fade along the trail.
				float shape = d < ahead
					? Mathf.SmoothStep(0f, 1f, d / Mathf.Max(ahead, 1e-3f))
					: 1f - Mathf.SmoothStep(0f, 1f, (d - ahead) / Mathf.Max(behind, 1e-3f));
				// Light, not paint: the color is added at GlowBrightness while alpha only slightly dims what is
				// behind (PremultAlpha), and both follow the shape so the ends fade to nothing.
				float a = Mathf.Clamp(alpha * shape, 0f, 1f);
				float light = Mathf.Clamp(GlowBrightness * strength * shape / (layer + 1f), 0f, 1f);
				_glowColors[k] = new Color(_accent.R * light, _accent.G * light, _accent.B * light, a);
			}
			DrawPolylineColors(_glowStrip, _glowColors, width, true);
		}
	}

	private void Ellipse(Vector2 center, Vector2 radii, Color color)
	{
		for (int i = 0; i < EllipseSegments; i++)
		{
			float angle = Mathf.Tau * i / EllipseSegments;
			_ellipse[i] = center + new Vector2(Mathf.Cos(angle) * radii.X, Mathf.Sin(angle) * radii.Y);
		}
		DrawColoredPolygon(_ellipse, color);
	}
}
