using Godot;

namespace LucioO.Config;

/// <summary>
/// Every feel-related number lives here so it can be tuned in the inspector
/// (open src/config/default_motion.tres) without touching code.
/// Distances are in pixels, angles in radians, times in seconds.
/// </summary>
[GlobalClass]
public partial class MotionTuning : Resource
{
	[ExportGroup("Body")]
	[Export] public float BodyRadius { get; set; } = 48f;
	[Export] public float CornerRadius { get; set; } = 90f;

	[ExportGroup("Wall ride")]
	[Export] public float CruiseSpeed { get; set; } = 390f;
	/// <summary>Climbing is this fraction slower and descending this fraction faster.</summary>
	[Export] public float SlopeSpeedFactor { get; set; } = 0.3f;
	[Export] public float Acceleration { get; set; } = 320f;
	[Export] public float Braking { get; set; } = 540f;
	/// <summary>Rate at which the body's rotation follows the surface (higher = snappier through corners and landings).</summary>
	[Export] public float AlignRate { get; set; } = 18f;

	[ExportGroup("Modes")]
	/// <summary>Heal mode rides at this fraction of the speed-mode cruise speed.</summary>
	[Export] public float HealSpeedFactor { get; set; } = 0.55f;
	/// <summary>Time between autonomous mode switches (min, max) s.</summary>
	[Export] public Vector2 ModeSwitchInterval { get; set; } = new(15f, 40f);

	[ExportGroup("Groove (headphones)")]
	/// <summary>Seconds between grooves, when the pet puts headphones on and cruises slowly (min, max).</summary>
	[Export] public Vector2 GrooveInterval { get; set; } = new(20f, 40f);
	/// <summary>How long a groove lasts (min, max) s.</summary>
	[Export] public Vector2 GrooveDuration { get; set; } = new(6f, 10f);
	/// <summary>Cruise speed while grooving, as a fraction (composes with the mode's factor). Reached through the usual acceleration.</summary>
	[Export] public float GrooveSpeedFactor { get; set; } = 0.35f;
	/// <summary>Seconds between skill casts (the speaker's spray). Not cast while resting or held.</summary>
	[Export] public float SkillInterval { get; set; } = 5f;
	/// <summary>A jump fires the skill early if at least this long (s) has passed since the last cast.</summary>
	[Export] public float JumpCastMinGap { get; set; } = 3f;
	/// <summary>Delay after take-off before a jump's cast, so the speaker has swung to aim downward first.</summary>
	[Export] public float JumpCastDelay { get; set; } = 0.15f;

	[ExportGroup("Ultimate")]
	/// <summary>Each charge takes a random time between these (s), drawn anew after every release.</summary>
	[Export] public float UltMinSeconds { get; set; } = 120f;
	[Export] public float UltMaxSeconds { get; set; } = 180f;
	/// <summary>Every icon a skill wave pushes adds this many seconds' worth of charge.</summary>
	[Export] public float UltSecondsPerPushedIcon { get; set; } = 2f;
	/// <summary>When full, the speaker light flashes this long (s) before the ultimate fires.</summary>
	[Export] public float UltWindUpSeconds { get; set; } = 1.2f;

	[ExportGroup("Lean")]
	[Export] public float LeanPerAcceleration { get; set; } = 0.00083f;
	[Export] public float LeanPerSpeed { get; set; } = 0.00025f;
	[Export] public float MaxLean { get; set; } = 0.45f;
	[Export] public float LeanStiffness { get; set; } = 220f;
	[Export] public float LeanDamping { get; set; } = 14f;

	[ExportGroup("Jump")]
	[Export] public float Gravity { get; set; } = 470f;
	[Export] public float FloorJumpSpeed { get; set; } = 570f;
	/// <summary>Kick-off speed from side walls; high enough to cross the screen.</summary>
	[Export] public float WallJumpSpeed { get; set; } = 1020f;
	/// <summary>Extra upward speed when jumping off a side wall, so wall jumps arc instead of dropping.</summary>
	[Export] public float WallJumpLift { get; set; } = 300f;
	/// <summary>Fraction of riding speed carried into the jump.</summary>
	[Export] public float JumpTangentKeep { get; set; } = 0.8f;

	[ExportGroup("Zigzag (wall-to-wall hops)")]
	/// <summary>Chance that a jump from a side wall starts a zigzag chain instead of a plain jump.</summary>
	[Export] public float ZigzagStartChance { get; set; } = 0.75f;
	/// <summary>Chance to start a zigzag right after arriving on a side wall (by riding or landing).</summary>
	[Export] public float ZigzagOnArrivalChance { get; set; } = 0.5f;
	/// <summary>Hops per chain (min, max).</summary>
	[Export] public Vector2 ZigzagHops { get; set; } = new(2f, 6f);
	/// <summary>Time on the wall between hops (min, max) s: the short "plant" before kicking off again.</summary>
	[Export] public Vector2 ZigzagDelay { get; set; } = new(0.1f, 0.25f);
	/// <summary>How much higher each hop lands (min, max) px.</summary>
	[Export] public Vector2 ZigzagRise { get; set; } = new(60f, 160f);
	/// <summary>Facing walls must be within this distance range (px, center to center) to zigzag.</summary>
	[Export] public Vector2 ZigzagDistance { get; set; } = new(30f, 2600f);
	/// <summary>Quiet time after a chain before arriving on a wall can start another (min, max) s.</summary>
	[Export] public Vector2 ZigzagCooldown { get; set; } = new(5f, 10f);
	/// <summary>Closer than this to the ceiling, the zigzag ends and the pet rides on up.</summary>
	[Export] public float CeilingMargin { get; set; } = 220f;
	/// <summary>Shortest flight time of an aimed hop, so near walls still read as a hop and not a teleport.</summary>
	[Export] public float MinHopTime { get; set; } = 0.42f;
	[Export] public float MaxAimedLift { get; set; } = 1400f;
	/// <summary>Speed kept when riding from one surface onto another (e.g. floor into a window's side).</summary>
	[Export] public float TransferSpeedKeep { get; set; } = 0.85f;
	/// <summary>Riding round to a window's underside falls off once the normal points this far down (0..1).</summary>
	[Export] public float UndersideFallThreshold { get; set; } = 0.5f;

	[ExportGroup("Air pose")]
	/// <summary>No flips: in the air the body eases back upright, leaning a little toward its horizontal travel.</summary>
	[Export] public float AirTiltPerSpeed { get; set; } = 0.0004f;
	[Export] public float MaxAirTilt { get; set; } = 0.45f;
	/// <summary>How quickly the body turns from the wall's orientation to the air pose after take-off.</summary>
	[Export] public float AirAlignRate { get; set; } = 5f;

	[ExportGroup("Landing")]
	[Export] public float LandDuration { get; set; } = 0.18f;
	/// <summary>Drive strength while recovering from a landing (1 = normal).</summary>
	[Export] public float LandingDriveScale { get; set; } = 0.3f;

	[ExportGroup("Squash")]
	/// <summary>Squash spring velocity added per px/s of impact speed into the surface.</summary>
	[Export] public float SquashPerImpact { get; set; } = 0.0075f;
	[Export] public float JumpStretchImpulse { get; set; } = 4f;
	[Export] public float SquashStiffness { get; set; } = 500f;
	[Export] public float SquashDamping { get; set; } = 16f;
	[Export] public float MaxSquash { get; set; } = 0.45f;

	[ExportGroup("Drag and throw")]
	/// <summary>How tightly the held pet follows the cursor (higher = less lag).</summary>
	[Export] public float DragFollowRate { get; set; } = 35f;
	/// <summary>Smoothing of the measured hand velocity, so one jittery frame does not decide the throw.</summary>
	[Export] public float ThrowVelocitySmoothing { get; set; } = 20f;
	[Export] public float MaxThrowSpeed { get; set; } = 2200f;
	/// <summary>Tilt per px/s of sideways hand speed while held, like something dangling from a string.</summary>
	[Export] public float DangleFactor { get; set; } = 0.0012f;
	[Export] public float MaxDangle { get; set; } = 0.9f;
	[Export] public float DangleRate { get; set; } = 12f;
	[Export] public float GrabStretchImpulse { get; set; } = 3f;

	[ExportGroup("Wander")]
	[Export] public Vector2 JumpInterval { get; set; } = new(3.5f, 8f);
	[Export] public Vector2 ReverseInterval { get; set; } = new(6f, 14f);
	[Export] public Vector2 SpeedChangeInterval { get; set; } = new(2f, 5f);
	[Export] public Vector2 SpeedMultiplierRange { get; set; } = new(0.55f, 1.45f);
	/// <summary>After the user drops or throws the pet, it sits still this long (s) once it lands.</summary>
	[Export] public Vector2 RestAfterDrop { get; set; } = new(1f, 2f);

	[ExportGroup("Companion")]
	/// <summary>
	/// Home is on the floor this share of the usable width left of its right edge (0.1 = about two icon
	/// columns at 2560 px), so it lands in about the same spot on any screen size.
	/// </summary>
	[Export] public float CompanionHomeFromRight { get; set; } = 0.1f;
	/// <summary>Riding speed on the way home, as a share of the cruise speed.</summary>
	[Export] public float CompanionSpeedFactor { get; set; } = 0.75f;
	/// <summary>Share of Braking planned for the stop at home, so it eases in rather than stopping hard.</summary>
	[Export] public float CompanionArriveBraking { get; set; } = 0.55f;
	/// <summary>Within this many px of home (and almost still) it counts as home.</summary>
	[Export] public float CompanionArriveTolerance { get; set; } = 3f;
	/// <summary>Put down elsewhere, it heads home after this many seconds; 0 = it stays where it was put.</summary>
	[Export] public float CompanionReturnHomeAfter { get; set; } = 0f;
	/// <summary>
	/// An edge counts as something to sit on when its normal points this much up (-Y); anything less, it
	/// slides down. Close to 1 so it never stops partway round a rounded corner: at 0.7 it settled tilted
	/// at 45 degrees in the screen's bottom corner after sliding down a side edge.
	/// </summary>
	[Export] public float CompanionSitNormal { get; set; } = 0.97f;
	/// <summary>Under an edge whose normal points this much down it lets go and drops.</summary>
	[Export] public float CompanionLetGoNormal { get; set; } = 0.3f;
	/// <summary>Landing after a drop of more than this share of the screen height raises a puff of dust.</summary>
	[Export] public float CompanionDustDropShare { get; set; } = 0.5f;
	/// <summary>
	/// Let go within this many px (horizontal gap) of a wall, a window side or a screen edge, it sidles
	/// onto that wall and slides down it (to the floor, or off the window's bottom corner) instead of
	/// dropping straight down. It stays wherever it ends up.
	/// </summary>
	[Export] public float CompanionWallSnapDistance { get; set; } = 140f;
	/// <summary>Sideways speed (px/s) of that short hop onto the wall.</summary>
	[Export] public float CompanionWallSnapSpeed { get; set; } = 700f;
}
