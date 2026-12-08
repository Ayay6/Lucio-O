using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class MenuLanguageTests
{
	[Theory]
	[InlineData("zh-CN", true)]
	[InlineData("zh-TW", true)]
	[InlineData("zh-Hans-CN", true)]
	[InlineData("ZH", true)]
	[InlineData("en-US", false)]
	[InlineData("en-AU", false)]
	[InlineData("ja-JP", false)]
	[InlineData("zu-ZA", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public void AutoFollowsTheDisplayLanguage(string? culture, bool chinese) =>
		Assert.Equal(chinese, MenuLanguage.IsChinese(MenuLanguageChoice.Auto, culture));

	[Fact]
	public void AnExplicitChoiceWinsOverTheDisplayLanguage()
	{
		Assert.True(MenuLanguage.IsChinese(MenuLanguageChoice.Chinese, "en-US"));
		Assert.False(MenuLanguage.IsChinese(MenuLanguageChoice.English, "zh-CN"));
	}

	[Theory]
	[InlineData(MenuLanguageChoice.Auto)]
	[InlineData(MenuLanguageChoice.Chinese)]
	[InlineData(MenuLanguageChoice.English)]
	public void KeysRoundTrip(MenuLanguageChoice choice) =>
		Assert.Equal(choice, MenuLanguage.FromKey(MenuLanguage.ToKey(choice)));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("fr")]
	public void UnknownKeysMeanAuto(string? key) =>
		Assert.Equal(MenuLanguageChoice.Auto, MenuLanguage.FromKey(key));
}
