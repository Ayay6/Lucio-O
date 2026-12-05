using System;
using System.Threading;

namespace LucioO.Platform;

/// <summary>
/// Makes sure only one pet runs per user session. Two pets would each push the same desktop icons and
/// double the cost of a full-screen transparent window, so a second launch just quits. The guard is a
/// named mutex held for the life of the process; Windows releases it when the process ends, even after
/// a crash, so a stale lock can never block the next start.
/// </summary>
public static class SingleInstance
{
	/// <summary>"Local\" = per user session: another signed-in user may run their own pet.</summary>
	private const string MutexName = @"Local\LucioO.SingleInstance";

	// Held in a field so the mutex lives (and stays owned) as long as the process.
	private static Mutex? _mutex;

	/// <summary>True if this process is the only pet (it now holds the lock); false if another pet already runs.</summary>
	public static bool TryAcquire()
	{
		if (_mutex is not null)
		{
			return true;
		}
		var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
		if (!createdNew)
		{
			mutex.Dispose();
			return false;
		}
		_mutex = mutex;
		return true;
	}
}
