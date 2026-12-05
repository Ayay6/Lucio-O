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
			float fade = 1f - t;
			float width = w.Width * (1f - 0.4f * t);
			if (w.GlowAlpha > 0f)
			{
				DrawArc(origin, radius, heading - spread, heading + spread, 20, w.Color with { A = w.GlowAlpha * fade }, width * 3f, true);
			}
			DrawArc(origin, radius, heading - spread, heading + spread, 20, w.Color with { A = fade }, width, true);
		}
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
