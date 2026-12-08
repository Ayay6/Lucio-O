# Architecture

## 1. Scene structure

```
Main (Node2D)                       src/app/Main.tscn + Main.cs: composition root, wiring only
├── DesktopWindow (Node)            src/platform/DesktopWindow.cs
│     transparent / topmost / borderless window; reads the usable area; sets the clickable region
├── Pet (Node)                      src/pet/logic/PetController.cs: no drawing at all
│     owns (plain C# objects, not nodes):
│     ├── PetBody                   position, velocity, perimeter coordinate s, rotation, lean/squash springs
│     ├── locomotion states         WallRide / Airborne / Landing / Dragged (later: Dodge)
│     ├── WanderBrain               random timers: jump, turn around, change speed (intents only)
│     ├── CompanionBrain            Companion play style: ride home and stay (intents only)
│     └── mode (step 8)             Speed / Heal (orthogonal to the locomotion states)
├── PetView (Node2D)                FrogView : PetView (the base class handles interpolation + clickable region)
├── PetInput (Node)                 src/pet/input/PetInput.cs
│     mouse events → intents: grab, drag, throw, click (jump), double-click (toggle mode), quit
├── FxLayer (Node2D, step 9)        src/pet/fx/FxLayer.cs: sound / heal waves sprayed from the speaker
├── IconPusher (Node)               src/pet/fx/IconPusher.cs: the waves push desktop icons
├── WindowTracker (Node)            src/platform/WindowTracker.cs: other windows as walls
└── PetMenu (Node)                  src/ui/PetMenu.cs: tray icon + the menu (pause icon pushing, hide frog, quit)
```

States and the brain are plain C# objects rather than nodes because they need nothing from the scene
tree; that keeps them light and easy to test on their own later.

The two state machines are orthogonal: locomotion (on a wall / in the air / being dragged…) and mode
(speed / heal) combine freely. A single big state machine would need 5 × 2 = 10 states and would be
hard to extend.

## 2. Logic ↔ presentation contract

This is the most important boundary in the project. The presentation layer (view + fx) learns about
the character **only** through the following two things:

### PetSnapshot (produced by logic every physics frame, read-only)

| Field | Type | Meaning |
|---|---|---|
| Position | Vector2 | usable-area local coordinates |
| Velocity | Vector2 | world velocity |
| Rotation | float | final body rotation (wall alignment + lean / air pose / swinging while held); 0 = standing on the floor |
| Facing | int | +1 = moving towards body-local +X (right), -1 = towards local -X |
| SurfaceNormal | Vector2 | on a wall = the wall's normal; in the air = Vector2.Zero |
| Lean | float | lean towards the direction of travel (already included in Rotation; for art that wants a lean pose) |
| Squash | float | 0 = normal, >0 squashed, <0 stretched (landing compression / rebound) |
| Locomotion | enum | WallRide / Airborne / Landing / Dragged (later: Dodge) |
| Mode | enum | Speed / Heal |
| SpeedRatio | float | 0..1, current speed / mode limit, drives effect intensity |
| Resting | bool | resting in place after being dropped |
| UltCharge | float | 0..1, the ultimate's charge (5d) |
| UltWindUp | float | 0 normally; rises 0..1 during the short warning before the ultimate fires |

### PetEvents (one-off C# events on PetController)

Implemented: `Ticked(snapshot)`, `Jumped(fromNormal)`, `Landed(impactSpeed, normal)`, `Grabbed()`,
`Thrown(velocity)`, `ModeChanged(mode)`, `SkillCast(mode)`, `UltCast(mode)`. Later: `Dodged(dir)`.

### Why this lets the art be swapped

- **Sprite frames**: `SpriteFramesView : PetView` picks the animation from `Locomotion`; `Rotation/Squash`
  are still applied procedurally on top of the sprite, so the art only needs a few loops.
- **Spine**: `SpineView : PetView`, `Locomotion` → animation track, `SpeedRatio` → animation speed / blend weight.
- **Live2D**: not recommended (see the art notes in the roadmap).

## 3. Motion model

### SurfaceWorld: where walls come from (introduced in Phase 1.5)

`src/core/SurfaceWorld.cs` (pure math, unit tested). Motion logic only asks it "what did I hit?":
`FindBlocker` (hitting another surface while riding), `FindContact` (the surface touched while flying),
`CastHorizontal` (aiming a zigzag jump). `WindowTracker` (platform) enumerates windows every 0.1 s and,
when something changed, updates it through `PetController.UpdateObstacles`.

- **Screen**: one rectangle; the character rides its **inside** (normals point inwards)
- **Other windows**: one rectangle each; the character rides their **outside** (normals point outwards).
  Same perimeter code, normals flipped
- Replaceable sources: `ScreenSurfaceSource` (Phase 1), `Win32WindowSource` (Phase 1.5)
- Each surface has a stable id; when a window moves the character moves with it (inherits the window's
  velocity); when a window closes or is minimized the character falls
- Riding into another surface (floor → window side, window top → screen edge) "transfers" onto it; at
  an inner corner it turns away from the old surface (starts climbing)
- Riding under a window (normal pointing down beyond `UndersideFallThreshold`) makes it fall: it never
  hangs upside down under a window
- Occlusion: a window covered ≥35% by higher windows is ignored entirely (coarse, see roadmap 13)

### Zigzag jumps (WanderBrain + PetBody.JumpAcross)

- On a side wall, `CastHorizontal` looks for the wall straight across (screen edge or window side);
  it only jumps if the distance is within `ZigzagDistance`
- `JumpAcross(distance, rise)` solves the trajectory: flight time = max(distance / `WallJumpSpeed`,
  `MinHopTime`), vertical launch speed chosen so the landing point is `rise` above the takeoff point →
  it lands slightly higher on the opposite wall
- A run of 2–6 hops with a `ZigzagDelay` pause between them; ends near the ceiling (`CeilingMargin`);
  followed by a `ZigzagCooldown`
- Triggers: the jump timer fires while on a side wall (`ZigzagStartChance`), or it just arrived on a
  side wall (`ZigzagOnArrivalChance`)
- Clicking the character while it is on a side wall also makes it zigzag towards the opposite wall

### Perimeter parameterization (src/core/PerimeterPath.cs)

The usable-area rectangle → one closed route, addressed by a 1D coordinate `s ∈ [0, P)`, positive
clockwise. Corners are not right angles but quarter circles of radius `CornerRadius`, so speed stays
continuous and rotation smooth through corners.

```
SurfacePoint Sample(float s)   // position, tangent, normal; pure function, testable
float Project(Vector2 point)  // snap to the nearest wall on landing / drag release
```

### On a wall (WallRide)

- State: `s`, `v_s` (signed velocity along the perimeter)
- `v_s` approaches the target speed: `Acceleration` to speed up, `Braking` to slow down / turn around;
  never assigned directly
- Target speed = cruise speed × the brain's multiplier × slope factor (climbing is slower by
  `SlopeSpeedFactor`, going down is faster); 0 while resting
- `lean` = f(v_s, acceleration), smoothed by a spring (wobbles once, then settles)

### In the air (Airborne)

- 2D ballistics: `velocity += gravity * delta`, gravity points down (the bottom of the screen is the "floor")
- Launch velocity = wall normal × jump force (floor `FloorJumpSpeed`, side wall `WallJumpSpeed` plus
  upward `WallJumpLift`) + tangential velocity × `JumpTangentKeep` → it can jump from the left wall to the right wall
- **No flipping** (character trait: no backflips). In the air the body smoothly rights itself
  (`AirAlignRate`) and tilts forward slightly with horizontal speed (`AirTiltPerSpeed`); after landing it
  aligns to the wall along the shortest path
- Only "moving towards an edge and crossing it" counts as contact (the takeoff edge does not) →
  snap (`Project`) → Landing

### Landing

- `squash` is a damped spring: the harder the impact, the larger the initial compression, then it
  overshoots and settles
- Lasts ~0.15–0.25 s, then back to WallRide keeping the tangential speed

### Frame-rate independence

Damping always uses `Smoothing.ExpDecay` (src/core/Smoothing.cs); springs use semi-implicit Euler.

## 4. Input intents (src/pet/input)

| Mouse action | Detection | Intent |
|---|---|---|
| Press on the character | left button down | `GrabStarted` → grabbed immediately (works on a moving character too); the window takes all mouse input |
| Drag | mouse motion | `DragMoved` → the character follows the cursor and swings with horizontal hand speed |
| Quick click | released within 0.25 s and moved < 6 px | `Released(wasClick: true)` → put back where it was and jump (if it was on a wall) |
| Throw / let go | any other release | `Released(false)` → thrown with the smoothed hand speed (capped by `MaxThrowSpeed`); letting go slowly = falls. After landing it rests in place for `RestAfterDrop` (1–2 s; `WanderBrain.BeginRest`, `PetBody.Resting` sets the target speed to 0 and it brakes normally); a click wakes it |
| Switch away | focus lost during a drag | treated as a release, so it never "sticks to the hand" |
| Double-click the character (step 8) | `InputEventMouseButton.DoubleClick` | toggle mode |
| Right-click the character | `InputEventMouseButton` right | `MenuRequested(screenPos)` → the same menu as the tray icon |
| Cursor approaches (step 7) | polling `DisplayServer.MouseGetPosition()` | Dodge (with cooldown) |

"Grab on press" turns a click into "pick up and put down": on a quick click the character is put back
on the wall and then jumps, which looks the same as jumping directly. On a double-click the first click
jumps once; that trade-off is intentional.

## 5. Modes

A mode is just `PetController.Mode` + the `ModeChanged` event, orthogonal to locomotion (no separate
state machine class).

| | Speed (green) | Heal (yellow) |
|---|---|---|
| Target speed | cruise speed ×1 | ×`HealSpeedFactor` (0.55) |
| Effect (`FxLayer`, three waves per `SkillCast`, every 5 s) | narrow, fast green sound-wave arcs from the speaker | wide, slow yellow heal-wave arcs + glow |
| Shoe glow (`FrogView`) | green, longer trail the faster it goes | yellow |
| Switching | `PetBody.ModeSpeedFactor` changes → the existing acceleration/braking smooths it; speaker color changes at once; the next skill uses the new color | same |

- Automatic switching: `WanderBrain.ShouldSwitchMode`, every `ModeSwitchInterval` (15–40 s)
- Manual switching: double-click. After one click the character is "held" for `DoubleClickWindow`
  (0.25 s) waiting for the second, so the second click always lands; only on timeout is it a single
  click → jump
- The skill beat is a logic event, `PetController.SkillCast` (every `SkillInterval`): FxLayer sprays
  the waves and PetView's `OnSkillCast` plays the raise-the-speaker pose, in sync

## 5d. Play styles: Dynamic and Companion

`PetController.PlayStyle` (picked in the menu, saved as `play_style` in `user://settings.cfg`) is
orthogonal to both locomotion and `PetMode`. Dynamic is everything above. Companion keeps the user
company instead:

- `CompanionBrain` replaces `WanderBrain`: no jumps, turns, zigzags, automatic mode flips, skill casts
  or ultimate (the charge pauses where it is), so nothing is ever pushed
- It rides home: the floor `CompanionHomeFromRight` (10% of the usable width, so the same spot on any
  screen; 256 px at 2560) left of the usable area's right edge,
  along the shorter way round the room at `CompanionSpeedFactor` of cruise speed. On a window it rides
  toward home along the top, or down the side, until rounding the bottom corner drops it off
- Arrival needs no snapping: `PetBody.SpeedLimit` is capped at `Homing.ArrivalSpeed` (v = sqrt(2ad),
  with a = `CompanionArriveBraking` × Braking) for the distance left, so ordinary braking eases it to a
  stop on the spot. There it rests (`PetBody.Resting`) facing the screen center
- It only sits on edges that face up (normal at least `CompanionSitNormal` (0.97) up: the floor, window
  tops). On a wall it slides down; under a ceiling (normal more than `CompanionLetGoNormal` down) it lets
  go and drops (`PetBody.LetGo`). So it never rides walls or ceilings on the way home either
- The user can still drag it anywhere. Let go, it is not thrown. If a wall is beside it (a window
  side or a screen edge within `CompanionWallSnapDistance`, found with `SurfaceWorld.CastHorizontal`)
  it hops sideways onto it (`CompanionWallSnapSpeed`) and slides down it until it lands on something
  it can sit on, then stays there (user request).
  Otherwise it drops straight down and stays on the first edge below it can sit on (a window top or the
  floor). Gravity speeds the drop up as usual
  and the landing squash gives a small bounce; after a drop of more than half the screen height
  (`CompanionDustDropShare`) `PetController.DustLanding` fires and DustLayer (src/pet/fx) rolls out a
  puff of dust both ways along the surface (10 pooled soft blobs, premultiplied, 0.75 s)
  (`CompanionReturnHomeAfter` > 0 sends it home after that long). A click is a small hop on the spot
- Switching back to Dynamic lifts the caps and the pet sets off again; the first cast comes a little
  later, as at startup
- In the menu, "Pause icon pushing" and "Auto ultimate" are greyed out in Companion mode

## 5a. Ultimate charge (src/core/UltMeter.cs)

- `UltMeter` (core, pure, unit tested) fills with **time**, on every tick. Each charge takes a random time
  between `UltMinSeconds` and `UltMaxSeconds` (MotionTuning, 120–180 s), drawn again after every release,
  so the ultimate comes at irregular moments
- Pushed icons speed it up: `IconPusher.IconsPushed` (one per icon a skill wave starts pushing) is wired by
  `Main` to `PetController.FeedUlt`, which adds `UltSecondsPerPushedIcon` (2 s) worth of charge per icon.
  Logic never references the effects; only the composition root connects them
- When full and auto-release is on, it winds up for `UltWindUpSeconds` (1.2 s), then `PetController.UltCast`
  fires and the charge empties. A wind-up pauses while the frog is held or resting and carries on after,
  so being picked up mid-flash delays the ultimate instead of losing it
- With "Auto ultimate" unchecked in the menu (7) a full charge just waits; checking it again releases it
- `FrogView` shows the charge on the speaker's indicator light: dim when empty, brighter with a growing
  halo as it fills, a slow breathing glow when full, a flash that speeds up during the wind-up. The
  "Ultimate light" export group tunes it. The light and halo use the mode accent, so the look stays the
  frog's own
- `UltCast` releases the sound barrier: a full green ring over the whole screen (5b) that pushes the
  `UltMaxIcons` (12) icons nearest the pet as it reaches them (5c)
- `-- --ult-seconds N` fills it in N seconds to try it quickly; `-- --debug-motion` prints `[ult]` lines

## 5b. Effects layer (src/pet/fx/FxLayer.cs)

- Drawn behind the character (before PetView in the scene tree), but `ProcessPriority = 1` makes it use
  this frame's character position
- Fixed-size object pool (12 waves); when full the oldest is reused: no GC while running
- Waves spray from `PetView.MuzzlePosition` along `MuzzleDirection` and follow the speaker (the character
  is faster than the waves and would catch up otherwise). A new view for different art only needs to
  override `MuzzleLocal` to point at its horn
- No afterimages or speed lines (user feedback: too dizzying); motion is conveyed only by the shoe glow
- All sizes are multiples of `BodyRadius`
- **Sound barrier** (on `UltCast`): one full ring in the mode color at the moment of casting (speed green, heal yellow;
  `FxLayer.ModeColor`), grows at
  `BarrierSpeed` from the speaker's position at the moment of casting. Unlike the skill waves its origin
  stays put, so the ring reads as a shockwave rather than a spray. Two fainter echo rings follow behind
  the front; it ends once the echoes have left the window (`SoundBarrier.CoverRadius`, core). It fades
  like the skill waves, for one visual style: a quick soft fade-in, then fading as (1 - t)^1.6 and
  thinning to 55% as it crosses the screen (`BarrierFadeIn`, `BarrierFadePower`, `BarrierTaper`),
  premultiplied for the PremultAlpha material. Tuned in the "Sound barrier (ultimate)" export group

- **Music notes** (`src/pet/fx/NoteLayer.cs`, a Node2D next to FxLayer): every 20-40 s (`BurstInterval`) a
  burst of 3 notes (♪ or ♫, drawn with primitives: oval head, stem, flag or beam) leaves the top of the
  head (`PetView.HeadTopPosition`), rises 2.2 body radii with a sway, pops in and fades out over 2.4 s.
  Decorative only; 8 pooled notes, premultiplied colors, no per-frame allocation. `Burst(n)` starts one
  on demand. Hidden and paused with the pet

- **Groove / headphones**: the logic decides when. `WanderBrain` starts a groove every 20-40 s
  (`MotionTuning.GrooveInterval`) once the pet is on a surface, lasting 6-10 s (`GrooveDuration`). While
  grooving it plans no hops, turns or zigzags, and `PetBody.GrooveSpeedFactor` (`GrooveSpeedFactor`,
  0.35) lowers the target speed, so it slows down through the normal acceleration/damping (rule 7) and
  composes with the heal-mode factor. Resting, being grabbed or a click ends it. `PetSnapshot.Grooving`
  tells the view: FrogView puts on white headphones (off-white band and cups, light grey rim and
  cushions). The free arm reaches up to the ear first (`HeadphonesReachTime`), the headphones then drop
  in from above (or lift off) over `HeadphonesTransition` (0.4 s), and the hand lingers
  `HeadphonesReachHold` before swinging back down, and nods the
  head to `HeadphonesBeatRate` (2 Hz, `GrooveNod`). While fully on the cups pulse to the beat and
  NoteLayer pops a small vibrating note out of one ear and then the other every 0.5 s.
  `PetView.Headphones` (0..1) and `Left/RightEarPosition` are how the effect layer knows; art without
  headphones leaves them at 0. Body colors stay fixed: the headphones are white, not the mode color

## 5c. Pushing desktop icons (src/pet/fx/IconPusher.cs + src/platform/DesktopIcons.cs)

- On every `SkillCast`: read the desktop icons (explorer's SysListView32, positions read through a
  cross-process buffer), keeping only those not covered by a window. Icons inside the speaker's fan are
  pushed along the wave direction (the way the frog faces) when the waves reach them. Hits are tested
  every frame against the real waves from `FxLayer.TryGetWaveFront` (the waves follow the speaker and
  sweep an area), so they match what is on screen. Distance is `PushDistance`, less farther away; green
  speed waves push twice as far (`SpeedPushMultiplier`). Icons **stay in their new position**
- On `UltCast` the same icon read is done once and only the `UltMaxIcons` (12, 0 = all) icons nearest the
  ring's origin are kept (`SoundBarrier.SkipAllButNearest`, core): pushing all 38 icons of a live test at
  once kept explorer busy for about 15 s and stalled the pet for 2. Then every frame each kept icon the ring touches
  (`SoundBarrier.Reaches`, core) is pushed `UltPushDistance` (360 px) straight away from the ring's origin,
  slower (`UltSlideDuration`) than a skill push, clamped so the whole icon stays on the primary monitor's
  usable area (`SoundBarrier.Shift`). While the ring runs, skill casts do not push, and a skill push
  still sliding an icon gives way to the barrier
- **Shields**: each icon the barrier reaches gets a shield bubble in the ultimate's color when it lands
  (`ShieldLayer`, a Node2D IconPusher creates; fades in 0.2 s, out over the last 1 s). The bubbles draw in
  `DesktopUnderlay` (src/platform), a second transparent, always click-through window slotted directly
  above the desktop icons and below every app window, so apps cover them (user request); while no shield is
  up it is hidden natively and its viewport stops rendering, so it costs nothing idle (shrinking it to
  1 px instead left an opaque black rectangle over the desktop) and is locked there for
  `ShieldSeconds` (5 s). Explorer cannot be told to refuse a drag, so the pet's own window takes the
  click instead: IconPusher sends the shielded rectangles (`ShieldRectsChanged`) to `DesktopWindow`, which
  stops being click-through while the cursor is on one and the window under it is the desktop's list view
  (an app window over the icon still gets its clicks), and swallows that input. As a fallback (keyboard
  moves, a drag that started before the shield), every `ShieldCheckInterval` (0.1 s) IconPusher reads the
  shielded icons on a worker and, once the left button is up, places one moved more than `ShieldTolerance`
  px from where it landed back there, touching no other icon. Skill waves skip
  shielded icons. "Pause icon pushing" also stops the lock. `IconShields` (core, unit tested) keeps the
  timing and the lock rule
- **A push never lands on another icon** (`PushRoom.Fit`, core): the push is shortened in `PushRoomStep`
  (8 px) steps until the icon's target rectangle overlaps no other icon's current or target rectangle,
  or dropped. Explorer un-overlaps icons by itself the next time the user drops one, so an overlap left
  by the pet made icons it never pushed jump (and quitting did not put those back)
- Intermediate slide frames use `LVM_SETITEMPOSITION` (cheap); **the final position must go through the
  shell's `IFolderView::SelectAndPositionItems`** (`src/platform/win32/ShellInterop.cs`): changing only
  the list-view control leaves explorer's own layout unchanged, and the next desktop refresh puts the
  icons back
- Does nothing when "Auto arrange icons" is on (explorer would rearrange them at once); with "Align icons
  to grid" they may snap to the grid
- **Startup snapshot**: before anything is pushed, `IconPusher` reads the whole desktop layout through
  the shell view (`DesktopIcons.TryReadLayout`: every icon's parsing name, display name and view
  position; covered icons too) and `IconSnapshotStore` (`src/core/IconSnapshot.cs`, unit tested) writes
  it to `%APPDATA%\Godot\app_userdata\Lucio-O\icon-snapshots\icons-YYYYMMDD-HHmmss.json`. Icons are
  keyed by parsing name (full path or `::{GUID}`), never by list index, which changes on every refresh.
  If the layout can't be read or saved, **nothing is pushed for the whole run**. One snapshot per start;
  the first of each day is kept for good (the restore default, taken before the pet touched that day's
  desktop), later ones are deleted after `SnapshotKeepDays` (14)
- **Restore**: the menu's "Restore desktop icons" lists each day's first snapshot (newest first, at most
  `MaxRestoreChoices`). After a native confirm dialog, `DesktopIcons.Restore` matches icons by parsing
  name (`IconSnapshot.PlanRestore`) and places them all in one `SelectAndPositionItems` call, so explorer
  keeps the layout after a refresh. Icons created since the snapshot are not moved; pushes still sliding
  are dropped first. A native message reports how many were placed and how many no longer exist
- **Restore icons on quit** (menu check item, default on, saved in `user://settings.cfg` by
  `src/ui/UserSettings.cs`): when the user picks Quit and the pet pushed anything this run,
  `IconPusher.UndoPushes` puts the **whole desktop** back as this run's startup snapshot has it, icons the
  user dragged during the run included; pushes still sliding are finished first. `PushUndo.Plan` (src/core,
  unit tested) skips only icons not in the startup snapshot (created during the run) and icons already home;
  the rest go back in one `DesktopIcons.Restore` call. Putting back only the icons the pet pushed was tried
  first: explorer un-overlaps and re-flows icons by itself, so icons the pet never touched moved too and
  stayed out of place, and users expect the desktop they started with. Only the menu's Quit does this;
  killing the process does not (the snapshots and the restore menu still cover that)
- **"Align icons to grid" is off while the pet runs** (`src/platform/DesktopGridSnap.cs`, IFolderView2 folder
  flag `FWF_SNAPTOGRID`, the same switch as the desktop's View menu): with it on, explorer snaps every
  placed icon to a cell, so pushes jump and re-flow. On start, if it is on, `Main` first saves
  `grid_snap_suspended` in `user://settings.cfg` and then turns it off; on Quit it turns it back on after
  the icons are put back, and clears the marker. If the pet was killed, the marker makes the next run
  turn it back on when that run ends. If it was off to begin with, nothing changes
- Every SendMessage has a timeout, so a hung explorer never hangs the pet
- **Nothing waits on explorer during a pet frame.** Each cross-process message is fast (about 0.05 ms)
  but a full read of 39 icons takes about 4-5.5 ms, and a slide used to send one synchronous message per
  icon per frame, so a cast or a big push could cost the pet a frame (very visible on a 240 Hz monitor),
  and slides only updated at the pet's 60 fps. Now:
  - the cast's icon read runs on a worker task with its own `DesktopIcons` instance (no shared state);
    the sweep starts in the frame after it finishes (a few ms, the waves have barely left the speaker)
  - `IconSlideAnimator` (src/platform) plays slides on a background thread at the monitor's refresh rate
    capped by `MaxSlideStepsPerSecond` (default 120: every step makes explorer repaint the icon). The
    path is `IconSlide.At` (src/core, eased by time, so a busy explorer gives coarser steps but the same
    timing). The thread only sends `LVM_SETITEMPOSITION`; the final `Place` (COM, bound to the main
    thread) happens in `IconPusher` when the animator reports the slide finished
  - quitting mid-slide places the sliding icons at their targets
  - explorer repaints the desktop for every step, so all steps together are capped by
    `MaxSlideMessagesPerSecond` (1000): a few icons still slide at 120 steps/s, a push of 38 icons
    gets about 26 steps/s per icon (`IconSlide.RoundSeconds`, core)
  - landing is also spread out: at most `MaxPlacementsPerFrame` (4) finished slides are placed through
    the shell view per frame, since each placement is several synchronous calls into explorer
- `-- --debug-icons` prints the icons read and every push

## 6. Platform layer (src/platform/DesktopWindow.cs)

- On startup: take the primary monitor's `screen_get_usable_rect()` and cover the usable area
- Every frame: cursor inside the character's clickable region → the window takes mouse input; otherwise
  the window has `WS_EX_TRANSPARENT` (layered) and clicks pass through to the desktop. Godot's
  passthrough polygon is not used because on Windows it clips rendering
- While dragging (`BeginCapture`/`EndCapture`) the whole window takes the mouse, so a fast drag cannot
  slip off the small region and lose the release
- The window never takes focus (`no_focus`), and once a second it restores its rectangle if a fullscreen
  game's resolution switch changed it
- Phase 1 supports the primary monitor only; multiple monitors, resolution changes and taskbar moves come later.
  On a multi-monitor desktop the pet, its walls, the windows it rides and the icons it pushes are all limited
  to the primary monitor's usable area: windows mostly on other monitors are ignored, and icons on other
  monitors are never pushed
- Coordinates: Godot's screen origin is the top-left of all monitors together, Win32's is the primary
  monitor's top-left. `NativeOffset` (the primary monitor's position in Godot coordinates) converts
  between them through `ScreenSpace` (core); `DesktopIcons` and `WindowTracker` convert every Win32
  position they read or write, so the rest of the code only sees Godot coordinates. The Win32 values used
  (DWM frame bounds, icon positions, the icon view's origin read in a per-monitor-DPI scope) are physical
  pixels, which equal Godot's pixels on the primary monitor
- One pet per user session (`SingleInstance`, a named mutex `Local\LucioO.SingleInstance`): `Main._EnterTree`
  checks it before any child's `_Ready`, and a second launch disables its nodes and quits at once, so it
  never reads or pushes icons. Two pets would push the same icons and double the cost of the
  full-screen transparent window. Windows frees the mutex when the process ends, even after a crash

## 7. Tray icon and menu (src/ui/PetMenu.cs)

- `StatusIndicator` puts a small frog in the notification area. The icon is drawn pixel by pixel at
  startup (`FrogIcon`, FrogView's palette), so there is no icon file
- One `PopupMenu` serves both the tray icon (either button) and a right-click on the pet: "Pause icon
  pushing", "Hide frog", "Auto ultimate" (on by default, 5a), "Quit", plus the "Restore desktop icons"
  submenu (5c). It only reports choices; `Main` wires them up
- Menu language: English or Chinese. Only the menu and its dialogs are translated (`MenuText` holds every
  string); logs and docs stay English. A "Language" submenu offers Auto / 中文 / English, saved in
  `user://settings.cfg`. Auto (the default) follows the Windows display language
  (`CultureInfo.CurrentUICulture`: any `zh` culture means Chinese, anything else English;
  `MenuLanguage` in src/core, unit tested). Switching relabels the open menu in place, no restart
- The menu is the native Windows popup menu (`PreferNativeMenu`): the pet window never takes focus, and a
  native menu tracks the mouse and closes on an outside click without it
- Godot's screen coordinates start at the top-left of all monitors together; the native menu uses
  Windows' coordinates (origin at the primary monitor). `PopupAt` converts, otherwise the menu opens on
  another monitor when there are monitors left of or above the primary one
- Hide freezes the pet in place (PetController, PetView, FxLayer, PetInput disabled: no motion, no skill
  casts, so no pushing) and clears the clickable region so the whole window clicks through.
  IconPusher keeps running so a slide already under way still ends with a real placement. Show resumes
  exactly where it stopped
