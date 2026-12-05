using System;
using Godot;

namespace LucioO.Core;

/// <summary>A point on the path: where the pet's center is, which way is "forward", which way is "up".</summary>
/// <param name="Tangent">Unit direction of increasing s (clockwise on screen).</param>
/// <param name="Normal">Unit direction pointing into the room, i.e. the pet's "up".</param>
/// <param name="Segment">0,2,4,6 = top, right, bottom, left edges; odd = the corner arc after that edge.</param>
public readonly record struct SurfacePoint(Vector2 Position, Vector2 Tangent, Vector2 Normal, int Segment);

/// <summary>
/// The inside of a rectangle as one closed loop with rounded corners, addressed by a single
/// coordinate s ∈ [0, Length). Rounded corners keep position, tangent and normal continuous,
/// so riding through a corner needs no special case.
/// s = 0 is the left end of the top edge; s increases clockwise on screen (y points down).
/// </summary>
public sealed class PerimeterPath
{
	private const int SegmentCount = 8;
	private readonly float[] _starts = new float[SegmentCount];
	private readonly float[] _lengths = new float[SegmentCount];

	public Rect2 Rect { get; }
	public float CornerRadius { get; }
	public float Length { get; }

	public PerimeterPath(Rect2 rect, float cornerRadius)
	{
		if (cornerRadius <= 0f || cornerRadius * 2f > Mathf.Min(rect.Size.X, rect.Size.Y))
		{
			throw new ArgumentOutOfRangeException(nameof(cornerRadius),
				$"Corner radius {cornerRadius} must be > 0 and fit inside {rect.Size}.");
		}

		Rect = rect;
		CornerRadius = cornerRadius;

		float arc = cornerRadius * Mathf.Pi / 2f;
		float horizontal = rect.Size.X - 2f * cornerRadius;
		float vertical = rect.Size.Y - 2f * cornerRadius;
		float[] lengths = { horizontal, arc, vertical, arc, horizontal, arc, vertical, arc };

		float total = 0f;
		for (int i = 0; i < SegmentCount; i++)
		{
			_starts[i] = total;
			_lengths[i] = lengths[i];
			total += lengths[i];
		}
		Length = total;
	}

	public float Wrap(float s) => Mathf.PosMod(s, Length);

	public SurfacePoint Sample(float s)
	{
		s = Wrap(s);
		int segment = SegmentCount - 1;
		for (int i = 0; i < SegmentCount; i++)
		{
			if (s < _starts[i] + _lengths[i])
			{
				segment = i;
				break;
			}
		}

		float along = Mathf.Min(s - _starts[segment], _lengths[segment]);
		int side = segment / 2;

		if (segment % 2 == 0)
		{
			Vector2 tangent = SideTangent(side);
			return new SurfacePoint(EdgeStart(side) + tangent * along, tangent, -Outward(side), segment);
		}

		float angle = OutwardAngle(side) + along / CornerRadius;
		var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
		return new SurfacePoint(
			CornerCenter(side) + radial * CornerRadius,
			new Vector2(-radial.Y, radial.X),
			-radial,
			segment);
	}

	/// <summary>The s of the path point closest to <paramref name="point"/>. Used to land and to snap after a drag.</summary>
	public float Project(Vector2 point)
	{
		float bestS = 0f;
		float bestDistance = float.PositiveInfinity;

		for (int segment = 0; segment < SegmentCount; segment++)
		{
			int side = segment / 2;
			float along;
			Vector2 closest;

			if (segment % 2 == 0)
			{
				Vector2 start = EdgeStart(side);
				Vector2 tangent = SideTangent(side);
				along = Mathf.Clamp((point - start).Dot(tangent), 0f, _lengths[segment]);
				closest = start + tangent * along;
			}
			else
			{
				Vector2 center = CornerCenter(side);
				Vector2 offset = point - center;
				float relative = offset.LengthSquared() < 1e-12f
					? Mathf.Pi / 4f
					: Mathf.PosMod(offset.Angle() - OutwardAngle(side), Mathf.Tau);
				if (relative > Mathf.Pi / 2f)
				{
					// Outside the quarter arc: the nearest arc point is whichever end is angularly closer.
					relative = relative < Mathf.Pi * 1.25f ? Mathf.Pi / 2f : 0f;
				}
				along = relative * CornerRadius;
				float angle = OutwardAngle(side) + relative;
				closest = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * CornerRadius;
			}

			float distance = point.DistanceSquaredTo(closest);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				bestS = _starts[segment] + along;
			}
		}

		return Wrap(bestS);
	}

	// Side k: 0 top, 1 right, 2 bottom, 3 left. Its outward direction is at angle -90° + 90°·k.
	private static float OutwardAngle(int side) => -Mathf.Pi / 2f + side * Mathf.Pi / 2f;

	private static Vector2 Outward(int side)
	{
		float a = OutwardAngle(side);
		return new Vector2(Mathf.Round(Mathf.Cos(a)), Mathf.Round(Mathf.Sin(a)));
	}

	private static Vector2 SideTangent(int side)
	{
		Vector2 outward = Outward(side);
		return new Vector2(-outward.Y, outward.X);
	}

	/// <summary>Center of the corner arc that follows side k (0 = top-right, then clockwise).</summary>
	private Vector2 CornerCenter(int side)
	{
		float r = CornerRadius;
		Vector2 min = Rect.Position;
		Vector2 max = Rect.End;
		return side switch
		{
			0 => new Vector2(max.X - r, min.Y + r),
			1 => new Vector2(max.X - r, max.Y - r),
			2 => new Vector2(min.X + r, max.Y - r),
			_ => new Vector2(min.X + r, min.Y + r),
		};
	}

	private Vector2 EdgeStart(int side) => CornerCenter((side + 3) % 4) + Outward(side) * CornerRadius;
}
