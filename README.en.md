# DoujieHub (豆姐 SuperGTA 启动器)

A launcher for the PC runtimes of GTA VI (called "cores" below). It keeps LARP, ReVIctory, jaxe, Doomsday and Nerr in one place: install, update, change settings and start the game from a single window.

**This software is free. Reselling it is forbidden. If you paid money for it, you have been scammed.**

> This repository only holds the launcher's own source code and documentation. It does **not** contain any game files, core files or trainer files.
> Grand Theft Auto / GTA and related names and trademarks belong to their respective owners.

中文版：[README.md](README.md)

## What it does

- **Manage several cores**: official AMD / NVIDIA branches, ReVIctory, ReVIctory-ZH, victory-bogdy, jaxe, Doomsday, Nerr v5 and the LARP 1.3.0 Mousse Chinese build. Install, update, back up, roll back, or import your own archive / folder.
- **Edit core options directly**: the four option pages (Graphics & Performance, In-game Menu, Controls, Launch Arguments) only list what the current core actually understands, and write back to that core's own config files.
- **One shared save folder**: every core shares `gamedata\`, so switching cores never loses saves. The Profiles page keeps slot snapshots you can switch, import and export.
- **One shared mod library**: the `mods` folder of every core is linked to a single `mods\`, so a change applies to all cores at once.
- **Built-in trainers**: Menyoo and WorldSmith are installed into the shared mod library the same way upstream does it, with update check, download, disable / enable.
- **Maintenance tools**: voice pack replacement (the original file is backed up first), shader cache management, log filtering and crash module lookup.
- **Chinese and English UI**: follows the system language by default, and can be switched by hand in *About → Interface language* (Auto / 中文 / English). Switching takes effect immediately.

## How to use

1. Extract the package anywhere and run `豆姐SuperGTA启动器.exe`.
2. On the *Getting started* page, pick the game folder (the one that contains `game_scarlett_master.exe`).
3. On the *Cores* page, install a core.
4. Press *Start game* in the bottom right corner.

More detail is in `使用说明.md` (Chinese) and `USAGE.en.md` (English), both shipped with the package.

## Projects it uses

The launcher does not ship any of the cores or trainers below — it only drives them. Copyright stays with their authors.

| Project | Homepage |
| --- | --- |
| LARP (CNF) | https://github.com/larpcity/larp |
| LARP AMD fork | https://github.com/iceboerg00/larp-amd |
| ReVIctory | https://github.com/ReTerryDavis/ReVIctory |
| ReVIctory-ZH | https://github.com/remembering7896/ReVIctory-ZH |
| victory-bogdy | https://github.com/ByBogdy/victory-bogdy |
| jaxe | https://git.gtahub.st/MrEikka/jaxe |
| Darner | https://github.com/tyr0nsur/Darner |
| Nerr v5 | https://bbs.3dmgame.com/thread-6726023-1-1.html |
| Menyoo dx12 | https://github.com/joeplenty/menyoo-dx12 |
| WorldSmith Trainer VI | https://git.gtahub.st/WorldSmith/WorldSmithTrainerVI |

## Build

Requires .NET SDK 8. The launcher references `lib\DoujieHub.Core.dll`, so rebuild and overwrite it after changing the core library:

```powershell
dotnet build .\Core\DoujieHub.Core.csproj -c Release -o .\Core\out
Copy-Item .\Core\out\DoujieHub.Core.dll .\lib\DoujieHub.Core.dll -Force
dotnet build .\Launcher\DoujieHub.csproj -c Release -o .\Launcher\out
```

The output is `Launcher\out\豆姐SuperGTA启动器.exe` + `DoujieHub.Core.dll` + `Iced.dll`; drop the three files into the launcher folder and it runs.

Three binary resources are not in the repository (`Launcher\app.ico`, `Launcher\Resources\input_icons_truekeys.gfx`, `lib\DoujieHub.Core.dll`). They ship with the release packages, and `lib\DoujieHub.Core.dll` can be rebuilt with the first command above.

## Command line entry points (no UI)

`--precheck`, `--plan [coreId]`, `--preset`, `--identify`, `--install`, `--releases`, `--adopt`, `--link-data`, `--trainer-update <menyoo|worldsmith>`. Each accepts `--out <file>`. See `USAGE.en.md`.

## Notes

- The launcher **never modifies a core's executable**. It only writes environment variables at launch time and writes the core's own config files.
- It writes nothing to system folders or the registry; all data stays inside its own folder.

## Buy me a lemonade

This software is free and I make nothing from it. If you like it and feel like buying me a few Mixue lemon waters, I would be very happy — I am thirsty.

| WeChat Pay | Alipay |
| --- | --- |
| ![WeChat Pay](docs/wechat-pay.png) | ![Alipay](docs/alipay.jpg) |

Any amount is appreciated, and not giving anything does not affect your use of the software at all.
