# Candy Match — a Candy-Crush-style match-3 built for architecture

[![CI](https://github.com/thefcan/unity-match3/actions/workflows/ci.yml/badge.svg)](https://github.com/thefcan/unity-match3/actions/workflows/ci.yml)

<p align="center">
  <img src="docs/candy-set.png" alt="The procedurally generated candy set — five silhouettes plus striped, wrapped and colour-bomb specials" width="780">
</p>

A complete Candy-Crush-style match-3 for Unity — a **120-level campaign** in six
chapters with more than a dozen blocker and special-candy mechanics, a meta economy, cloud
save and an endless time-attack mode with an online leaderboard — built as an
**architecture exercise first and a game second**. Every rule of the game lives in
an engine-free C# assembly that the compiler forbids from touching `UnityEngine`;
Unity only draws, animates and forwards input. That split is what lets **764 rule
tests run in about four seconds with no Unity installed**, on every push.

<p align="center">
  <img src="docs/gameplay.gif" alt="Eleven seconds of level 108: a match beside the clutch cracks the mystery eggs, one hatches striped and another wrapped, the wrapped one blasts, and the egg objective fills and rings gold" width="270">
  &nbsp;
  <img src="docs/screenshots/mystery-eggs.png" alt="Level 108 at rest — six mystery eggs over two rows of jelly, in chapter 6's candy-garden palette" width="270">
</p>
<p align="center"><sub><i>Chapter 6, recorded from a player build: the game playing itself through its real input path on a fixed seed — <a href="tools/smoke">tools/smoke</a> re-shoots it with one command whenever the art changes.</i></sub></p>

## Why this exists

Most Unity code puts the game's rules inside `MonoBehaviour`s. It works, until you
want to test a rule: then you need a scene, Play mode and frame timing just to ask
"does an L-shape make a wrapped candy?". Coming to Unity from a Java background —
the source still carries `C# note for Java readers` comments — the question this
project set out to answer was the opposite one: **can a real, shippable Unity game
keep its rules in plain C# that does not know Unity exists?**

A match-3 is a better test of that than it looks. Underneath the candy it is a
cascade engine: matches feed detonations, detonations chain into other specials,
gravity and refills create new matches, and every blocker added later (jelly,
locks, chocolate, ingredients, frosting, bombs, swirls, eggs) interacts with all
of the above. It also has to *look* instant while being strictly sequential, which
is exactly where game logic usually leaks into animation code.

And a prototype proves nothing about an architecture — the proof is whether the
tenth mechanic goes in as cleanly as the first. So the game kept growing: six
chapters, each one added without touching the levels before it (that is pinned by
tests), until the interesting question stopped being "does it work" and became
"does the boundary still hold". It does: `Match3.Core` is ~8,300 lines with zero
engine references, the engine side is ~11,500, and the tests (~8,100 lines) are
nearly as big as the code they test.

## Start here — a 10-minute tour of the code

Read these in order; each one is the next link in a single player move.

1. **[`Match3.Core.asmdef`](Assets/Scripts/Core/Match3.Core.asmdef)** — one line,
   `"noEngineReferences": true`. The whole architecture is enforced by this flag, not
   by convention.
2. **[`Board.cs`](Assets/Scripts/Core/Board.cs)** — the grid: matches, 2×2 squares,
   gravity, refill, possible moves, and a shuffle that repairs instead of conceding.
3. **[`CascadeResolver.cs`](Assets/Scripts/Core/CascadeResolver.cs)** — the wave
   loop. Note what it returns: not events, a **recording** of every wave.
4. **[`CascadeModels.cs`](Assets/Scripts/Core/CascadeModels.cs)** — `CascadeStep`, the
   single contract between the rules and everything you see.
5. **[`ResolvingState.cs`](Assets/Scripts/Game/States/ResolvingState.cs)** — the
   engine side of one move: resolve first, then play the recording back wave by wave
   with coroutines. State pattern, no `isBusy` flags.
6. **[`BoardView.cs`](Assets/Scripts/View/BoardView.cs)** (`PlayStep`) — the view
   obeying: it animates the recording and never recomputes a rule.
7. **[`EggTests.cs`](Assets/Tests/EditMode/EggTests.cs)** — what testing a mechanic
   looks like when the randomness is injected: boards written as letter grids
   (`{ A, B, _ }`), every dice roll scripted.
8. **[`tests/Match3.Core.Tests`](tests/Match3.Core.Tests)** — the proof of step 1:
   the same sources compiled as a plain .NET project. `dotnet test tests/Match3.Core.Tests`.

## Decisions worth arguing about

Each of these was a trade-off; the cost side is real and shows up elsewhere in the repo.

| Decision | Bought | Paid |
|---|---|---|
| The resolver returns a **recording** (`CascadeStep[]`), the view replays it | Rules are testable without timing; the view cannot drift from the logic | `CascadeStep` grows with every mechanic: fourteen lists today. It used to grow one telescoping constructor per mechanic too; now each mechanic is one optional named argument |
| **UI built in code at runtime**, not in scenes or prefabs | Reviewable diffs, no YAML merge conflicts, nothing to wire | Layout bugs only exist at runtime — hence [`tools/smoke`](tools/smoke), which drives a real build and screenshots every panel; every visual defect fixed recently was found that way |
| **All randomness injected** (`IRandom`) | Deterministic tests, a reproducible recorded take | Adding one random draw shifts every scripted test sequence after it |
| **120 levels from a formula** ([`LevelCurve`](Assets/Scripts/Core/LevelCurve.cs)), not hand-authored | Campaign-wide invariants are testable (no blocker off the board, star bars in order, no level fades to grey) | Tuning one level means changing a curve; regenerating assets needs Unity |
| **Hand-rolled `key=value` saves**, not JSON | No dependency; tolerant of old and new fields | A truncated file looked like a valid smaller save — fixed with atomic writes and an end marker |
| **No tween library** — coroutines and one shared vocabulary | Zero dependencies, consistent timing house-wide | More code to own ([`UiTween`](Assets/Scripts/UI/UiTween.cs)) |
| **Everything generated** — candies, UI, icon, sound, music | The repo rebuilds every asset; nothing is a binary nobody can edit | Programmer art, honestly: shapes over illustration |

**Contents:** [Gameplay](#gameplay) · [Architecture](#architecture) ·
[Design patterns](#design-patterns-used-and-why) · [Game feel](#game-feel--the-juice-layer) ·
[Generated assets](#generated-assets--no-art-or-audio-dependencies) ·
[Testing](#testing) · [Project structure](#project-structure) · [Run it](#run-it) ·
[Shipping it](#shipping-it) · [Scope cuts](#scope-cuts-deliberate)

<p align="center">
  <img src="docs/screenshots/menu.png" alt="Main menu — level map, DAILY/TASKS/TOWN and RANKS/CHEST/EVENT openers" width="170">
  &nbsp;
  <img src="docs/screenshots/weekend-race.png" alt="Weekend race — five seeded bot racers, the trophy shelf and the podium rewards" width="170">
  &nbsp;
  <img src="docs/screenshots/level-100.png" alt="Level 100 — chocolate fountain, licorice swirls and the frosting shelf on one board" width="170">
  &nbsp;
  <img src="docs/screenshots/star-chest.png" alt="Star chest — 20 chests opened at once, milestone pips and the payout line" width="170">
  &nbsp;
  <img src="docs/screenshots/candy-town.png" alt="Candy Town — the stage-5 night town celebrating a new unlock" width="170">
  &nbsp;
  <img src="docs/screenshots/album.png" alt="Sticker album — six pages of the game's own bestiary, filled by opening earned packs" width="170">
</p>
<p align="center"><sub><i>Straight from the game: the level map, the <b>weekend race</b> with its seeded bot racers, the all-blockers <b>level-100 finale</b>, a 20-chest <b>star-chest</b> payout, <b>Candy Town</b> at full build, and the <b>sticker album</b>.</i></sub></p>

<p align="center">
  <img src="docs/design-main-menu.png" alt="Main menu with the scrollable level map" width="230">
  &nbsp;
  <img src="docs/design-hud.png" alt="In-game HUD with objective chips and the jelly rows" width="230">
  &nbsp;
  <img src="docs/design-level-complete.png" alt="Level-complete panel with the star trio and gold score" width="230">
</p>
<p align="center"><sub><i>UI design previews (Stitch + Figma) — the game builds this exact language at runtime, no scene wiring.</i></sub></p>

**The ambience drifts with the campaign** — every 20-level chapter slides towards a
new palette (purple night → ocean teal → dusk plum → warm ember → golden dawn →
candy garden), one gentle step per level, and each chapter hums its own
**procedurally composed music loop**:

<p align="center">
  <img src="docs/design-hud-ocean.png" alt="Chapter 2 ambience — ocean teal" width="230">
  &nbsp;
  <img src="docs/design-hud-plum.png" alt="Chapter 3 ambience — dusk plum" width="230">
</p>

**Stack:** Unity 2022.3 LTS · 2D URP · TextMeshPro · Unity Test Framework (NUnit) ·
Unity Gaming Services (optional, anonymous auth + cloud save + leaderboards) ·
no third-party assets — candy sprites, UI chrome, sound effects **and the music**
are all **procedurally generated**, the UI implements a Figma-authored design
language (Baloo 2 + Nunito), and all "juice" is hand-rolled coroutine tweens + one
runtime-built ParticleSystem. Mobile-hardened: safe-area aware, 60 fps capped,
pooled everything, virtualized level list, per-frame animated widgets isolated on
their own nested canvases, pause/settings with persisted options, haptics, and a
colorblind sprite mode.

## Gameplay

Two modes: a Candy-Crush-style **moves campaign** — objectives, special candies
including the 2×2 **jelly fish**, jelly, licorice locks, spreading chocolate and
**fountains**, **layered frosting**, **countdown bombs**, beam-eating **swirls**,
hatching **mystery eggs**, ingredient drops, the **Sugar Crush** finale, boosters,
win streaks, a star chest + daily missions economy, a buildable candy town, a
sticker album, a local event calendar, tutorial overlays, a relaxed mode and
accessibility switches — and the original **endless time attack** with an online
leaderboard.

### Moves campaign (Candy Crush style — the main mode)

- **120 authored levels** on a scrollable (virtualized) level map, sequentially
  unlocked, each with a **move limit** and **objectives** shown as icon chips over
  the board: reach a score, collect N candies of a colour, **clear all the jelly**,
  **crush the chocolate**, **peel the frosting**, **hatch the mystery eggs**, or
  **bring the ingredients home**. The map scrolls itself to the level you're on
  the moment it opens — and once the last level is beaten the menu stops saying
  "Continue": it points at the earliest level still short of three stars, and only
  when none is left does it say so.
- **Chapters that drift, never jump.** Every 20 levels is a chapter with its own
  ambience — purple night → ocean teal → dusk plum → warm ember → golden dawn →
  candy garden — and each level interpolates 1/20th of the way towards the next
  palette (`ThemeCurve`, unit-tested to never shift a colour channel more than
  0.02 per level) while `MusicComposer`'s
  chapter loop crossfades underneath. Difficulty repeats the chapter rhythm one
  notch harder; candy colours and controls never change.
- **Jelly blockers** (from level 8): translucent cells under the candies, in one or
  two layers. A match on a jelly cell peels one layer; jelly sticks to the CELL, so
  candies fall through it. Late levels widen the jelly and double its layers.
- **Chapter 4 blockers** (levels 61–80, taught in five-level acts):
  **licorice locks** pin their candy — a hit breaks the cage, the candy survives,
  and gravity treats the cell as a floor; **chocolate** is immobile, crumbles next
  to any clear, and *eats a neighbouring candy* at the end of every move that
  ignored it; **ingredients** are indestructible colourless pieces that trickle in
  through refills and score when they reach the bottom row.
- **Chapter 5 blockers** (levels 81–100, same act rhythm): **layered frosting**
  (1–3 layers; adjacent matches and blasts peel one per wave — the last layer lets
  the clear through); **countdown bombs** — coloured candies on a move fuse, match
  them or lose (boosters and shuffles never burn the fuse); **licorice swirls**
  that fall like candy but *absorb striped beams* (the ray stops, cells behind
  survive); and the indestructible **chocolate fountain**, which revives the
  spread even after the last chocolate dies. The finale act runs two moves tighter.
- **Chapter 6 — mystery eggs** (levels 101–120, four acts): colourless **eggs**
  that fall and shuffle like candy but never form a run of their own. Any
  adjacent clear — or a direct hit — cracks the shell instead of clearing the
  cell, and what hatches is rolled on the spot: 70% a plain candy, 15% striped,
  10% wrapped, 5% a jelly fish, landing dormant and joining play the next wave.
  A striped beam cracks an egg rather than being absorbed, a fish prefers an egg
  over a plain candy, chocolate refuses to eat one, jelly underneath takes no
  damage, and a **caged** egg sleeps through nearby clears until its lock breaks.
  The acts stage it: meet the clutch → eggs over a jelly encore → eggs waiting
  behind a frosting shelf → a caged bar over the clutch with late bombs.
- **The jelly fish** — the 2×2 square match (a dead shape in most match-3s) mints
  a fish that darts at the board's most urgent target: jelly → frosting →
  chocolate → swirl → a random candy. Fish+fish = a school of three; fish+striped
  and fish+wrapped carry the partner's blast to every target; bomb+fish strikes
  two rounds.
- **Sugar Crush finale:** winning converts leftover moves into striped candies
  (4 per 5 moves) and fires every special on the board — with finale bonuses
  (striped/fish 500, wrapped 1000, colour bomb 5000) raining into the score.
- **Boosters** (SMASH hammer / free SWAP / MIX shuffle): tray at the bottom,
  never cost a move, starter pack of 3 each, refilled by streak days, chests and
  missions — or bought with coins: an empty pill shows its price on a coin badge
  and one tap buys and arms it. Hidden in time attack — the leaderboard stays pure.
- **Coins and pre-game boosters:** winning pays coins — a first clear 20 + 10 per
  star, a replay 5 + only the stars it adds, a relaxed (unlimited-move) run
  nothing, so no level is a coin farm. The intro card offers three pre-game
  boosters (**+3 moves**, a **striped + wrapped** pair, a **colour bomb**), each
  from stock or bought in the same tap. They are placed from an enumerated list of
  plain candies, and a booster is taken from stock only if it actually LANDED on
  the board; a fail-card Retry doesn't get them again. Coins are earned only —
  there is nothing to buy them with.
- **Win streak ("Butler's Gift"):** consecutive wins pre-load specials on the next
  board (striped → +wrapped → +colour bomb); abandoning a level breaks the streak,
  and chest-earned **streak shields** can absorb one loss.
- **Star chest + daily missions:** every 20 stars opens a booster chest (milestone
  chests pay more); three deterministic daily missions + one weekly ride along on
  the cascade recording — no separate counters to desync. The dailies **follow the
  player**: a mission for content you haven't unlocked (jelly before level 8,
  chocolate before 66) is never rolled, against a frontier snapshotted once per day
  so the set can't shift under its own stored progress.
- **Candy Town:** total stars silently build a five-stage night town per chapter —
  a decor meta with zero choices to grind.
- **Level framing, the genre's way:** tapping a level (or Continue) opens an
  **intro card** — goals in plain words, each beside the icon its HUD chip will
  wear in play, the move budget, the stars you hold — and
  only its PLAY starts the level, so a stray tap never marks a level in progress.
  The last levels of every chapter after the first are tagged **HARD** and the
  finale **SUPER HARD** on the map, the card and the HUD (15 of 120 — and a test
  checks each label against the level's real objective load per move, so the tag
  has to move if the curve does). Crossing **5 moves left** gets a call-out, and
  the fail card says what was **still needed** ("33 yellow candies · 45 jelly"),
  not just the score.
- **Shaped boards:** 28 of levels 21-60 are cut into hearts, octagons, crosses,
  waists and boards with a hole in the middle (chapter 1 stays the original
  rectangle; the blocker chapters keep their frozen layouts). A hole is a cell that
  is simply not part of the board: never filled, never swapped into, a run stops at
  it — and gravity passes **straight through** it, the genre's convention, so a
  refill above a gap lands on the far side. The board's backdrop is painted to the
  outline at runtime, so a hole reads as background, never as an empty cell. One
  property test plays forty real moves with the full resolver on every shape and
  checks after each that every hole is still empty and every other cell is full.
  The shapes were then **measured**, not eyeballed: an explicit report test plays
  every level 21-60 with a greedy bot, shaped and as a plain rectangle. Shapes add
  difficulty almost everywhere (level 55: 30% → 12% bot wins); the act-1 shapes
  that stayed at 90-100% run two moves tighter, and level 50 — whose octagon cut
  its own jelly goal and made it *easier* than its rectangle — became a waist.
- **"Make N specials" goals:** levels 24/44 ask for striped candies, 30/50 for
  wrapped, 31/51 for a colour bomb, each introduced by a one-line tutorial. They
  count only what the player's shapes mint and land — a bomb+striped conversion
  that fires in its own wave and the Sugar Crush finale's free stripes don't. The
  targets aren't guessed: a test runs a longest-run-greedy bot over 60 seeded boards
  of each level, inside its real move budget and board shape, and requires it to
  reach the goal on at least 40% of them (it manages 51-90%; the colour bomb sits on
  rectangular levels because hole-cut boards starve the 5-runs it needs).
- **Adaptive difficulty (invisible by design):** the candies that drop in after a
  clear lean, slightly, toward the player's measured skill. A rating (an EMA of
  each real attempt's result against what the level's label leads to expect)
  and a mercy ladder (2nd, 3rd, 4th consecutive fail on one level) set a refill
  **assist** for the attempt, frozen at its start: helping raises the odds of a
  colour that completes a run or sits beside its own kind; pushing only trims
  free cascades and never the moves on the board. It is bounded on every side —
  no colour ever below 40% of its normal weight, no push on levels 1-10, on HARD
  levels, or once the player spends a booster or a rescue, no skew on the Sugar
  Crush finale, nothing at all on relaxed runs, replays count half, early
  bail-outs and deliberate fails teach the model nothing — and at assist 0 the
  game is bit-identical to one without it. An explicit report test measured the
  range with the greedy bot over twelve chapter 1-3 levels: mean win rate 32%
  fully pushed, 40% neutral, 51% fully helped.
- **Tutorial overlays:** each act opener dims the board once, rings the mechanic's
  cells in pulsing gold and says one short line ("A 2X2 MAKES A FISH"); the first
  tap dismisses it.
- **Relaxed mode + accessibility:** effectively unlimited moves (wins cap at one
  star, so the economy holds), reduced-motion and big-text switches, and the
  colorblind sprite badges — all in Settings.
- **Daily streak rewards:** a 7-day calendar (menu → DAILY) of extra-moves and
  special-candy head starts, with local "your treat is ready / streak about to
  melt" notifications — fully offline, clock-rollback safe.
- **Candy Calendar (menu → EVENT):** fully local time-limited events on a weekly
  beat — Tue–Thu runs a 3-day objective event (Candy Rush / Specialist Week /
  Blocker Bash / Star Sprint, three claimable reward tiers), Fri–Sun runs the
  **weekend race**: five seeded bot racers who advance only when you win a
  distinct level; first to 10 wins takes the podium, and podium finishes mint
  permanent gold/silver/bronze **trophies**. Mondays are deliberately quiet.
  Everything derives from the day number (no server): a clock pulled backwards
  freezes the event, and rewards you earned but never claimed are **auto-banked
  into your inventory** when the next window opens — generosity over deadlines.
- **Special candies** from match shapes:

  | Shape | Candy | Detonation |
  |---|---|---|
  | 4 in a line | **Striped** (perpendicular) | clears a full row / column (a beam — swirls absorb it) |
  | L or T | **Wrapped** | 3×3 blast — **twice** (survives, falls, re-detonates) |
  | 5 in a line | **Colour bomb** | clears every candy of one colour |
  | 2×2 square | **Jelly fish** | darts at the most urgent cell (jelly → blockers → random) |

- **Special + special swaps:** striped+striped = cross; striped+wrapped = triple
  cross; wrapped+wrapped = two 5×5 blasts; bomb+normal = that colour wiped;
  bomb+striped = that colour *converted to striped and all detonated*;
  bomb+wrapped = colour wipe + double blast; bomb+bomb = **board wipe**.
  Activation swaps never bounce back — a bomb is always a legal move.
- **Chain reactions:** any special caught in a blast goes off too, within the wave.
- **Win** = all objectives complete (unused moves cash out as bonus points *before*
  the 1–3 **star rating**); **lose** = out of moves (or a bomb goes off). Stars and
  unlocks are **saved** (`progress.sav` in `persistentDataPath` — plain
  `level=stars` lines).
- **Sticker album (menu → ALBUM):** a six-page collection of the game's own
  bestiary — candies, specials, fish, blockers, the town, the trophy — filled by
  opening **packs** earned from stars (one per ten, retroactively — veterans get
  a launch splash), chests, weekly missions and event podiums. Deterministic
  per-save rolls with a **pity ladder** that guarantees completion; dupes pay
  boosters; page completions pay bundles and finishing everything earns the
  permanent **golden cover**. No purchases, ever.
- **Rescues (free continues):** the fail panel can offer *SAVE ME — +5 moves*
  (on a bomb loss: *DEFUSE* — every short fuse is re-armed too) for one **Rescue**
  from your shelf. One per attempt, no purchases ever: you start with 2 and earn
  more from star-chest milestones, weekly missions and weekend-race podiums. A
  rescued level never counts as a loss — win it and your streak lives on.

### Time attack (the original endless mode)

Race a countdown to rising score targets; 4+ matches add seconds; endless levels on
the same board. Reachable from the main menu — and its scores feed an **online
leaderboard** (menu → RANKS) where every submission passes a **Cloud Code
plausibility check** server-side (`ScoreBounds`: no run may score faster than
physically possible).

Shared by both modes: cascades with rising multipliers, auto-shuffle on dead boards
(a board holding a colour bomb is never dead — and a shuffle that still can't find
a move ends the level instead of soft-locking it), idle move hints, drag-to-swap
input, a pause/settings overlay grouped into SOUND / GAMEPLAY / ACCESSIBILITY
(music + SFX + haptics + colorblind + reminders + relaxed + reduced motion + big
text, all persisted, whole-row tap targets), and Android back-button handling that
closes the top-most open panel before it considers quitting.

### Cloud sync (optional, free)

With the Unity Gaming Services packages installed and a project linked
(`docs/UGS-SETUP.md`, no credit card), the game signs in **anonymously** at boot
and syncs progress: per-level **max-stars merging** (`ProgressMerger`, a CRDT-style
join — no sync order or retry can ever lose progress). The game is strictly
**local-first**: nothing ever blocks the menu, and every cloud failure silently
degrades to local-only play.

## Architecture

The rule of the codebase: **logic decides, views obey.** All game rules live in
`Match3.Core`, a separate assembly compiled with `noEngineReferences: true` — the
compiler physically rejects `using UnityEngine` there. MonoBehaviours render, animate
and forward input; they never decide anything.

A player move flows one way: `InputController` raises an event → the current
`GameState` validates it → `CascadeResolver.ResolveSwap` mutates the `Board` and
returns a **recording** (`CascadeStep[]`: what cleared, what **morphed into a
special** (`SpecialCreation`), what **detonated** (`Detonation` — kind + area, in
chain order), which **jelly layers came off** (`JellyHit`), what fell, what spawned,
wave by wave) → `BoardView` animates the recording (staggered blast pops,
converge-and-morph beats, jelly pops) → C# events update the HUD. The view never
re-derives rules, so logic and presentation can't drift apart.

```mermaid
flowchart LR
    subgraph engine["Match3.Game · View · UI — MonoBehaviours (engine side)"]
        direction TB
        input["InputController<br/>(swipe / tap)"]
        state["GameState<br/>(Playing, Resolving, …)"]
        view["BoardView · HudView<br/>(animate + display)"]
    end
    subgraph core["Match3.Core — noEngineReferences (no UnityEngine, at all)"]
        direction TB
        resolver["CascadeResolver<br/>(the wave loop)"]
        board["Board + blocker grids<br/>ObjectiveTracker · progress"]
    end

    input -- "swap request" --> state
    state -- "ResolveSwap(from, to)" --> resolver
    resolver <--> board
    resolver == "CascadeStep[] recording" ==> view
    view -. "animation finished" .-> state

    style core fill:#2b1b47,stroke:#f5c542,color:#fff
    style engine fill:#1d2a44,stroke:#8ea9db,color:#fff
```

The one thick arrow is the whole contract: everything the view draws is read off
that recording, so no gameplay fact is ever recomputed on the engine side. The
boundary isn't a convention either — `Match3.Core.asmdef` sets
`noEngineReferences: true` and `Match3.Tests.EditMode.asmdef` references only
`Match3.Core`, which is exactly why the same sources compile and run under plain
`dotnet test` with no Unity installed.

Core rule units, each small and independently tested:

- `Board` — match runs **and 2×2 squares**, gravity (immobile cells act as
  floors), refill, possible moves (incl. activation swaps), immobile-preserving
  shuffle, a square-free initial fill
- `JellyGrid` / `LockGrid` / `FrostingGrid` / `BombTimers` — the blocker ledgers;
  matches damage jelly, break locks and peel frosting layers; bomb countdowns key
  by tile id (positions go stale under gravity) and tick only on counted moves
- `SpecialMatchAnalyzer` — match *shape* → which special is born, and in which cell
- `DetonationRules` — pure blast geometry (rows, columns, blasts, colour/board wipes)
- `SwapRules` — classifies special+special / bomb swaps
- `CascadeResolver` — the wave loop: combos → matches → creations → detonation
  worklist (chains, wrapped double-blast) → lock absorption → frosting peel →
  **egg hatching** → chocolate crumble → ingredient exits → jelly damage → score →
  clear/morph → gravity → refill (+ ingredient injection), and the end-of-move
  chocolate spread
- `ObjectiveTracker` / `StarCalculator` / `PlayerProgress` / `ProgressMerger` —
  moves-mode win logic, save, and the conflict-free cloud merge
- `DailyStreak` / `MetaState` — the login-streak rules and their tolerant save format
- `LevelCurve` / `ThemeCurve` — the 120-level difficulty curve (chapter 4-6
  blocker/egg acts + tutorial lines included) and the per-chapter ambience
  drift (single source for generated assets and runtime tinting)
- `CandyArtist` / `UiArtist` / `SfxSynth` / `MusicComposer` — procedural candy
  sprites, UI chrome, sounds and loop-perfect chapter music (pure pixel/sample
  math, no engine types; the music wraps note tails around the loop seam)

### Game flow (State pattern)

```mermaid
stateDiagram-v2
    [*] --> Init
    Init --> Playing : board built (shuffles first if dead)
    Playing --> Resolving : swap gesture
    Resolving --> Playing : nothing happened (bounce back)
    Resolving --> LevelWon : objectives complete (moves mode)
    Resolving --> LevelFailed : out of moves / bomb (moves mode)
    Resolving --> LevelComplete : target reached (time attack)
    Resolving --> Shuffling : no moves left on board
    Resolving --> GameOver : clock ran out (time attack)
    LevelComplete --> Playing : after the celebration beat
    Shuffling --> Playing : board reshuffled
    LevelWon --> Init : Next / Replay
    LevelFailed --> Playing : Rescue spent (+5 moves, fuses re-armed)
    LevelFailed --> Init : Retry
    GameOver --> Init : Restart
```

## Design patterns used (and why)

| Pattern | Where | Why it earns its place |
|---|---|---|
| **State** | `Scripts/Game/States/` | Each phase's behaviour and its input/clock rules live in one class; no `if (isBusy)` flags anywhere. |
| **Observer** (C# `event`) | `GameManager` → `HudView`, `LevelResultPanel` | UI subscribes to score / moves / objectives / win / fail / game-over. GameManager has zero references to UI types. |
| **Object Pool** | `TilePool`, `ScorePopup` | Constant clear/respawn churn without Instantiate/Destroy GC spikes. |
| **Factory** | `TileFactory` | Single creation point: unique tile IDs, injected randomness, and the only place special candies are minted. |
| **ScriptableObject config** | `LevelConfig`, `LevelDefinition`, `LevelCatalog`, `CandySpriteLibrary` | Levels, palette, and sprite lookups are data assets. |
| **Strategy-ish rule units** | `SpecialMatchAnalyzer` / `DetonationRules` / `SwapRules` | The resolver stays a loop; the candy rules stay unit-testable functions. |

Two supporting ideas: **dependency inversion** on randomness (`IRandom` is injected
into the factory, shuffle *and* resolver, so tests script every dice roll) and on
persistence (`IProgressRepository`), and **runtime-built UI** (result panel, main
menu, objective chips, HUD card, effects, audio) — no fragile scene wiring; each
builds itself from code and `Resources/`.

## Design language

The UI implements a Figma-authored design ("Candy Match — Game UI"): a deep
purple-navy gradient, rounded cards, pill CTAs with a pink gradient, gold star
pips, and a **Baloo 2 / Nunito** type pairing (TTFs ship in `Resources/Fonts`,
turned into TMP font assets at runtime). The whole language lives in one code
surface — [`UiTheme`](Assets/Scripts/UI/UiTheme.cs) mirrors the Figma colour
variables, fonts and generated sprites, so restyling the game is a one-file edit.

## Game feel — the juice layer

All animation is hand-rolled coroutine tweening (no DOTween, no packages), built
on a small shared vocabulary — swap 0.18s, pop 0.25s, overshoot-to-1.25 pops,
SmoothStep easing, pitch ladders that climb with cascade depth:

- **Board feel** — candies *fall* with a quadratic ease-in and land with a squash
  + overshoot; touched tiles press down and pop back; an invalid swap answers
  with a low-pitch thunk and a head-shake wiggle. Special candies breathe with a
  phase-offset shimmer (transform-only: zero extra draw calls); deep cascades pop
  **SWEET! → TASTY! → DIVINE! → DELICIOUS!** banners; striped blasts sweep lane
  beams whose tip rides the same stagger as the cell pops, wrapped blasts ring,
  colour bombs crackle tendrils to their victims.
- **Screens** — panels fade + soft-pop open through one kit
  ([`UiTween`](Assets/Scripts/UI/UiTween.cs), all unscaled time so the pause
  panel animates at `timeScale 0`), every runtime button squeezes on press, the
  HUD score bar glides, levels open with a diagonal grow-in curtain, and scene
  changes ride a `ScreenFader` curtain that eats double-taps. Wins get the full
  ceremony: card pop → stars → UI-space confetti (one driver coroutine, zero
  per-burst allocs) → a 0→score count-up, while cleared-goal sparks fly from the
  board to their objective chips.
- **Panels behave like an app** — every overlay closes three ways: its Close pill
  (one shared widget, [`UiWidgets.ClosePill`](Assets/Scripts/UI/UiWidgets.cs), so
  all seven panels dismiss identically), a tap on the dim outside the card, or the
  Android back button, which pops `UiTween`'s open-panel stack before it ever
  considers quitting. Settings is grouped under SOUND / GAMEPLAY / ACCESSIBILITY
  headers with whole-row tap targets, and the level map scrolls itself to the level
  you're on. Widgets that animate every frame (booster tray, objective chips,
  confetti) each sit on their **own nested `Canvas`**, so a breathing badge
  re-batches only itself — each with its own `GraphicRaycaster`, since uGUI
  registers a graphic with its *nearest* canvas.
- **The ear tracks the state too** — a completing objective lands with a sound +
  haptic (outside the reduced-motion gate: that pref suppresses movement, not
  feedback), the countdown-bomb tick climbs in pitch and volume as the shortest
  fuse shortens, and the armed booster pill breathes until you spend it.
- **The view stays rule-free** — everything above derives from the resolver's
  recordings (`Detonation.Origin/Kind/Area`, `CascadeIndex`, tracker deltas); no
  gameplay fact is ever recomputed in the view layer. **Reduced Motion** turns
  scale beats instant, halves informative fades, and skips shakes, wiggles,
  beams, flyers and most confetti.

## Generated assets — no art or audio dependencies

Everything visual/audible ships generated, and can be regenerated inside Unity:

- **Match3 → Generate → Candy Sprites** — 75 PNGs drawn by `CandyArtist`: 5 colours
  × normal/stripedH/stripedV/wrapped/**fish**/**bomb**, the same set again with
  **colorblind glyph badges**, the colour bomb, chocolate, the ingredient
  cherries, the licorice cage, the **frosting stack (3 thicknesses)**, the
  **swirl**, the **chocolate fountain**, the **mystery egg** and the five
  candy-town stages. One silhouette per colour so candies stay tellable-apart
  without colour vision even before the badge mode.
- **Match3 → Generate → App Icons** — the launcher icon, Android's two adaptive
  layers and the 1024×500 Play feature graphic from `IconArtist`, coloured by the
  campaign's own level-1 palette and drawn from the real candy silhouettes — so the
  icon can't drift from the game. Assigns them in PlayerSettings too.
- **Match3 → Generate → UI Sprites** — the design's chrome from `UiArtist`:
  9-slice rounded cards and pills (+outline rings), star, padlock, circle, trophy,
  the daily-task **swap icon** (drawn, because no shipped font carries a refresh
  arrow), and the baked background/CTA gradients.
- **Match3 → Generate → Level Definitions** — the 120 campaign levels + catalog
  from `LevelCurve` (jelly, locks, chocolate, frosting, swirls, fountains, bombs,
  mystery eggs, ingredient counts and tutorial lines included).
- **Match3 → Generate → Sound Effects** — 10 WAVs synthesized by `SfxSynth`.
- **Match3 → Generate → Music** — one loop-perfect stereo track per chapter from
  `MusicComposer` (deterministic: same chapter, same bytes).
- **Match3 → Generate → Sprite Atlas / Font Assets** — the candy atlas (draw-call
  batching) and pre-baked TMP SDF fonts (no runtime rasterization hitches).
- **Match3 → Setup → Apply Mobile Settings** — portrait lock, IL2CPP + ARM64,
  safe-area flag, vSync off on every tier, URP HDR/shadows off, Android ASTC
  texture overrides, mono SFX.
- **Match3 → Setup → Add Scenes To Build** — registers MainMenu + Game scenes.

## Testing

**764 EditMode tests, all green** — the core is tested without ever opening a scene:

```
Assets/Tests/EditMode/
├── MatchDetectionTests.cs        runs of 3/4, L-shapes counted once, no false positives
├── BoardTests.cs                 no-match initial fill (30 seeds), swap mechanics, factory rules
├── GravityTests.cs               falling, identity preservation, refill stacking
├── CascadeResolverTests.cs       chain reactions, multipliers, board stability after resolve
├── MatchRunTests.cs              per-run lengths → big-match (4+) detection
├── BoardRecoveryTests.cs         find-a-move, dead boards, colour-preserving shuffle that
│                                 settles the 4-colour campaign board and never parks an
│                                 ingredient on the exit row
├── SpecialMatchAnalyzerTests.cs  4/L/T/5 shapes → striped/wrapped/bomb, placement rules
├── DetonationTests.cs            blast geometry + wrapped double-blast + chain order
├── SwapComboTests.cs             all special+special / bomb swaps, no-bounce activation
├── SpecialBoardTests.cs          bombs never colour-match, bomb keeps a board playable
├── ObjectiveTrackerTests.cs      collection/score objectives, star thresholds
├── JellyTests.cs                 jelly damage/recording, double layers, morph-cell hits, curve
├── LockTests.cs                  lock absorption, dormant locked specials, gravity floors,
│                                 pinned shuffles, dead-board detection, jelly shielding
├── ChocolateTests.cs             adjacent crumbling, deterministic spread, spread suppression,
│                                 immobility, no spread without a player move
├── IngredientTests.cs            fall-and-exit flow, blast immunity, refill injection budget
├── FishTests.cs                  2×2 shape priority, target priority, the fish combo matrix
├── BlockerTests.cs               frosting layers, bomb fuses (birth-move grace), swirl beam
│                                 absorption, fountain revival — and their recordings
├── LevelIntroTests.cs            hard-level labels pinned to measured load per move; goal
│                                 and "still needed" wording; the 5-moves-left crossing
├── LevelAuthoringTests.cs        campaign-wide invariants: every authored cell inside its
│                                 board, no two blockers on one cell, star bars in order,
│                                 nothing authored into a hole, jelly goals = holdable jelly
├── ShapedBoardTests.cs           holes: fill, refill, pass-through gravity, swaps, hints,
│                                 shuffles, beams, ingredient floors, forty-move play test
├── BoardShapeArtistTests.cs      the shaped backdrop: clear holes, solid cells, round corners
├── SpecialObjectiveTests.cs      make-N-specials goals: what counts, wording, placement, and
│                                 a greedy bot that must reach each goal on 40%+ of boards
├── Chapter5Tests.cs              level 81-100 landmarks, tutorial lines, 1-80 bit-identical
├── Chapter6Tests.cs              level 101-120 egg acts, jelly encore, 1-100 landmark pins
├── EggTests.cs                   mystery-egg hatching: weights, row-major rolls, cage/jelly/
│                                 chocolate/fish interplay, finale cracks, classic-mode inertness
├── FinaleTests.cs                Sugar Crush conversions, determinism, finale score bonuses
├── BoosterTests.cs               inventory roundtrip, hammer/free-swap/shuffle behaviour
├── AdaptiveTests.cs              the refill lever (bounds, no excluded colour, holes, squares,
│                                 one draw per spawn, assist 0 == no adaptation, finale untouched)
│                                 and the skill model (cold start, push/help, mercy, replays)
├── CoinTests.cs                  win pay (first clear / replay / relaxed), prices, buying,
│                                 pre-coin saves, pre-game boosters land once or aren't charged
├── WinStreakTests.cs             streak growth/reset, structural abandon, preload ladder
├── EconomyTests.cs               star chest math, town stages, shields, mission determinism
├── MissionFrontierTests.cs       dailies never ask for locked content; veterans' missions
│                                 stay byte-identical; the roll can always terminate
├── EventTests.cs                 candy-calendar windows, clock-rollback freeze, race bots,
│                                 rollover banking, tier claims (the freeze's first real coverage)
├── AlbumTests.cs                 catalog integrity, deterministic pack rolls, the pity ladder,
│                                 dupe payouts, page/album rewards, the meta.sav roundtrip
├── RescueTests.cs                rescue mints and spends, fuse re-arming, deferred streak break
├── DailyStreakTests.cs           streak rules (rollback-safe), 7-day reward cycle, meta roundtrip
├── MusicComposerTests.cs         byte determinism, exact bar lengths, stereo PCM headers
├── ProgressMergerTests.cs        max-stars merge, order independence, ScoreBounds pinning
├── ThemeCurveTests.cs            chapter anchors, drift-rate bound, no level fades to grey,
│                                 campaign rhythm, blocker acts, early-chapter immutability
├── UiArtistTests.cs              generated UI glyphs are tintable white masks; the swap
│                                 icon is the same arrow twice, half a turn apart
├── IconArtistTests.cs            the generated app icon: opaque background layer, nothing
│                                 outside Android's adaptive safe zone, rounded corners
├── SaveIntegrityTests.cs         reflection-driven full MetaState roundtrip, truncation
│                                 detection, atomic writes + their backup, and the
│                                 finale paying out no mission credit
└── ProgressTests.cs              save roundtrip, corrupt input, unlocks, level curve
```

Plus **3 PlayMode smoke tests** (`Assets/Tests/PlayMode/SceneSmokeTests.cs`) that
boot the real scenes: the Game scene builds a full match-free board in Moves mode
with the runtime UI attached, TimeAttack starts with a running clock, and the
MainMenu builds its level map. These catch what unit tests can't — broken
scene references, missing Resources assets, lifecycle ordering.

Run in Unity via **Window → General → Test Runner** (EditMode and PlayMode tabs),
or headless without Unity (the core is plain C#):

```bash
dotnet test tests/Match3.Core.Tests   # globs Assets/Scripts/Core + Assets/Tests/EditMode
```

That project is **tracked** (the only `.csproj` this repo's `.gitignore` lets
through), needs the .NET 9 SDK and nothing else, and is what CI runs on every
push — the Unity-licensed EditMode job is an optional extra that skips itself
when no `UNITY_LICENSE` secret is set.

## Project structure

```
Assets/
├── Scripts/
│   ├── Core/        ← Match3.Core.asmdef (noEngineReferences) — board, jelly grid,
│   │                  resolver, special-candy rules, objectives, progress, level
│   │                  curve, CandyArtist + UiArtist + SfxSynth generators
│   ├── Game/        ← GameManager, GameSession, LevelConfig/LevelDefinition/
│   │                  LevelCatalog, AudioManager, ProgressService, States/
│   ├── View/        ← BoardView (incl. jelly overlay), TileView, TilePool,
│   │                  InputController, EffectsView, ScorePopup, CameraFitter
│   ├── UI/          ← UiTheme + UiTween/UiWidgets/ScreenFader (the shared tween,
│   │                  widget and scene-curtain kits), HudView, ObjectiveBarView,
│   │                  LevelResultPanel, MainMenuView (all runtime-built)
│   └── Editor/      ← Match3.Editor.asmdef — sprite/UI/level/SFX generators, scene setup
├── Tests/EditMode/  ← NUnit tests for the core (dotnet-runnable)
├── Tests/PlayMode/  ← scene-boot smoke tests
├── Resources/       ← CandySpriteLibrary, LevelCatalog, Levels/, Audio/, Fonts/, UI/
├── Prefabs/ · Scenes/ (MainMenu + Game) · ScriptableObjects/ · Sprites/Candies/
tests/
└── Match3.Core.Tests/  ← the tracked csproj that runs Core + EditMode under plain
                           `dotnet test` (no Unity) — what CI executes
tools/
└── smoke/              ← drives a real player build with no input: screenshots of
                           any save state, and the recorder behind docs/gameplay.gif
```

## Run it

1. Clone, open with Unity 2022.3 LTS via Unity Hub.
2. Open `Assets/Scenes/MainMenu.unity` (or `Game.unity` to jump straight into
   level 1) and press Play. All required assets ship generated; the SETUP.md wiring
   guide is only needed if you rebuild the Game scene from scratch.
3. Drag a candy towards a neighbour to swap. Make 4/L/T/5 shapes for specials, swap
   specials together for combos, finish the objectives before the moves run out.

## Shipping it

[docs/RELEASE.md](docs/RELEASE.md) is the path from this repo to a Play listing:
what the two editor menu items already set (package name, version + derived
versionCode, pinned targetSdk, icons), what only a human can do (the Android module,
the upload keystore — never in this repo, the developer account), the scripted AAB
build (**Match3 → Build → Android AAB**, which refuses to produce a debug-signed
bundle Play would reject), and the Data safety answers implied by what the game
actually collects: a UGS anonymous player id and nothing else.

## Scope cuts (deliberate)

Kept out to leave obvious seams to grow from: **account linking** (cloud identity
is anonymous-only for now) and **any form of monetization** — no lives, no
real-money purchases; coins, boosters and rescues are all earned in play, never
bought. Shaped boards,
locks, chocolate, ingredients, the chapter-5 blockers, the chapter-6 mystery eggs,
the booster kit, the candy calendar and the rescues all landed through the seams
the jelly layer established — a state grid or tile kind beside the board, a per-step
recording list, an append-only enum — which is exactly how the next mechanic
should arrive too.
