using System;
using System.Runtime.InteropServices;

namespace LucioO.Platform.Win32;

/// <summary>
/// COM interfaces for reaching the desktop's shell view (the approach from Raymond Chen's
/// "Manipulating the positions of desktop icons"). Placing icons through IFolderView, rather than
/// only the list view control, updates explorer's own layout, so a desktop refresh keeps them there.
/// Only the methods used are declared; _VtblGapN_M reserves the vtable slots in between.
/// </summary>
internal static class ShellInterop
{
	public static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
	public static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
	public static readonly Guid IidShellBrowser = new("000214E2-0000-0000-C000-000000000046");
	public const int CsidlDesktop = 0;
	public const int SwcDesktop = 8;
	public const int SwfoNeedDispatch = 1;
	public const uint SvsiPositionItem = 0x80;
	public static readonly Guid IidShellFolder = new("000214E6-0000-0000-C000-000000000046");
	/// <summary>SVGIO_ALLVIEW: every item in the view, not only the selected ones.</summary>
	public const uint SvgioAllView = 2;
	public const uint ShgdnNormal = 0;
	/// <summary>SHGDN_FORPARSING: a full path, or ::{GUID} for virtual items; unique on the desktop.</summary>
	public const uint ShgdnForParsing = 0x8000;
	/// <summary>Size of STRRET on 64-bit Windows: 4-byte type, padding, 260-byte union aligned to 8.</summary>
	public const int StrRetSize = 272;

	[ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
	public interface IShellWindows
	{
		// get_Count, Item, _NewEnum, Register, RegisterPending, Revoke, OnNavigate, OnActivated
		void _VtblGap1_8();

		[return: MarshalAs(UnmanagedType.IDispatch)]
		object FindWindowSW([In, MarshalAs(UnmanagedType.Struct)] ref object location,
			[In, MarshalAs(UnmanagedType.Struct)] ref object locationRoot, int windowClass, out int hwnd, int options);
	}

	[ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IServiceProvider
	{
		[return: MarshalAs(UnmanagedType.IUnknown)]
		object QueryService(in Guid service, in Guid riid);
	}

	[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IShellBrowser
	{
		// IOleWindow: GetWindow, ContextSensitiveHelp; then InsertMenusSB .. SendControlMsg
		void _VtblGap1_12();

		[return: MarshalAs(UnmanagedType.IUnknown)]
		object QueryActiveShellView();
	}

	[ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IFolderView
	{
		// GetCurrentViewMode, SetCurrentViewMode
		void _VtblGap1_2();

		[return: MarshalAs(UnmanagedType.IUnknown)]
		object GetFolder(in Guid riid);

		IntPtr Item(int index);

		int ItemCount(uint flags);

		// Items, GetSelectionMarkedItem, GetFocusedItem
		void _VtblGap2_3();

		NativeMethods.Point GetItemPosition(IntPtr pidl);

		// GetSpacing, GetDefaultSpacing
		void _VtblGap3_2();

		/// <summary>S_OK (0) when auto-arrange is on, S_FALSE (1) when off.</summary>
		[PreserveSig]
		int GetAutoArrange();

		// SelectItem
		void _VtblGap4_1();

		void SelectAndPositionItems(uint count, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls,
			[In, MarshalAs(UnmanagedType.LPArray)] NativeMethods.Point[] points, uint flags);
	}

	/// <summary>FWF_SNAPTOGRID: the view's "Align icons to grid".</summary>
	public const uint FwfSnapToGrid = 0x4;

	[ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IFolderView2
	{
		// IFolderView's 14 methods, then SetGroupBy, GetGroupBy, SetViewProperty, GetViewProperty,
		// SetTileViewProperties, SetExtendedTileViewProperties, SetText
		void _VtblGap1_21();

		void SetCurrentFolderFlags(uint mask, uint flags);

		uint GetCurrentFolderFlags();
	}

	[ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IShellFolder
	{
		// ParseDisplayName, EnumObjects, BindToObject, BindToStorage, CompareIDs, CreateViewObject,
		// GetAttributesOf, GetUIObjectOf
		void _VtblGap1_8();

		/// <summary><paramref name="name"/> points to a caller-owned STRRET buffer of <see cref="StrRetSize"/> bytes.</summary>
		void GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
	}

	/// <summary>Turns a STRRET into a string and frees whatever the STRRET owned.</summary>
	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
	public static extern void StrRetToBSTR(IntPtr strRet, IntPtr pidl, [MarshalAs(UnmanagedType.BStr)] out string name);

	/// <summary>The desktop's folder view, or null if explorer's desktop is not available.</summary>
	[System.Runtime.Versioning.SupportedOSPlatform("windows")]
	public static IFolderView? FindDesktopFolderView()
	{
		Type? type = Type.GetTypeFromCLSID(ClsidShellWindows);
		if (type is null || Activator.CreateInstance(type) is not IShellWindows windows)
		{
			return null;
		}
		object location = CsidlDesktop;
		// A null VARIANT marshals as VT_EMPTY, which FindWindowSW expects for the unused root.
		object empty = null!;
		object dispatch = windows.FindWindowSW(ref location, ref empty, SwcDesktop, out _, SwfoNeedDispatch);
		if (dispatch is not IServiceProvider provider)
		{
			return null;
		}
		var browser = (IShellBrowser)provider.QueryService(SidTopLevelBrowser, IidShellBrowser);
		return browser.QueryActiveShellView() as IFolderView;
	}
}
