using System;
using Godot;
using LucioO.Platform.Win32;

namespace LucioO.Platform;

/// <summary>
/// A second transparent, click-through window that sits just above the desktop icons and below every app
/// window, for effects that belong to the desktop rather than to the pet (the shields on pushed icons).
/// The pet's own window is always on top, so anything drawn there would float over the user's apps.
/// </summary>
/// <remarks>
/// While nothing is drawn the window is hidden (natively, so Godot keeps the window and its GL surface) and
/// its viewport stops rendering, so an idle underlay costs nothing. Resizing it to a pixel instead left
/// the old full-screen surface behind as an opaque black rectangle. Each time it is shown it is slotted
/// back right above the desktop: apps raised since then stay above it, and one that was sent to the back
/// cannot end up under it.
/// </remarks>
public partial class DesktopUnderlay : Node
{
	private Window? _window;
	private IntPtr _hwnd;
	private bool _active;

	/// <summary>Add drawing nodes here; they draw in the same window-local coordinates as the pet's window.</summary>
	public Node Host => _window ?? (Node)this;

	/// <summary>Creates the window over <paramref name="screenRect"/> (Godot screen coordinates), idle.</summary>
	public void Begin(Rect2I screenRect)
	{
		_window = new Window
		{
			Name = "UnderlayWindow",
			Title = "Lucio-O underlay",
			Borderless = true,
			Transparent = true,
			TransparentBg = true,
			Unfocusable = true,
			AlwaysOnTop = false,
			Transient = false,
			Position = screenRect.Position,
			// Created tiny so the first (unpainted) frame cannot flash over the screen; it grows once hidden.
			Size = Vector2I.One,
		};
		AddChild(_window);
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		_hwnd = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, _window.GetWindowId());
		if (_hwnd == IntPtr.Zero)
		{
			return;
		}
		// Click-through like the pet's window, but always; no taskbar button, never activated.
		long style = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GwlExStyle).ToInt64();
		style = (style | NativeMethods.WsExLayered | NativeMethods.WsExTransparent | NativeMethods.WsExToolWindow | NativeMethods.WsExNoActivate)
			& ~NativeMethods.WsExAppWindow;
		NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GwlExStyle, new IntPtr(style));
		NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, 255, NativeMethods.LwaAlpha);
		// Starts hidden (idle); hiding also makes the taskbar reread the tool-window style on the next show.
		NativeMethods.ShowWindow(_hwnd, NativeMethods.SwHide);
		RenderingServer.ViewportSetActive(_window.GetViewportRid(), false);
		_window.Size = screenRect.Size;
	}

	/// <summary>Shows the window (and renders it) while something is drawn, hides it otherwise.</summary>
	public void SetActive(bool active)
	{
		if (active == _active || _window is null || _hwnd == IntPtr.Zero)
		{
			return;
		}
		_active = active;
		RenderingServer.ViewportSetActive(_window.GetViewportRid(), active);
		if (active)
		{
			NativeMethods.ShowWindow(_hwnd, NativeMethods.SwShowNoActivate);
			PlaceAboveDesktop();
		}
		else
		{
			NativeMethods.ShowWindow(_hwnd, NativeMethods.SwHide);
		}
	}

	/// <summary>Puts the window directly above the window that holds the desktop icons.</summary>
	private void PlaceAboveDesktop()
	{
		if (_hwnd == IntPtr.Zero)
		{
			return;
		}
		IntPtr defView = DesktopIcons.FindDefView();
		IntPtr desktop = defView == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetAncestor(defView, NativeMethods.GaRoot);
		if (desktop == IntPtr.Zero)
		{
			return;
		}
		IntPtr above = NativeMethods.GetWindow(desktop, NativeMethods.GwHwndPrev);
		if (above == _hwnd)
		{
			return;
		}
		// Inserting after a topmost window would make this one topmost; with no app window between, the top
		// of the normal band is directly above the desktop anyway.
		bool aboveIsTopmost = above != IntPtr.Zero
			&& (NativeMethods.GetWindowLongPtr(above, NativeMethods.GwlExStyle).ToInt64() & NativeMethods.WsExTopmost) != 0;
		IntPtr insertAfter = above == IntPtr.Zero || aboveIsTopmost ? NativeMethods.HwndNoTopmost : above;
		NativeMethods.SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0,
			NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder);
	}
}
