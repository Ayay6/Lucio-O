using System;
using Godot;

namespace LucioO.Pet.Input;

public enum ReleaseKind
{
	/// <summary>Moved or held: throw with the hand's velocity.</summary>
	Throw,
	/// <summary>A single quick click (decided after the double-click window passed).</summary>
	Click,
	/// <summary>Two quick clicks.</summary>
	DoubleClick,
}

/// <summary>
/// Turns raw mouse events into intents. Outside a drag the window only receives mouse events
/// inside the pet's region, so every press that arrives here is a press on the pet.
/// Pressing grabs immediately (so a moving pet can be caught). A quick click keeps the pet held in
/// place for the double-click window, so the second click can still land on it; only then is it
/// decided whether that was a click (jump) or a double-click (switch mode).
/// </summary>
public partial class PetInput : Node
{
	/// <summary>Cursor travel (px) beyond which a press is a drag, not a click.</summary>
	[Export] public float DragThreshold { get; set; } = 6f;
	/// <summary>A press held longer than this (s) is never a click, even without moving.</summary>
	[Export] public float ClickMaxDuration { get; set; } = 0.25f;
	/// <summary>Time after a click (s) in which a second press counts as a double-click.</summary>
	[Export] public float DoubleClickWindow { get; set; } = 0.25f;

	/// <summary>Argument: window-local cursor position.</summary>
	public event Action<Vector2>? GrabStarted;
	public event Action<Vector2>? DragMoved;
	/// <summary>The button went up (the drag-time mouse capture can end); the decision may come later.</summary>
	public event Action? ButtonReleased;
	/// <summary>What the press turned out to be. The pet stays held until this fires.</summary>
	public event Action<ReleaseKind>? Released;
	/// <summary>Right-click on the pet. Argument: cursor position in screen pixels, for the menu.</summary>
	public event Action<Vector2I>? MenuRequested;

	private bool _held;
	private bool _moved;
	private bool _pendingClick;
	private bool _swallowNextRelease;
	private Vector2 _pressPosition;
	private ulong _pressTimeMs;
	private ulong _clickTimeMs;

	public override void _UnhandledInput(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when _pendingClick:
				_pendingClick = false;
				_swallowNextRelease = true;
				Released?.Invoke(ReleaseKind.DoubleClick);
				break;

			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press when !_held:
				_held = true;
				_moved = false;
				_pressPosition = press.Position;
				_pressTimeMs = Time.GetTicksMsec();
				Godot.Input.SetDefaultCursorShape(Godot.Input.CursorShape.Drag);
				GrabStarted?.Invoke(press.Position);
				break;

			case InputEventMouseMotion motion when _held:
				if (motion.Position.DistanceTo(_pressPosition) > DragThreshold)
				{
					_moved = true;
				}
				DragMoved?.Invoke(motion.Position);
				break;

			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _swallowNextRelease:
				_swallowNextRelease = false;
				break;

			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _held:
				float heldSeconds = (Time.GetTicksMsec() - _pressTimeMs) / 1000f;
				EndHold(isClick: !_moved && heldSeconds <= ClickMaxDuration);
				break;

			case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when !_held && !_pendingClick:
				MenuRequested?.Invoke(DisplayServer.MouseGetPosition());
				break;
		}
	}

	public override void _Process(double delta)
	{
		if (_pendingClick && (Time.GetTicksMsec() - _clickTimeMs) / 1000f > DoubleClickWindow)
		{
			_pendingClick = false;
			Released?.Invoke(ReleaseKind.Click);
		}
	}

	public override void _Notification(int what)
	{
		// Alt-Tab or similar mid-drag: the release will never arrive, so let go now.
		if (what == NotificationApplicationFocusOut && _held)
		{
			EndHold(isClick: false);
		}
	}

	private void EndHold(bool isClick)
	{
		_held = false;
		Godot.Input.SetDefaultCursorShape(Godot.Input.CursorShape.Arrow);
		ButtonReleased?.Invoke();
		if (isClick)
		{
			_pendingClick = true;
			_clickTimeMs = Time.GetTicksMsec();
		}
		else
		{
			Released?.Invoke(ReleaseKind.Throw);
		}
	}
}
