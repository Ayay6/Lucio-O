using System;
using Godot;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class PerimeterPathTests
{
	private static readonly Rect2 Arena = new(10f, 20f, 1000f, 600f);
	private const float Radius = 50f;
	private static readonly PerimeterPath Path = new(Arena, Radius);

	[Fact]
	public void Length_IsStraightEdgesPlusOneFullCircle()
	{
		float expected = 2f * (1000f - 2f * Radius) + 2f * (600f - 2f * Radius) + Mathf.Tau * Radius;
		Assert.Equal(expected, Path.Length, 2);
	}

	[Fact]
	public void Start_IsLeftEndOfTopEdge_MovingRight_WithUpPointingDown()
	{
		SurfacePoint p = Path.Sample(0f);
		AssertClose(new Vector2(10f + Radius, 20f), p.Position);
		AssertClose(Vector2.Right, p.Tangent);
		AssertClose(Vector2.Down, p.Normal);
	}

	[Fact]
	public void EveryEdge_HasNormalPointingIntoTheRoom()
	{
		AssertClose(Vector2.Down, NormalAt(new Vector2(500f, 20f)));     // ceiling
		AssertClose(Vector2.Left, NormalAt(new Vector2(1010f, 300f)));   // right wall
		AssertClose(Vector2.Up, NormalAt(new Vector2(500f, 620f)));      // floor
		AssertClose(Vector2.Right, NormalAt(new Vector2(10f, 300f)));    // left wall
	}

	[Fact]
	public void Path_IsContinuous_IncludingCornersAndWrap()
	{
		const float step = 0.5f;
		SurfacePoint previous = Path.Sample(-step);
		for (float s = 0f; s <= Path.Length + step; s += step)
		{
			SurfacePoint current = Path.Sample(s);
			Assert.True(previous.Position.DistanceTo(current.Position) <= step + 1e-2f, $"Position jump at s={s}");
			Assert.True(previous.Normal.DistanceTo(current.Normal) < 0.05f, $"Normal jump at s={s}");
			previous = current;
		}
	}

	[Fact]
	public void TangentAndNormal_AreUnitAndPerpendicular_Everywhere()
	{
		for (float s = 0f; s < Path.Length; s += 7.3f)
		{
			SurfacePoint p = Path.Sample(s);
			Assert.Equal(1f, p.Tangent.Length(), 3);
			Assert.Equal(1f, p.Normal.Length(), 3);
			Assert.Equal(0f, p.Tangent.Dot(p.Normal), 3);
		}
	}

	[Fact]
	public void Sample_WrapsNegativeAndOversizedCoordinates()
	{
		AssertClose(Path.Sample(100f).Position, Path.Sample(100f + Path.Length).Position);
		AssertClose(Path.Sample(Path.Length - 100f).Position, Path.Sample(-100f).Position);
	}

	[Fact]
	public void Project_InvertsSample()
	{
		for (float s = 0f; s < Path.Length; s += 11.1f)
		{
			float projected = Path.Project(Path.Sample(s).Position);
			float error = MathF.Min(MathF.Abs(projected - s), Path.Length - MathF.Abs(projected - s));
			Assert.True(error < 0.05f, $"s={s} projected to {projected}");
		}
	}

	[Fact]
	public void Project_OfARoomCornerPoint_LandsOnThatCornerArc()
	{
		Vector2 bottomRightCorner = Arena.End;
		SurfacePoint p = Path.Sample(Path.Project(bottomRightCorner));
		Assert.Equal(3, p.Segment);
	}

	[Fact]
	public void Constructor_RejectsCornerRadiusThatDoesNotFit()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new PerimeterPath(Arena, 301f));
		Assert.Throws<ArgumentOutOfRangeException>(() => new PerimeterPath(Arena, 0f));
	}

	private static Vector2 NormalAt(Vector2 point) => Path.Sample(Path.Project(point)).Normal;

	private static void AssertClose(Vector2 expected, Vector2 actual)
	{
		Assert.True(expected.DistanceTo(actual) < 1e-3f, $"Expected {expected}, got {actual}");
	}
}
