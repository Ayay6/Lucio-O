using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using LucioO.Core;
using LucioO.Pet.Logic;
using LucioO.Platform;

namespace LucioO.Pet.Fx;

/// <summary>
/// The skill's effect on the real desktop: while a cast's waves are showing, every desktop icon the
/// waves sweep over (and that is not hidden behind a window) is carried along the waves' direction and
/// stays where it ends up. Hits are tested each frame against <see cref="FxLayer.TryGetWaveFront"/>,
/// so what gets pushed is exactly what the waves visibly reach, even though they follow the moving
/// speaker. The desktop itself is behind <see cref="DesktopIcons"/>. Does nothing when
/// "Auto arrange icons" is on (explorer would undo it).
/// Nothing here waits on explorer during a frame: a cast's icons are read on a worker thread (the
/// read takes a few milliseconds, more than a frame on a high refresh rate monitor) and slides are
/// played by <see cref="IconSlideAnimator"/> on its own thread; only the final placement of each
/// slide happens here.
/// </summary>
public partial class IconPusher : Node
{
	[Export] public bool Enabled { get; set; } = true;
	/// <summary>How far an icon hit near the speaker is pushed (px); icons hit at the wave's edge move half as far.</summary>
	[Export] public float PushDistance { get; set; } = 120f;
	/// <summary>Speed (green) waves push this many times farther than heal (yellow) waves.</summary>
	[Export] public float SpeedPushMultiplier { get; set; } = 2f;
	[Export] public float SlideDuration { get; set; } = 0.3f;
	/// <summary>Slide steps per second: the monitor's refresh rate up to this cap (each step makes explorer repaint).</summary>
	[Export] public float MaxSlideStepsPerSecond { get; set; } = 120f;
	/// <summary>Slide steps per second when the monitor's refresh rate can't be read.</summary>
	[Export] public float FallbackSlideStepsPerSecond { get; set; } = 60f;
	/// <summary>Wave reach in body radii at which pushes are weakest; matches FxLayer's largest reach.</summary>
	[Export] public float FalloffReach { get; set; } = 3.8f;

	private readonly List<DesktopIcon> _icons = new();
	private readonly List<bool> _hit = new();
	/// <summary>Icons sliding right now, by list index, and where each one lands.</summary>
	private readonly Dictionary<int, Vector2> _sliding = new();
	private PetController? _pet;
	private FxLayer? _fx;
	private DesktopIcons? _desktop;
	/// <summary>A second view of the desktop used only by the worker thread, so no state is shared with <see cref="_desktop"/>.</summary>
	private DesktopIcons? _reader;
	private IconSlideAnimator? _slides;
	/// <summary>The worker's icon read for the latest cast, and the list it fills (untouched here until it finishes).</summary>
	private Task<bool>? _read;
	private List<DesktopIcon> _readIcons = new();
	private List<DesktopIcon> _castIcons = new();
	private Rect2 _screen;
	private float _bodyRadius;
	/// <summary>A cast's icons were read and its waves may still hit some.</summary>
	private bool _sweeping;
	private bool _log;

	public void Bind(PetController pet, FxLayer fx, float bodyRadius, Rect2I screenRect)
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		_pet = pet;
		_fx = fx;
		_bodyRadius = bodyRadius;
		_screen = new Rect2(screenRect.Position, screenRect.Size);
		var ownWindow = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
		float refresh = DisplayServer.ScreenGetRefreshRate(DisplayServer.GetPrimaryScreen());
		_slides = new IconSlideAnimator(IconSlide.StepRate(refresh, MaxSlideStepsPerSecond, FallbackSlideStepsPerSecond));
		_desktop = new DesktopIcons(ownWindow, _slides);
		_reader = new DesktopIcons(ownWindow);
		_log = Array.IndexOf(OS.GetCmdlineUserArgs(), "--debug-icons") >= 0;
		pet.SkillCast += OnSkillCast;
		if (_log)
		{
			bool read = _desktop.CollectVisible(_icons);
			GD.Print($"[icons] desktop read={read} visible={_icons.Count} canMove={_desktop.CanMove} slideSteps/s={IconSlide.StepRate(refresh, MaxSlideStepsPerSecond, FallbackSlideStepsPerSecond)}");
		}
	}

	public override void _ExitTree()
	{
		if (_pet is not null)
		{
			_pet.SkillCast -= OnSkillCast;
		}
		_read?.Wait(500);
		if (_slides is not null)
		{
			_slides.Dispose();
			_slides = null;
			// Quitting mid-slide: put those icons where they were headed rather than half way.
			foreach (KeyValuePair<int, Vector2> slide in _sliding)
			{
				_desktop!.Place(slide.Key, slide.Value);
			}
			_sliding.Clear();
		}
	}

	public override void _Process(double delta)
	{
		if (_desktop is null)
		{
			return;
		}
		if (_read is not null && _read.IsCompleted)
		{
			TakeRead();
		}
		if (_sweeping)
		{
			Sweep();
		}
		FinishSlides();
	}

	private void OnSkillCast(PetMode mode)
	{
		_sweeping = false;
		if (!Enabled || _desktop is null || _reader is null || _read is not null || !_desktop.CanMove)
		{
			return;
		}
		DesktopIcons reader = _reader;
		List<DesktopIcon> into = _readIcons;
		_read = Task.Run(() => reader.CollectVisible(into));
	}

	/// <summary>Takes over a finished worker read and starts sweeping its icons.</summary>
	private void TakeRead()
	{
		bool ok = _read!.Status == TaskStatus.RanToCompletion && _read.Result;
		_read = null;
		// Swap lists: the worker fills one while the sweep reads the other.
		(_castIcons, _readIcons) = (_readIcons, _castIcons);
		if (!ok || !Enabled)
		{
			return;
		}
		_icons.Clear();
		_icons.AddRange(_castIcons);
		_hit.Clear();
		for (int i = 0; i < _icons.Count; i++)
		{
			_hit.Add(false);
		}
		_sweeping = _icons.Count > 0;
	}

	/// <summary>Starts a push for every icon the waves cover this frame.</summary>
	private void Sweep()
	{
		if (_fx is null || !_fx.TryGetWaveFront(out FxLayer.WaveFront front))
		{
			// Waves still waiting for their stagger count as live; only stop when all are gone.
			_sweeping = _fx is not null && _fx.HasWaves;
			return;
		}

		Vector2 origin = front.Origin + _screen.Position;
		float reach = FalloffReach * _bodyRadius;
		float multiplier = front.Mode == PetMode.Speed ? SpeedPushMultiplier : 1f;
		for (int i = 0; i < _icons.Count; i++)
		{
			if (_hit[i])
			{
				continue;
			}
			DesktopIcon icon = _icons[i];
			Vector2 away = icon.Bounds.GetCenter() - origin;
			float distance = away.Length();
			float halfSize = 0.5f * Mathf.Max(icon.Bounds.Size.X, icon.Bounds.Size.Y);
			if (distance > front.Radius + halfSize)
			{
				continue;
			}
			// An icon counts as inside the cone if any part of it is: widen the cone by the icon's angular size.
			float angularHalfSize = distance > halfSize ? Mathf.Asin(halfSize / distance) : Mathf.Pi;
			if (Mathf.Abs(front.Direction.AngleTo(away)) > front.HalfAngle + angularHalfSize)
			{
				continue;
			}

			_hit[i] = true;
			float strength = 1f - 0.5f * Mathf.Min(distance / reach, 1f);
			// The wave carries icons along its travel direction, not radially.
			Vector2 shift = front.Direction * PushDistance * strength * multiplier;
			// Keep the whole icon on screen.
			Vector2 bounds = (icon.Bounds.Position + shift).Clamp(_screen.Position, _screen.End - icon.Bounds.Size);
			shift = bounds - icon.Bounds.Position;
			if (shift.LengthSquared() < 1f || _sliding.ContainsKey(icon.Index)
				|| !_desktop!.StartSlide(icon.Index, icon.Position, icon.Position + shift, SlideDuration))
			{
				continue;
			}
			_sliding[icon.Index] = icon.Position + shift;
			if (_log)
			{
				GD.Print($"[icons] push #{icon.Index} at {icon.Bounds.GetCenter()} by {shift}");
			}
		}
	}

	/// <summary>Places every icon whose slide just ended, through explorer's own view so the new spot sticks.</summary>
	private void FinishSlides()
	{
		while (_slides is not null && _slides.TryTakeFinished(out int index))
		{
			if (!_sliding.Remove(index, out Vector2 to))
			{
				continue;
			}
			_desktop!.Place(index, to);
			if (_log)
			{
				GD.Print($"[icons] placed #{index} at {to}, explorer says {_desktop.ShellPosition(index)}");
			}
		}
	}
}
