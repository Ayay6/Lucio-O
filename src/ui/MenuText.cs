using System.Globalization;
using LucioO.Core;

namespace LucioO.Ui;

/// <summary>
/// Every string the menu and its dialogs show, in English and Chinese. Only the menu is translated
/// (user request); logs and docs stay English. <see cref="Choice"/> picks the language, Auto following
/// the Windows display language.
/// </summary>
public static class MenuText
{
	private static MenuLanguageChoice _choice;

	/// <summary>True when the strings below are Chinese.</summary>
	public static bool Chinese { get; private set; }

	public static MenuLanguageChoice Choice
	{
		get => _choice;
		set
		{
			_choice = value;
			Chinese = MenuLanguage.IsChinese(value, CultureInfo.CurrentUICulture.Name);
		}
	}

	public static string DynamicMode => Pick("Dynamic mode", "动感模式");
	public static string CompanionMode => Pick("Companion mode", "陪伴模式");
	public static string RestoreDesktopIcons => Pick("Restore desktop icons", "还原桌面图标");
	public static string RestoreOnQuit => Pick("Restore icons on quit", "退出时还原图标");
	public static string PausePushing => Pick("Pause icon pushing", "暂停推图标");
	public static string HideFrog => Pick("Hide frog", "隐藏青蛙");
	public static string AutoUltimate => Pick("Auto ultimate", "自动放大招");
	public static string Quit => Pick("Quit", "退出");
	public static string Language => Pick("Language", "语言");
	public static string LanguageAuto => Pick("Auto (Windows)", "跟随系统");
	// Each language is named in itself, so it can be found whatever the menu currently speaks.
	public static string LanguageChinese => "中文";
	public static string LanguageEnglish => "English";
	public static string NoSnapshots => Pick("No snapshots yet", "还没有快照");
	public static string Restore => Pick("Restore", "还原");
	public static string Cancel => Pick("Cancel", "取消");
	public static string Ok => Pick("OK", "确定");
	public static string CouldNotReachDesktop =>
		Pick("Could not reach the desktop. Is Explorer running?", "无法访问桌面，资源管理器（Explorer）在运行吗？");

	public static string ConfirmRestore(string? when) => Pick(
		$"Put the desktop icons back where they were on {when}?\n\nIcons added since then stay where they are.",
		$"把桌面图标还原到 {when} 时的位置吗？\n\n之后新增的图标保持不动。");

	public static string CouldNotReadSnapshot(string error) => Pick(
		$"Could not read the snapshot: {error}",
		$"读取快照失败：{error}");

	public static string Restored(int placed, int missing) => Chinese
		? $"已还原 {placed} 个图标。" + (missing > 0 ? $"快照里有 {missing} 个图标已经不在桌面上了。" : "")
		: $"Put {placed} icons back." + (missing > 0 ? $" {missing} icons from the snapshot are no longer on the desktop." : "");

	private static string Pick(string english, string chinese) => Chinese ? chinese : english;
}
