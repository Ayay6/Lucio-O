using Godot;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class SurfaceWorldTests
{
	private const float BodyRadius = 20f;
	private static readonly Rect2 Room = new(0f, 0f, 2000f, 1000f);
	private static readonly Rect2 WindowRect = new(800f, 300f, 400f, 300f);

	private static SurfaceWorld WorldWithWindow()
	{
		var world = new SurfaceWorld(Room, BodyRadius, 60f);
		world.SetObstacles(new[] { new ObstacleRect(42, WindowRect) });
		return world;
	}

	[Fact]
	public void Obstacle_NormalsPointAwayFromTheWindow()
	{
		Surface window = WorldWithWindow().Find(42)!;
		Assert.True(window.Outside);
		AssertClose(Vector2.Up, NormalAt(window, new Vector2(1000f, 300f)));     // standing on top
		AssertClose(Vector2.Left, NormalAt(window, new Vector2(800f, 450f)));    // its left side
		AssertClose(Vector2.Right, NormalAt(window, new Vector2(1200f, 450f)));  // its right side
		AssertClose(Vector2.Down, NormalAt(window, new Vector2(1000f, 600f)));   // hanging underneath
	}

	[Fact]
	public void Obstacle_TrackKeepsTheBodyOneRadiusAwayFromTheWindow()
	{
		Surface window = WorldWithWindow().Find(42)!;
		SurfacePoint top = window.Sample(window.Project(new Vector2(1000f, 0f)));
		Assert.Equal(300f - BodyRadius, top.Position.Y, 3);
	}

	[Fact]
	public void RidingTheFloorIntoAWindow_IsBlockedByThatWindow()
	{
		var world = new SurfaceWorld(Room, BodyRadius, 60f);
		world.SetObstacles(new[] { new ObstacleRect(7, new Rect2(800f, 600f, 400f, 400f)) });
		float floorY = Room.End.Y - BodyRadius;

		Surface? blocker = world.FindBlocker(world.Room, new Vector2(770f, floorY), new Vector2(790f, floorY));

		Assert.Equal(7, blocker?.Id);
	}

	[Fact]
	public void PetAlreadyInsideAWindow_IsNotBlockedUntilItLeaves()
	{
		SurfaceWorld world = WorldWithWindow();
		Assert.Null(world.FindBlocker(world.Room, new Vector2(1000f, 450f), new Vector2(1001f, 450f)));
	}

	[Fact]
	public void RidingAWindowOffTheScreen_IsBlockedByTheRoom()
	{
		var world = new SurfaceWorld(Room, BodyRadius, 60f);
		world.SetObstacles(new[] { new ObstacleRect(9, new Rect2(-100f, 300f, 400f, 300f)) });
		Surface window = world.Find(9)!;

		Surface? blocker = world.FindBlocker(window, new Vector2(30f, 280f), new Vector2(10f, 280f));

		Assert.Same(world.Room, blocker);
	}

	[Fact]
	public void FlyingIntoAWindow_TouchesIt_ButLeavingOneDoesNot()
	{
		SurfaceWorld world = WorldWithWindow();
		Vector2 outside = new(700f, 450f);
		Vector2 inside = new(790f, 450f);

		Assert.Equal(42, world.FindContact(outside, inside, Vector2.Right)?.Id);
		Assert.Null(world.FindContact(inside, outside, Vector2.Left));
	}

	[Fact]
	public void FlyingOutOfTheRoom_TouchesTheRoom_OnlyWhenMovingOutward()
	{
		SurfaceWorld world = WorldWithWindow();
		Vector2 pastLeftWall = new(BodyRadius - 1f, 500f);
		Assert.Same(world.Room, world.FindContact(new Vector2(40f, 500f), pastLeftWall, Vector2.Left));
		Assert.Null(world.FindContact(pastLeftWall, new Vector2(BodyRadius - 0.5f, 500f), Vector2.Right));
	}

	[Fact]
	public void CastHorizontal_FindsTheNearerOfWindowAndScreenEdge()
	{
		SurfaceWorld world = WorldWithWindow();
		Vector2 onLeftWall = new(BodyRadius, 450f);

		Assert.Equal(800f - BodyRadius - BodyRadius, world.CastHorizontal(onLeftWall, +1, world.Room), 3);
		// Above the window the ray reaches the far screen edge.
		Assert.Equal(Room.End.X - 2f * BodyRadius, world.CastHorizontal(new Vector2(BodyRadius, 100f), +1, world.Room), 3);
	}

	[Fact]
	public void SetObstacles_KeepsUnchangedSurfaces_AndReplacesMovedOnes()
	{
		SurfaceWorld world = WorldWithWindow();
		Surface before = world.Find(42)!;

		world.SetObstacles(new[] { new ObstacleRect(42, WindowRect) });
		Assert.Same(before, world.Find(42));

		world.SetObstacles(new[] { new ObstacleRect(42, new Rect2(WindowRect.Position + new Vector2(50f, 0f), WindowRect.Size)) });
		Assert.NotSame(before, world.Find(42));

		world.SetObstacles(System.Array.Empty<ObstacleRect>());
		Assert.Null(world.Find(42));
	}

	private static Vector2 NormalAt(Surface surface, Vector2 near) => surface.Sample(surface.Project(near)).Normal;

	private static void AssertClose(Vector2 expected, Vector2 actual)
	{
		Assert.True(expected.DistanceTo(actual) < 1e-3f, $"Expected {expected}, got {actual}");
	}
}
