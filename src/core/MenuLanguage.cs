using System;

namespace LucioO.Core;

/// <summary>The language picked in the menu. Auto follows the Windows display language.</summary>
public enum MenuLanguageChoice
{
	Auto,
	Chinese,
	English,
}

/// <summary>
/// Decides which language the menu speaks, and how the choice is stored in settings.cfg. Only the menu
/// and its dialogs are translated; everything else (logs, docs) stays English.
/// </summary>
public static class MenuLanguage
{
	/// <summary>
	/// True when the menu should be Chinese: picked explicitly, or Auto with a Chinese display language
	/// (any "zh" culture, simplified or traditional). Anything else is English.
	/// </summary>
	public static bool IsChinese(MenuLanguageChoice choice, string? uiCultureName) => choice switch
	{
		MenuLanguageChoice.Chinese => true,
		MenuLanguageChoice.English => false,
		_ => uiCultureName is not null
			&& (uiCultureName.Equals("zh", StringComparison.OrdinalIgnoreCase)
				|| uiCultureName.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
				|| uiCultureName.StartsWith("zh_", StringComparison.OrdinalIgnoreCase)),
	};

	/// <summary>The value written to settings.cfg.</summary>
	public static string ToKey(MenuLanguageChoice choice) => choice switch
	{
		MenuLanguageChoice.Chinese => "zh",
		MenuLanguageChoice.English => "en",
		_ => "auto",
	};

	/// <summary>Reads a stored value back; anything unknown (or missing) means Auto.</summary>
	public static MenuLanguageChoice FromKey(string? key) => key switch
	{
		"zh" => MenuLanguageChoice.Chinese,
		"en" => MenuLanguageChoice.English,
		_ => MenuLanguageChoice.Auto,
	};
}
