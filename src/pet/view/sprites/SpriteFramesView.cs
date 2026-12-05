using Godot;
using LucioO.Pet.Logic;

namespace LucioO.Pet.View.Sprites;

/// <summary>
/// Shows a <see cref="CharacterPack"/>: picks frames by motion state and layers the motion system's
/// pose on top (rotation, lean, squash about the feet, facing flip). When a pack has only stills,
/// a procedural bob and sway stand in for a skating cycle.
/// </summary>
public partial class SpriteFramesView : PetView
{
	[Export] public float SquashWidening { get; set; } = 0.5f;
	/// <summary>Bob height at full speed, in body radii.</summary>
	[Export] public float BobAmplitude { get; set; } = 0.06f;
	/// <summary>Bob cycles per second at full speed (rad/s).</summary>
	[Export] public float BobFrequency { get; set; } = 14f;
	/// <summary>Side-to-side sway at full speed (rad), like pushing off with alternate skates.</summary>
	[Export] public float SwayAmplitude { get; set; } = 0.06f;

	private CharacterPack? _pack;
	private Texture2D[] _frames = System.Array.Empty<Texture2D>();
	private Locomotion _shown;
	private float _frameTime;
	private float _bobPhase;
	private float _squash;
	private int _facing = 1;
	private float _bob;
	private float _sway;

	public void Load(CharacterPack pack)
	{
		_pack = pack;
		_frames = pack.FramesFor(Locomotion.WallRide);
	}

	protected override void Render(in PetSnapshot snapshot, float rotation)
	{
		if (_pack is null)
		{
			return;
		}
		float dt = (float)GetProcessDeltaTime();

		if (snapshot.Locomotion != _shown)
		{
			_shown = snapshot.Locomotion;
			_frames = _pack.FramesFor(_shown);
			_frameTime = 0f;
		}
		_frameTime += dt;

		bool skating = _pack.ProceduralBob && snapshot.Locomotion == Locomotion.WallRide;
		float intensity = skating ? snapshot.SpeedRatio : 0f;
		_bobPhase += BobFrequency * Mathf.Max(intensity, 0.2f) * dt;
		_bob = Mathf.Abs(Mathf.Sin(_bobPhase)) * BobAmplitude * intensity;
		_sway = Mathf.Sin(_bobPhase) * SwayAmplitude * intensity;

		Rotation = rotation;
		_squash = snapshot.Squash;
		_facing = snapshot.Facing;
		QueueRedraw();
	}

	public override void _Draw()
	{
		if (CurrentFrame() is { } frame)
		{
			DrawFrame(this, frame, Transform2D.Identity, _squash, _facing, _bob, _sway, Colors.White);
		}
	}

	/// <summary>Clickable circle around the drawn figure (feet at R, extending Height radii up), not just the body.</summary>
	protected override (Vector2 Center, float Radius) HitCircle()
	{
		if (_pack is null || CurrentFrame() is not { } frame)
		{
			return base.HitCircle();
		}
		float r = BodyRadius;
		float height = _pack.Height * r;
		float width = frame.GetSize().X * height / frame.GetSize().Y;
		return (new Vector2(0f, r - height / 2f), 0.55f * Mathf.Max(height, width));
	}

	private Texture2D? CurrentFrame()
	{
		if (_pack is null || _frames.Length == 0)
		{
			return null;
		}
		int index = (int)(_frameTime * _pack.Fps) % _frames.Length;
		return _frames[index];
	}

	private void DrawFrame(CanvasItem canvas, Texture2D frame, Transform2D placement, float squash, int facing, float bob, float sway, Color modulate)
	{
		float r = BodyRadius;
		if (r <= 0f || _pack is null)
		{
			return;
		}

		Vector2 size = frame.GetSize();
		float height = _pack.Height * r;
		float width = size.X * height / size.Y;

		// Same pose rules as FrogView: feet at (0, R), squash about the feet, flip to face travel.
		float scaleY = 1f - squash;
		float scaleX = (1f + squash * SquashWidening) * facing * (_pack.FacesRight ? 1f : -1f);
		var squashAboutFeet = new Transform2D(0f, new Vector2(scaleX, scaleY), 0f, new Vector2(0f, r * (1f - scaleY)));
		var swayAboutFeet = new Transform2D(sway, new Vector2(0f, r)) * new Transform2D(0f, new Vector2(0f, -r));
		canvas.DrawSetTransformMatrix(placement * swayAboutFeet * squashAboutFeet);

		var rect = new Rect2(-width / 2f, r - height - bob * r, width, height);
		canvas.DrawTextureRect(frame, rect, false, modulate);
		canvas.DrawSetTransformMatrix(Transform2D.Identity);
	}
}
