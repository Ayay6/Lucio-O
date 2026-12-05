using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace LucioO.Core;

/// <summary>
/// Where one desktop icon sat. <see cref="Id"/> is the shell's parsing name (a full path, or ::{GUID}
/// for items such as the Recycle Bin), which stays the same when explorer refreshes or re-sorts the
/// desktop; list indices do not, so they can never be used to put icons back.
/// <see cref="X"/>/<see cref="Y"/> are in the desktop view's own coordinates, the ones explorer takes
/// back when placing an item.
/// </summary>
public sealed record IconPlacement(string Id, string Name, int X, int Y);

/// <summary>The whole desktop layout at one moment, as written to disk before the pet may move anything.</summary>
public sealed record IconSnapshot(DateTime TakenAt, IReadOnlyList<IconPlacement> Icons)
{
	private const string Prefix = "icons-";
	private const string Extension = ".json";
	private const string StampFormat = "yyyyMMdd-HHmmss";

	private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

	/// <summary>File name for a snapshot taken at <paramref name="takenAt"/> (local time); sorts chronologically.</summary>
	public static string FileNameFor(DateTime takenAt) =>
		Prefix + takenAt.ToString(StampFormat, CultureInfo.InvariantCulture) + Extension;

	/// <summary>Reads the time back out of a snapshot file name; false for any other file.</summary>
	public static bool TryParseFileName(string fileName, out DateTime takenAt)
	{
		takenAt = default;
		if (!fileName.StartsWith(Prefix, StringComparison.Ordinal) || !fileName.EndsWith(Extension, StringComparison.Ordinal))
		{
			return false;
		}
		string stamp = fileName.Substring(Prefix.Length, fileName.Length - Prefix.Length - Extension.Length);
		return DateTime.TryParseExact(stamp, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out takenAt);
	}

	public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

	/// <summary>Parses a snapshot; throws <see cref="JsonException"/> on a damaged or foreign file.</summary>
	public static IconSnapshot FromJson(string json)
	{
		IconSnapshot? snapshot = JsonSerializer.Deserialize<IconSnapshot>(json, JsonOptions);
		if (snapshot?.Icons is null)
		{
			throw new JsonException("Not an icon snapshot.");
		}
		foreach (IconPlacement icon in snapshot.Icons)
		{
			if (string.IsNullOrEmpty(icon?.Id))
			{
				throw new JsonException("Icon snapshot entry without an id.");
			}
		}
		return snapshot;
	}

	/// <summary>
	/// Where icons on the desktop now should go to match this snapshot, as (index into
	/// <paramref name="currentIds"/>, saved placement). Matching is by id, ignoring case like Windows paths.
	/// Icons the snapshot does not know (created since) are left out, so a restore never moves them.
	/// </summary>
	public List<(int CurrentIndex, IconPlacement Target)> PlanRestore(IReadOnlyList<string> currentIds)
	{
		var byId = new Dictionary<string, IconPlacement>(StringComparer.OrdinalIgnoreCase);
		foreach (IconPlacement icon in Icons)
		{
			byId.TryAdd(icon.Id, icon);
		}
		var plan = new List<(int, IconPlacement)>();
		for (int i = 0; i < currentIds.Count; i++)
		{
			if (byId.TryGetValue(currentIds[i], out IconPlacement? icon))
			{
				plan.Add((i, icon));
			}
		}
		return plan;
	}

	/// <summary>Menu label for a snapshot file: its local date and time, e.g. "2026-12-05 09:12"; null for other files.</summary>
	public static string? Label(string fileName) =>
		TryParseFileName(fileName, out DateTime takenAt)
			? takenAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
			: null;
}

/// <summary>
/// The folder of saved snapshots. One snapshot is written per start. The first snapshot of each day is
/// kept for good: it is the one most likely taken before the pet touched anything that day, so it is
/// the default to restore. Later ones expire after <c>keepDays</c>.
/// </summary>
public static class IconSnapshotStore
{
	/// <summary>Writes the snapshot (all or nothing) and prunes expired ones. Returns the new file's path.</summary>
	public static string Save(string directory, IconSnapshot snapshot, int keepDays)
	{
		Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, IconSnapshot.FileNameFor(snapshot.TakenAt));
		// Write aside and rename, so a crash mid-write never leaves a half snapshot that looks valid.
		string temp = path + ".tmp";
		File.WriteAllText(temp, snapshot.ToJson());
		File.Move(temp, path, overwrite: true);
		Prune(directory, snapshot.TakenAt, keepDays);
		return path;
	}

	/// <summary>Deletes the snapshots <see cref="SelectExpired"/> picks; a file that can't be deleted is left for next time.</summary>
	public static void Prune(string directory, DateTime now, int keepDays)
	{
		var names = new List<string>();
		foreach (string file in Directory.EnumerateFiles(directory))
		{
			names.Add(Path.GetFileName(file));
		}
		foreach (string name in SelectExpired(names, now, keepDays))
		{
			try
			{
				File.Delete(Path.Combine(directory, name));
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}

	/// <summary>
	/// Of <paramref name="fileNames"/>, the snapshots to delete: not the first of their day, and taken more
	/// than <paramref name="keepDays"/> days before <paramref name="now"/>. Other files are never selected.
	/// </summary>
	public static List<string> SelectExpired(IEnumerable<string> fileNames, DateTime now, int keepDays)
	{
		var firstOfDay = new Dictionary<DateTime, DateTime>();
		var snapshots = new List<(string Name, DateTime TakenAt)>();
		foreach (string name in fileNames)
		{
			if (!IconSnapshot.TryParseFileName(name, out DateTime takenAt))
			{
				continue;
			}
			snapshots.Add((name, takenAt));
			if (!firstOfDay.TryGetValue(takenAt.Date, out DateTime first) || takenAt < first)
			{
				firstOfDay[takenAt.Date] = takenAt;
			}
		}

		DateTime cutoff = now.AddDays(-keepDays);
		var expired = new List<string>();
		foreach ((string name, DateTime takenAt) in snapshots)
		{
			if (takenAt < cutoff && firstOfDay[takenAt.Date] != takenAt)
			{
				expired.Add(name);
			}
		}
		return expired;
	}

	/// <summary>The first snapshot of each day, newest day first: the restore candidates.</summary>
	public static List<string> DailyFirsts(IEnumerable<string> fileNames)
	{
		var firstOfDay = new SortedDictionary<DateTime, (string Name, DateTime TakenAt)>();
		foreach (string name in fileNames)
		{
			if (IconSnapshot.TryParseFileName(name, out DateTime takenAt)
				&& (!firstOfDay.TryGetValue(takenAt.Date, out var first) || takenAt < first.TakenAt))
			{
				firstOfDay[takenAt.Date] = (name, takenAt);
			}
		}
		var result = new List<string>();
		foreach (var entry in firstOfDay.Values)
		{
			result.Insert(0, entry.Name);
		}
		return result;
	}
}
