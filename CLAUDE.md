# Lucio-O — Windows desktop pet (Godot 4.7 .NET / C#)

A transparent, borderless, always-on-top desktop pet: the character keeps riding along the screen's
edges (and the edges of other windows), can wall-jump to another wall, and has two modes, "speed"
and "heal". The mechanics are inspired by wall-riding plus switching music.

Detailed design: [docs/architecture.md](docs/architecture.md). Phase plan: [docs/roadmap.md](docs/roadmap.md).
Read both before implementing a step; when the architecture changes, update them.

## Hard rules

1. **Do not extract or copy any game assets** (models, textures, sounds, UI, character designs).
   Character art is replaceable data; the repo only contains the procedurally drawn original frog
   and original or licensed assets.
2. **Logic and presentation are separate**: `src/pet/logic/` must not reference `view/`, `fx/` or any
   drawing API. The presentation layer only reads `PetSnapshot` and subscribes to `PetEvents`; it never
   writes motion state back. Goal: replacing `FrogView` with sprite frames / Spine later needs zero
   changes in the logic folder.
3. **No physics simulation** (RigidBody). Motion is hand-written kinematics; walls come from
   `SurfaceWorld` (screen edges + rectangles of other application windows). Motion logic only knows
   `SurfaceWorld`, not where the walls come from.
   (`src/core/SurfaceWorld.cs`; window rectangles are provided by `src/platform/WindowTracker.cs`.)
4. **Motion logic only advances in `_PhysicsProcess`** (120 Hz); the presentation layer interpolates
   and renders in `_Process`.
5. **All feel parameters live in the `MotionTuning` resource** (`src/config/*.tres`, `[Export]` fields);
   no magic numbers in code.
6. `src/core/` is pure C#: it may only use Godot value types (Vector2, Rect2, Mathf), must not
   inherit `Node`/`GodotObject` or touch the scene tree. That way it can be tested in `tests/`
   without the engine, and it must have unit tests.
7. No constant-velocity translation only: every speed change goes through acceleration/damping;
   never assign the target velocity directly (debug features excepted).
8. Win32 calls (P/Invoke) may only appear in `src/platform/`.

## Settled design decisions

- Gravity points down; the bottom edge of the screen is the "floor". On a wall, the wall-ride force
  cancels gravity.
- A single click on the character jumps **immediately** (no waiting for double-click detection);
  the second click of a double-click toggles the mode and does not jump again.
- Phase 1 supports the primary monitor only; multiple monitors come later.
- Mode color only appears on the **handheld speaker** (horn, indicator light) and the **glow under
  the skate shoes**; the body color is fixed. The skill effect is a fan of waves sprayed forward out
  of the speaker's horn (speed green, heal yellow), not rings around the body. It is driven by
  `PetController.SkillCast`, once every `SkillInterval` (5 s); on takeoff, if at least
  `JumpCastMinGap` (3 s) has passed since the last one, it sprays early in the air. No spraying while
  resting or being dragged.
- No afterimages or speed lines (the user finds them dizzying).
- Each spray pushes the visible desktop icons inside the fan away, and they stay in their new
  position while the pet runs (user request: no snapping back). On Quit from the menu (if the pet
  pushed anything that run) the whole desktop goes back to that run's startup snapshot, icons the user
  dragged included; the
  "Restore icons on quit" menu item (default on) turns this off (architecture 5c).
- Before the first push of a run, the whole desktop layout is saved as a snapshot; no snapshot, no
  pushing for that run (see architecture 5c). The tray / right-click menu restores any day's first
  snapshot (after a confirm dialog).
- The character should feel alive: FrogView uses procedural animation (alternating push-offs, bobbing,
  arm swing, blinking, one expression/pose per motion state, raising the speaker and shouting when
  spraying).
- After the user drags it and lets go or throws it, it rests in place for `RestAfterDrop` (1–2 s,
  at most 2 s) after landing, then sets off on its own; a click wakes it up.
- Other windows as walls (Phase 1.5) are implemented; the character does not flip in the air
  (no backflips); it does not hang upside down under windows.

## Code conventions

- C# with `Nullable` and `TreatWarningsAsErrors`. Naming follows .NET conventions: types/methods/properties
  PascalCase, private fields `_camelCase`, locals camelCase. File name = class name.
- Folder names are lowercase (matching Godot `res://` path habits); namespaces are PascalCase:
  `LucioO.Core`, `LucioO.Platform`, `LucioO.Pet.Logic`, `LucioO.Pet.View`, `LucioO.Pet.Fx`, `LucioO.Pet.Input`.
- Scripts attached to nodes must be `public partial class X : Node...` (required by Godot's source generator).
- One-off events use C# `event Action<...>`; use `[Signal]` only when wiring in the editor is needed.
- One file per motion state: `src/pet/logic/locomotion/<Name>State.cs`, namespace `LucioO.Pet.Logic.States`
  (not `...Locomotion`, which would clash with the `Locomotion` enum).
- States, `PetBody` and `WanderBrain` are plain C# objects, not nodes; only things that need the scene
  tree are nodes.
- Coordinates: logic uses "usable-area local coordinates" (origin = top-left of the usable area,
  taskbar excluded). Only `src/platform/` knows real screen coordinates.
- Directions: perimeter coordinate `s` is positive clockwise; wall normals point to the side the
  character can be on.
- Indent with tabs (.editorconfig). Comments explain "why", not "what".
- Everything in the repo (code, comments, docs, commit messages) is in English.

## Layout

```
src/app/        Main.tscn composition root: only instantiates and wires, no logic
src/platform/   window transparency/topmost/click-through, usable screen area, Win32 window enumeration, desktop icons
src/core/       pure math: perimeter parameterization, corners, ballistics, Smoothing (unit tested)
src/pet/logic/  PetBody (motion) + motion state machine + mode + PetSnapshot/PetEvents + SurfaceWorld
src/pet/input/  mouse: click/double-click/drag/throw/approach → intents; never changes motion directly
src/pet/view/   PetView base class + frog/ procedurally drawn frog (default character) + sprites/ character packs (CharacterPack, SpriteFramesView)
src/ui/         PetMenu: tray icon (StatusIndicator, procedurally drawn FrogIcon) + the menu shared with right-click on the pet
src/pet/fx/     sound / heal waves sprayed from the speaker; IconPusher pushes desktop icons (events only; FrogView draws the shoe glow itself)
src/config/     MotionTuning.tres and other tunable resources
assets/art/     future sprite-frame / Spine exports (original or licensed)
packs/          character packs (user content, gitignored)
tools/          Python tools such as make_pack.py (.gdignore, not imported by Godot)
tests/LucioO.Tests/  xUnit, compiles the sources in src/core/**, does not start Godot
docs/reference/ small motion reference screenshots / gifs. Raw recordings stay out of git (.gitignore excludes *.mp4)
```

## Commands (Git Bash)

```bash
GODOT="$LOCALAPPDATA/Microsoft/WinGet/Packages/GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"

dotnet build LucioO.csproj                       # build the game assembly
dotnet test tests/LucioO.Tests                   # unit tests (core)
"$GODOT" --headless --path . --import --quit     # import check (run after changing scenes/resources)
"$GODOT" --path .                                # run (or double-click run.cmd, which builds first)
"$GODOT" --path . -- --debug-motion --debug-windows   # print every jump/landing and the detected windows
"$GODOT" --path . -- --start-heal                     # start in heal mode (to check the yellow effects)
"$GODOT" --path . -- --debug-icons                    # print the desktop icons read and every push
"$GODOT" --path . -- --ult-seconds 20 --debug-motion  # fill the ultimate in 20 s instead of 120-180 and print [ult] lines
"$GODOT" --path . -- --pack packs/sample              # use a character pack instead of the default frog (or run.cmd --pack ...)

# Character pack tools (Python venv in tools/.venv; the rembg model, about 1 GB, is cached in ~/.rembg)
tools/.venv/Scripts/python tools/make_pack.py --front front.png --back back.png --name NAME
tools/.venv/Scripts/python tools/make_sample_images.py   # generate neutral test images in tools/samples/
"$GODOT" --path . -e                             # open the editor
```

`dotnet` is in `C:\Program Files\dotnet`; only new terminals have it on PATH, old ones need it added by hand.

## Workflow

- One roadmap step = one branch = one PR; no direct commits to main.
- After each step: `dotnet build` + `dotnet test` + import check → `/code-review` → then merge.
- Feel changes cannot be verified automatically: write down in the PR description what was verified
  by hand (e.g. "rode all four corners continuously for 2 minutes without hitches").

## Review checklist (go through each item during /code-review)

- [ ] Does logic reference view/fx/drawing APIs? Does the presentation layer write motion state back?
- [ ] Did Node/scene-tree dependencies creep into `src/core/`? Do new functions have tests?
- [ ] Is P/Invoke only in `src/platform/`? Are handles/callbacks leaked (delegates must be kept referenced so the GC doesn't collect them)?
- [ ] Any new magic numbers not in `MotionTuning`?
- [ ] Does every speed change go through acceleration/damping (rule 7)?
- [ ] Frame-rate independence: every integration multiplied by `delta`; damping uses `Smoothing.ExpDecay`, not `v *= 0.9f`.
- [ ] State machine: does each state's `Enter/Exit` clean up in pairs (timers, event subscriptions, particles)?
      Are C# event subscriptions removed when the node leaves the tree (`_ExitTree`)?
- [ ] Input: is autonomous motion paused while dragging? Is the throw speed capped?
- [ ] Is the clickable region updated with the character (`SetInteractiveRegion`)? Can a drag "click through" to the desktop?
- [ ] Corners / wall-to-wall: can it leave the screen or get stuck in a corner (check boundary values: s=0, s=perimeter)?
- [ ] Any per-frame allocations (new List, LINQ, string concatenation)? The pet runs all the time, so GC hitches are very visible.
- [ ] Are particles/waves capped (target: resident CPU < 3%)?

## Known risks (verify while implementing, update this section once verified)

- On Windows a borderless window the size of the screen may be treated as exclusive fullscreen,
  breaking transparency or flashing black. Mitigation: the window uses the usable area (taskbar
  excluded), 1 px smaller in width/height if needed.
- The transparent window uses the `gl_compatibility` renderer (set in project.godot); effects use
  `_Draw` + object pools, not particle nodes.
- **Keep `run/max_fps=60`**: uncapped, the full-screen transparent window renders at full speed and
  takes 75–90% of a core; capped, total CPU is about 2–2.7%.
- **Do not use `DisplayServer.WindowSetMousePassthrough`**: on Windows it is `SetWindowRgn`, which also
  clips rendering (effects shrink to a small circle around the character). Current approach: the
  window is layered, `DesktopWindow` polls the cursor every frame and removes `WS_EX_TRANSPARENT`
  while it is inside the character's clickable region, adding it back when it leaves (click-through).
- The transparent window needs straight alpha: semi-transparent effects use `CanvasItemMaterial`
  with `PremultAlpha` blending, otherwise glows turn dark or brown.
- Window rectangles must come from `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`; `GetWindowRect`
  includes the drop shadow.
- Verified (2026-12-04, RTX 3060 Ti, 2560×1440, 60 px taskbar): transparency, topmost and click-through
  all work. On startup NVIDIA shows a "Press Alt+Z" overlay hint (it treats Godot as a game); unrelated
  to this project.
- When taking verification screenshots, PowerShell must call `SetProcessDPIAware()` first, otherwise
  on high DPI it only captures part of the top-left of the screen.
- With `--headless` there is no screen; `PetController.Start` skips startup and prints a warning. That is expected.
- Feel/behavior changes can be checked by running `timeout 60 "$GODOT" --path . -- --debug-motion`
  for a minute and reading the log (ignore Godot's exit errors when the timeout kills it).
- The pet window never takes focus (`window/size/no_focus=true`): otherwise launching or clicking it
  steals focus from a fullscreen game, and when the game switches resolution Windows shrinks the pet
  window into a small box. `DesktopWindow` checks the window rectangle every second and restores it if changed.
