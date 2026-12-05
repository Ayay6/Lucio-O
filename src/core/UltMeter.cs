namespace LucioO.Core;

/// <summary>
/// The ultimate's charge. It fills while the pet rides a surface (riding time, not distance) and,
/// once full, winds up briefly (the speaker flashes) and fires. Pure state, advanced by the caller each
/// physics tick, so the timing rules are unit tested without the engine.
/// </summary>
public sealed class UltMeter
{
	/// <summary>0 = empty, 1 = full.</summary>
	public float Charge { get; private set; }

	/// <summary>Seconds of wind-up left; 0 when not winding up.</summary>
	public float WindUpLeft { get; private set; }

	public bool IsFull => Charge >= 1f;

	public bool IsWindingUp => WindUpLeft > 0f;

	/// <summary>
	/// Advances by <paramref name="dt"/> seconds. Returns true on the tick the ultimate fires; the charge
	/// is then empty again.
	/// </summary>
	/// <param name="charging">Riding a surface and not resting: only then does the charge fill.</param>
	/// <param name="canRelease">
	/// Free to fire (not held, not resting). A wind-up pauses while this is false and carries on after,
	/// so being picked up mid-flash delays the ultimate rather than losing it.
	/// </param>
	/// <param name="autoRelease">Fire on its own when full. When off, a full meter just waits.</param>
	/// <param name="secondsToFull">Riding time from empty to full.</param>
	/// <param name="windUpSeconds">How long the warning flash lasts before firing (0 = fire at once).</param>
	public bool Step(float dt, bool charging, bool canRelease, bool autoRelease, float secondsToFull, float windUpSeconds)
	{
		if (IsWindingUp)
		{
			if (!canRelease)
			{
				return false;
			}
			WindUpLeft -= dt;
			if (WindUpLeft > 0f)
			{
				return false;
			}
			return Fire();
		}

		if (charging && !IsFull)
		{
			Charge = secondsToFull > 0f ? System.Math.Min(1f, Charge + dt / secondsToFull) : 1f;
		}

		if (IsFull && autoRelease && canRelease)
		{
			if (windUpSeconds <= 0f)
			{
				return Fire();
			}
			WindUpLeft = windUpSeconds;
		}
		return false;
	}

	/// <summary>0 while not winding up, rising to 1 at the moment of firing.</summary>
	public float WindUpProgress(float windUpSeconds) =>
		IsWindingUp && windUpSeconds > 0f ? 1f - WindUpLeft / windUpSeconds : 0f;

	private bool Fire()
	{
		Charge = 0f;
		WindUpLeft = 0f;
		return true;
	}
}
