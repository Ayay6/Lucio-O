using System;
using System.Runtime.InteropServices;
using LucioO.Platform.Win32;

namespace LucioO.Platform;

/// <summary>
/// The desktop's "Align icons to grid" setting, read and changed through explorer's own view
/// (IFolderView2 folder flags), exactly as the desktop's View menu does. With it on, explorer snaps every
/// icon the pet places to a grid cell, so pushed icons jump instead of landing where the wave put them.
/// Call from the main thread (the shell view is a COM object bound to it).
/// </summary>
public static class DesktopGridSnap
{
	/// <summary>Whether "Align icons to grid" is on, or null if the desktop could not be reached.</summary>
	public static bool? IsOn()
	{
		ShellInterop.IFolderView2? view = Find();
		if (view is null)
		{
			return null;
		}
		try
		{
			return (view.GetCurrentFolderFlags() & ShellInterop.FwfSnapToGrid) != 0;
		}
		catch (COMException)
		{
			return null;
		}
	}

	/// <summary>Turns "Align icons to grid" on or off. False if the desktop could not be reached.</summary>
	public static bool Set(bool on)
	{
		ShellInterop.IFolderView2? view = Find();
		if (view is null)
		{
			return false;
		}
		try
		{
			view.SetCurrentFolderFlags(ShellInterop.FwfSnapToGrid, on ? ShellInterop.FwfSnapToGrid : 0);
			return true;
		}
		catch (COMException)
		{
			return false;
		}
	}

	private static ShellInterop.IFolderView2? Find()
	{
		if (!OperatingSystem.IsWindows())
		{
			return null;
		}
		try
		{
			return ShellInterop.FindDesktopFolderView() as ShellInterop.IFolderView2;
		}
		catch (Exception e) when (e is COMException or InvalidCastException)
		{
			return null;
		}
	}
}
