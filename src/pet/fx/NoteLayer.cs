using System;
using Godot;
using LucioO.Pet.View;

namespace LucioO.Pet.Fx;

/// <summary>
/// Now and then a few music notes (♪ and ♫, drawn with primitives) drift up from the pet's head, swaying,
/// and fade out. Purely decorative: it only reads where the head is. Notes live in a fixed pool and the
/// glyph buffers are reused, so nothing is allocated per frame.
/// </summary>
public partial class NoteLayer : Node2D
{
	/// <summary>Seconds between bursts, picked at random in this range.</summary>
	[Export] public Vector2 BurstInterval { get; set; } = new(20f, 40f);
	[Export] public int NotesPerBurst { get; set; } = 3;
	/// <summary>Seconds between the notes of one burst.</summary>
	[Export] public float NoteStagger { get; set; } = 0.35f;
	[Export] public float NoteLifetime { get; set; } = 2.4f;
	/// <summary>How high a note rises over its life, in body radii.</summary>
	[Export] public float NoteRise { get; set; } = 2.2f;
	/// <summary>Side-to-side sway, in body radii, and how many sways per second.</summary>
	[Export] public float NoteSway { get; set; } = 0.25f;
	[Export] public float NoteSwayRate { get; set; } = 0.9f;
	/// <summary>Note size (the note head's height), in body radii.</summary>
	[Export] public float NoteSize { get; set; } = 0.22f;
	/// <summary>Share of a note's life spent fading in, and how sharply it fades out afterwards.</summary>
	[Export] public float NoteFadeIn { get; set; } = 0.12f;
	[Export] public float NoteFadePower { get; set; } = 1.5f;
	[Export] public float NoteAlpha { get; set; } = 0.9f;
	[Export] public Color NoteColor { get; set; } = new(0.97f, 0.97f, 0.92f);

	[ExportGroup("With headphones on")]
	/// <summary>Seconds between the small notes that pop out at the ears, alternating sides, while the pet wears headphones.</summary>
	[Export] public float EarNoteInterval { get; set; } = 0.5f;
	[Export] public float EarNoteLifetime { get; set; } = 1.2f;
	/// <summary>Ear notes are this much smaller, rise this many body radii, and shake this much (body radii) at this rate (1/s).</summary>
	[Export] public float EarNoteScale { get; set; } = 0.75f;
	[Export] public float EarNoteRise { get; set; } = 0.9f;
	[Export] public float EarNoteShake { get; set; } = 0.04f;
	[Export] public float EarNoteShakeRate { get; set; } = 9f;

	private struct Note
	{
		public bool Alive;
		/// <summary>Negative while waiting to start (staggers a burst).</summary>
		public float Age;
		public Vector2 Origin;
		public float Phase;
		public float Side;
		public bool Double;
		/// <summary>A small note from the headphones: shorter, lower, and it vibrates to the beat.</summary>
		public bool Ear;
	}

	private const int HeadPoints = 14;
	private readonly Note[] _notes = new Note[10];
	private readonly Vector2[] _head = new Vector2[HeadPoints];
	private readonly Random _random = new();
	private PetView? _view;
	private float _untilBurst;
	private bool _drewLast;
	private float _untilEarNote;
	private bool _rightEar;

	public override void _Ready()
	{
		// Same reason as FxLayer: the transparent window needs premultiplied blending for soft edges.
		Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
		_untilBurst = NextInterval();
	}

	public void Bind(PetView view) => _view = view;

	/// <summary>Starts a burst of <paramref name="count"/> notes from the head now.</summary>
	public void Burst(int count)
	{
		if (_view is null)
		{
			return;
		}
		for (int n = 0; n < count; n++)
		{
			int slot = FreeSlot();
			if (slot < 0)
			{
				return;
			}
			_notes[slot] = new Note
			{
				Alive = true,
				Age = -n * NoteStagger,
				Phase = (float)_random.NextDouble() * Mathf.Tau,
				Side = _random.Next(2) == 0 ? -1f : 1f,
				Double = _random.Next(3) == 0,
			};
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_untilBurst -= dt;
		if (_untilBurst <= 0f)
		{
			_untilBurst = NextInterval();
			Burst(NotesPerBurst);
		}

		StepEarNotes(dt);

		bool any = false;
		for (int i = 0; i < _notes.Length; i++)
		{
			ref Note note = ref _notes[i];
			if (!note.Alive)
			{
				continue;
			}
			bool waiting = note.Age < 0f;
			note.Age += dt;
			// A note leaves from wherever the head is when it starts, then drifts on its own.
			if (waiting && note.Age >= 0f && _view is not null)
			{
				note.Origin = _view.HeadTopPosition;
			}
			note.Alive = note.Age < (note.Ear ? EarNoteLifetime : NoteLifetime);
			any |= note.Alive;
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
		for (int i = 0; i < _notes.Length; i++)
		{
			ref Note note = ref _notes[i];
			if (!note.Alive || note.Age < 0f)
			{
				continue;
			}
			float t = note.Age / (note.Ear ? EarNoteLifetime : NoteLifetime);
			float rise = 1f - (1f - t) * (1f - t);
			float sway = Mathf.Sin(note.Phase + note.Age * NoteSwayRate * Mathf.Tau);
			Vector2 position = note.Ear
				? note.Origin + new Vector2(note.Side * 0.35f * r * rise + EarNoteShake * r * Mathf.Sin(note.Age * EarNoteShakeRate * Mathf.Tau), -EarNoteRise * r * rise)
				: note.Origin + new Vector2(note.Side * 0.2f * r * rise + NoteSway * r * sway * rise, -NoteRise * r * rise);
			float fadeIn = NoteFadeIn > 0f ? Mathf.SmoothStep(0f, 1f, t / NoteFadeIn) : 1f;
			float alpha = NoteAlpha * fadeIn * Mathf.Pow(1f - t, NoteFadePower);
			// A small pop as it appears.
			float size = NoteSize * r * (note.Ear ? EarNoteScale : 1f) * Mathf.Lerp(0.7f, 1f, Mathf.SmoothStep(0f, 1f, t / 0.2f));
			DrawSetTransform(position, 0.25f * sway, Vector2.One);
			DrawGlyph(size, note.Double, Premultiplied(alpha));
		}
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	/// <summary>♪ or ♫ with its head at the origin, <paramref name="s"/> = the head's height.</summary>
	private void DrawGlyph(float s, bool beamed, Color color)
	{
		float stem = 0.16f * s;
		DrawHead(Vector2.Zero, s, color);
		DrawLine(new Vector2(0.5f * s, -0.1f * s), new Vector2(0.5f * s, -2f * s), color, stem, true);
		if (!beamed)
		{
			// The flag of a single eighth note.
			DrawLine(new Vector2(0.5f * s, -2f * s), new Vector2(1.05f * s, -1.35f * s), color, stem * 1.3f, true);
			return;
		}
		var second = new Vector2(1.3f * s, -0.3f * s);
		DrawHead(second, s, color);
		DrawLine(second + new Vector2(0.5f * s, -0.1f * s), second + new Vector2(0.5f * s, -1.95f * s), color, stem, true);
		DrawLine(new Vector2(0.5f * s, -2f * s), second + new Vector2(0.5f * s, -1.95f * s), color, 0.34f * s, true);
	}

	/// <summary>A tilted oval note head; the AA outline softens the polygon's hard edge.</summary>
	private void DrawHead(Vector2 center, float s, Color color)
	{
		const float tilt = -0.4f;
		for (int i = 0; i < HeadPoints; i++)
		{
			float angle = Mathf.Tau * i / HeadPoints;
			var point = new Vector2(Mathf.Cos(angle) * 0.62f * s, Mathf.Sin(angle) * 0.42f * s);
			_head[i] = center + point.Rotated(tilt);
		}
		DrawColoredPolygon(_head, color);
		DrawPolyline(_head, color, 1f, true);
	}

	private Color Premultiplied(float alpha)
	{
		float a = Mathf.Clamp(alpha, 0f, 1f);
		return new Color(NoteColor.R * a, NoteColor.G * a, NoteColor.B * a, a);
	}

	/// <summary>While the pet wears its headphones, a small note pops out at one ear and then the other.</summary>
	private void StepEarNotes(float dt)
	{
		if (_view is null || _view.Headphones < 0.999f)
		{
			_untilEarNote = 0f;
			return;
		}
		_untilEarNote -= dt;
		if (_untilEarNote > 0f)
		{
			return;
		}
		_untilEarNote = EarNoteInterval;
		int slot = FreeSlot();
		if (slot < 0)
		{
			return;
		}
		_rightEar = !_rightEar;
		_notes[slot] = new Note
		{
			Alive = true,
			Age = 0f,
			Origin = _rightEar ? _view.RightEarPosition : _view.LeftEarPosition,
			Phase = (float)_random.NextDouble() * Mathf.Tau,
			Side = _rightEar ? 1f : -1f,
			Double = _random.Next(4) == 0,
			Ear = true,
		};
	}

	private int FreeSlot()
	{
		for (int i = 0; i < _notes.Length; i++)
		{
			if (!_notes[i].Alive)
			{
				return i;
			}
		}
		return -1;
	}

	private float NextInterval() =>
		BurstInterval.X + (float)_random.NextDouble() * Mathf.Max(0f, BurstInterval.Y - BurstInterval.X);
}
