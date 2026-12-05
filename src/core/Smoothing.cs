using System;
using Godot;

namespace LucioO.Core;

/// <summary>Frame-rate independent smoothing helpers used by all motion code.</summary>
public static class Smoothing
{
	/// <summary>
	/// Moves <paramref name="current"/> toward <paramref name="target"/> so that the result
	/// is the same whether it runs once with dt or twice with dt/2. Plain lerp with a fixed
	/// factor (v = lerp(v, t, 0.1)) would make the pet feel different at 60 vs 144 Hz.
	/// </summary>
	/// <param name="rate">Higher = faster convergence (1/seconds).</param>
	public static float ExpDecay(float current, float target, float rate, float dt)
	{
		return target + (current - target) * MathF.Exp(-rate * dt);
	}

	/// <summary>Same as <see cref="ExpDecay"/> but for angles, always turning the short way round.</summary>
	public static float ExpDecayAngle(float current, float target, float rate, float dt)
	{
		float diff = WrapAngle(target - current);
		return current + diff * (1f - MathF.Exp(-rate * dt));
	}

	/// <summary>Wraps an angle into [-π, π).</summary>
	public static float WrapAngle(float angle)
	{
		return Mathf.PosMod(angle + Mathf.Pi, Mathf.Tau) - Mathf.Pi;
	}

	/// <summary>
	/// One semi-implicit Euler step of a damped spring. Underdamped settings
	/// (damping &lt; 2·√stiffness) overshoot and bounce, which is what squash and lean want.
	/// </summary>
	public static void SpringStep(ref float value, ref float velocity, float target, float stiffness, float damping, float dt)
	{
		velocity += (-(value - target) * stiffness - velocity * damping) * dt;
		value += velocity * dt;
	}
}
