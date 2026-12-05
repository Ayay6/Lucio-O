using System.Collections.Generic;
using Godot;

namespace LucioO.Core;

/// <summary>A rectangle the pet can ride around the outside of, e.g. another app's window (window-local pixels).</summary>
public readonly record struct ObstacleRect(long Id, Rect2 Rect);

/// <summary>
/// One closed loop the pet can ride: the inside of the room (the screen) or the outside of an obstacle.
/// Both use the same <see cref="PerimeterPath"/> geometry. Positions are body centers, so the track is
/// the source rectangle shrunk (room) or grown (obstacle) by the body radius; only the normal's sign differs.
/// </summary>
public sealed class Surface
{
	internal Surface(long id, Rect2 source, Rect2 track, float cornerRadius, bool outside)
	{
		Id = id;
		Source = source;
		Outside = outside;
		Path = new PerimeterPath(track, cornerRadius);
	}

	public long Id { get; }
	/// <summary>The room or window rectangle this surface was built from.</summary>
	public Rect2 Source { get; }
	/// <summary>True for obstacles: the pet rides the outside, so "up" points away from the rectangle.</summary>
	public bool Outside { get; }
	public PerimeterPath Path { get; }
	public Rect2 Track => Path.Rect;

	public SurfacePoint Sample(float s)
	{
		SurfacePoint point = Path.Sample(s);
		return Outside ? point with { Normal = -point.Normal } : point;
	}

	public float Project(Vector2 point) => Path.Project(point);

	internal bool ContainsStrict(Vector2 p, float margin) =>
		p.X > Track.Position.X + margin && p.X < Track.End.X - margin
		&& p.Y > Track.Position.Y + margin && p.Y < Track.End.Y - margin;
}

/// <summary>
/// Everything the pet can ride: the room plus any number of obstacles. Motion code asks this class
/// "did I run into something?" and never needs to know whether a surface is the screen or a window.
/// </summary>
public sealed class SurfaceWorld
{
	public const long RoomId = 0;
	/// <summary>Tolerance so points lying exactly on a track do not flicker between inside and outside.</summary>
	private const float Margin = 0.5f;

	private readonly float _bodyRadius;
	private List<Surface> _obstacles = new();

	public SurfaceWorld(Rect2 room, float bodyRadius, float roomCornerRadius)
	{
		_bodyRadius = bodyRadius;
		Room = new Surface(RoomId, room, room.Grow(-bodyRadius), roomCornerRadius, outside: false);
	}

	public Surface Room { get; }
	public IReadOnlyList<Surface> Obstacles => _obstacles;

	/// <summary>
	/// Replaces the obstacle set. A surface whose rectangle did not change is kept as the same object,
	/// so a rider can tell "my window moved" (new object, same id) from "nothing happened".
	/// </summary>
	public void SetObstacles(IReadOnlyList<ObstacleRect> rects)
	{
		var next = new List<Surface>(rects.Count);
		foreach (ObstacleRect rect in rects)
		{
			if (rect.Id == RoomId || rect.Rect.Size.X <= 0f || rect.Rect.Size.Y <= 0f)
			{
				continue;
			}
			Surface? existing = FindObstacle(rect.Id);
			next.Add(existing is not null && existing.Source == rect.Rect
				? existing
				: new Surface(rect.Id, rect.Rect, rect.Rect.Grow(_bodyRadius), _bodyRadius, outside: true));
		}
		_obstacles = next;
	}

	public Surface? Find(long id) => id == RoomId ? Room : FindObstacle(id);

	/// <summary>
	/// While riding <paramref name="riding"/> from <paramref name="previous"/> to <paramref name="current"/>,
	/// did the pet run into another surface? Leaving the room counts; entering an obstacle counts only when
	/// it was not already inside (a window opened on top of the pet is ignored until the pet leaves it).
	/// </summary>
	public Surface? FindBlocker(Surface riding, Vector2 previous, Vector2 current)
	{
		if (riding != Room && IsOutsideRoom(current))
		{
			return Room;
		}
		foreach (Surface obstacle in _obstacles)
		{
			if (obstacle != riding && obstacle.ContainsStrict(current, Margin) && !obstacle.ContainsStrict(previous, Margin))
			{
				return obstacle;
			}
		}
		return null;
	}

	/// <summary>In flight from <paramref name="previous"/> to <paramref name="current"/>: the surface touched, if any.</summary>
	public Surface? FindContact(Vector2 previous, Vector2 current, Vector2 velocity)
	{
		Rect2 room = Room.Track;
		// Only moving *into* a side counts, otherwise the take-off point would count as a landing.
		bool leavesRoom = (current.X < room.Position.X && velocity.X < 0f)
			|| (current.X > room.End.X && velocity.X > 0f)
			|| (current.Y < room.Position.Y && velocity.Y < 0f)
			|| (current.Y > room.End.Y && velocity.Y > 0f);
		if (leavesRoom)
		{
			return Room;
		}
		foreach (Surface obstacle in _obstacles)
		{
			if (obstacle.ContainsStrict(current, 0f) && !obstacle.ContainsStrict(previous, 0f))
			{
				return obstacle;
			}
		}
		return null;
	}

	/// <summary>
	/// Distance along a horizontal ray to the first wall the pet's center would reach. Used to aim wall-to-wall hops.
	/// The room always bounds the result, so it is finite.
	/// </summary>
	public float CastHorizontal(Vector2 origin, int direction, Surface? ignore)
	{
		Rect2 room = Room.Track;
		float best = direction > 0 ? room.End.X - origin.X : origin.X - room.Position.X;
		foreach (Surface obstacle in _obstacles)
		{
			Rect2 track = obstacle.Track;
			if (obstacle == ignore || origin.Y <= track.Position.Y || origin.Y >= track.End.Y)
			{
				continue;
			}
			float distance = direction > 0 ? track.Position.X - origin.X : origin.X - track.End.X;
			if (distance > 0f && distance < best)
			{
				best = distance;
			}
		}
		return best;
	}

	private bool IsOutsideRoom(Vector2 p)
	{
		Rect2 r = Room.Track;
		return p.X < r.Position.X - Margin || p.X > r.End.X + Margin
			|| p.Y < r.Position.Y - Margin || p.Y > r.End.Y + Margin;
	}

	private Surface? FindObstacle(long id)
	{
		foreach (Surface obstacle in _obstacles)
		{
			if (obstacle.Id == id)
			{
				return obstacle;
			}
		}
		return null;
	}
}
