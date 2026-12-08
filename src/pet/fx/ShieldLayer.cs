using Godot;
using LucioO.Core;

namespace LucioO.Pet.Fx;

/// <summary>
/// Draws the shield (in the ultimate's mode color) around each icon the ultimate pushed (see <see cref="IconShields"/>): a faint
/// halo (barely tinted fill, thin rim, soft glow) that leaves the icon readable, fading in as the icon
/// lands and out at the end. Colors are premultiplied: with <c>PremultAlpha</c> blending the color is
/// added as given, so an unpremultiplied green at low alpha still paints near full brightness.
/// Created by <see cref="IconPusher"/> inside the desktop underlay window, so app windows cover it; reads its shields, owns no state of its own.
/// </summary>
public partial class ShieldLayer : Node2D
{
	public Color Color { get; set; } = new(0.3f, 0.95f, 0.45f);
	public float Duration { get; set; } = 5f;
	public float FadeIn { get; set; } = 0.2f;
	public float FadeOut { get; set; } = 1f;
	/// <summary>Bubble radius relative to the icon's larger side.</summary>
	public float RadiusScale { get; set; } = 0.62f;
	public float FillAlpha { get; set; } = 0.06f;
	public float RingAlpha { get; set; } = 0.3f;
	public float GlowAlpha { get; set; } = 0.1f;

	private IconShields? _shields;
	/// <summary>Window origin in screen coordinates: icon bounds are screen, drawing is window-local.</summary>
	private Vector2 _origin;
	private float _time;
	private bool _drewLast;

	public void Bind(IconShields shields, Vector2 windowOrigin)
	{
		_shields = shields;
		_origin = windowOrigin;
		// Same reason as FxLayer: the transparent window expects straight alpha.
		Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
	}

	public override void _Process(double delta)
	{
		_time += (float)delta;
		bool any = _shields is { Any: true };
		if (any || _drewLast)
		{
			QueueRedraw();
		}
		_drewLast = any;
	}

	private Color Premultiplied(float alpha) => new(Color.R * alpha, Color.G * alpha, Color.B * alpha, alpha);

	public override void _Draw()
	{
		if (_shields is null)
		{
			return;
		}
		foreach (IconShields.Shield s in _shields.Items)
		{
			float a = IconShields.Alpha(s.Age, Duration, FadeIn, FadeOut);
			if (a <= 0f)
			{
				continue;
			}
			Vector2 center = s.Bounds.GetCenter() - _origin;
			float radius = RadiusScale * Mathf.Max(s.Bounds.Size.X, s.Bounds.Size.Y);
			// A slow shimmer so the bubble reads as energy, not a sticker.
			float shimmer = 0.85f + 0.15f * Mathf.Sin(_time * 4f + s.Index);
			DrawCircle(center, radius, Premultiplied(FillAlpha * a), true, -1f, true);
			DrawArc(center, radius, 0f, Mathf.Tau, 64, Premultiplied(GlowAlpha * a), 8f, true);
			DrawArc(center, radius, 0f, Mathf.Tau, 64, Premultiplied(RingAlpha * a * shimmer), 1.5f, true);
		}
	}
}
