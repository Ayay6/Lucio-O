using Godot;
using LucioO.Core;
using LucioO.Pet.Logic;

namespace LucioO.Ui;

/// <summary>
/// The few choices the user makes in the menu that should survive a restart, kept in
/// user://settings.cfg (next to the icon snapshots). A missing or unreadable file means defaults.
/// </summary>
public static class UserSettings
{
	private const string Path = "user://settings.cfg";
	private const string Section = "menu";
	private const string RestoreOnQuitKey = "restore_icons_on_quit";
	private const string StateSection = "state";
	private const string GridSnapSuspendedKey = "grid_snap_suspended";

	private const string LanguageKey = "language";
	private const string PlayStyleKey = "play_style";

	/// <summary>Put the icons the pet pushed back when quitting from the menu. Default on.</summary>
	public static bool RestoreOnQuit
	{
		get => Load().GetValue(Section, RestoreOnQuitKey, true).AsBool();
		set => Save(RestoreOnQuitKey, value);
	}

	/// <summary>The menu language. Default Auto (follow the Windows display language).</summary>
	public static MenuLanguageChoice Language
	{
		get => MenuLanguage.FromKey(Load().GetValue(Section, LanguageKey, "auto").AsString());
		set => Save(LanguageKey, MenuLanguage.ToKey(value));
	}

	/// <summary>Dynamic (default) or Companion.</summary>
	public static PlayStyle PlayStyle
	{
		get => Load().GetValue(Section, PlayStyleKey, "dynamic").AsString() == "companion" ? PlayStyle.Companion : PlayStyle.Dynamic;
		set => Save(PlayStyleKey, value == PlayStyle.Companion ? "companion" : "dynamic");
	}

	private static void Save(string key, Variant value)
	{
		ConfigFile config = Load();
		config.SetValue(Section, key, value);
		Error error = config.Save(Path);
		if (error != Error.Ok)
		{
			GD.PushWarning($"[settings] Could not save {Path}: {error}");
		}
	}

	/// <summary>
	/// Set while the pet has turned the desktop's "Align icons to grid" off and owes it back. Written
	/// before turning it off, so if the pet is killed the next start still knows to turn it back on.
	/// </summary>
	public static bool GridSnapSuspended
	{
		get => Load().GetValue(StateSection, GridSnapSuspendedKey, false).AsBool();
		set
		{
			ConfigFile config = Load();
			config.SetValue(StateSection, GridSnapSuspendedKey, value);
			Error error = config.Save(Path);
			if (error != Error.Ok)
			{
				GD.PushWarning($"[settings] Could not save {Path}: {error}");
			}
		}
	}

	private static ConfigFile Load()
	{
		var config = new ConfigFile();
		// A missing file is normal on the first run; anything else just means defaults this time.
		config.Load(Path);
		return config;
	}
}
