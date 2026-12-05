using Godot;

namespace LucioO.Ui;

/// <summary>
/// The tray icon: a small original frog face drawn pixel by pixel at startup, in the same palette as
/// FrogView, so the repo needs no icon file. Shapes are signed-distance discs with one pixel of
/// anti-aliasing; all sizes are fractions of the icon size.
/// </summary>
public static class FrogIcon
{
	private static readonly Color Outline = new(0.22f, 0.36f, 0.2f);
	private static readonly Color Skin = new(0.55f, 0.79f, 0.42f);
	private static readonly Color SkinLight = new(0.72f, 0.89f, 0.58f);
	private static readonly Color Belly = new(0.96f, 0.94f, 0.8f);
	private static readonly Color EyeWhite = new(0.86f, 0.96f, 0.92f);
	private static readonly Color Iris = new(0.2f, 0.33f, 0.6f);
	private static readonly Color Cheek = new(1f, 0.7f, 0.56f);
	private static readonly Color Mouth = new(0.55f, 0.22f, 0.26f);

	public static ImageTexture Create(int size)
	{
		var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float s = size;
		Vector2 head = new(0.5f * s, 0.6f * s);
		Vector2 headRadii = new(0.44f * s, 0.34f * s);
		Vector2 leftEye = new(0.3f * s, 0.32f * s);
		Vector2 rightEye = new(0.7f * s, 0.32f * s);
		float eyeRadius = 0.17f * s;
		float outline = Mathf.Max(1.5f, 0.05f * s);

		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				var p = new Vector2(x + 0.5f, y + 0.5f);
				var color = new Color(0, 0, 0, 0);

				float headD = Ellipse(p, head, headRadii);
				float eyesD = Mathf.Min(Disc(p, leftEye, eyeRadius), Disc(p, rightEye, eyeRadius));
				float bodyD = Mathf.Min(headD, eyesD);
				color = Over(color, Outline, Coverage(bodyD - outline));
				color = Over(color, Skin, Coverage(bodyD));
				color = Over(color, SkinLight, Coverage(Ellipse(p, head - new Vector2(0, 0.1f * s), headRadii * new Vector2(0.7f, 0.45f))));
				color = Over(color, Belly, Coverage(Ellipse(p, head + new Vector2(0, 0.17f * s), new Vector2(0.24f * s, 0.12f * s))));

				foreach (Vector2 eye in new[] { leftEye, rightEye })
				{
					color = Over(color, EyeWhite, Coverage(Disc(p, eye, 0.11f * s)));
					color = Over(color, Iris, Coverage(Disc(p, eye + new Vector2(0, 0.02f * s), 0.065f * s)));
					color = Over(color, Colors.White, Coverage(Disc(p, eye + new Vector2(-0.025f * s, -0.015f * s), 0.025f * s)));
				}

				color = Over(color, Cheek, 0.8f * Coverage(Disc(p, new Vector2(0.2f * s, 0.62f * s), 0.06f * s)));
				color = Over(color, Cheek, 0.8f * Coverage(Disc(p, new Vector2(0.8f * s, 0.62f * s), 0.06f * s)));

				// The smile: a thin ring, lower half only.
				Vector2 smileCenter = new(0.5f * s, 0.52f * s);
				float ring = Mathf.Abs(p.DistanceTo(smileCenter) - 0.16f * s) - 0.022f * s;
				if (p.Y > smileCenter.Y + 0.04f * s)
				{
					color = Over(color, Mouth, Coverage(ring));
				}

				image.SetPixel(x, y, color);
			}
		}
		return ImageTexture.CreateFromImage(image);
	}

	private static float Disc(Vector2 p, Vector2 center, float radius) => p.DistanceTo(center) - radius;

	/// <summary>Approximate distance to an ellipse: exact enough for one pixel of anti-aliasing.</summary>
	private static float Ellipse(Vector2 p, Vector2 center, Vector2 radii)
	{
		Vector2 q = (p - center) / radii;
		float k = q.Length();
		return (k - 1f) * Mathf.Min(radii.X, radii.Y);
	}

	private static float Coverage(float distance) => Mathf.Clamp(0.5f - distance, 0f, 1f);

	private static Color Over(Color under, Color over, float alpha)
	{
		if (alpha <= 0f)
		{
			return under;
		}
		float outA = alpha + under.A * (1f - alpha);
		Color mixed = (over * alpha + under * under.A * (1f - alpha)) / Mathf.Max(outA, 1e-5f);
		mixed.A = outA;
		return mixed;
	}
}
