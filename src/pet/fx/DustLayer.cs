using System;
using Godot;
using LucioO.Pet.Logic;
using LucioO.Pet.View;

namespace LucioO.Pet.Fx;

/// <summary>
/// A puff of dust where the pet lands after a long drop (<see cref="PetController.DustLanding"/>): soft
/// little clouds roll out both ways along the surface, swell, drift up a touch and fade. Reads events
/// only; fixed-size pool, premultiplied colors, nothing allocated per frame. Sizes are multiples of the
/// body radius.
/// </summary>
public partial class DustLayer : Node2D
{
	[Export] public int PuffsPerLanding { get; set; } = 10;
	[Export] public float PuffLifetime { get; set; } = 0.75f;
	/// <summary>How far a puff rolls along the surface (body radii), picked at random in this range.</summary>
	[Export] public Vector2 PuffReach { get; set; } = new(0.6f, 1.5f);
	/// <summary>How far it drifts away from the surface (body radii).</summary>
	[Export] public float PuffRise { get; set; } = 0.25f;
	/// <summary>Start and end radius of a puff (body radii).</summary>
	[Export] public Vector2 PuffSize { get; set; } = new(0.12f, 0.32f);
	[Export] public float PuffAlpha { get; set; } = 0.35f;
	[Export] public Color DustColor { get; set; } = new(0.86f, 0.83f, 0.77f);

	private struct Puff
	{
		public bool Alive;
		public float Age;
		public Vector2 Origin;
		/// <summary>Roll direction and distance along the surface, plus the drift off it, in pixels.</summary>
		public Vector2 Travel;
		public float Size;
	}

	private readonly Puff[] _puffs = new Puff[20];
	private readonly Random _random = new();
	private PetController? _pet;
	private PetView? _view;
	private bool _drewLast;

	public override void _Ready()
	{
		// Same reason as FxLayer: the transparent window needs premultiplied blending for soft edges.
		Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
	}

	public void Bind(PetController pet, PetView view)
	{
		_pet = pet;
		_view = view;
		pet.DustLanding += OnDustLanding;
	}

	public override void _ExitTree()
	{
		if (_pet is not null)
		{
			_pet.DustLanding -= OnDustLanding;
		}
	}

	private void OnDustLanding(Vector2 feet, Vector2 normal)
	{
		if (_view is null)
		{
			return;
		}
		float r = _view.BodyRadius;
		var tangent = new Vector2(-normal.Y, normal.X);
		for (int n = 0; n < PuffsPerLanding; n++)
		{
			int slot = FreeSlot();
			if (slot < 0)
			{
				return;
			}
			float side = n % 2 == 0 ? 1f : -1f;
			float reach = Mathf.Lerp(PuffReach.X, PuffReach.Y, (float)_random.NextDouble()) * r;
			float rise = PuffRise * r * (0.5f + (float)_random.NextDouble());
			_puffs[slot] = new Puff
			{
				Alive = true,
				Age = 0f,
				Origin = feet + tangent * side * 0.2f * r,
				Travel = tangent * side * reach + normal * rise,
				Size = 0.8f + 0.4f * (float)_random.NextDouble(),
			};
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		bool any = false;
		for (int i = 0; i < _puffs.Length; i++)
		{
			ref Puff p = ref _puffs[i];
			if (!p.Alive)
			{
				continue;
			}
			p.Age += dt;
			p.Alive = p.Age < PuffLifetime;
			any |= p.Alive;
		}
		if (any || _drewLast)
		{
			QueueRedraw();
		}
		_drewLast = any;
	}

	public override void _Draw()
	{
		if (_view is null)
		{
			return;
		}
		float r = _view.BodyRadius;
		for (int i = 0; i < _puffs.Length; i++)
		{
			ref Puff p = ref _puffs[i];
			if (!p.Alive)
			{
				continue;
			}
			float t = Mathf.Clamp(p.Age / PuffLifetime, 0f, 1f);
			// Quick out, slow settle; fade in fast, out gently.
			float move = 1f - (1f - t) * (1f - t) * (1f - t);
			float alpha = PuffAlpha * Mathf.Min(1f, t / 0.08f) * (1f - t) * (1f - t);
			float radius = Mathf.Lerp(PuffSize.X, PuffSize.Y, move) * r * p.Size;
			Vector2 at = p.Origin + p.Travel * move;
			// A soft blob: a wide faint disc under a smaller, denser one.
			DrawCircle(at, radius * 1.35f, Premultiplied(DustColor, alpha * 0.45f), true, -1f, true);
			DrawCircle(at, radius, Premultiplied(DustColor, alpha), true, -1f, true);
		}
	}

	private int FreeSlot()
	{
		for (int i = 0; i < _puffs.Length; i++)
		{
			if (!_puffs[i].Alive)
			{
				return i;
			}
		}
		return -1;
	}

	private static Color Premultiplied(Color c, float a) => new(c.R * a, c.G * a, c.B * a, a);
}
