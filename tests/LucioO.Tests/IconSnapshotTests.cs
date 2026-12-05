using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using LucioO.Core;
using Xunit;

namespace LucioO.Tests;

public class IconSnapshotTests
{
	private static readonly DateTime Now = new(2026, 12, 20, 9, 30, 0);

	[Fact]
	public void FileName_RoundTripsAndSortsByTime()
	{
		var early = new DateTime(2026, 1, 2, 3, 4, 5);
		var late = new DateTime(2026, 11, 2, 3, 4, 5);
		string earlyName = IconSnapshot.FileNameFor(early);

		Assert.True(IconSnapshot.TryParseFileName(earlyName, out DateTime parsed));
		Assert.Equal(early, parsed);
		Assert.True(string.CompareOrdinal(earlyName, IconSnapshot.FileNameFor(late)) < 0);
	}

	[Theory]
	[InlineData("notes.txt")]
	[InlineData("icons-20261205-120000.json.tmp")]
	[InlineData("icons-garbage.json")]
	public void TryParseFileName_RejectsOtherFiles(string name)
	{
		Assert.False(IconSnapshot.TryParseFileName(name, out _));
	}

	[Fact]
	public void Json_RoundTripsEveryIcon()
	{
		var snapshot = new IconSnapshot(Now, new List<IconPlacement>
		{
			new(@"C:\Users\me\Desktop\Notes 2026.txt", "Notes 2026", 10, 20),
			new("::{645FF040-5081-101B-9F08-00AA002F954E}", "Recycle Bin", -5, 900),
		});

		IconSnapshot back = IconSnapshot.FromJson(snapshot.ToJson());

		Assert.Equal(Now, back.TakenAt);
		Assert.Equal(snapshot.Icons, back.Icons);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("{\"TakenAt\":\"2026-12-05T10:00:00\",\"Icons\":[{\"Id\":\"\",\"Name\":\"x\",\"X\":1,\"Y\":2}]}")]
	[InlineData("not json")]
	public void FromJson_RejectsDamagedFiles(string json)
	{
		Assert.ThrowsAny<JsonException>(() => IconSnapshot.FromJson(json));
	}

	[Fact]
	public void PlanRestore_MatchesByIdAndSkipsNewIcons()
	{
		var snapshot = new IconSnapshot(Now, new List<IconPlacement>
		{
			new(@"C:\Desk\a.txt", "a", 1, 1),
			new(@"C:\Desk\b.txt", "b", 2, 2),
		});

		var plan = snapshot.PlanRestore(new[] { @"C:\Desk\new.txt", @"c:\desk\B.TXT" });

		var only = Assert.Single(plan);
		Assert.Equal(1, only.CurrentIndex);
		Assert.Equal(@"C:\Desk\b.txt", only.Target.Id);
		Assert.Equal(2, only.Target.X);
	}

	[Fact]
	public void Label_ShowsDateAndMinute()
	{
		Assert.Equal("2026-12-05 09:12", IconSnapshot.Label("icons-20261205-091233.json"));
		Assert.Null(IconSnapshot.Label("readme.txt"));
	}

	[Fact]
	public void SelectExpired_KeepsFirstOfEachDayAndRecentOnes()
	{
		string oldFirst = IconSnapshot.FileNameFor(new DateTime(2026, 11, 1, 8, 0, 0));
		string oldLater = IconSnapshot.FileNameFor(new DateTime(2026, 11, 1, 18, 0, 0));
		string recentLater = IconSnapshot.FileNameFor(new DateTime(2026, 12, 19, 18, 0, 0));
		string recentFirst = IconSnapshot.FileNameFor(new DateTime(2026, 12, 19, 7, 0, 0));
		var names = new[] { oldLater, "readme.txt", oldFirst, recentLater, recentFirst };

		List<string> expired = IconSnapshotStore.SelectExpired(names, Now, keepDays: 14);

		Assert.Equal(new[] { oldLater }, expired);
	}

	[Fact]
	public void SelectExpired_OnlyCountsAgeAtTheBoundary()
	{
		DateTime cutoff = Now.AddDays(-14);
		string firstOfThatDay = IconSnapshot.FileNameFor(cutoff.Date.AddMinutes(1));
		string exactlyAtCutoff = IconSnapshot.FileNameFor(cutoff);
		string justPast = IconSnapshot.FileNameFor(cutoff.AddSeconds(-1));

		List<string> expired = IconSnapshotStore.SelectExpired(new[] { firstOfThatDay, exactlyAtCutoff, justPast }, Now, keepDays: 14);

		Assert.Equal(new[] { justPast }, expired);
	}

	[Fact]
	public void DailyFirsts_NewestDayFirst()
	{
		string dayOneLate = IconSnapshot.FileNameFor(new DateTime(2026, 12, 1, 20, 0, 0));
		string dayOneEarly = IconSnapshot.FileNameFor(new DateTime(2026, 12, 1, 6, 0, 0));
		string dayTwo = IconSnapshot.FileNameFor(new DateTime(2026, 12, 2, 12, 0, 0));

		List<string> firsts = IconSnapshotStore.DailyFirsts(new[] { dayOneLate, dayTwo, dayOneEarly });

		Assert.Equal(new[] { dayTwo, dayOneEarly }, firsts);
	}

	[Fact]
	public void Save_WritesReadableFileAndPrunes()
	{
		string dir = Path.Combine(Path.GetTempPath(), "lucio-snapshots-" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.CreateDirectory(dir);
			string stale = IconSnapshot.FileNameFor(Now.AddDays(-30).AddHours(5));
			File.WriteAllText(Path.Combine(dir, IconSnapshot.FileNameFor(Now.AddDays(-30))), "{}");
			File.WriteAllText(Path.Combine(dir, stale), "{}");

			var snapshot = new IconSnapshot(Now, new List<IconPlacement> { new(@"C:\Desk\a.txt", "a", 3, 4) });
			string path = IconSnapshotStore.Save(dir, snapshot, keepDays: 14);

			Assert.Equal(snapshot.Icons, IconSnapshot.FromJson(File.ReadAllText(path)).Icons);
			Assert.False(File.Exists(Path.Combine(dir, stale)));
			Assert.False(File.Exists(path + ".tmp"));
			Assert.Equal(2, Directory.GetFiles(dir).Length);
		}
		finally
		{
			Directory.Delete(dir, recursive: true);
		}
	}
}
