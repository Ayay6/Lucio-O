using Godot;
using LucioO.Core;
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
/// On <see cref="PetController.UltCast"/> a full green ring (the sound barrier) grows from the speaker
/// until it has crossed the whole window.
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

	[ExportGroup("Sound barrier (ultimate)")]
	/// <summary>How fast the ring grows (px/s); it lives until it has crossed the whole window.</summary>
	[Export] public float BarrierSpeed { get; set; } = 1500f;
	/// <summary>Ring line width, and the width of its soft glow, in body radii.</summary>
	[Export] public float BarrierWidth { get; set; } = 0.12f;
	[Export] public float BarrierGlowWidth { get; set; } = 0.9f;
	[Export] public float BarrierGlowAlpha { get; set; } = 0.22f;
	/// <summary>Faint inner echo rings, spaced this many body radii behind the front.</summary>
	[Export] public int BarrierEchoes { get; set; } = 2;
	[Export] public float BarrierEchoSpacing { get; set; } = 1.4f;
	/// <summary>
	/// The ring fades like the speaker's waves: in over the first <see cref="BarrierFadeIn"/> of its travel,
	/// then out as (1 - t)^<see cref="BarrierFadePower"/>, thinning to <see cref="BarrierTaper"/> of its width.
	/// </summary>
	[Export] public float BarrierFadeIn { get; set; } = 0.06f;
	[Export] public float BarrierFadePower { get; set; } = 1.6f;
	[Export] public float BarrierTaper { get; set; } = 0.55f;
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

	/// <summary>The ultimate's ring: origin fixed where it was cast (window coordinates).</summary>
	private bool _barrierAlive;
	/// <summary>The mode color at the moment of casting (user request: a heal-mode ultimate is yellow).</summary>
	private Color _barrierColor;
	private Vector2 _barrierOrigin;
	private float _barrierRadius;
	private float _barrierCoverRadius;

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
		pet.UltCast += OnUltCast;
	}

	public override void _ExitTree()
	{
		if (_pet is not null)
		{
			_pet.SkillCast -= OnSkillCast;
			_pet.UltCast -= OnUltCast;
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
		if (_barrierAlive)
		{
			_barrierRadius += BarrierSpeed * dt;
			// Keep drawing until the echoes behind the front have left the window too.
			float tail = (_view?.BodyRadius ?? 0f) * BarrierEchoSpacing * BarrierEchoes;
			_barrierAlive = _barrierRadius - tail < _barrierCoverRadius;
			any |= _barrierAlive;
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
		if (_barrierAlive)
		{
			DrawBarrier(r);
		}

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

	private void DrawBarrier(float r)
	{
		const int Points = 128;
		float cover = Mathf.Max(_barrierCoverRadius, 1f);
		for (int k = BarrierEchoes; k >= 0; k--)
		{
			float radius = _barrierRadius - k * BarrierEchoSpacing * r;
			if (radius <= 0f)
			{
				continue;
			}
			// Same gradient as a speaker wave: a soft fade-in, then fading and thinning as it travels.
			float t = Mathf.Clamp(radius / cover, 0f, 1f);
			float fadeIn = BarrierFadeIn > 0f ? Mathf.SmoothStep(0f, 1f, t / BarrierFadeIn) : 1f;
			float alpha = fadeIn * Mathf.Pow(1f - t, BarrierFadePower) / (1f + 1.5f * k);
			if (alpha <= 0.002f)
			{
				continue;
			}
			float width = BarrierWidth * r / (1f + k) * Mathf.Lerp(1f, BarrierTaper, t);
			// Premultiplied, for the PremultAlpha material (straight colors would add at full brightness).
			DrawArc(_barrierOrigin, radius, 0f, Mathf.Tau, Points, Premultiplied(_barrierColor, BarrierGlowAlpha * alpha), BarrierGlowWidth * r * Mathf.Lerp(1f, BarrierTaper, t), true);
			DrawArc(_barrierOrigin, radius, 0f, Mathf.Tau, Points, Premultiplied(_barrierColor, alpha), width, true);
		}
	}

	/// <summary>Speed green or heal yellow: the ultimate and the shields it leaves follow the mode.</summary>
	public Color ModeColor(PetMode mode) => mode == PetMode.Speed ? SpeedColor : HealColor;

	private static Color Premultiplied(Color color, float alpha)
	{
		alpha = Mathf.Clamp(alpha, 0f, 1f);
		return new Color(color.R * alpha, color.G * alpha, color.B * alpha, alpha);
	}

	/// <summary>
	/// The ultimate's ring in window coordinates: where it started and how far it has grown. False when
	/// no ring is showing.
	/// </summary>
	public bool TryGetBarrier(out Vector2 origin, out float radius)
	{
		origin = _barrierOrigin;
		radius = _barrierRadius;
		return _barrierAlive;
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
				ModeColor(mode));
		}
	}

	private void OnUltCast(PetMode mode)
	{
		if (_view is null)
		{
			return;
		}
		_barrierOrigin = _view.MuzzlePosition;
		_barrierColor = ModeColor(mode);
		_barrierRadius = 0.5f * _view.BodyRadius;
		_barrierCoverRadius = SoundBarrier.CoverRadius(_barrierOrigin, GetViewportRect());
		_barrierAlive = true;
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
