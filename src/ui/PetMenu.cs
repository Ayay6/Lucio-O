using System;
using System.Collections.Generic;
using Godot;
using LucioO.Core;
using LucioO.Pet.Logic;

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
	private const int RestoreOnQuitId = 6;
	private const int DynamicId = 7;
	private const int CompanionId = 8;
	// Submenu entries need explicit ids too: left at -1, Godot gives them their index as id, which can
	// clash with the ids above once items are inserted before them.
	private const int RestoreSubmenuId = 9;
	private const int LanguageSubmenuId = 10;
	private const int LanguageAutoId = 200;
	private const int LanguageChineseId = 201;
	private const int LanguageEnglishId = 202;
	/// <summary>Restore entries use ids from here up, one per offered snapshot.</summary>
	private const int RestoreBaseId = 100;

	/// <summary>Tray icon edge length in pixels; Windows scales it down for the tray.</summary>
	[Export] public int IconSize { get; set; } = 64;
	/// <summary>At most this many snapshots are offered under "Restore desktop icons".</summary>
	[Export] public int MaxRestoreChoices { get; set; } = 10;

	/// <summary>Argument: true when icon pushing should stop.</summary>
	public event Action<bool>? PushingPausedChanged;
	/// <summary>Argument: true when the frog should be hidden.</summary>
	public event Action<bool>? HiddenChanged;
	/// <summary>Argument: true when the ultimate should fire on its own once charged.</summary>
	public event Action<bool>? AutoUltChanged;
	/// <summary>The user picked Dynamic or Companion.</summary>
	public event Action<PlayStyle>? PlayStyleChanged;
	public event Action? QuitRequested;
	/// <summary>Argument: true when the icons the pet pushed should be put back on quit.</summary>
	public event Action<bool>? RestoreOnQuitChanged;
	/// <summary>The menu is about to open; refresh anything it shows (e.g. <see cref="SetSnapshots"/>).</summary>
	public event Action? Opening;
	/// <summary>The user picked a snapshot and confirmed. Argument: its file name.</summary>
	public event Action<string>? RestoreRequested;

	private PopupMenu _menu = null!;
	private StatusIndicator _tray = null!;
	private PopupMenu _restoreMenu = null!;
	private PopupMenu _languageMenu = null!;
	private readonly List<string> _snapshots = new();

	public bool PushingPaused => _menu.IsItemChecked(_menu.GetItemIndex(PauseId));
	public bool Hidden => _menu.IsItemChecked(_menu.GetItemIndex(HideId));
	public bool RestoreOnQuit => _menu.IsItemChecked(_menu.GetItemIndex(RestoreOnQuitId));

	public override void _Ready()
	{
		MenuText.Choice = UserSettings.Language;

		// Items are added with empty text; ApplyText fills it in, and fills it in again on a language switch.
		_menu = new PopupMenu { Name = "Menu", PreferNativeMenu = true };
		_restoreMenu = new PopupMenu { Name = "Restore", PreferNativeMenu = true };
		_restoreMenu.IdPressed += OnRestorePressed;
		_menu.AddChild(_restoreMenu);
		_menu.AddRadioCheckItem("", DynamicId);
		_menu.AddRadioCheckItem("", CompanionId);
		_menu.AddSeparator();
		_menu.AddSubmenuNodeItem("", _restoreMenu, RestoreSubmenuId);
		_menu.AddCheckItem("", RestoreOnQuitId);
		_menu.AddSeparator();
		_menu.AddCheckItem("", PauseId);
		_menu.AddCheckItem("", HideId);
		_menu.AddCheckItem("", AutoUltId);
		_menu.SetItemChecked(_menu.GetItemIndex(AutoUltId), true);
		_menu.AddSeparator();
		_languageMenu = new PopupMenu { Name = "Language", PreferNativeMenu = true };
		_languageMenu.AddRadioCheckItem("", LanguageAutoId);
		_languageMenu.AddRadioCheckItem("", LanguageChineseId);
		_languageMenu.AddRadioCheckItem("", LanguageEnglishId);
		_languageMenu.IdPressed += OnLanguagePressed;
		_menu.AddChild(_languageMenu);
		_menu.AddSubmenuNodeItem("", _languageMenu, LanguageSubmenuId);
		_menu.AddSeparator();
		_menu.AddItem("", QuitId);
		_menu.IdPressed += OnIdPressed;
		AddChild(_menu);
		ApplyText();
		ShowPlayStyle(PlayStyle.Dynamic);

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
		_restoreMenu.IdPressed -= OnRestorePressed;
		_languageMenu.IdPressed -= OnLanguagePressed;
	}

	/// <summary>Writes every label in the current language and ticks the chosen language.</summary>
	private void ApplyText()
	{
		SetText(_menu, DynamicId, MenuText.DynamicMode);
		SetText(_menu, CompanionId, MenuText.CompanionMode);
		SetText(_menu, RestoreSubmenuId, MenuText.RestoreDesktopIcons);
		SetText(_menu, RestoreOnQuitId, MenuText.RestoreOnQuit);
		SetText(_menu, PauseId, MenuText.PausePushing);
		SetText(_menu, HideId, MenuText.HideFrog);
		SetText(_menu, AutoUltId, MenuText.AutoUltimate);
		SetText(_menu, LanguageSubmenuId, MenuText.Language);
		SetText(_menu, QuitId, MenuText.Quit);
		SetText(_languageMenu, LanguageAutoId, MenuText.LanguageAuto);
		SetText(_languageMenu, LanguageChineseId, MenuText.LanguageChinese);
		SetText(_languageMenu, LanguageEnglishId, MenuText.LanguageEnglish);
		_languageMenu.SetItemChecked(_languageMenu.GetItemIndex(LanguageAutoId), MenuText.Choice == MenuLanguageChoice.Auto);
		_languageMenu.SetItemChecked(_languageMenu.GetItemIndex(LanguageChineseId), MenuText.Choice == MenuLanguageChoice.Chinese);
		_languageMenu.SetItemChecked(_languageMenu.GetItemIndex(LanguageEnglishId), MenuText.Choice == MenuLanguageChoice.English);
	}

	/// <summary>
	/// Ticks the current play style. Pushing and the ultimate do nothing in Companion mode, so their
	/// items are greyed out there.
	/// </summary>
	public void ShowPlayStyle(PlayStyle style)
	{
		_menu.SetItemChecked(_menu.GetItemIndex(DynamicId), style == PlayStyle.Dynamic);
		_menu.SetItemChecked(_menu.GetItemIndex(CompanionId), style == PlayStyle.Companion);
		bool companion = style == PlayStyle.Companion;
		_menu.SetItemDisabled(_menu.GetItemIndex(PauseId), companion);
		_menu.SetItemDisabled(_menu.GetItemIndex(AutoUltId), companion);
	}

	private static void SetText(PopupMenu menu, int id, string text) => menu.SetItemText(menu.GetItemIndex(id), text);

	private void OnLanguagePressed(long id)
	{
		MenuLanguageChoice choice = id switch
		{
			LanguageChineseId => MenuLanguageChoice.Chinese,
			LanguageEnglishId => MenuLanguageChoice.English,
			_ => MenuLanguageChoice.Auto,
		};
		MenuText.Choice = choice;
		UserSettings.Language = choice;
		ApplyText();
	}

	/// <summary>
	/// The snapshots offered under "Restore desktop icons", newest first, as file names. Each shows as its
	/// date and time; an empty list shows one disabled "No snapshots yet" entry.
	/// </summary>
	public void SetSnapshots(IReadOnlyList<string> fileNames)
	{
		_snapshots.Clear();
		_restoreMenu.Clear();
		foreach (string name in fileNames)
		{
			string? label = IconSnapshot.Label(name);
			if (label is null)
			{
				continue;
			}
			_restoreMenu.AddItem(label, RestoreBaseId + _snapshots.Count);
			_snapshots.Add(name);
			if (_snapshots.Count >= MaxRestoreChoices)
			{
				break;
			}
		}
		if (_snapshots.Count == 0)
		{
			_restoreMenu.AddItem(MenuText.NoSnapshots, RestoreBaseId - 1);
			_restoreMenu.SetItemDisabled(0, true);
		}
	}

	/// <summary>Shows the saved "Restore icons on quit" choice without reporting it as a change.</summary>
	public void SetRestoreOnQuit(bool on) => _menu.SetItemChecked(_menu.GetItemIndex(RestoreOnQuitId), on);

	/// <summary>Opens the menu with its corner at a screen position (e.g. the cursor).</summary>
	public void PopupAt(Vector2I screenPosition)
	{
		Opening?.Invoke();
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
			case DynamicId:
			case CompanionId:
				PlayStyle style = id == CompanionId ? PlayStyle.Companion : PlayStyle.Dynamic;
				ShowPlayStyle(style);
				PlayStyleChanged?.Invoke(style);
				break;
			case RestoreOnQuitId:
				RestoreOnQuitChanged?.Invoke(Toggle(RestoreOnQuitId));
				break;
		}
	}

	private void OnRestorePressed(long id)
	{
		int index = (int)id - RestoreBaseId;
		if (index < 0 || index >= _snapshots.Count)
		{
			return;
		}
		string file = _snapshots[index];
		// Moving every icon is a big change, so it is confirmed first. The native dialog needs no focus.
		DisplayServer.DialogShow(
			"Lucio-O",
			MenuText.ConfirmRestore(IconSnapshot.Label(file)),
			new[] { MenuText.Restore, MenuText.Cancel },
			Callable.From<int>(button =>
			{
				if (button == 0)
				{
					RestoreRequested?.Invoke(file);
				}
			}));
	}

	/// <summary>Shows a short native message box, e.g. the result of a restore.</summary>
	public static void ShowMessage(string text) =>
		DisplayServer.DialogShow("Lucio-O", text, new[] { MenuText.Ok }, Callable.From<int>(_ => { }));

	private bool Toggle(int id)
	{
		int index = _menu.GetItemIndex(id);
		bool on = !_menu.IsItemChecked(index);
		_menu.SetItemChecked(index, on);
		return on;
	}
}
