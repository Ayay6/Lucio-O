using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using LucioO.Core;
using LucioO.Pet.Fx;
using LucioO.Pet.Input;
using LucioO.Pet.Logic;
using LucioO.Pet.View;
using LucioO.Pet.View.Sprites;
using LucioO.Platform;
using LucioO.Ui;

namespace LucioO.App;

/// <summary>Composition root: wires nodes together and holds no behavior of its own.</summary>
public partial class Main : Node2D
{
	private DesktopWindow _window = null!;
	private PetController _pet = null!;
	private PetView _view = null!;
	private PetInput _input = null!;
	private WindowTracker _windows = null!;
	private FxLayer _fx = null!;
	private NoteLayer _notes = null!;
	private DustLayer _dust = null!;
	private IconPusher _iconPusher = null!;
	/// <summary>This run turned "Align icons to grid" off and must turn it back on.</summary>
	private bool _gridSnapSuspended;
	private PetMenu _menu = null!;
	/// <summary>Another pet is already running: this one does nothing and quits.</summary>
	private bool _duplicate;

	public override void _EnterTree()
	{
		// Runs before any child's _Ready, so a second pet never binds to the desktop or reads its icons.
		if (SingleInstance.TryAcquire())
		{
			return;
		}
		_duplicate = true;
		GD.Print("[app] another Lucio-O is already running; quitting");
		// Children inherit this: nothing processes during the frame before the quit takes effect.
		ProcessMode = ProcessModeEnum.Disabled;
		Visible = false;
		GetTree().Quit();
	}

	public override void _Ready()
	{
		if (_duplicate)
		{
			return;
		}
		_window = GetNode<DesktopWindow>("DesktopWindow");
		_pet = GetNode<PetController>("Pet");
		_view = GetNode<PetView>("PetView");
		_input = GetNode<PetInput>("PetInput");
		_windows = GetNode<WindowTracker>("WindowTracker");
		_fx = GetNode<FxLayer>("FxLayer");
		_notes = GetNode<NoteLayer>("NoteLayer");
		_dust = GetNode<DustLayer>("DustLayer");
		_iconPusher = GetNode<IconPusher>("IconPusher");
		_menu = GetNode<PetMenu>("PetMenu");

		_view = UsePackIfRequested(_view);
		_pet.Start(new Rect2(Vector2.Zero, _window.ScreenRect.Size));
		_view.Bind(_pet);
		_fx.Bind(_pet, _view);
		SuspendGridSnap();
		var underlay = new DesktopUnderlay { Name = "DesktopUnderlay" };
		AddChild(underlay);
		underlay.Begin(_window.ScreenRect);
		_iconPusher.Bind(_pet, _fx, underlay, _view.BodyRadius, _window.ScreenRect, _window.NativeOffset);
		_notes.Bind(_view);
		_dust.Bind(_pet, _view);
		_iconPusher.IconsPushed += _pet.FeedUlt;
		_iconPusher.ShieldRectsChanged += _window.SetBlockedRects;

		_view.RegionChanged += _window.SetInteractiveRegion;
		_input.GrabStarted += OnGrabStarted;
		_input.DragMoved += _pet.DragTo;
		_input.ButtonReleased += _window.EndCapture;
		_input.Released += OnReleased;
		_input.MenuRequested += _menu.PopupAt;
		_menu.PushingPausedChanged += OnPushingPausedChanged;
		_menu.HiddenChanged += OnHiddenChanged;
		_menu.AutoUltChanged += OnAutoUltChanged;
		_menu.QuitRequested += OnQuitRequested;
		_menu.Opening += OnMenuOpening;
		_menu.RestoreRequested += OnRestoreRequested;
		_menu.RestoreOnQuitChanged += OnRestoreOnQuitChanged;
		_menu.SetRestoreOnQuit(UserSettings.RestoreOnQuit);
		_menu.PlayStyleChanged += OnPlayStyleChanged;
		PlayStyle style = UserSettings.PlayStyle;
		_pet.SetPlayStyle(style);
		_menu.ShowPlayStyle(style);
		_windows.WindowsChanged += _pet.UpdateObstacles;
		_windows.Begin(_window.ScreenRect, _window.NativeOffset);
	}

	public override void _ExitTree()
	{
		if (_duplicate)
		{
			return;
		}
		_iconPusher.IconsPushed -= _pet.FeedUlt;
		_iconPusher.ShieldRectsChanged -= _window.SetBlockedRects;
		_view.RegionChanged -= _window.SetInteractiveRegion;
		_input.GrabStarted -= OnGrabStarted;
		_input.DragMoved -= _pet.DragTo;
		_input.ButtonReleased -= _window.EndCapture;
		_input.Released -= OnReleased;
		_input.MenuRequested -= _menu.PopupAt;
		_menu.PushingPausedChanged -= OnPushingPausedChanged;
		_menu.HiddenChanged -= OnHiddenChanged;
		_menu.AutoUltChanged -= OnAutoUltChanged;
		_menu.QuitRequested -= OnQuitRequested;
		_menu.Opening -= OnMenuOpening;
		_menu.RestoreRequested -= OnRestoreRequested;
		_menu.RestoreOnQuitChanged -= OnRestoreOnQuitChanged;
		_menu.PlayStyleChanged -= OnPlayStyleChanged;
		_windows.WindowsChanged -= _pet.UpdateObstacles;
		// Any other way out (closing the window, the tree going away) still gives the setting back.
		ResumeGridSnap();
	}

	/// <summary>
	/// Turns the desktop's "Align icons to grid" off for this run, so pushed icons land where the waves put
	/// them instead of jumping to grid cells (and explorer is not re-snapping every slide step). A marker is
	/// saved first: if the last run was killed while it was off, it counts as on and is given back at the
	/// end of this run.
	/// </summary>
	private void SuspendGridSnap()
	{
		bool owed = UserSettings.GridSnapSuspended;
		if (!owed && DesktopGridSnap.IsOn() != true)
		{
			return;
		}
		if (!owed)
		{
			UserSettings.GridSnapSuspended = true;
		}
		if (DesktopGridSnap.Set(false))
		{
			_gridSnapSuspended = true;
			GD.Print("[icons] \"Align icons to grid\" turned off for this run");
		}
		else if (!owed)
		{
			UserSettings.GridSnapSuspended = false;
		}
	}

	/// <summary>Gives "Align icons to grid" back if this run turned it off. Runs after icons are put back.</summary>
	private void ResumeGridSnap()
	{
		if (!_gridSnapSuspended)
		{
			return;
		}
		_gridSnapSuspended = false;
		if (DesktopGridSnap.Set(true))
		{
			UserSettings.GridSnapSuspended = false;
			GD.Print("[icons] \"Align icons to grid\" turned back on");
		}
	}

	private void OnPlayStyleChanged(PlayStyle style)
	{
		_pet.SetPlayStyle(style);
		UserSettings.PlayStyle = style;
	}

	private void OnGrabStarted(Vector2 cursor)
	{
		_window.BeginCapture();
		_pet.Grab(cursor);
	}

	private void OnReleased(ReleaseKind kind)
	{
		switch (kind)
		{
			case ReleaseKind.Throw:
				_pet.Release(wasClick: false);
				break;
			case ReleaseKind.Click:
				_pet.Release(wasClick: true);
				break;
			case ReleaseKind.DoubleClick:
				_pet.ToggleMode();
				_pet.Release(wasClick: true, jump: false);
				break;
		}
	}

	/// <summary>
	/// Quit from the menu. With "Restore icons on quit" on (the default), the icons the pet pushed this
	/// run go back first, so trying the pet out never leaves a scrambled desktop behind.
	/// </summary>
	private void OnQuitRequested()
	{
		if (_menu.RestoreOnQuit)
		{
			int? restored = _iconPusher.UndoPushes();
			GD.Print(restored is { } n ? $"[icons] put {n} pushed icons back on quit" : "[icons] could not put pushed icons back on quit");
		}
		// After the icons are back: they return to the grid cells they came from, so snapping changes nothing.
		ResumeGridSnap();
		GetTree().Quit();
	}

	private static void OnRestoreOnQuitChanged(bool on) => UserSettings.RestoreOnQuit = on;

	/// <summary>Offers each day's first snapshot: the one taken before the pet touched that day's desktop.</summary>
	private void OnMenuOpening()
	{
		var names = new List<string>();
		if (Directory.Exists(IconPusher.SnapshotDirectory))
		{
			foreach (string file in Directory.EnumerateFiles(IconPusher.SnapshotDirectory))
			{
				names.Add(Path.GetFileName(file));
			}
		}
		_menu.SetSnapshots(IconSnapshotStore.DailyFirsts(names));
	}

	private void OnRestoreRequested(string fileName)
	{
		IconSnapshot snapshot;
		try
		{
			snapshot = IconSnapshot.FromJson(File.ReadAllText(Path.Combine(IconPusher.SnapshotDirectory, fileName)));
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
		{
			PetMenu.ShowMessage(MenuText.CouldNotReadSnapshot(e.Message));
			return;
		}

		(int Placed, int Missing)? result = _iconPusher.Restore(snapshot);
		PetMenu.ShowMessage(result is { } r
			? MenuText.Restored(r.Placed, r.Missing)
			: MenuText.CouldNotReachDesktop);
	}

	private void OnPushingPausedChanged(bool paused) => _iconPusher.Enabled = !paused;

	private void OnAutoUltChanged(bool on) => _pet.AutoUlt = on;

	/// <summary>
	/// Hiding freezes the pet where it is (no motion, no skill casts, so nothing is pushed) and makes the
	/// whole window click-through; showing picks up exactly where it stopped. IconPusher keeps running so
	/// a slide already under way still ends with a real placement.
	/// </summary>
	private void OnHiddenChanged(bool hidden)
	{
		ProcessModeEnum mode = hidden ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
		_pet.ProcessMode = mode;
		_view.ProcessMode = mode;
		_fx.ProcessMode = mode;
		_notes.ProcessMode = mode;
		_dust.ProcessMode = mode;
		_input.ProcessMode = mode;
		_view.Visible = !hidden;
		_fx.Visible = !hidden;
		_notes.Visible = !hidden;
		_dust.Visible = !hidden;
		if (hidden)
		{
			_window.ClearInteractiveRegion();
		}
		else
		{
			_view.ResendRegion();
		}
	}

	/// <summary>
	/// `-- --pack DIR` swaps the placeholder for a character pack (relative paths are from the project
	/// folder). On a bad pack it reports why and keeps the placeholder, so the pet still runs.
	/// </summary>
	private static PetView UsePackIfRequested(PetView placeholder)
	{
		string[] args = OS.GetCmdlineUserArgs();
		int flag = Array.IndexOf(args, "--pack");
		if (flag < 0 || flag + 1 >= args.Length)
		{
			return placeholder;
		}

		string directory = args[flag + 1];
		if (!Path.IsPathRooted(directory))
		{
			directory = Path.Combine(ProjectSettings.GlobalizePath("res://"), directory);
		}

		CharacterPack pack;
		try
		{
			pack = CharacterPack.Load(directory);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or FormatException)
		{
			GD.PushError($"Could not load pack '{directory}': {e.Message}");
			return placeholder;
		}

		var view = new SpriteFramesView { Name = placeholder.Name };
		view.Load(pack);
		placeholder.ReplaceBy(view);
		placeholder.QueueFree();
		return view;
	}
}
