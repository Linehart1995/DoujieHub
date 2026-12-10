# DoujieHub (豆姐SuperGTA启动器) — User guide

A launcher that keeps several GTA VI Windows runtimes (called "cores" below) installed side by side and manages them from one place.
All you have to do is pick the game folder, pick the right core and press Start; saves, settings, caches, mods, trainers and updates are handled for you.

This guide is written for someone opening the package for the first time. It does not assume which graphics card or which Windows build you have.

> The Chinese version is `使用说明.md` in the same folder.
> The interface language follows the system by default (Chinese system → Chinese, anything else → English) and can be switched by hand in *About → Interface language*.
> **This software is free and reselling it is forbidden.** The first launch shows this notice once; press "我知道了" to close it. The same sentence also stays on the *About* page.

---

## 1. Where to put it and how to start it

Put the whole folder anywhere on **any drive** and double-click `豆姐SuperGTA启动器.exe`.

- The path may contain Chinese characters and spaces; do not put the launcher in a place that needs administrator rights to write, such as `C:\Program Files`.
- The launcher writes **nothing** to system folders or the registry. All data stays in its own folder.
- Moving to another PC: copy the whole folder (saves live in `gamedata\`, so they come along).
- Uninstalling: delete the whole folder.

### Folder layout

```
豆姐SuperGTA启动器\
├─ 豆姐SuperGTA启动器.exe     the launcher itself
├─ DoujieHub.Core.dll         core logic
├─ Iced.dll                   disassembler library (used for gamepad combo analysis)
├─ core\                      all cores, one folder each
│   ├─ larp-amd\              official AMD branch (default)
│   ├─ larp-nvidia\           official NVIDIA branch
│   └─ …                      other cores installed later
├─ gamedata\                  game data: saves + game settings, shared by all cores
│   ├─ 7952987A\              the copy the game is currently using
│   └─ slots\                 save slots (each slot is a full save + settings snapshot)
├─ profiles\                  profiles (branch choice, user configuration)
├─ coresettings\              each core's own settings
├─ mods\                      shared mod library (every core's mods folder is linked here)
│   ├─ MenyooDX12.dll         built-in trainer Menyoo (official mods-folder mode)
│   ├─ menyooStuff\           Menyoo's config, scripts, plugins, language packs
│   └─ worldsmith.dll         built-in trainer WorldSmith
├─ cache\                     shader caches (one per core)
├─ cfg\                       the launcher's own config files
├─ backups\                   snapshots taken before updates / installs, used for rollback
│   ├─ menyoo\  worldsmith\   backup of each built-in trainer before every update
│   └─ mods\  cores\  exe\    backups before removing mods, updating cores, updating the launcher
├─ downloads\                 download cache for online updates
├─ extract\                   temporary extraction folder
├─ logs\                      launcher logs, runtime logs, crash logs
├─ voicepack\                  voice packs
└─ 使用说明.md
```

`gamedata\` `profiles\` `coresettings\` `cache\` `backups\` `logs\` are created on first launch.
Deleting `cfg\` resets the launcher to a freshly installed state (it does **not** touch the runtimes in `core\`, and it does **not** touch the saves in `gamedata\`).

---

## 2. First run: four steps

### Step 1 · Point it at the game folder

Open the launcher, go to *Getting started* → *Game folder* → *Browse…* and select **the folder that contains `game_scarlett_master.exe`**
(not its parent, not a subfolder of it).

Press *Detect*. A green ✓ means it works. If it is red, the page states exactly what is missing, what was actually found on your machine and what to do about it.

### Step 2 · Pick a core

The launcher detects whether your card is AMD or NVIDIA and recommends a core accordingly. **Just follow the recommendation**; section 4 has the details.

### Step 3 · Pick a graphics preset

The *Getting started* page asks you to choose a preset (Fast / Safe / Default). If you are not sure, pick *Safe*; you can change it later on *Graphics & Performance*.

### Step 4 · Start

Press *Start game*. **The first time you enter the game it compiles the shader cache on the landing screen. The official reference time is 30–60 minutes**
(slower on older cards). The progress bar is at the top of the game window. **Do not close the game before it finishes**, otherwise it has to be recompiled next time.

> The shader cache can only be built by the game itself while it runs. The launcher cannot precompile it without starting the game. This was confirmed by testing.

---

## 3. What each sidebar page does

| Page | Purpose |
| --- | --- |
| Getting started | The four-step first-run wizard: game folder → core → graphics preset → controls → pre-launch check |
| Cores | See which cores are installed, switch the current core, check for updates, download and install, back up and roll back |
| Profiles | Switch, create, rename, delete, import and export save slots / user profiles |
| Graphics & Performance | Frame-rate cap, upscaling, frame generation, latency, vsync, VRAM budget, … |
| Shaders & Cache | Cache overview, clear cache, translation check, graphics driver cache |
| In-game Menu | The options you would normally have to press F10 in game to change, listed in English here and written back to the same file |
| Controls | Key bindings + input device / gamepad channel |
| Core Options | **Every** option the current core supports (environment variables + its own config files) |
| Launch Arguments | Console profile, budgets, extra command line arguments, environment variables |
| Mods | The shared mod library and mounting it into the current core |
| Built-in Trainers | Install, update, disable / enable and configure Menyoo / WorldSmith (see section 7) |
| Misc | Voice packs and similar |
| Logs & Diagnostics | Launcher output, runtime logs, which module the last crash landed in |
| About | Version, folder locations, hardware information, useful links |

### These four pages change when you switch cores

The content of *Graphics & Performance / In-game Menu / Controls / Launch Arguments* **follows the current core**:

- If the core is in the LARP family (official AMD, official NVIDIA, the AMD community branch, Nerr, …) you get the launcher's full set of LARP switches;
- If you switch to a core that **does not read LARP variables** — doomsday / jaxe / ReVIctory / victory-bogdy — these four pages automatically switch to
  "the kind of options this core supports" instead of showing you a pile of switches it does not understand.

So it is normal for the pages to look different after switching cores. *Core Options* always lists every option of the current core.

---

## 4. Which core to pick (it depends on your graphics card)

The launcher recommends one based on your card, so you normally do not have to choose. When you do:

| Your card | Recommendation |
| --- | --- |
| NVIDIA RTX 20 / 30 / 40 / 50 series | Official NVIDIA branch (`larp-nvidia`). Tick *Include pre-releases* in Cores if you want the newest features |
| AMD RX 6000 / 7000 / 9000 series | Official AMD branch (`larp-amd`, the launcher default) |
| AMD RX 5000 and older (Vega / Polaris) | **Will not run.** The game needs mesh shaders, which these generations do not support in hardware |
| Intel discrete | No dedicated branch; use whichever of AMD / NVIDIA starts, frame generation most likely will not work |

- **RX 6000 series (RDNA 2)** may go black / drop the driver a few seconds after entering the world. If that happens, go to *Cores* and switch the source to
  the *AMD community branch*, then install the newest `amd-*` version — that branch carries the fix.
- **Not sure which generation you have**: open *About* and read the card model, or just use the launcher's recommendation.

---

## 5. Saves, settings and profiles

**Saves and game settings are shared by all cores** and live in `gamedata\`. Switching cores therefore never loses a save.

The *Profiles* page manages **slots**: each slot is a complete save + settings snapshot you can switch to at any time.

- Before switching slots the launcher writes the current content back into the current slot, so nothing is lost.
- Every slot can be: switched to / backed up into from the current content / created / renamed / deleted / opened in Explorer.
- *Import save into selected slot*: import from someone else's save folder or a zip.
- *Export from selected slot*: export a slot as a folder, handy for sharing or backing up.

Slots live in `gamedata\slots\<slot name>\`; the copy the game currently uses is `gamedata\7952987A\`.

---

## 6. Updating a core

*Cores* → select a core → *Check for updates* → pick a version from the list. There are three install buttons:

- **Install full package**: overwrites the whole runtime (saves are not touched).
- **Install incremental package**: only replaces the files that changed, deletes nothing else.
- **Replace main program only**: some branches only ship a single exe.

Downloads are SHA-256 verified. A snapshot is taken in `backups\` before installing, and you can roll back with one click on the same page.

You do not have to use online updates: *Import manually* → import a ZIP or folder you downloaded yourself (the folder must contain the `bin\` level).

**Updates never touch your saves.** If the new package loses `options.ini` / `controls.ini` and similar, the launcher puts them back; keys you added yourself are appended to the end of the file and are not overwritten.

---

## 7. Built-in trainers (Menyoo / WorldSmith)

Both trainers are **installed as mods in the shared mod library `mods\`**, so you install once and every core can use them
(each core's `mods` folder is linked to this same folder).

| Trainer | Where it lives | Notes |
| --- | --- | --- |
| Menyoo Trainer DX12 | `mods\MenyooDX12.dll` + `mods\menyooStuff\` | Official mods-folder mode: the package's `dxgi.dll` is renamed to `MenyooDX12.dll` |
| WorldSmith Trainer VI | `mods\worldsmith.dll` | It is a DLL in the mods folder by design (not a dxgi proxy), so it can coexist with Menyoo |

### What the *Built-in Trainers* page can do

- **Check for updates / Download and update**: pull the newest version from upstream (Menyoo via GitHub; WorldSmith tries git.gtahub.st first and falls back to GitHub).
- **Disable / Enable**: disabling only renames the file with a `.disabled` suffix, so the launcher does not load it. **Nothing is deleted.**
- **Open mods folder / Open settings file / Open log / Project homepage / Mirror page**.
- **WorldSmith settings**: lists the entries of `settings.txt` in English and writes back to the same file; the menu key is changed on this card.
- **Menyoo configuration**: lists the commonly used entries of `menyooConfig.ini` by group (interface & menu, sound, HUD, world, weapons, gameplay, camera, online, …).
  It is the same file you would edit in game.
- **Interface language**: switch the official language pack between Simplified Chinese and English with one click (written to `[ui] language`).

### What the launcher does while updating

1. Downloads the official package (Menyoo is SHA-256 verified);
2. Backs the old files up to `backups\menyoo` (WorldSmith: `backups\worldsmith`);
3. Installs it into the mod library as a mod;
4. **Keeps your own `menyooConfig.ini`** (including the interface language) **and any files you put into `menyooStuff`**;
5. Fills in the config keys the new version added;
6. If a core's `bin\` still holds an old Menyoo proxy (which would load a second copy alongside the one in the mod library), the launcher parks it in
   that core's `menyoo-parked\` and puts it back when you want it.

**Removing a trainer is not done on this page**: go to *Mods*. *Remove* first backs the whole thing up to `backups\mods` and then deletes it cleanly.

### Menu keys

- **Menyoo**: **F7** by default (`[settings] open_key` in `menyooConfig.ini`); on a gamepad, RB/R1 + D-pad **down**.
- **WorldSmith**: the launcher sets **F4**. Do not use F8 — F8 is already taken by the core's own "camera auto-centre" and cannot be overridden;
  the gamepad menu key is hard-coded to RB + D-pad **left**.

When both are enabled there is one gamepad clash: WorldSmith opens its menu with RB + D-pad left, and Menyoo's "keyboard toggle hotkey" gamepad equivalent is also
RB + D-pad left, so both menus may open at once. Keyboard players are not affected. Also avoid turning on the same kind of feature (invincibility, spawning cars,
spawning people, weather, time, teleport, money) in both trainers at the same time — they easily overwrite each other.

### One exception to be aware of

The core "LARP 1.3.0 · Mousse Chinese build" **ships its own Menyoo 3.4.1** (`bin\dxgi.dll`).
If you tick its "use built-in Menyoo trainer" option in *Core Options*, using that core loads both its own copy and the one in the mod library,
and two Menyoo instances fight each other. Pick one:

- Want the newer one → turn that option off and use only the version in the mod library;
- Want the one Mousse ships → disable Menyoo on the *Built-in Trainers* page.

---

## 8. Frame-rate cap

The game is locked to 30 fps by default. That is the **frame-rate cap** at work, not a lack of performance. Change it in the top card of *Graphics & Performance*.

- The "frame rate" you change in the game's own menu is overridden by the environment variable the launcher passes, so it only takes effect here.
- Only **30 / 40 / 60 / 120 / 240** are accepted. 0 is rejected by the core and falls back to 30.
- For "unlimited", pick 240; the real frame rate is then decided by your monitor's refresh rate and your card.
- If you want to hit the full refresh rate afterwards, set *VSync* to 1; 2 / 3 / 4 divides the frame rate by 2 / 3 / 4.

To confirm it took effect: press **F9** in game to open the performance panel, or look at the `frame rate` line in `logs\<core id>\play.log`.

---

## 9. FAQ

**Q: *Getting started* says "graphics data package missing"?**
The core requires a graphics data package file in the game root, and both the path and the size must match. The page lists the expected path / expected size /
the file actually found on your machine. Three ways out: use a game version that matches; tick *Ignore graphics package check* and try to start anyway;
or install the newest core in *Cores*.

**Q: Game folder detection fails?**
It has to be **the folder that contains** `game_scarlett_master.exe`, not its parent.

**Q: The first launch is stuck compiling shaders?**
Normal. 30–60 minutes (slower on older cards), progress bar at the top of the game window. Do not close the game halfway.

**Q: The gamepad does nothing at all after starting the game, I cannot even reach the main menu?**
Most likely the core's SDL3 gamepad channel and the trainer are fighting over the same gamepad functions. Go to *Controls* and change *Gamepad channel* to XInput.
This only affects this one launch; no file in the game folder is touched.

**Q: After switching cores, *Graphics & Performance* shows fewer / different options?**
Normal. Different cores support different options and the page only lists what the current core really understands. Every option is on *Core Options*.

**Q: After an update the game fails to start with "main program not found"?**
Use *Roll back to previous version* in *Cores*, or *Install full package* again.

**Q: The Menyoo menu no longer opens after an update?**
First check that *Built-in Trainers* shows "Installed" and not "Disabled"; then make sure the game is not running (updates must be done with the game closed);
if it still fails, remove Menyoo in *Mods* and *Download and update* again — the old files are backed up before every update.

**Q: The taskbar icon looks blurry?**
Windows caches old icons. Delete the old shortcut and create a new one; if that does not help, log out and back in, or run `ie4uinit.exe -show` to refresh the icon cache.

**Q: The launcher opens with an empty window?**
Delete the old exe and overwrite it with the one from the package; if `cfg\` holds a very old config, delete it and let the launcher regenerate it (saves are in `gamedata\` and are not affected).

---

## 10. Limits, stated honestly

- **The shader cache cannot be precompiled.** The game has to compile it itself while running.
- **Very old cards cannot run it**: RX 5000 and older AMD cards, and any card without mesh shader support, are out on a hardware level.
- **Options differ between cores**: the launcher only lists options it actually knows and can write for that core. When a core has nothing adjustable in a category,
  the page says so plainly and lists the items that can only be changed in that core's own in-game menu.
- **Windows only.** Linux / Proton packages never show up in the update list, so you cannot install the wrong platform.
- **Core executables are never modified**: the launcher only writes environment variables at launch time and writes the core's own config files.
  Only three things ever put files on disk, and only when you press the corresponding button:
  installing / updating a core (that is what installing a core is), *Misc → Voice pack* (the original file is backed up first and can be restored),
  and attaching third-party modules (unlockers and similar, placed next to the core's main program).
- The actual in-game result (frame rate, generated frames, whether the compile threads are saturated) **can only be verified in game**. What the launcher can guarantee is that
  the files it writes and the environment variables and command line arguments it passes are correct.

---

## 11. For people who want to change things

### Source code

The source is in `DoujieHub-Source\` inside the package:

```
DoujieHub-Source\
├─ Launcher\      the launcher itself (WinForms, .NET Framework 4.8 / x64)
├─ Core\          core library DoujieHub.Core (netstandard2.0)
├─ lib\           build output of the core library, referenced directly by the launcher
├─ Removed\       old code removed from the main program, kept for reference (not compiled)
├─ README.md / README.en.md
└─ .gitignore
```

Requires .NET SDK 8. The launcher references `lib\DoujieHub.Core.dll`, so rebuild and overwrite it after changing the core library:

```powershell
dotnet build .\Core\DoujieHub.Core.csproj -c Release -o .\Core\out
Copy-Item .\Core\out\DoujieHub.Core.dll .\lib\DoujieHub.Core.dll -Force
dotnet build .\Launcher\DoujieHub.csproj -c Release -o .\Launcher\out
```

### Command line entry points (no UI)

Each of them accepts `--out <file>` to write the result as text (otherwise it goes to `logs\` in the launcher folder).

| Command | Purpose |
| --- | --- |
| `--precheck` | Run the pre-launch check and list key conflicts |
| `--plan [coreId]` | Export the launch plan: main program, working directory, command line and all environment variables (prints only, does not launch) |
| `--preset <presetId\|list> [coreId] [--apply]` | Preview (or apply) one of the recommended presets |
| `--identify <path> [<path> …]` | Identify a core package / folder |
| `--install <coreId> <packagePath>` | Run exactly the same install flow as the UI |
| `--releases <coreId> [linkIndex]` | List the upstream releases |
| `--adopt [all\|coreId]` | Adopt the core's own config files |
| `--link-data` | Link each core's `data\` to the shared `gamedata\` |
| `--trainer-update <menyoo\|worldsmith>` | Update a built-in trainer without the UI (same code as *Check for updates → Download and update*) |

### Environment variables used for developer self-checks

Combine with `LARP_LAUNCHER_AUTOTEST_OUT=<file>` to write the result to a file:

- `LARP_LAUNCHER_PAGE=<pageKey>` pick the page to open on startup (`guide` / `cores` / `profiles` / `upscale` / `cache` /
  `ingame` / `controls` / `settings` / `game` / `mods` / `trainers` / `voice` / `logs` / `about`)
- `LARP_LAUNCHER_AUTOTEST=scroll` export scroll metrics for every page
- `LARP_LAUNCHER_AUTOTEST=geom` find controls that are misaligned or clipped, page by page
- `LARP_LAUNCHER_AUTOTEST=timing` walk every page twice (cold build + warm switch) and report timings
- `LARP_LAUNCHER_AUTOTEST=busy` verify the bottom bar's "busy / cancel" state machine
- `LARP_LAUNCHER_AUTOTEST=drift` scroll and refresh every page to verify content does not drift
- `LARP_LAUNCHER_AUTOTEST=pins` apply the pinned settings keys and report what the files ended up as
- `LARP_LAUNCHER_AUTOTEST=gaps` check whether every core version difference has been followed
- `LARP_LAUNCHER_AUTOTEST=classify` export how every release / asset was classified
