using System;
using System.Collections.Generic;
using System.IO;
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

	/// <summary>A skill wave started pushing icons. Argument: how many (Main feeds it to the ultimate's charge).</summary>
	public event Action<int>? IconsPushed;
	/// <summary>
	/// The shielded icons' rectangles (window-local) whenever the set changes; the window swallows clicks
	/// there so a shielded icon cannot be dragged. Empty when no shield is up.
	/// </summary>
	public event Action<IReadOnlyList<Rect2>>? ShieldRectsChanged;
	/// <summary>How far an icon hit near the speaker is pushed (px); icons hit at the wave's edge move half as far.</summary>
	[Export] public float PushDistance { get; set; } = 120f;
	/// <summary>Speed (green) waves push this many times farther than heal (yellow) waves.</summary>
	[Export] public float SpeedPushMultiplier { get; set; } = 2f;
	[Export] public float SlideDuration { get; set; } = 0.3f;
	/// <summary>Slide steps per second: the monitor's refresh rate up to this cap (each step makes explorer repaint).</summary>
	[Export] public float MaxSlideStepsPerSecond { get; set; } = 120f;
	/// <summary>Slide steps per second when the monitor's refresh rate can't be read.</summary>
	[Export] public float FallbackSlideStepsPerSecond { get; set; } = 60f;
	/// <summary>
	/// Cap on slide steps per second for all sliding icons together: each step makes explorer repaint the
	/// desktop, so a push of many icons at once moves each in coarser steps rather than swamping explorer.
	/// </summary>
	[Export] public float MaxSlideMessagesPerSecond { get; set; } = 1000f;
	/// <summary>
	/// At most this many finished slides are placed through the shell view per frame. Each placement is a
	/// few synchronous calls into explorer; when many icons land together the rest wait a frame or two.
	/// </summary>
	[Export] public int MaxPlacementsPerFrame { get; set; } = 4;
	/// <summary>Wave reach in body radii at which pushes are weakest; matches FxLayer's largest reach.</summary>
	[Export] public float FalloffReach { get; set; } = 3.8f;
	/// <summary>How far the ultimate's sound barrier pushes every icon it reaches (px), straight away from its origin.</summary>
	[Export] public float UltPushDistance { get; set; } = 360f;
	/// <summary>The barrier's slide is slower than a skill's, so the shove reads as heavier.</summary>
	[Export] public float UltSlideDuration { get; set; } = 0.45f;
	/// <summary>
	/// The ultimate pushes only this many icons, the nearest to the pet (0 = all). Every push is a re-layout
	/// for explorer; all 38 icons at once kept it busy for 15 s and stalled the pet for 2.
	/// </summary>
	[Export] public int UltMaxIcons { get; set; } = 12;
	/// <summary>How long an icon the barrier pushed wears its shield and stays locked where it landed (s).</summary>
	[Export] public float ShieldSeconds { get; set; } = 5f;
	/// <summary>How often shielded icons are checked for having been dragged away (s).</summary>
	[Export] public float ShieldCheckInterval { get; set; } = 0.1f;
	/// <summary>A shielded icon farther than this (px) from its spot counts as moved and is put back.</summary>
	[Export] public float ShieldTolerance { get; set; } = 3f;
	/// <summary>Shield look: a faint halo. Fill inside the bubble, its thin rim, and the soft glow around the rim (alpha 0-1).</summary>
	[Export] public float ShieldFillAlpha { get; set; } = 0.03f;
	[Export] public float ShieldRingAlpha { get; set; } = 0.22f;
	[Export] public float ShieldGlowAlpha { get; set; } = 0.06f;
	/// <summary>A push that would land on another icon is shortened in steps of this many px until it does not.</summary>
	[Export] public float PushRoomStep { get; set; } = 8f;
	/// <summary>Startup snapshots other than each day's first are deleted after this many days.</summary>
	[Export] public int SnapshotKeepDays { get; set; } = 14;
	/// <summary>A pushed icon still counts as where the pet left it within this many pixels (explorer may nudge it).</summary>
	[Export] public int UndoTolerance { get; set; } = 2;

	/// <summary>Folder (under the Godot user data dir) that holds the startup layout snapshots.</summary>
	public const string SnapshotFolder = "icon-snapshots";

	/// <summary>Absolute path of the snapshot folder.</summary>
	public static string SnapshotDirectory => Path.GetFullPath(Path.Combine(OS.GetUserDataDir(), SnapshotFolder));

	private readonly List<DesktopIcon> _icons = new();
	private readonly List<bool> _hit = new();
	/// <summary>The icons' bounds for picking the ultimate's nearest ones; kept so the pick does not allocate a list.</summary>
	private readonly List<Rect2> _barrierBounds = new();
	/// <summary>Where each read icon is or is being pushed to, so a push never lands on another icon.</summary>
	private readonly List<Rect2> _occupied = new();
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
	/// <summary>A restore happened while <see cref="_read"/> was running: its positions are stale, so it is not swept.</summary>
	private bool _dropRead;
	private Rect2 _screen;
	private float _bodyRadius;
	/// <summary>A cast's icons were read and its waves may still hit some.</summary>
	private bool _sweeping;
	/// <summary>Same for the ultimate's ring; while it runs, skill casts do not push.</summary>
	private bool _barrierSweeping;
	/// <summary>What the pending read is for: the ultimate's ring, or a skill's waves.</summary>
	private bool _readForBarrier;
	private readonly IconShields _shields = new();
	/// <summary>Barrier slides under way: the icon gets a shield with these bounds when it lands.</summary>
	private readonly Dictionary<int, Rect2> _shieldOnLanding = new();
	private ShieldLayer? _shieldLayer;
	/// <summary>The window below the user's apps the shields draw in (user request: apps may cover them).</summary>
	private DesktopUnderlay? _underlay;
	private float _untilShieldCheck;
	/// <summary>Its own view of the desktop for the shield checks, which run on a worker like the cast reads.</summary>
	private DesktopIcons? _guardReader;
	private Task<bool>? _guardRead;
	private readonly List<int> _guardIndices = new();
	private readonly List<DesktopIcon> _guardIcons = new();
	/// <summary>
	/// Where each shielded icon actually came to rest, as first read back from explorer. A shield locks
	/// the icon there, not at the push's target: with "Align icons to grid" explorer snaps a placed icon to
	/// a grid cell, so comparing with the target saw every shielded icon as dragged and kept re-placing it
	/// (each re-place could snap it to another cell, and the lag lasted the whole shield).
	/// </summary>
	private readonly Dictionary<int, Vector2> _shieldAnchors = new();
	/// <summary>Shields were added or cleared since <see cref="ShieldRectsChanged"/> last fired.</summary>
	private bool _shieldsDirty;
	private bool _auditButtonDown;
	private readonly List<Rect2> _shieldRects = new();
	private bool _log;
	/// <summary>
	/// Set only once this run's desktop layout is safely on disk. Until then nothing is pushed, and if the
	/// snapshot fails nothing is pushed for the whole run: the user must always be able to put icons back.
	/// </summary>
	private bool _snapshotSaved;
	/// <summary>This run's startup layout, kept so <see cref="UndoPushes"/> can put pushed icons back.</summary>
	private IconSnapshot? _startup;
	/// <summary>Every icon the pet pushed this run (by shell id) and where it last put it, in view coordinates.</summary>
	private readonly Dictionary<string, IconPlacement> _pushedTo = new(StringComparer.OrdinalIgnoreCase);

	public void Bind(PetController pet, FxLayer fx, DesktopUnderlay underlay, float bodyRadius, Rect2I screenRect, Vector2I nativeOffset)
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
		float stepRate = IconSlide.StepRate(refresh, MaxSlideStepsPerSecond, FallbackSlideStepsPerSecond);
		_slides = new IconSlideAnimator(stepRate, MaxSlideMessagesPerSecond);
		_desktop = new DesktopIcons(ownWindow, nativeOffset, _slides);
		_reader = new DesktopIcons(ownWindow, nativeOffset);
		_guardReader = new DesktopIcons(ownWindow, nativeOffset);
		_log = Array.IndexOf(OS.GetCmdlineUserArgs(), "--debug-icons") >= 0;
		_snapshotSaved = SaveSnapshot(_desktop);
		pet.SkillCast += OnSkillCast;
		pet.UltCast += OnUltCast;
		_shieldLayer = new ShieldLayer
		{
			Name = "Shields",
			Duration = ShieldSeconds,
			FillAlpha = ShieldFillAlpha,
			RingAlpha = ShieldRingAlpha,
			GlowAlpha = ShieldGlowAlpha,
		};
		_underlay = underlay;
		underlay.Host.AddChild(_shieldLayer);
		_shieldLayer.Bind(_shields, _screen.Position);
		if (_log)
		{
			bool read = _desktop.CollectVisible(_icons);
			int all = _icons.Count;
			_icons.RemoveAll(icon => !_screen.HasPoint(icon.Bounds.GetCenter()));
			GD.Print($"[icons] desktop read={read} visible={all} onPrimary={_icons.Count} canMove={_desktop.CanMove} screen={_screen} nativeOffset={nativeOffset} slideSteps/s={stepRate}");
			foreach (DesktopIcon icon in _icons)
			{
				GD.Print($"[icons]   #{icon.Index} bounds={icon.Bounds}");
			}
		}
	}

	public override void _ExitTree()
	{
		if (_pet is not null)
		{
			_pet.SkillCast -= OnSkillCast;
			_pet.UltCast -= OnUltCast;
		}
		_read?.Wait(500);
		_guardRead?.Wait(500);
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
		if (_barrierSweeping)
		{
			SweepBarrier();
		}
		else if (_sweeping)
		{
			Sweep();
		}
		FinishSlides();
		GuardShields((float)delta);
		LogButton();
	}

	/// <summary>
	/// Ages the shields and puts any shielded icon that was dragged away back on its spot. The positions
	/// are read on a worker (one cross-process read per shielded icon); this frame only compares and, rarely,
	/// places an icon back.
	/// </summary>
	private void GuardShields(float dt)
	{
		PublishShieldRects();
		_underlay?.SetActive(_shields.Any);
		if (_guardRead is not null && _guardRead.IsCompleted)
		{
			bool ok = _guardRead.Status == TaskStatus.RanToCompletion && _guardRead.Result;
			_guardRead = null;
			if (ok && Enabled && !DesktopWindow.LeftButtonDown())
			{
				PutBackMovedShields();
			}
		}
		if (!_shields.Any)
		{
			return;
		}
		int before = _shields.Items.Count;
		_shields.Step(dt, ShieldSeconds);
		_shieldsDirty |= _shields.Items.Count != before;
		if (!_shields.Any)
		{
			_shieldAnchors.Clear();
		}
		_untilShieldCheck -= dt;
		if (_untilShieldCheck > 0f || !Enabled || _guardRead is not null || _guardReader is null)
		{
			return;
		}
		_untilShieldCheck = ShieldCheckInterval;
		_guardIndices.Clear();
		foreach (IconShields.Shield shield in _shields.Items)
		{
			if (!_sliding.ContainsKey(shield.Index))
			{
				_guardIndices.Add(shield.Index);
			}
		}
		if (_guardIndices.Count == 0)
		{
			return;
		}
		DesktopIcons reader = _guardReader;
		_guardRead = Task.Run(() => reader.ReadIcons(_guardIndices, _guardIcons));
	}

	/// <summary>
	/// Debug only (--debug-icons): prints each press and release of the left button with the time, to line
	/// up icons jumping with the user's own drags. (A per-icon comparison with explorer's record ran here in
	/// one test build; it found no difference and its synchronous calls into explorer cost the pet frames.)
	/// </summary>
	private void LogButton()
	{
		if (!_log)
		{
			return;
		}
		bool down = DesktopWindow.LeftButtonDown();
		if (down != _auditButtonDown)
		{
			_auditButtonDown = down;
			GD.Print($"[icons] {Time.GetTimeStringFromSystem()} left button {(down ? "down" : "up")}");
		}
	}

	private void PublishShieldRects()
	{
		if (!_shieldsDirty)
		{
			return;
		}
		_shieldsDirty = false;
		_shieldRects.Clear();
		foreach (IconShields.Shield shield in _shields.Items)
		{
			_shieldRects.Add(new Rect2(shield.Bounds.Position - _screen.Position, shield.Bounds.Size));
		}
		ShieldRectsChanged?.Invoke(_shieldRects);
	}

	private void PutBackMovedShields()
	{
		foreach (DesktopIcon icon in _guardIcons)
		{
			// Shields may have expired or been cleared (restore) while the read ran.
			if (!_shields.IsShielded(icon.Index) || _sliding.ContainsKey(icon.Index))
			{
				continue;
			}
			if (!_shieldAnchors.TryGetValue(icon.Index, out Vector2 anchor))
			{
				_shieldAnchors[icon.Index] = icon.Position;
				continue;
			}
			if (!IconShields.IsMoved(icon.Position, anchor, ShieldTolerance))
			{
				continue;
			}
			_desktop!.Place(icon.Index, anchor);
			if (_log)
			{
				GD.Print($"[icons] shield #{icon.Index}: moved to {icon.Position}, put back at {anchor}");
			}
		}
	}

	/// <summary>
	/// Puts the desktop back as <paramref name="snapshot"/> recorded it. Pushes still sliding are dropped
	/// first, or their last step would move an icon away again right after the restore; a cast's icon read
	/// still running is dropped too, since it holds the positions from before the restore.
	/// </summary>
	public (int Placed, int Missing)? Restore(IconSnapshot snapshot)
	{
		if (_desktop is null)
		{
			return null;
		}
		_slides?.CancelAll();
		_sliding.Clear();
		_sweeping = false;
		_barrierSweeping = false;
		// A shield would put its icon straight back where the ultimate pushed it.
		_shields.Clear();
		_shieldsDirty = true;
		_shieldOnLanding.Clear();
		_dropRead = _read is not null;
		return _desktop.Restore(snapshot);
	}

	/// <summary>
	/// Puts back the icons the pet pushed this run, to where this run's startup snapshot has them, unless
	/// the user has moved them since (see <see cref="PushUndo"/>). Pushes still sliding are finished first so
	/// they count too. Returns how many icons were put back, or null if the desktop could not be read.
	/// </summary>
	public int? UndoPushes()
	{
		if (_desktop is null || _startup is null)
		{
			return null;
		}
		// Stop the animator first so no later step moves an icon after it is put back.
		_slides?.CancelAll();
		foreach (KeyValuePair<int, Vector2> slide in _sliding)
		{
			PlaceAndRecord(slide.Key, slide.Value);
		}
		_sliding.Clear();
		_sweeping = false;
		_barrierSweeping = false;
		// A shield would put its icon straight back where the ultimate pushed it.
		_shields.Clear();
		_shieldsDirty = true;
		_shieldOnLanding.Clear();
		_dropRead = _read is not null;
		if (_pushedTo.Count == 0)
		{
			return 0;
		}
		var current = new List<IconPlacement>();
		if (!_desktop.TryReadLayout(current))
		{
			return null;
		}
		List<IconPlacement> plan = PushUndo.Plan(_startup, current, _pushedTo, UndoTolerance);
		if (plan.Count == 0)
		{
			return 0;
		}
		(int Placed, int Missing)? result = _desktop.Restore(new IconSnapshot(_startup.TakenAt, plan));
		if (result is { } r)
		{
			_pushedTo.Clear();
			return r.Placed;
		}
		return null;
	}

	private void OnSkillCast(PetMode mode)
	{
		if (_barrierSweeping)
		{
			// The ring owns the icon list until it has crossed the screen.
			return;
		}
		_sweeping = false;
		RequestRead(forBarrier: false);
	}

	private void OnUltCast(PetMode mode)
	{
		if (_shieldLayer is not null && _fx is not null)
		{
			// The shields this ultimate leaves wear its ring's color.
			_shieldLayer.Color = _fx.ModeColor(mode);
		}
		_sweeping = false;
		RequestRead(forBarrier: true);
	}

	/// <summary>Starts reading the icons on the worker; a read already under way is reused (the ultimate wins).</summary>
	private void RequestRead(bool forBarrier)
	{
		if (!Enabled || !_snapshotSaved || _desktop is null || _reader is null || !_desktop.CanMove)
		{
			return;
		}
		if (_read is not null)
		{
			_readForBarrier |= forBarrier;
			return;
		}
		_readForBarrier = forBarrier;
		DesktopIcons reader = _reader;
		List<DesktopIcon> into = _readIcons;
		_read = Task.Run(() => reader.CollectVisible(into));
	}

	/// <summary>Takes over a finished worker read and starts the skill sweep or the barrier with it.</summary>
	private void TakeRead()
	{
		bool ok = _read!.Status == TaskStatus.RanToCompletion && _read.Result && !_dropRead;
		_read = null;
		_dropRead = false;
		// Swap lists: the worker fills one while the sweep reads the other.
		(_castIcons, _readIcons) = (_readIcons, _castIcons);
		if (!ok || !Enabled || (_barrierSweeping && !_readForBarrier))
		{
			return;
		}
		_icons.Clear();
		// Phase 1 is primary-monitor only: icons on other monitors are never pushed (the clamp in Sweep
		// would otherwise pull them onto the primary one).
		foreach (DesktopIcon icon in _castIcons)
		{
			if (_screen.HasPoint(icon.Bounds.GetCenter()))
			{
				_icons.Add(icon);
			}
		}
		_hit.Clear();
		_occupied.Clear();
		for (int i = 0; i < _icons.Count; i++)
		{
			_hit.Add(false);
			_occupied.Add(_icons[i].Bounds);
		}
		bool any = _icons.Count > 0;
		if (_readForBarrier)
		{
			_sweeping = false;
			_barrierSweeping = any;
			if (any && _fx is not null && _fx.TryGetBarrier(out Vector2 localOrigin, out _))
			{
				_barrierBounds.Clear();
				foreach (DesktopIcon icon in _icons)
				{
					_barrierBounds.Add(icon.Bounds);
				}
				SoundBarrier.SkipAllButNearest(localOrigin + _screen.Position, _barrierBounds, UltMaxIcons, _hit);
			}
			if (_log)
			{
				GD.Print($"[icons] ultimate: {_icons.Count} icons on screen, pushing up to {UltMaxIcons}");
			}
		}
		else
		{
			_sweeping = any;
		}
	}

	/// <summary>Pushes every icon the ultimate's ring has reached, straight away from where it started.</summary>
	private void SweepBarrier()
	{
		if (_fx is null || !_fx.TryGetBarrier(out Vector2 localOrigin, out float radius))
		{
			_barrierSweeping = false;
			return;
		}
		Vector2 origin = localOrigin + _screen.Position;
		for (int i = 0; i < _icons.Count; i++)
		{
			DesktopIcon icon = _icons[i];
			if (_hit[i] || !SoundBarrier.Reaches(origin, radius, icon.Bounds))
			{
				continue;
			}
			_hit[i] = true;
			Vector2 shift = PushRoom.Fit(icon.Bounds, SoundBarrier.Shift(origin, icon.Bounds, UltPushDistance, _screen), _occupied, i, PushRoomStep);
			// A skill slide still running for this icon is replaced by the barrier's (the animator takes over).
			if (shift.LengthSquared() < 1f)
			{
				// Already against the edge: it still gets its shield, right where it is.
				_shields.Add(icon.Index, icon.Position, icon.Bounds);
				_shieldsDirty = true;
				continue;
			}
			if (!_desktop!.StartSlide(icon.Index, icon.Position, icon.Position + shift, UltSlideDuration))
			{
				continue;
			}
			_sliding[icon.Index] = icon.Position + shift;
			_shieldOnLanding[icon.Index] = new Rect2(icon.Bounds.Position + shift, icon.Bounds.Size);
			_occupied[i] = new Rect2(icon.Bounds.Position + shift, icon.Bounds.Size);
			if (_log)
			{
				GD.Print($"[icons] barrier push #{icon.Index} at {icon.Bounds.GetCenter()} by {shift}");
			}
		}
	}

	/// <summary>Writes this start's desktop layout to the user data folder. Runs once, before any push.</summary>
	private bool SaveSnapshot(DesktopIcons desktop)
	{
		var layout = new List<IconPlacement>();
		if (!desktop.TryReadLayout(layout))
		{
			GD.PushWarning("[icons] Could not read the desktop layout; icons will not be pushed this run.");
			return false;
		}
		string directory = SnapshotDirectory;
		try
		{
			var snapshot = new IconSnapshot(DateTime.Now, layout);
			string path = IconSnapshotStore.Save(directory, snapshot, SnapshotKeepDays);
			_startup = snapshot;
			GD.Print($"[icons] snapshot of {layout.Count} desktop icons saved to {path}");
			return true;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			GD.PushWarning($"[icons] Could not save the desktop snapshot ({e.Message}); icons will not be pushed this run.");
			return false;
		}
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
			if (_hit[i] || _shields.IsShielded(_icons[i].Index))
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
			shift = PushRoom.Fit(icon.Bounds, bounds - icon.Bounds.Position, _occupied, i, PushRoomStep);
			if (shift.LengthSquared() < 1f || _sliding.ContainsKey(icon.Index)
				|| !_desktop!.StartSlide(icon.Index, icon.Position, icon.Position + shift, SlideDuration))
			{
				continue;
			}
			_sliding[icon.Index] = icon.Position + shift;
			_occupied[i] = new Rect2(icon.Bounds.Position + shift, icon.Bounds.Size);
			IconsPushed?.Invoke(1);
			if (_log)
			{
				GD.Print($"[icons] push #{icon.Index} at {icon.Bounds.GetCenter()} by {shift}");
			}
		}
	}

	/// <summary>Places every icon whose slide just ended, through explorer's own view so the new spot sticks.</summary>
	private void FinishSlides()
	{
		for (int placed = 0; placed < MaxPlacementsPerFrame && _slides is not null && _slides.TryTakeFinished(out int index); placed++)
		{
			if (!_sliding.Remove(index, out Vector2 to))
			{
				continue;
			}
			PlaceAndRecord(index, to);
			if (_log)
			{
				GD.Print($"[icons] placed #{index} at {to}, explorer says {_desktop!.ShellPosition(index)}");
			}
			if (_shieldOnLanding.Remove(index, out Rect2 bounds))
			{
				_shields.Add(index, to, bounds);
				_shieldsDirty = true;
			}
		}
	}

	/// <summary>Finishes a push and remembers where the icon was left, for <see cref="UndoPushes"/>.</summary>
	private void PlaceAndRecord(int index, Vector2 to)
	{
		_desktop!.Place(index, to);
		if (_desktop.ReadPlacement(index) is { } placed)
		{
			_pushedTo[placed.Id] = placed;
		}
	}

}
