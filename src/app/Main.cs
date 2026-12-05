using System;
using System.IO;
using Godot;
using LucioO.Pet.Fx;
using LucioO.Pet.Input;
using LucioO.Pet.Logic;
using LucioO.Pet.View;
using LucioO.Pet.View.Sprites;
using LucioO.Platform;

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
	private IconPusher _iconPusher = null!;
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
		_iconPusher = GetNode<IconPusher>("IconPusher");

		_view = UsePackIfRequested(_view);
		_pet.Start(new Rect2(Vector2.Zero, _window.ScreenRect.Size));
		_view.Bind(_pet);
		_fx.Bind(_pet, _view);
		_iconPusher.Bind(_pet, _fx, _view.BodyRadius, _window.ScreenRect);

		_view.RegionChanged += _window.SetInteractiveRegion;
		_input.GrabStarted += OnGrabStarted;
		_input.DragMoved += _pet.DragTo;
		_input.ButtonReleased += _window.EndCapture;
		_input.Released += OnReleased;
		_input.QuitRequested += OnQuitRequested;
		_windows.WindowsChanged += _pet.UpdateObstacles;
		_windows.Begin(_window.ScreenRect);
	}

	public override void _ExitTree()
	{
		if (_duplicate)
		{
			return;
		}
		_view.RegionChanged -= _window.SetInteractiveRegion;
		_input.GrabStarted -= OnGrabStarted;
		_input.DragMoved -= _pet.DragTo;
		_input.ButtonReleased -= _window.EndCapture;
		_input.Released -= OnReleased;
		_input.QuitRequested -= OnQuitRequested;
		_windows.WindowsChanged -= _pet.UpdateObstacles;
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

	private void OnQuitRequested() => GetTree().Quit();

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
