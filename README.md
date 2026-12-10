# 豆姐 SuperGTA 启动器（DoujieHub）

给 GTA VI 的 PC 运行时（下面叫「内核」）做的一个启动器：把 LARP、ReVIctory、jaxe、Doomsday、Nerr 这些内核装在一起管，装、更新、改设置、起游戏都在一个窗口里。

**本软件免费，禁止倒卖。如果你花钱买到了它，说明你上当受骗了。**

> 仓库里只放启动器自己的源码与说明文档，**不含**游戏文件、内核文件或修改器文件。
> Grand Theft Auto / GTA 等名称与商标归其权利人所有。

English: [README.en.md](README.en.md)

## 功能

- **多内核管理**：官方 A 卡 / N 卡分支、ReVIctory、ReVIctory-ZH、victory-bogdy、jaxe、Doomsday、Nerr v5、LARP 1.3.0 Mousse 汉化版，可以安装、更新、备份回滚，也能手动导入压缩包或文件夹。
- **内核选项直接改**：画质与性能、游戏内菜单、按键设置、启动参数四页只列当前内核真正认的选项，改完写回它自己的配置文件，不用手翻 ini。
- **存档共用一份**：所有内核共用 `gamedata\`，换内核不丢存档；「配置档」页做槽位快照，可切换、导入、导出。
- **统一模组库**：所有内核的 `mods` 目录联接到同一个 `mods\`，改一次所有内核生效。
- **内置修改器**：Menyoo 与 WorldSmith，按上游的 mods 文件夹模式装在共用模组库里，支持检查更新、下载安装、停用 / 启用。
- **维护工具**：语音包替换（换之前先备份原文件）、着色器缓存管理、日志筛选与崩溃模块定位。
- **中英文界面**：默认跟着系统语言走，也可以在「关于 → 界面语言」里手动切「自动 / 中文 / English」，切换立即生效。

## 怎么用

1. 解压到任意目录，双击 `豆姐SuperGTA启动器.exe`。
2. 在「使用引导」里选游戏目录（`game_scarlett_master.exe` 所在的文件夹）。
3. 在「内核管理」里装一个内核。
4. 点右下角「启动游戏」。

更细的说明见随包附带的 `使用说明.md`（英文版 `USAGE.en.md`）。

## 用到的项目

启动器本身不包含下面任何一个内核或修改器的文件，只是调用它们。版权归各自作者。

| 项目 | 主页 |
| --- | --- |
| LARP（CNF） | https://github.com/larpcity/larp |
| LARP AMD 分支 | https://github.com/iceboerg00/larp-amd |
| ReVIctory | https://github.com/ReTerryDavis/ReVIctory |
| ReVIctory-ZH | https://github.com/remembering7896/ReVIctory-ZH |
| victory-bogdy | https://github.com/ByBogdy/victory-bogdy |
| jaxe | https://git.gtahub.st/MrEikka/jaxe |
| Darner | https://github.com/tyr0nsur/Darner |
| Nerr v5 | https://bbs.3dmgame.com/thread-6726023-1-1.html |
| Menyoo dx12 | https://github.com/joeplenty/menyoo-dx12 |
| WorldSmith Trainer VI | https://git.gtahub.st/WorldSmith/WorldSmithTrainerVI |

## 构建

需要 .NET SDK 8。启动器引用的是 `lib\DoujieHub.Core.dll`，改了核心库要先重建并覆盖它：

```powershell
dotnet build .\Core\DoujieHub.Core.csproj -c Release -o .\Core\out
Copy-Item .\Core\out\DoujieHub.Core.dll .\lib\DoujieHub.Core.dll -Force
dotnet build .\Launcher\DoujieHub.csproj -c Release -o .\Launcher\out
```

产物是 `Launcher\out\豆姐SuperGTA启动器.exe` + `DoujieHub.Core.dll` + `Iced.dll`，三个文件放进启动器目录就能跑。

仓库里不含三个二进制资源（`Launcher\app.ico`、`Launcher\Resources\input_icons_truekeys.gfx`、`lib\DoujieHub.Core.dll`），它们随发行包提供；其中 `lib\DoujieHub.Core.dll` 按上面第一条命令就能自己编出来。

## 不开界面的命令行入口

`--precheck`、`--plan [内核ID]`、`--preset`、`--identify`、`--install`、`--releases`、`--adopt`、`--link-data`、`--trainer-update <menyoo|worldsmith>`，每条都可以加 `--out <文件>`。详见 `使用说明.md`。

## 几点说明

- 启动器**不改内核的可执行文件**，它只做两件事：起游戏那一刻临时写环境变量、写内核自己的配置文件。
- 不会往系统目录或注册表里写东西，全部数据都在它自己的文件夹里。

## 请我喝杯柠檬水

这个软件免费，我做它也没赚一分钱。如果你觉得它还不错，愿意请我喝几杯无敌至尊的雪王柠檬水，我会非常开心——我好渴。

| 微信 | 支付宝 |
| --- | --- |
| ![微信](docs/wechat-pay.png) | ![支付宝](docs/alipay.jpg) |

给多给少都是心意，不给也完全不影响使用。
