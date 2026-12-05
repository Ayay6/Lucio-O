using System;
using Godot;

namespace LucioO.Ui;

/// <summary>
/// The tray icon and the one menu it shares with a right-click on the pet. It only reports what the
/// user picked; Main decides what that does. The menu prefers the native Windows popup menu: the pet
/// window never takes focus (window/size/no_focus), and a native menu tracks the mouse and closes on
/// an outside click on its own, without needing that focus.
/// </summary>
public partial class PetMenu : Node
{
	private const int PauseId = 1;
	private const int HideId = 2;
	private const int QuitId = 3;
	private const int AutoUltId = 4;

	/// <summary>Tray icon edge length in pixels; Windows scales it down for the tray.</summary>
	[Export] public int IconSize { get; set; } = 64;

	/// <summary>Argument: true when icon pushing should stop.</summary>
	public event Action<bool>? PushingPausedChanged;
	/// <summary>Argument: true when the frog should be hidden.</summary>
	public event Action<bool>? HiddenChanged;
	/// <summary>Argument: true when the ultimate should fire on its own once charged.</summary>
	public event Action<bool>? AutoUltChanged;
	public event Action? QuitRequested;

	private PopupMenu _menu = null!;
	private StatusIndicator _tray = null!;

	public bool PushingPaused => _menu.IsItemChecked(_menu.GetItemIndex(PauseId));
	public bool Hidden => _menu.IsItemChecked(_menu.GetItemIndex(HideId));

	public override void _Ready()
	{
		_menu = new PopupMenu { Name = "Menu", PreferNativeMenu = true };
		_menu.AddCheckItem("Pause icon pushing", PauseId);
		_menu.AddCheckItem("Hide frog", HideId);
		_menu.AddCheckItem("Auto ultimate", AutoUltId);
		_menu.SetItemChecked(_menu.GetItemIndex(AutoUltId), true);
		_menu.AddSeparator();
		_menu.AddItem("Quit", QuitId);
		_menu.IdPressed += OnIdPressed;
		AddChild(_menu);

		_tray = new StatusIndicator
		{
			Name = "Tray",
			Icon = FrogIcon.Create(IconSize),
			Tooltip = "Lucio-O",
		};
		_tray.Pressed += OnTrayPressed;
		AddChild(_tray);
	}

	public override void _ExitTree()
	{
		_menu.IdPressed -= OnIdPressed;
		_tray.Pressed -= OnTrayPressed;
	}

	/// <summary>Opens the menu with its corner at a screen position (e.g. the cursor).</summary>
	public void PopupAt(Vector2I screenPosition)
	{
		if (NativeMenu.HasFeature(NativeMenu.Feature.PopupMenu))
		{
			// Godot's screen coordinates start at the top-left of all monitors together, but the native
			// Windows menu is placed in Windows' own coordinates, which start at the primary monitor.
			// Without this, on a setup with monitors left of or above the primary one the menu opens on
			// another monitor, or off screen (seen with Godot 4.7.2).
			screenPosition -= DisplayServer.ScreenGetPosition(DisplayServer.GetPrimaryScreen());
		}
		_menu.Popup(new Rect2I(screenPosition, Vector2I.Zero));
	}

	private void OnTrayPressed(long mouseButton, Vector2I mousePosition) => PopupAt(mousePosition);

	private void OnIdPressed(long id)
	{
		switch (id)
		{
			case PauseId:
				PushingPausedChanged?.Invoke(Toggle(PauseId));
				break;
			case HideId:
				HiddenChanged?.Invoke(Toggle(HideId));
				break;
			case AutoUltId:
				AutoUltChanged?.Invoke(Toggle(AutoUltId));
				break;
			case QuitId:
				QuitRequested?.Invoke();
				break;
		}
	}

	private bool Toggle(int id)
	{
		int index = _menu.GetItemIndex(id);
		bool on = !_menu.IsItemChecked(index);
		_menu.SetItemChecked(index, on);
		return on;
	}
}
