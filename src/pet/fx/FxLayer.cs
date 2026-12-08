using Godot;
using LucioO.Pet.Logic;
using LucioO.Pet.View;

namespace LucioO.Pet.Fx;

/// <summary>
/// Skill effects: on each <see cref="PetController.SkillCast"/> the held speaker sprays a short burst
/// of light arcs forward. Speed mode = quick, narrow green sound waves; heal mode = slower, wider
/// yellow waves with a soft glow. Casts are rare (every few seconds, timed by the controller), so the
/// desktop stays calm. The waves stay attached to the speaker so they read as coming out of it while
/// the pet moves. Reads events only; never touches motion. Fixed-size pool, nothing allocated per frame.
/// Sizes are multiples of the body radius so effects scale with the art.
/// </summary>
public partial class FxLayer : Node2D
{
	[Export] public Color SpeedColor { get; set; } = new(0.3f, 0.95f, 0.45f);
	[Export] public Color HealColor { get; set; } = new(1f, 0.82f, 0.2f);
	/// <summary>Arcs per cast, and the delay between them (s).</summary>
	[Export] public int WavesPerCast { get; set; } = 3;
	[Export] public float WaveStagger { get; set; } = 0.12f;

	[ExportGroup("Sound waves (speed)")]
	[Export] public float SoundWaveLifetime { get; set; } = 0.6f;
	/// <summary>How far a wave travels from the speaker, in body radii.</summary>
	[Export] public float SoundWaveReach { get; set; } = 3f;
	/// <summary>Half-angle of the wave arc (rad).</summary>
	[Export] public float SoundWaveSpread { get; set; } = 0.5f;
	[Export] public float SoundWaveWidth { get; set; } = 3.5f;

	[ExportGroup("Heal waves")]
	[Export] public float HealWaveLifetime { get; set; } = 1f;
	[Export] public float HealWaveReach { get; set; } = 3.8f;
	[Export] public float HealWaveSpread { get; set; } = 0.8f;
	[Export] public float HealWaveWidth { get; set; } = 5f;
	/// <summary>Alpha of the wide, faint arc drawn under each heal wave as a glow.</summary>
	[Export] public float HealGlowAlpha { get; set; } = 0.07f;

	[ExportGroup("Wave softness")]
	/// <summary>Scales every wave's brightness and thickness (1 = as tuned below; 1.1 reads a little stronger).</summary>
	[Export] public float WaveIntensity { get; set; } = 1.1f;
	/// <summary>Share of a wave's life spent fading in, so it does not pop out of the horn.</summary>
	[Export] public float WaveFadeIn { get; set; } = 0.12f;
	/// <summary>How fast the wave fades as it travels: alpha follows (1 - t)^power after the fade-in.</summary>
	[Export] public float WaveFadePower { get; set; } = 1.6f;
	/// <summary>Share of the arc at each end over which it thins out to nothing (soft tips instead of cut ends).</summary>
	[Export] public float WaveTipSoftness { get; set; } = 0.3f;
	/// <summary>A wave ends this much thinner than it starts.</summary>
	[Export] public float WaveTaper { get; set; } = 0.55f;
	/// <summary>Soft halo drawn around every wave: width in wave widths and alpha relative to the wave.</summary>
	[Export] public float WaveHaloWidth { get; set; } = 2.6f;
	[Export] public float WaveHaloAlpha { get; set; } = 0.22f;

	private struct Wave
	{
		public bool Alive;
		/// <summary>Negative while waiting to start (staggers the arcs of one cast).</summary>
		public float Age;
		public float Lifetime;
		public float Reach;
		public float Spread;
		public float Width;
		public float GlowAlpha;
		public Color Color;
	}

	/// <summary>Where the waves are right now, so other effects can react to what is actually shown.</summary>
	public readonly record struct WaveFront(Vector2 Origin, Vector2 Direction, float Radius, float HalfAngle, PetMode Mode);

	private PetMode _castMode;

	private readonly Wave[] _waves = new Wave[12];

	private const int ArcPoints = 24;
	/// <summary>Reused for every soft arc, so drawing allocates nothing per frame.</summary>
	private readonly Vector2[] _arcPoints = new Vector2[ArcPoints];
	private readonly Color[] _arcColors = new Color[ArcPoints];

	private PetController? _pet;
	private PetView? _view;

	public override void _Ready()
	{
		// Must update after the view, to use this frame's speaker position.
		ProcessPriority = 1;
		// The transparent window expects straight alpha; normal blending over the empty (black, alpha 0)
		// backbuffer darkens translucent pixels, so glows would show up brown instead of bright.
		Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
	}

	public void Bind(PetController pet, PetView view)
	{
		_pet = pet;
		_view = view;
		pet.SkillCast += OnSkillCast;
	}

	public override void _ExitTree()
	{
		if (_pet is not null)
		{
			_pet.SkillCast -= OnSkillCast;
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		bool any = false;
		for (int i = 0; i < _waves.Length; i++)
		{
			ref Wave w = ref _waves[i];
			w.Age += dt;
			w.Alive &= w.Age < w.Lifetime;
			any |= w.Alive;
		}
		// Redraw while waves live, plus once more to clear the last one.
		if (any || _drewLast)
		{
			QueueRedraw();
		}
		_drewLast = any;
	}

	private bool _drewLast;

	public override void _Draw()
	{
		if (_view is null)
		{
			return;
		}
		float r = _view.BodyRadius;
		Vector2 origin = _view.MuzzlePosition;
		float heading = _view.MuzzleDirection.Angle();

		for (int i = 0; i < _waves.Length; i++)
		{
			ref Wave w = ref _waves[i];
			if (!w.Alive || w.Age < 0f)
			{
				continue;
			}
			float t = w.Age / w.Lifetime;
			float easeOut = 1f - (1f - t) * (1f - t);
			float radius = Mathf.Lerp(0.25f * r, w.Reach * r, easeOut);
			// Arcs open up a little as they travel, like sound spreading from a horn.
			float spread = w.Spread * (0.6f + 0.4f * easeOut);
			float fadeIn = WaveFadeIn > 0f ? Mathf.SmoothStep(0f, 1f, t / WaveFadeIn) : 1f;
			float fade = WaveIntensity * fadeIn * Mathf.Pow(1f - t, WaveFadePower);
			float width = WaveIntensity * w.Width * (1f - WaveTaper * easeOut);
			if (w.GlowAlpha > 0f)
			{
				DrawSoftArc(origin, radius, heading, spread, w.Color, w.GlowAlpha * fade, width * 3f);
			}
			DrawSoftArc(origin, radius, heading, spread, w.Color, WaveHaloAlpha * fade, width * WaveHaloWidth);
			DrawSoftArc(origin, radius, heading, spread, w.Color, fade, width);
		}
	}

	/// <summary>
	/// An arc whose ends thin out to nothing. Colors are premultiplied: with <c>PremultAlpha</c> blending the
	/// color is added as given, so an unpremultiplied color would stay at full brightness however low its alpha.
	/// </summary>
	private void DrawSoftArc(Vector2 center, float radius, float heading, float halfAngle, Color color, float alpha, float width)
	{
		if (alpha <= 0.002f || width <= 0f)
		{
			return;
		}
		for (int i = 0; i < ArcPoints; i++)
		{
			float u = i / (float)(ArcPoints - 1);
			float angle = heading - halfAngle + 2f * halfAngle * u;
			_arcPoints[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
			float edge = Mathf.Min(u, 1f - u);
			float tip = WaveTipSoftness > 0f ? Mathf.SmoothStep(0f, 1f, edge / WaveTipSoftness) : 1f;
			float a = Mathf.Clamp(alpha * tip, 0f, 1f);
			_arcColors[i] = new Color(color.R * a, color.G * a, color.B * a, a);
		}
		DrawPolylineColors(_arcPoints, _arcColors, width, true);
	}

	/// <summary>
	/// The farthest-reaching live wave (all waves share the speaker's origin and direction), in window
	/// coordinates. False when no wave is showing.
	/// </summary>
	public bool TryGetWaveFront(out WaveFront front)
	{
		front = default;
		if (_view is null)
		{
			return false;
		}
		float r = _view.BodyRadius;
		bool found = false;
		for (int i = 0; i < _waves.Length; i++)
		{
			ref Wave w = ref _waves[i];
			if (!w.Alive || w.Age < 0f)
			{
				continue;
			}
			float t = w.Age / w.Lifetime;
			float easeOut = 1f - (1f - t) * (1f - t);
			float radius = Mathf.Lerp(0.25f * r, w.Reach * r, easeOut);
			if (!found || radius > front.Radius)
			{
				front = new WaveFront(_view.MuzzlePosition, _view.MuzzleDirection, radius, w.Spread * (0.6f + 0.4f * easeOut), _castMode);
				found = true;
			}
		}
		return found;
	}

	/// <summary>True while any wave of the last cast is pending or showing.</summary>
	public bool HasWaves
	{
		get
		{
			for (int i = 0; i < _waves.Length; i++)
			{
				if (_waves[i].Alive)
				{
					return true;
				}
			}
			return false;
		}
	}

	private void OnSkillCast(PetMode mode)
	{
		_castMode = mode;
		bool speed = mode == PetMode.Speed;
		for (int k = 0; k < WavesPerCast; k++)
		{
			Spawn(-k * WaveStagger,
				speed ? SoundWaveLifetime : HealWaveLifetime,
				speed ? SoundWaveReach : HealWaveReach,
				speed ? SoundWaveSpread : HealWaveSpread,
				speed ? SoundWaveWidth : HealWaveWidth,
				speed ? 0f : HealGlowAlpha,
				speed ? SpeedColor : HealColor);
		}
	}

	private void Spawn(float age, float lifetime, float reach, float spread, float width, float glowAlpha, Color color)
	{
		int slot = 0;
		for (int i = 0; i < _waves.Length; i++)
		{
			if (!_waves[i].Alive)
			{
				slot = i;
				break;
			}
			// Pool full: reuse the oldest wave rather than grow.
			if (_waves[i].Age > _waves[slot].Age)
			{
				slot = i;
			}
		}
		_waves[slot] = new Wave
		{
			Alive = true,
			Age = age,
			Lifetime = lifetime,
			Reach = reach,
			Spread = spread,
			Width = width,
			GlowAlpha = glowAlpha,
			Color = color,
		};
	}
}
