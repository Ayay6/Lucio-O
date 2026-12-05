# Roadmap

Every step ends with something that runs and can be seen. Each step = one branch + one PR.

## Phase 1 — Procedural placeholder

| # | Content | Acceptance |
|---|---|---|
| 0 | ✅ Install Godot 4.7.2 .NET + .NET 10; xUnit test project; build/import/test commands working | Done |
| 1 | ✅ DesktopWindow: transparent, borderless, topmost, covers the usable area, click-through; a circle follows the cursor | Desktop icons can be clicked through the window; clicks outside the circle pass through to the desktop |
| 2 | ✅ `core/PerimeterPath.cs` + unit tests | All four corners continuous, no jumps; tests cover s=0 / s=P / corners |
| 3 | ✅ PetBody + WallRide: acceleration/deceleration, lean spring, MotionTuning.tres | Acceleration/deceleration visible, leans on walls |
| 4 | ✅ PetView base class + FrogView (original green frog: skate shoes + speaker, driven by the snapshot; originally a round-head robot) | Swapping the view needs no logic changes |
| 5 | ✅ Airborne + Landing + WanderBrain (random jumps / turns / speed changes): jumping, crossing walls, air pose (no flipping), landing squash and rebound | Can jump from the left wall to the right wall; landings feel springy |
| 6 | ✅ PetInput: grab on press, swing while dragged, throw, quick click = jump | Flies wherever it is thrown |
| 7 | Dodge when the cursor approaches | No jitter; has a cooldown |
| 8 | ✅ Modes: random switch every 15–40 s + double-click to switch; heal mode speed ×0.55, smoothed by braking | Speed changes smoothly on switching |
| 9 | ✅ FX: green sound waves / yellow heal waves sprayed from the speaker, three per cast, shoe glow in the mode color (afterimages and speed lines removed after feedback); frame rate capped at 60 | Measured (debug build) 2.65% speed / 1.92% heal total CPU |
| 10 | Polish: ✅ tray icon + menu (pause icon pushing / hide frog / quit, also on right-click); start with Windows (optional), export an exe | Double-clicking the exe runs it |

## Phase 1.5 — Other windows as walls

| # | Content | Acceptance |
|---|---|---|
| 11 | ✅ `WindowTracker`: EnumWindows + real DWM frames, filtering hidden / minimized / cloaked / tool / maximized / mostly covered windows | Rectangles printed by `-- --debug-windows` match the real windows |
| 12 | ✅ `SurfaceWorld`: window tops/sides can be ridden, riding under a window falls off; follows a moving window, falls when the window disappears | Can stand on a window |
| 12b | ✅ Zigzag: on a side wall, aims at the opposite wall (screen edge or window side) and hops 2–6 times, climbing each hop; ends near the ceiling; then a cooldown | Hops alternate between two walls in the `-- --debug-motion` log |
| 13 | Exact occlusion: today "a window ≥35% covered is ignored entirely"; later "only the covered part of an edge cannot be ridden" | Never rides an invisible edge |

## Phase 2 — Swappable art (character packs)

- ✅ Character pack format (`packs/<name>/manifest.json` + transparent PNGs) + `SpriteFramesView` + `run.cmd --pack <dir>`
- ✅ `tools/make_pack.py`: 1–2 images (front/back) → rembg background removal → crop and scale → character
  pack; missing animations are filled in procedurally (skating bob / sway)
- To do: multi-frame animations, a weapon glow mask (`weapon_mask`) tinted by mode, rendering a Blender
  3D model to sprite frames, image → 3D
- Very few animations are needed, because lean / rotation / squash are applied procedurally:
  `skate_loop`, `air`, `land`, `dragged`, `dodge`. **The body needs only one color scheme**; the weapon
  is a separate layer (or has its glow area marked separately) that the code tints green/yellow by mode

## Art pipeline notes

| Approach | Good for | Notes |
|---|---|---|
| 3D model (Blender) → toon shading → PNG sequence export | A 3D look, multiple angles | Model once, render new moves again and again; recommended |
| 2D hand-drawn sprite frames | Stylized, few moves | Cost grows with every move |
| Spine skeletal animation | 2D with many moves that need blending | The Spine editor is paid; Godot needs the spine-godot runtime |
| Live2D | ❌ Not recommended | Only suits front-facing / half-body expression animation, not full-body rotation and skating |
