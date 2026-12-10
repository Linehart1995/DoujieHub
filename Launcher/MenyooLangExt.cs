using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DoujieHub
{
    /// <summary>
    /// 官方 zh-CN.json 声称「100% COMPLETE COVERAGE」，实测只覆盖约 40% 的界面字符串：
    /// 大量菜单标题、分类头、说明文字、状态标签都不在包里（例如 Wave Survival Arena、
    /// Zone Cleared、UNLOCKED、Global Sea Level (LIVE)、Multiplayer v4 (Room Codes &amp; LAN)）。
    ///
    /// 这里用「外挂语言包」的方式补齐：启动器把官方包备份成 zh-CN.official.json，
    /// 再把下面这张表合并进 zh-CN.json。关掉开关就还原官方包。
    /// 只做 JSON 合并，不改 dxgi.dll，不改任何官方文件内容。
    /// </summary>
    internal static class MenyooLangExt
    {
        public const string PrefEnabled = "menyoo_lang_ext";

        /// <summary>官方包备份文件名（放在同一目录）。</summary>
        public const string OfficialName = "zh-CN.official.json";
        public const string TargetName = "zh-CN.json";

        public static bool Enabled(LauncherPrefs prefs)
        {
            return prefs != null && prefs.GetBool(PrefEnabled, true);
        }

        public static void SetEnabled(LauncherPrefs prefs, bool on)
        {
            if (prefs != null) prefs.SetBool(PrefEnabled, on);
        }

        // ------------------------------------------------------------------ 翻译表
        // 术语参照 GTA 官方中文：载具 / Ped / 道具 / 航点 / 标记 / 通缉等级 / 衣橱 /
        // 故事模式 / 合作 / 任务 / 检查点 / 过场动画 / 布娃娃 / 无敌 / 护甲 / 弹药。
        // 不译：Menyoo / LARP / DLSS / FSR / Spooner / MetaPed / 文件名 / 按键名 / 十六进制。

        internal static readonly string[][] Table =
        {
            // ---------------- 分类标题 / 菜单头
            new[]{ "Active Mission Controls (Live Pause Channel)", "当前任务控制（实时暂停频道）" },
            new[]{ "Custom Saved Loadout", "自定义已保存配装" },
            new[]{ "Full In-Game Animation Player", "完整游戏内动画播放器" },
            new[]{ "Ambient GI & SSAO", "环境 GI 与 SSAO" },
            new[]{ "Ambient Brightness", "环境亮度" },
            new[]{ "Ambient Sky Tint", "环境天空色调" },
            new[]{ "SSAO Strength", "SSAO 强度" },
            new[]{ "Transformed Attack, Voices & Walk Style", "变形攻击、语音与行走风格" },
            new[]{ "Trigger & Reticle", "扳机与准星" },
            new[]{ "Tire Smoke / Accent RGB", "轮胎烟雾 / 强调色 RGB" },
            new[]{ "Waypoints & Quick Warp", "航点与快速传送" },
            new[]{ "Map Reveal & HUD", "地图揭示与 HUD" },
            new[]{ "Ready To Go & World Atlas", "准备就绪与世界地图集" },
            new[]{ "Custom Bookmarks & World Atlas", "自定义书签与世界地图集" },
            new[]{ "World Atlas", "世界地图集" },
            new[]{ "Ped Spawner", "Ped 生成器" },
            new[]{ "Ped & Bodyguard Spawner", "Ped 与保镖生成器" },
            new[]{ "Vehicle Spawner", "载具生成器" },
            new[]{ "Weapon Spawner", "武器生成器" },
            new[]{ "Prop Spawner", "道具生成器" },
            new[]{ "Mission & Script Launcher", "任务与脚本启动器" },
            new[]{ "Multiplayer v4 (Room Codes & LAN)", "多人 v4（房间码与局域网）" },
            new[]{ "Lobby Hosting", "大厅托管" },
            new[]{ "[EXPERIMENTAL]", "[实验性]" },
            new[]{ "Status (Multiplayer v4)", "状态（多人 v4）" },
            new[]{ "Keyless / Immobilizer Bypass (LIVE)", "无钥匙 / 防盗绕过（实时）" },
            new[]{ "Global Sea Level (LIVE)", "全局海平面（实时）" },
            new[]{ "Flood & Drain Presets", "洪水与排水预设" },
            new[]{ "Live Water Telemetry", "实时水面遥测" },
            new[]{ "Zombie Apocalypse Mode", "僵尸末日模式" },
            new[]{ "Live Outbreak Status", "实时爆发状态" },
            new[]{ "Wave Survival Arena (LIVE)", "波次生存竞技场（实时）" },
            new[]{ "Wave Survival Arena", "波次生存竞技场" },
            new[]{ "Squad Orders & Cleanup", "小队命令与清理" },
            new[]{ "Peds & Squad AI", "Ped 与小队 AI" },
            new[]{ "Peds & Bodyguards", "Ped 与保镖" },
            new[]{ "Squad AI", "小队 AI" },
            new[]{ "Quick Actions & Body Mods (LSC)", "快捷操作与车身改装（LSC）" },
            new[]{ "Quick Packs & Controls (LIVE)", "快捷包与控制（实时）" },
            new[]{ "Quick Strip & Base Presets (LIVE)", "快捷剥除与基础预设（实时）" },
            new[]{ "Saved Outfits, Part Saver & Hair (LIVE)", "已保存服装、部件保存器与发型（实时）" },
            new[]{ "Backpacks & Functional Carry Bags (LIVE)", "背包与功能性携带包（实时）" },
            new[]{ "Live Engine Stats & Phone Sync", "实时引擎属性与手机同步" },
            new[]{ "Live Fat, Muscle & Height", "实时肥胖、肌肉与身高" },
            new[]{ "Per-Scenario First-Person Profiles", "按场景第一人称配置" },
            new[]{ "Pinned Menu Favourites", "已固定菜单收藏" },
            new[]{ "Numeric Mod / Extra & Handling IDs", "数值改装 / 附加件与操控 ID" },
            new[]{ "Advanced Dev IDs & Roof Extras", "高级开发 ID 与车顶附加件" },
            new[]{ "Primary RGB Swatches", "主色 RGB 色板" },
            new[]{ "Secondary RGB Swatches", "副色 RGB 色板" },
            new[]{ "Body Morph Sliders", "体型变形滑块" },
            new[]{ "Body & Nutrition", "身体与营养" },
            new[]{ "Body & Performance Mods (LSC", "车身与性能改装（LSC" },
            new[]{ "Menya-Car Builder", "Menyoo 载具构建器" },
            new[]{ "MENYOO CUSTOMS", "MENYOO 改装店" },
            new[]{ "MENYOO MOTORSPORTS", "MENYOO 赛车" },
            new[]{ "Vehicle Doors", "载具车门" },
            new[]{ "Saved Vehicles", "已保存载具" },
            new[]{ "Live Vehicle Mod Categories", "实时载具改装类别" },
            new[]{ "Entity Database", "实体数据库" },
            new[]{ "Tracked Entities", "追踪实体" },
            new[]{ "Inspected Parts", "已检查部件" },
            new[]{ "Teleporter Portal Pair", "传送门配对" },
            new[]{ "Nearby LAN Hosts", "附近局域网主机" },
            new[]{ "Story Mode Co-Op Sync", "故事模式合作同步" },
            new[]{ "Tattoo Catalog", "纹身目录" },
            new[]{ "Search Results", "搜索结果" },
            new[]{ "Load Errors", "载入错误" },
            new[]{ "Available Scripts", "可用脚本" },
            new[]{ "Plugin Menus", "插件菜单" },
            new[]{ "Loaded Plugins", "已载入插件" },
            new[]{ "Live Ped Models", "实时 Ped 模型" },
            new[]{ "Playable Skins", "可扮演皮肤" },
            new[]{ "Matched Outfits", "匹配服装" },
            new[]{ "Quick Load Saved Outfits", "快速载入已保存服装" },
            new[]{ "Story Mode Outfits", "故事模式服装" },
            new[]{ "Saved Outfits", "已保存服装" },
            new[]{ "Saved Part Presets", "已保存部件预设" },
            new[]{ "Saved Rides", "已保存载具" },
            new[]{ "Saved Scenes", "已保存场景" },
            new[]{ "Saved Stunt Maps", "已保存特技地图" },
            new[]{ "Stunt Maps", "特技地图" },
            new[]{ "Discovered Weapons", "已发现武器" },
            new[]{ "Discovered Attachments", "已发现配件" },
            new[]{ "All Discovered Weapons", "所有已发现武器" },
            new[]{ "Live Stats", "实时属性" },
            new[]{ "Items", "物品" },
            new[]{ "Missions", "任务" },
            new[]{ "Clips", "片段" },
            new[]{ "Animals", "动物" },
            new[]{ "Custom Bookmarks", "自定义书签" },
            new[]{ "Weather & Sky", "天气与天空" },
            new[]{ "Weather & Wind", "天气与风" },
            new[]{ "World Physics", "世界物理" },
            new[]{ "World Chaos", "世界混沌" },
            new[]{ "World Prompts", "世界提示" },
            new[]{ "Tactical Actions", "战术动作" },
            new[]{ "Movement Style", "移动风格" },
            new[]{ "Zero-G Ragdoll", "零重力布娃娃" },
            new[]{ "Engine Build Preset", "引擎构建预设" },
            new[]{ "Body Physique", "体格" },
            new[]{ "Photo Mode", "拍照模式" },
            new[]{ "Photo / Drone Cam", "拍照 / 无人机镜头" },
            new[]{ "Cinema Camera", "电影镜头" },
            new[]{ "Horizon Level", "地平线水平" },
            new[]{ "Main-Thread Hook", "主线程钩子" },
            new[]{ "FreeCam", "自由镜头" },
            new[]{ "Turbo Boost", "涡轮加速" },
            new[]{ "Quick Toggle", "快速切换" },
            new[]{ "Quick Attach", "快速附着" },
            new[]{ "Carry Ahead", "前方携带" },
            new[]{ "Grab Prop", "抓取道具" },
            new[]{ "Move Up", "上移" },
            new[]{ "Move Down", "下移" },
            new[]{ "Pin", "固定" },
            new[]{ "Unpin", "取消固定" },
            new[]{ "Reset", "重置" },
            new[]{ "Character", "角色" },
            new[]{ "Holding Prop", "持有道具" },
            new[]{ "Holding Vehicle", "持有载具" },
            new[]{ "Riding Passenger", "乘客模式" },
            new[]{ "Appearance", "外观" },
            new[]{ "Active Skin", "当前皮肤" },
            new[]{ "Outfit", "服装" },
            new[]{ "Clothes", "服装" },
            new[]{ "Wardrobe Equip", "衣橱装备" },
            new[]{ "Wardrobe Transfer", "衣橱转移" },
            new[]{ "Clipboard", "剪贴板" },
            new[]{ "Time", "时间" },
            new[]{ "Gravity", "重力" },
            new[]{ "Earth Gravity", "地球重力" },
            new[]{ "Moon Gravity ON", "月球重力 开" },
            new[]{ "Physics", "物理" },
            new[]{ "Memory", "内存" },
            new[]{ "UI", "界面" },
            new[]{ "Menu Font", "菜单字体" },
            new[]{ "Menu Scale", "菜单缩放" },
            new[]{ "Aspect Ratio", "宽高比" },
            new[]{ "Task Sequence", "任务序列" },
            new[]{ "Haptics", "触感反馈" },
            new[]{ "Menyoo Controls", "Menyoo 控制" },
            new[]{ "LIVE Input Assist", "实时输入辅助" },
            new[]{ "Menyoo Weapons", "Menyoo 武器" },
            new[]{ "Menyoo Weather", "Menyoo 天气" },
            new[]{ "LIVE Rapid-Fire", "实时连发" },
            new[]{ "LIVE Weather", "实时天气" },
            new[]{ "LIVE Catalog", "实时目录" },
            new[]{ "LIVE Change", "实时变更" },
            new[]{ "LIVE Paint", "实时喷涂" },
            new[]{ "LIVE Ped Catalog", "实时 Ped 目录" },
            new[]{ "LIVE Prop Catalog", "实时道具目录" },
            new[]{ "LIVE Weapon Catalog", "实时武器目录" },
            new[]{ "LIVE Weather Catalog", "实时天气目录" },
            new[]{ "LIVE Traffic Density", "实时交通密度" },
            new[]{ "LIVE Direct Teleport", "实时直接传送" },
            new[]{ "LIVE Direct Weather", "实时直接天气" },
            new[]{ "LIVE Warp ->", "实时传送 ->" },
            new[]{ "LIVE Warp -> XYZ:", "实时传送 -> XYZ：" },
            new[]{ "LIVE Toggle", "实时开关" },
            new[]{ "LIVE Action", "实时动作" },
            new[]{ "LIVE Active", "实时生效" },
            new[]{ "LIVE Write", "实时写入" },
            new[]{ "Live Coordinates", "实时坐标" },
            new[]{ "Live Telemetry", "实时遥测" },
            new[]{ "Live Active Scenario", "实时当前场景" },
            new[]{ "Profile Mode", "配置模式" },
            new[]{ "Scenario", "场景" },
            new[]{ "Camera X Offset (Left / Right)", "镜头 X 偏移（左 / 右）" },
            new[]{ "Camera Y Offset (Fwd / Back)", "镜头 Y 偏移（前 / 后）" },
            new[]{ "Camera Z Offset (Up / Down)", "镜头 Z 偏移（上 / 下）" },
            new[]{ "Scenario Vertical FOV", "场景垂直视野" },
            new[]{ "Switch between Native First-Person and Custom First-Person Mode tables!", "在原生第一人称与自定义第一人称模式表之间切换！" },
            new[]{ "Choose scenario: Walking / Holding Weapon / Aiming / Driving!", "选择场景：步行 / 持械 / 瞄准 / 驾驶！" },
            new[]{ "Lateral camera offset for this scenario (-0.60m left to +0.60m right)", "该场景的横向镜头偏移（左 -0.60m 到 右 +0.60m）" },
            new[]{ "Forward/back camera offset for this scenario (-0.60m back to +0.85m fwd)", "该场景的前后镜头偏移（后 -0.60m 到 前 +0.85m）" },
            new[]{ "Vertical camera height offset for this scenario (-0.50m to +1.35m)", "该场景的垂直镜头高度偏移（-0.50m 到 +1.35m）" },
            new[]{ "Vertical FOV for this scenario (0 = Engine Default, or 20 - 120 deg)", "该场景的垂直视野（0 = 引擎默认，或 20 - 120 度）" },

            // ---------------- 菜单项 / 说明
            new[]{ "Skip Current Mission Stage / Checkpoint", "跳过当前任务阶段 / 检查点" },
            new[]{ "Restart Current Mission Stage", "重启当前任务阶段" },
            new[]{ "Restart Current Mission", "重启当前任务" },
            new[]{ "Quit Active Mission (Clean Exit)", "退出当前任务（干净退出）" },
            new[]{ "Dispatches the official Pause Menu Skip Stage event on the always-subscribed Pause channel!", "在始终订阅的暂停频道上派发官方暂停菜单「跳过阶段」事件！" },
            new[]{ "Dispatches the official Pause Menu Restart Stage / Retry Checkpoint event!", "派发官方暂停菜单「重启阶段 / 重试检查点」事件！" },
            new[]{ "Dispatches the official Pause Menu Restart Mission event cleanly!", "干净地派发官方暂停菜单「重启任务」事件！" },
            new[]{ "Dispatches the official Pause Menu Quit Mission event so the story controller exits cleanly!", "派发官方暂停菜单「退出任务」事件，让剧情控制器干净退出！" },
            new[]{ "Enable Story Mode Co-Op Sync", "启用故事模式合作同步" },
            new[]{ "Syncs Host mission objectives, wanted level, mission enemies & cutscene safety!", "同步主机任务目标、通缉等级、任务敌人与过场安全！" },
            new[]{ "Disable Clone Key / Unlock All Cars", "禁用克隆钥匙 / 解锁所有车辆" },
            new[]{ "Unlock & Hotwire Current / Nearest Car", "解锁并短接启动当前 / 最近车辆" },
            new[]{ "Grant Key Cloner & Lockpick (Player)", "授予钥匙克隆器与开锁器（玩家）" },
            new[]{ "Capabilities", "能力" },
            new[]{ "Key Cloner Granted", "钥匙克隆器已授予" },
            new[]{ "Granted Key Cloner & Lockpick capabilities on local protagonist!", "已对本地主角授予钥匙克隆器与开锁器能力！" },
            new[]{ "Active Tracker", "活动追踪器" },
            new[]{ "Jammed / Blocked", "已干扰 / 已阻止" },
            new[]{ "Relationship Lock", "关系锁定" },
            new[]{ "Temperament Lock", "性格锁定" },
            new[]{ "Criminal Profile Lock", "犯罪档案锁定" },
            new[]{ "Startup Toast OFF", "启动提示 关" },
            new[]{ "Startup Toast ON", "启动提示 开" },
            new[]{ "Zero frame-0 overlay submit on next launch (ideal for Frame Gen / Smooth Motion)!", "下次启动零第 0 帧覆盖层提交（适合帧生成 / 平滑运动）！" },
            new[]{ "Will show the welcome load toast on next launch.", "下次启动将显示欢迎载入提示。" },
            new[]{ "Prompts Restored", "提示已恢复" },
            new[]{ "Re-enabled Greet/Taunt/World prompts, cleared stuck tasks & disabled Ignore/Witness/Freeze flags!", "已重新启用问候 / 嘲讽 / 世界提示，清除卡住的任务并禁用忽略 / 目击 / 冻结标志！" },
            new[]{ "Prompts restored! Active mission (0x", "提示已恢复！活动任务（0x" },

            // ---------------- 海平面 / 水面
            new[]{ "Sea Level Offset (m)", "海平面偏移（米）" },
            new[]{ "Ocean Wave / Sea State", "海浪 / 海况" },
            new[]{ "Reset Normal Water & Sea Level", "重置正常水面与海平面" },
            new[]{ "Normal Sea Level (0 m)", "正常海平面（0 米）" },
            new[]{ "Ankle Flood (+3 m)", "脚踝洪水（+3 米）" },
            new[]{ "Street Flood (+8 m)", "街道洪水（+8 米）" },
            new[]{ "Rooftop Flood (+25 m)", "屋顶洪水（+25 米）" },
            new[]{ "Atlantis Deep Flood (+60 m)", "亚特兰蒂斯深洪（+60 米）" },
            new[]{ "Drain Ocean (-50 m)", "排干海洋（-50 米）" },
            new[]{ "Snapshotted Water Quads", "已快照水面四边形" },
            new[]{ "Adjust global ocean & water quad height (-50.0 m .. +120.0 m, auto-restores on Reset/Unload)", "调整全局海洋与水面高度（-50.0 米 .. +120.0 米，重置/卸载时自动恢复）" },
            new[]{ "Override live ocean wave simulation intensity (-1 Default, 0 Calm .. 12 Hurricane)", "覆盖实时海浪模拟强度（-1 默认，0 平静 .. 12 飓风）" },
            new[]{ "Restores exact snapshotted original water quad heights and default ocean wave state!", "恢复精确快照的原始水面高度与默认海浪状态！" },
            new[]{ "Restores baseline sea level (+0.0 m)", "恢复基准海平面（+0.0 米）" },
            new[]{ "Raises sea level +3.0 m onto low coastal roads", "把海平面抬高 +3.0 米到低洼滨海道路" },
            new[]{ "Submerges downtown streets & beaches (+8.0 m)", "淹没市区街道与海滩（+8.0 米）" },
            new[]{ "Floods multi-story buildings & overpasses (+25.0 m)", "淹没多层建筑与高架桥（+25.0 米）" },
            new[]{ "Extreme city-wide ocean flood (+60.0 m)", "极端全城海洋洪水（+60.0 米）" },
            new[]{ "Drops ocean level -50.0 m to explore the dry seabed!", "把海平面降低 -50.0 米以探索干涸海床！" },
            new[]{ "Original WaterQuad Z values safely backed up for lossless restore", "原始 WaterQuad Z 值已安全备份，可无损恢复" },

            // ---------------- 僵尸 / 波次 / 小队
            new[]{ "Spawn Zombie Horde (5)", "生成僵尸群（5）" },
            new[]{ "Clear Zombie Horde", "清除僵尸群" },
            new[]{ "Zombie Horde (5)", "僵尸群（5）" },
            new[]{ "Zombie Horde", "僵尸群" },
            new[]{ "Spawned Horde / Converted", "已生成尸群 / 已转化" },
            new[]{ "Disables cops & turns nearby NPCs into bloodied bare-handed melee zombies chasing you!", "禁用警察并把附近 NPC 变成血淋淋的徒手近战僵尸追你！" },
            new[]{ "Spawns a staggered 5-zombie melee horde around you!", "在你周围生成错落的 5 僵尸近战尸群！" },
            new[]{ "Destroys spawned horde zombies and resets conversion tracking", "销毁已生成的尸群僵尸并重置转化追踪" },
            new[]{ "Active spawned horde members and converted nearby world NPCs", "当前已生成的尸群成员与已转化的附近世界 NPC" },
            new[]{ "are turning into hostile bare-handed zombies!", "正在变成敌对徒手僵尸！" },
            new[]{ "Spawning 5 hostile bare-handed melee zombies around you!", "正在你周围生成 5 个敌对徒手近战僵尸！" },
            new[]{ "Removed spawned horde zombies and reset conversion tracking", "已移除生成的尸群僵尸并重置转化追踪" },
            new[]{ "Wave Survival Status", "波次生存状态" },
            new[]{ "Start Wave Survival Arena", "开始波次生存竞技场" },
            new[]{ "Restart Wave Survival (Wave 1)", "重启波次生存（第 1 波）" },
            new[]{ "Escalate To Next Wave Now", "立即升级到下一波" },
            new[]{ "Stop & Despawn Wave Arena", "停止并清除波次竞技场" },
            new[]{ "Summon Tamed Pet Companion", "召唤驯服宠物伙伴" },
            new[]{ "Ride Nearest Ped (Mount)", "骑乘最近的 Ped（坐骑）" },
            new[]{ "Warp Into Nearest Train / Rail Car", "传送进最近的火车 / 轨道车" },
            new[]{ "Spawn 3v3 3v3 Squad Shootout!", "生成 3v3 小队枪战！" },
            new[]{ "3v3 Squad Shootout", "3v3 小队枪战" },
            new[]{ "3v3 Shootout!", "3v3 枪战！" },
            new[]{ "Ped Riot Mode (All Brawl)", "Ped 暴动模式（全员斗殴）" },
            new[]{ "Order: Attack Nearest Threat", "命令：攻击最近威胁" },
            new[]{ "Order: Regroup & Follow Me", "命令：集合并跟随我" },
            new[]{ "Order: Hold & Guard Position", "命令：原地坚守" },
            new[]{ "Order: Hands Up (Surrender)", "命令：举手（投降）" },
            new[]{ "Arm All Defenders (Selected Gun)", "武装所有防御者（所选枪械）" },
            new[]{ "Dismiss All Attackers", "解散所有攻击者" },
            new[]{ "Dismiss All Defenders", "解散所有防御者" },
            new[]{ "Escalating combat waves capped at <= 6 active hostile peds for zero streaming lag!", "逐波升级的战斗，活跃敌对 Ped 上限 <= 6，零流式卡顿！" },
            new[]{ "Starts escalating hostile NPC waves armed with your selected Squad Firearm (<= 6)!", "开始逐波升级的敌对 NPC 潮，使用你所选的小队枪械（<= 6）！" },
            new[]{ "Immediately advances the Wave Survival counter and spawns the next tougher wave!", "立即推进波次生存计数并生成下一波更强的敌人！" },
            new[]{ "Ends Wave Survival cleanly and removes all spawned wave hostiles!", "干净结束波次生存并移除所有生成的波次敌人！" },
            new[]{ "Spawns an invincible friendly pet/companion ped that follows you!", "生成一个跟随你的无敌友好宠物 / 伙伴 Ped！" },
            new[]{ "Classic Menyoo AnimalRiding: mount nearest ped & steer with WASD + Space!", "经典 Menyoo 动物骑乘：骑上最近的 Ped，用 WASD + 空格操控！" },
            new[]{ "Scans g_VehiclePool up to 800m for a train/rail car and warps you aboard!", "在 800 米内扫描 g_VehiclePool 找火车 / 轨道车并把你传送上去！" },
            new[]{ "Spawns 3 Armed Defenders vs 3 Armed Attackers in an instant street shootout!", "在瞬间街头枪战中生成 3 名武装防御者对 3 名武装攻击者！" },
            new[]{ "Spawns an armed invincible twin of your current player ped!", "生成你当前玩家 Ped 的武装无敌分身！" },
            new[]{ "Spawns an armed hostile twin of your current player ped!", "生成你当前玩家 Ped 的武装敌对分身！" },
            new[]{ "Turns nearby Sandbox NPCs hostile to each other with live TASK_COMBAT_PED!", "用实时 TASK_COMBAT_PED 让附近沙盒 NPC 互相敌对！" },
            new[]{ "Orders all Defenders to engage the closest attacker or nearby hostile ped!", "命令所有防御者攻击最近的攻击者或附近敌对 Ped！" },
            new[]{ "Orders all Defenders into tight formation via TASK_FOLLOW_TO_OFFSET!", "通过 TASK_FOLLOW_TO_OFFSET 命令所有防御者紧密编队！" },
            new[]{ "Orders all Defenders to hold ground via TASK_GUARD_CURRENT_POSITION!", "通过 TASK_GUARD_CURRENT_POSITION 命令所有防御者原地坚守！" },
            new[]{ "Orders Defenders to put their hands up via TASK_HANDS_UP!", "通过 TASK_HANDS_UP 命令防御者举手！" },
            new[]{ "Equips all active Defending Bodyguards with your selected Squad Firearm!", "用你所选的小队枪械装备所有现役防御保镖！" },
            new[]{ "Safely removes all spawned hostile Attackers via DestroyEntity", "通过 DestroyEntity 安全移除所有生成的敌对攻击者" },
            new[]{ "Safely removes all spawned Defending Bodyguards via DestroyEntity", "通过 DestroyEntity 安全移除所有生成的防御保镖" },

            // ---------------- 传送 / 航点 / 地图
            new[]{ "Teleport To Waypoint [F6]", "传送到航点 [F6]" },
            new[]{ "Auto-Teleport To Waypoint", "自动传送到航点" },
            new[]{ "Waypoint Manager [Shift+F6]", "航点管理器 [Shift+F6]" },
            new[]{ "Teleport To Nearest Map POI / Club Blip", "传送到最近地图 POI / 俱乐部标记" },
            new[]{ "Forward (+5m)", "前进（+5 米）" },
            new[]{ "Into Nearest Vehicle", "进入最近载具" },
            new[]{ "Reveal Entire Map (No Fog of War)", "揭示整张地图（无战争迷雾）" },
            new[]{ "Reset Map Fog of War", "重置地图战争迷雾" },
            new[]{ "Display Coords (XYZH)", "显示坐标（XYZH）" },
            new[]{ "Auto-warps you (and your car!) onto solid ground when you place a new map pin!", "当你放下新的地图标记时，自动把你（和你的车！）传送到坚实地面！" },
            new[]{ "Full Waypoint Menu: Drop pins by X/Y, Landmark, Favourite, Ahead, Auto-Pilot & F6 Hotkey!", "完整航点菜单：按 X/Y、地标、收藏、前方、自动驾驶放置标记，含 F6 热键！" },
            new[]{ "Scans live g_BlipPool for the nearest map venue/POI blip & warps safely onto solid ground!", "在实时 g_BlipPool 中扫描最近的地图场所 / POI 标记并安全传送到坚实地面！" },
            new[]{ "Warp 5 metres ahead along your live 3D heading (+ vehicle!)", "沿当前实时 3D 朝向前进 5 米（含载具！）" },
            new[]{ "Finds closest live CVehicle* and warps you straight into the driver's seat!", "找到最近的实时 CVehicle* 并把你直接传送进驾驶座！" },
            new[]{ "Reveals the entire Pause Map & Minimap immediately (removes Fog of War, persisted)!", "立即揭示整张暂停地图与小地图（移除战争迷雾，持久化）！" },
            new[]{ "Wipes discovered map tiles and restores default Fog of War cleanly.", "清除已发现的地图区块并干净恢复默认战争迷雾。" },
            new[]{ "Show live X / Y / Z / Heading HUD in top-right", "在右上角显示实时 X / Y / Z / 朝向 HUD" },

            // ---------------- 载具 / 改装
            new[]{ "Vehicle Extra #", "载具附加件 #" },
            new[]{ "Mod Slot 0x", "改装槽位 0x" },
            new[]{ "eVehicleModType bit #", "eVehicleModType 位 #" },
            new[]{ "Enable Bitfield 1 Slot #", "启用位域 1 槽位 #" },
            new[]{ "Enable Bitfield 2 Slot #", "启用位域 2 槽位 #" },
            new[]{ "Bitfield | Style #", "位域 | 样式 #" },
            new[]{ "x, Tint #", "x，色调 #" },
            new[]{ "3D Weapon Component [0x", "3D 武器组件 [0x" },
            new[]{ "3D Component Detached", "3D 组件已分离" },
            new[]{ "Remove Last 3D Component (0x", "移除最后一个 3D 组件（0x" },
            new[]{ "Catalog attachment", "目录配件" },
            new[]{ "3D physical component", "3D 实体组件" },
            new[]{ "Mod Removed", "改装已移除" },
            new[]{ "Mod Installed", "改装已安装" },
            new[]{ "Siren / Beacon", "警笛 / 警灯" },
            new[]{ "Underglow neon OFF.", "底盘霓虹 关。" },
            new[]{ "4 neon underglow tubes ON!", "4 根霓虹底盘灯管 开！" },
            new[]{ "Lowrider hydraulics engaged!", "低趴液压已启用！" },
            new[]{ "Engine Ignited!", "引擎已点燃！" },
            new[]{ "Ignited engine bay flames!", "已点燃引擎舱火焰！" },
            new[]{ "Ignited player flame burst!", "已点燃玩家火焰爆发！" },
            new[]{ "siren & beacon ON!", "警笛与警灯 开！" },
            new[]{ "siren OFF.", "警笛 关。" },
            new[]{ "Tire Smoke Red", "轮胎烟雾 红" },
            new[]{ "Tire Smoke Green", "轮胎烟雾 绿" },
            new[]{ "Tire Smoke Blue", "轮胎烟雾 蓝" },
            new[]{ "Custom Tire Smoke / Accent Red channel (0 - 255)", "自定义轮胎烟雾 / 强调色 红通道（0 - 255）" },
            new[]{ "Custom Tire Smoke / Accent Green channel (0 - 255)", "自定义轮胎烟雾 / 强调色 绿通道（0 - 255）" },
            new[]{ "Custom Tire Smoke / Accent Blue channel (0 - 255)", "自定义轮胎烟雾 / 强调色 蓝通道（0 - 255）" },
            new[]{ "Open All", "全部打开" },
            new[]{ "Shut All", "全部关闭" },
            new[]{ "Pop Doors", "弹开车门" },
            new[]{ "Latch", "门锁" },
            new[]{ "Save & load custom tuned rides from menyooStuff/Vehicles/*.json", "从 menyooStuff/Vehicles/*.json 保存与载入自定义调校载具" },
            new[]{ "Click To Delete Ride", "点击删除载具" },
            new[]{ "No pin active ", "无活动标记 " },
            new[]{ "Vehicle Hash", "载具哈希" },
            new[]{ "Ped Model Hash", "Ped 模型哈希" },
            new[]{ "Prop Model Hash", "道具模型哈希" },
            new[]{ "Wardrobe Item Hash", "衣橱物品哈希" },
            new[]{ "Copy Item Hash (0x", "复制物品哈希（0x" },
            new[]{ "Copy Ped Hash (0x", "复制 Ped 哈希（0x" },
            new[]{ "Copy Prop Hash (0x", "复制道具哈希（0x" },
            new[]{ "Copy Vehicle Hash (0x", "复制载具哈希（0x" },
            new[]{ "Copy Current Ped Model Hash", "复制当前 Ped 模型哈希" },
            new[]{ "Copy Last Ped Model Hash", "复制上一个 Ped 模型哈希" },
            new[]{ "Copy Last Prop Model Hash", "复制上一个道具模型哈希" },
            new[]{ "Copy Last Vehicle Model Hash", "复制上一个载具模型哈希" },

            // ---------------- 服装 / 衣橱 / 体型
            new[]{ "Save Current Loadout", "保存当前配装" },
            new[]{ "Saving Loadout", "正在保存配装" },
            new[]{ "Saved current carried weapons to menyooStuff/saved_weapon_loadout.txt!", "已将当前携带武器保存到 menyooStuff/saved_weapon_loadout.txt！" },
            new[]{ "No Saved Loadout", "无已保存配装" },
            new[]{ "No Saved Preset", "无已保存预设" },
            new[]{ "No Parts Copied", "未复制部件" },
            new[]{ "No Removable Parts", "无可移除部件" },
            new[]{ "Equip Item First", "请先装备物品" },
            new[]{ "Inspect or Copy a ped's clothes first before saving a preset.", "保存预设前请先检查或复制某个 Ped 的服装。" },
            new[]{ "Target ped had no removable MetaPed clothing items in range.", "范围内目标 Ped 没有可移除的 MetaPed 服装物品。" },
            new[]{ "Save Clipboard Preset (", "保存剪贴板预设（" },
            new[]{ "Save Error", "保存错误" },
            new[]{ "Choose '", "选择 '" },
            new[]{ "Saved Part Preset", "已保存部件预设" },
            new[]{ "Saved Wardrobe Outfit", "已保存衣橱服装" },
            new[]{ "Saved Full Wardrobe Outfit", "已保存完整衣橱服装" },
            new[]{ "WardrobeOutfit Saved", "衣橱服装已保存" },
            new[]{ "Wardrobe Outfit #", "衣橱服装 #" },
            new[]{ "Click To Delete Outfit", "点击删除服装" },
            new[]{ "Copy Single Part", "复制单个部件" },
            new[]{ "Remove Part", "移除部件" },
            new[]{ "Permanently deletes this saved outfit .json from menyooStuff/Outfits/!", "永久删除 menyooStuff/Outfits/ 中的这个已保存服装 .json！" },
            new[]{ "Loads base outfit, stacked items, physique & body morphs from Outfits/!", "从 Outfits/ 载入基础服装、叠加物品、体格与体型变形！" },
            new[]{ "Applied Outfit Hash 0x", "已应用服装哈希 0x" },
            new[]{ "Loaded Outfit", "已载入服装" },
            new[]{ "Deleted Outfit", "已删除服装" },
            new[]{ "Deleted Ride", "已删除载具" },
            new[]{ "Restored default protagonist outfit (#000)!", "已恢复默认主角服装（#000）！" },
            new[]{ "Applied shared minimal underwear preset!", "已应用共享极简内衣预设！" },
            new[]{ "Strip All Clothes (Player)", "剥除全部服装（玩家）" },
            new[]{ "Underwear Only Preset (Player)", "仅内衣预设（玩家）" },
            new[]{ "Restore Default Outfit (Player)", "恢复默认服装（玩家）" },
            new[]{ "Strip Clothes (Nearby World NPCs)", "剥除服装（附近世界 NPC）" },
            new[]{ "Continuous Strip World NPCs", "持续剥除世界 NPC" },
            new[]{ "Removes outer clothes (shirts, pants, shoes, hats, gear) while keeping body intact!", "移除外层服装（上衣、裤子、鞋、帽、装备）同时保持身体完整！" },
            new[]{ "Applies the shared minimal underwear-only MetaPed preset for both protagonists!", "对两位主角应用共享的仅内衣 MetaPed 预设！" },
            new[]{ "Restores default outfit preset (#000) cleanly!", "干净恢复默认服装预设（#000）！" },
            new[]{ "Strips removable outer clothing off nearby world NPCs within 80m in one batch!", "一次性批量剥除 80 米内附近世界 NPC 的可移除外层服装！" },
            new[]{ "Continuously strips wearable clothing off nearby world NPCs cleanly with zero frame hitch!", "持续干净剥除附近世界 NPC 的可穿戴服装，零帧卡顿！" },
            new[]{ "Removed wearable MetaPed layers cleanly (base body preserved)!", "已干净移除可穿戴 MetaPed 层（保留基础身体）！" },
            new[]{ "Removed Category", "已移除类别" },
            new[]{ "Removed MetaPed category 0x", "已移除 MetaPed 类别 0x" },
            new[]{ "Removed Slot", "已移除槽位" },
            new[]{ "Removed from ", "已从 移除 " },
            new[]{ "Removed -$", "已移除 -$" },
            new[]{ "Removed / ", "已移除 / " },
            new[]{ "Atomic 1-call removal across all 140 tattoo slots on ", "在所有 140 个纹身槽位上一次调用移除 " },
            new[]{ "Remove Current Zone Tattoos (", "移除当前区域纹身（" },
            new[]{ "tattoos cleanly!", "纹身已干净移除！" },
            new[]{ "World Strip OFF", "世界剥除 关" },
            new[]{ "World Strip ON", "世界剥除 开" },
            new[]{ "Stopped continuous world ", "已停止持续世界 " },
            new[]{ "stripping.", "剥除。" },
            new[]{ "Continuously stripping wearable layers from nearby ", "正在持续剥除附近可穿戴层 " },
            new[]{ "Outfits ON", "服装 开" },
            new[]{ "Outfits OFF", "服装 关" },
            new[]{ "Stopped street ", "已停止街头 " },
            new[]{ "outfit randomization.", "服装随机化。" },
            new[]{ "Randomizing nearby street pedestrian outfits & accessories cleanly!", "正在随机化附近街头行人的服装与配饰！" },
            new[]{ "Street Randomized", "街头已随机化" },
            new[]{ "Replacing nearby ambient vehicles & street ", "正在替换附近环境载具与街头 " },
            new[]{ "Randomized!", "已随机化！" },
            new[]{ "Swapping to a random loaded human ped + random wardrobe variation!", "正在换成随机已载入人类 Ped + 随机衣橱变体！" },
            new[]{ "Restoring Original Skin", "正在恢复原始皮肤" },
            new[]{ "Swapping back to your original ", "正在换回你的原始 " },
            new[]{ "Currently active playable ped model", "当前可扮演的 Ped 模型" },
            new[]{ "Become Nearest NPC (Swap Model)", "变成最近的 NPC（替换模型）" },
            new[]{ "Wear Appearance Mode (Keep Protag Rig)", "穿戴外观模式（保留主角骨架）" },
            new[]{ "1-click swap: resolves the nearest live NPC or animal and swaps your model into them!", "一键替换：解析最近的实时 NPC 或动物并把你的模型换成它们！" },
            new[]{ "ON: wears any human NPC's appearance on your protagonist (keeps moves & cutscenes)!", "开：把任意人类 NPC 的外观穿到你的主角身上（保留动作与过场）！" },
            new[]{ "Slim / Lean", "纤瘦 / 精瘦" },
            new[]{ "Athletic / Fit", "健美 / 匀称" },
            new[]{ "Shredded / Ripped", "精雕 / 撕裂" },
            new[]{ "Bodybuilder / Strong", "健美 / 强壮" },
            new[]{ "Heavy / Stocky", "重型 / 敦实" },
            new[]{ "Powerlifter / Broad", "力量举 / 宽阔" },
            new[]{ "Lean / Cut (-)", "精瘦 / 线条（-）" },
            new[]{ "Bulk / Heavy (+)", "增肌 / 厚重（+）" },
            new[]{ "Balanced (0)", "均衡（0）" },
            new[]{ "Frosty (Broken)", "冰霜（损坏）" },
            new[]{ "1/4 (Strained)", "1/4（拉紧）" },
            new[]{ "2/4 (Steady)", "2/4（稳定）" },
            new[]{ "3/4 (Close)", "3/4（亲近）" },
            new[]{ "4/4 (Inseparable)", "4/4（形影不离）" },
            new[]{ "00: Thin", "00：纤瘦" },
            new[]{ "01: Half Thin", "01：半纤瘦" },
            new[]{ "02: Regular (", "02：常规（" },
            new[]{ "03: Half Heavy", "03：半重型" },
            new[]{ "04: Heavy", "04：重型" },
            new[]{ "08: Belly Thin", "08：腹部纤瘦" },
            new[]{ "09: Belly", "09：腹部" },
            new[]{ "12: Athletic / Lean Tone", "12：健美 / 精瘦线条" },
            new[]{ "13: Linebacker / Power", "13：线卫 / 力量" },
            new[]{ "15: Heavy Extreme", "15：极重型" },
            new[]{ "Physique Lock OFF", "体格锁定 关" },
            new[]{ "Physique Lock ON", "体格锁定 开" },
            new[]{ "Unlocked physique auto-reapply.", "已解锁体格自动重新应用。" },
            new[]{ "Fat, ", "肥胖，" },
            new[]{ "& Height stay locked across outfit swaps!", "与身高在换装时保持锁定！" },
            new[]{ "Max Lv. 5 Applied", "已应用最高 5 级" },
            new[]{ "Replenished Health, Armor, Cores, Metabolism, Stamina & Special Ability!", "已补满生命、护甲、核心、代谢、体力与特殊能力！" },
            new[]{ "Clean Ped", "清理 Ped" },
            new[]{ "Fresh Face", "焕然一新" },
            new[]{ "character fatigue, dark eye-bags, skin grime & blood decals!", "角色疲劳、黑眼圈、皮肤污垢与血迹贴花！" },
            new[]{ "fatigue attribute & cleared dark under-eye bags!", "疲劳属性并清除黑眼圈！" },
            new[]{ "keeps battle scars, dirt & blood while keeping health full!", "保留战痕、污垢与血迹同时保持满血！" },
            new[]{ "Unarmed LT Protected", "徒手 LT 保护" },
            new[]{ "Unarmed LT ON", "徒手 LT 开" },
            new[]{ "Unarmed controller LT greetings will never grab or ragdoll ", "徒手手柄 LT 问候永不抓取或布娃娃 " },

            // ---------------- 武器 / 战斗
            new[]{ "Trigger Rapid-Fire OFF", "扳机连发 关" },
            new[]{ "Trigger Rapid-Fire ON", "扳机连发 开" },
            new[]{ "1000.0x player weapon damage multiplier engaged!", "已启用 1000.0x 玩家武器伤害倍率！" },
            new[]{ "Native SetPedInfiniteAmmo active!", "原生 SetPedInfiniteAmmo 已生效！" },
            new[]{ "Native SetPedInfiniteAmmoClip active!", "原生 SetPedInfiniteAmmoClip 已生效！" },
            new[]{ "Ammo Refilled", "弹药已补满" },
            new[]{ "Topped up active clip & carried reserve ammo!", "已补满当前弹匣与备弹！" },
            new[]{ "Standard rounds restored.", "标准弹药已恢复。" },
            new[]{ "Tranq Rounds OFF", "麻醉弹 关" },
            new[]{ "Tranq Rounds ON", "麻醉弹 开" },
            new[]{ "Bullet Time on Aim OFF", "瞄准时子弹时间 关" },
            new[]{ "Bullet Time on Aim (LT / RMB) ON", "瞄准时子弹时间（LT / RMB）开" },
            new[]{ "Bullet Time OFF", "子弹时间 关" },
            new[]{ "1.00x Real-Time", "1.00x 实时" },
            new[]{ "Quick Hotkey (Alt+B)", "快捷热键（Alt+B）" },
            new[]{ "Triggerbot OFF", "自瞄扳机 关" },
            new[]{ "Triggerbot ON", "自瞄扳机 开" },
            new[]{ "Triggerbot disabled.", "自瞄扳机已禁用。" },
            new[]{ "Car Launch Gun OFF", "载具发射枪 关" },
            new[]{ "Car Launch Gun ON", "载具发射枪 开" },
            new[]{ "Rapid-Fire Trigger", "连发扳机" },
            new[]{ "Pulses RT automatically while firing", "开火时自动脉冲 RT" },
            new[]{ "Aim (RMB/LT) to levitate, Mouse Wheel or LB/RB for distance (4-28m), Fire to launch!", "按住瞄准（RMB/LT）悬浮，滚轮或 LB/RB 调距离（4-28 米），开火发射！" },
            new[]{ "Fire (LMB/RT) on foot to blast vehicles along your aim ray (max 10 ring)!", "步行时开火（LMB/RT）沿瞄准射线轰飞载具（最多 10 辆）！" },
            new[]{ "Hold Aim (RMB/LT) to levitate targets; press Fire (LMB/RT) to blast!", "按住瞄准（RMB/LT）悬浮目标；按开火（LMB/RT）轰飞！" },
            new[]{ "Every shot ignites a live fire on impact!", "每发子弹命中都会点燃火焰！" },
            new[]{ "Every shot triggers a live explosion on impact!", "每发子弹命中都会引发爆炸！" },
            new[]{ "Attack / Bite Nearest Target", "攻击 / 咬最近目标" },
            new[]{ "Auto-Bind Animal Attack (LMB / R / RT / B)", "自动绑定动物攻击（LMB / R / RT / B）" },
            new[]{ "Speak / Bark / Roar Now", "立即说话 / 吠叫 / 咆哮" },
            new[]{ "Play Random Voice Now", "立即播放随机语音" },
            new[]{ "Voice Line Style", "语音风格" },
            new[]{ "Triggers real NPC melee or Animal bite/charge on nearest target within 15m!", "对 15 米内最近目标触发真实 NPC 近战或动物撕咬 / 冲撞！" },
            new[]{ "Animal Mode: press LMB/R/RT/B to bite or lunge! Never hijacks human skin controls!", "动物模式：按 LMB/R/RT/B 撕咬或扑击！绝不劫持人类皮肤控制！" },
            new[]{ "Plays the selected NPC ambient voice line or Animal vocalization safely on main thread!", "在主线程安全播放所选 NPC 环境语音或动物叫声！" },
            new[]{ "Immediately plays a non-repeating random NPC voice line or animal vocalization!", "立即播放不重复的随机 NPC 语音或动物叫声！" },
            new[]{ "Select voice style: Pain/Roar, Greet, Taunt, Cheer, Shocked, Insult, Bye, or Animal!", "选择语音风格：疼痛/咆哮、问候、嘲讽、欢呼、震惊、侮辱、告别或动物！" },
            new[]{ "Balanced Loadout", "均衡配装" },
            new[]{ "Balanced Tactical Loadout", "均衡战术配装" },
            new[]{ "12 Multi-Class Firearms + Max Reserve Ammo", "12 把多类别枪械 + 最大备弹" },
            new[]{ "Arsenal ", "武器库 " },
            new[]{ "Give & equip [", "给予并装备 [" },
            new[]{ "Adds & equips the ", "添加并装备 " },
            new[]{ "Buffs & Meds Pack", "增益与药品包" },
            new[]{ "Tools & Heist Kit", "工具与劫案套件" },
            new[]{ "Equip Functional Backpack", "装备功能性背包" },
            new[]{ "Equip Functional Duffel Bag", "装备功能性旅行包" },
            new[]{ "Equip Functional Stash Bag", "装备功能性藏匿包" },
            new[]{ "Equip Explosives Carry Bag", "装备爆炸物携带包" },
            new[]{ "Equip Tote Carry Bag", "装备托特携带包" },
            new[]{ "Equip Briefcase", "装备公文包" },
            new[]{ "Equip Cooler Box", "装备保温箱" },
            new[]{ "Equip Supply Crate", "装备补给箱" },
            new[]{ "Equip Wallet", "装备钱包" },
            new[]{ "Grants medical kits, stimulants, vitality buffs & recovery gear into inventory!", "向物品栏授予医疗包、兴奋剂、活力增益与恢复装备！" },
            new[]{ "Instantly grants tracker jammers, lockpicks, bolt cutters, key cloner, plate changer & gear!", "立即授予追踪干扰器、开锁器、断线钳、钥匙克隆器、换牌器与装备！" },
            new[]{ "Adds & equips the carry Backpack into your active inventory & duffel slot!", "把携带背包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Duffel Bag into your active inventory & duffel slot!", "把旅行包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Stash Bag into your active inventory & duffel slot!", "把藏匿包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Explosives Bag into your active inventory & duffel slot!", "把爆炸物包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Tote Bag into your active inventory & duffel slot!", "把托特包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Briefcase into your active inventory & duffel slot!", "把公文包加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Cooler into your active inventory & duffel slot!", "把保温箱加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Crate into your active inventory & duffel slot!", "把补给箱加入并装备到你的当前物品栏与旅行包槽！" },
            new[]{ "Adds & equips the Wallet into your active inventory!", "把钱包加入并装备到你的当前物品栏！" },
            new[]{ "Armed Nearby ", "已武装附近 " },
            new[]{ "Disarmed Nearby ", "已解除附近 " },
            new[]{ "Removed all weapons from nearest human ", "已移除最近人类的所有武器 " },
            new[]{ "Removed all weapons from up to 16 human ", "已移除最多 16 个人类的所有武器 " },
            new[]{ "cycles all scanned firearms & melee!", "循环所有已扫描枪械与近战！" },
            new[]{ "= balanced multi-class weapons + max ammo into ", "= 均衡多类别武器 + 最大弹药到 " },
            new[]{ "saved weapons + full ammo!", "已保存武器 + 满弹药！" },
            new[]{ "weapons + full ammo!", "武器 + 满弹药！" },
            new[]{ "each) directly to inventory!", "各）直接进入物品栏！" },
            new[]{ "into inventory & carry slot!", "进入物品栏与携带槽！" },
            new[]{ "into your active inventory!", "进入你的当前物品栏！" },
            new[]{ "into your active inventory & duffel slot!", "进入你的当前物品栏与旅行包槽！" },
            new[]{ "medical kits, stimulants, buffs & supplies!", "医疗包、兴奋剂、增益与补给！" },
            new[]{ "( heist tools, jammers, lockpicks & gear!", "（劫案工具、干扰器、开锁器与装备！" },
            new[]{ "Equipped all Defenders with ", "已为所有防御者装备 " },
            new[]{ "Equipped functional ", "已装备功能性 " },

            // ---------------- 世界 / 天气 / 时间 / 物理
            new[]{ "MASTER OFF", "主控 关" },
            new[]{ "MASTER ON", "主控 开" },
            new[]{ "Force ON", "强制 开" },
            new[]{ "Force OFF", "强制 关" },
            new[]{ "Lock OFF", "锁定 关" },
            new[]{ "Lock ON", "锁定 开" },
            new[]{ "Traffic OFF", "交通 关" },
            new[]{ "Traffic ON", "交通 开" },
            new[]{ "Peds OFF", "Ped 关" },
            new[]{ "Peds ON", "Ped 开" },
            new[]{ "World OFF", "世界 关" },
            new[]{ "World ON", "世界 开" },
            new[]{ "Ghost Town ON", "鬼城 开" },
            new[]{ "Traffic Disabled", "交通已禁用" },
            new[]{ "Mayhem OFF", "混乱 关" },
            new[]{ "Mayhem ON!", "混乱 开！" },
            new[]{ "Restored normal street traffic.", "已恢复正常街道交通。" },
            new[]{ "Nearby ", "附近 " },
            new[]{ "Random Street Vehicles (<=6 FIFO), ", "随机街头载具（<=6 FIFO），" },
            new[]{ "loops stopped cleanly.", "循环已干净停止。" },
            new[]{ "Stopped all chaos loops, evicted tracked chaos vehicles & reset ", "已停止所有混沌循环、驱逐追踪的混沌载具并重置 " },
            new[]{ "ALL OFF (Restored)", "全部 关（已恢复）" },
            new[]{ "Disabled all ambient ", "已禁用所有环境 " },
            new[]{ "ALL ON", "全部 开" },
            new[]{ "Enabled Traffic, Street Peds, Traffic Colors, ", "已启用交通、街头 Ped、交通颜色、" },
            new[]{ "modules & restored vanilla sky/callsites!", "模块并恢复原始天空 / 调用点！" },
            new[]{ "ALL cheats/loops and restored vanilla world, time, weather, sea level, vehicle & character!", "全部作弊 / 循环并恢复原始世界、时间、天气、海平面、载具与角色！" },
            new[]{ "Sky Randomized!", "天空已随机化！" },
            new[]{ "Random Sky OFF", "随机天空 关" },
            new[]{ "Random Sky ON", "随机天空 开" },
            new[]{ "Restored vanilla sky colors.", "已恢复原始天空颜色。" },
            new[]{ "Cycling vivid random sky colors every ~4 seconds!", "每约 4 秒循环鲜艳随机天空颜色！" },
            new[]{ "METEOR SHOWER OFF", "流星雨 关" },
            new[]{ "METEOR SHOWER ON", "流星雨 开" },
            new[]{ "Skies cleared over Metro City.", "都会城上空已放晴。" },
            new[]{ "Raining fiery sky impacts around you via AddExplosion!", "通过 AddExplosion 在你周围降下炽热天空冲击！" },
            new[]{ "Unlocked dynamic weather transitions.", "已解锁动态天气过渡。" },
            new[]{ "Froze g_Weather transitions at current weather!", "已在当前天气冻结 g_Weather 过渡！" },
            new[]{ "Queued weather #", "已排队天气 #" },
            new[]{ "LIVE ForceWeather #", "实时强制天气 #" },
            new[]{ "LIVE ForceWeather", "实时强制天气" },
            new[]{ "LIVE Cheat #6", "实时作弊 #6" },
            new[]{ "Cycled engine weather on main thread!", "已在主线程循环引擎天气！" },
            new[]{ "Synced Metro sky to local time (", "已把都会天空同步到本地时间（" },
            new[]{ "World clock set to ", "世界时钟已设为 " },
            new[]{ "World clock resumed.", "世界时钟已恢复。" },
            new[]{ "World clock paused.", "世界时钟已暂停。" },
            new[]{ "Weather updated + Wind ", "天气已更新 + 风 " },
            new[]{ "Set weather: ", "设置天气：" },
            new[]{ "Applied weather #", "已应用天气 #" },
            new[]{ "Restored normal traffic & pedestrian density (1.00x).", "已恢复正常交通与行人密度（1.00x）。" },
            new[]{ "Restored ped density to 1.00x.", "已恢复 Ped 密度到 1.00x。" },
            new[]{ "Restored traffic density to 1.00x.", "已恢复交通密度到 1.00x。" },
            new[]{ "Restored native vehicle camera auto-centering.", "已恢复原生载具镜头自动回中。" },
            new[]{ "Restored original Chapter 1 vanilla cash limits.", "已恢复第一章原始现金上限。" },
            new[]{ "Restored stock 0.00 ms bypass.", "已恢复原生 0.00 ms 旁路。" },
            new[]{ "Restored your active character model's exact vanilla walk style!", "已恢复当前角色模型的原始行走风格！" },
            new[]{ "Restored WASD + Space/Ctrl + Shift defaults.", "已恢复 WASD + 空格 / Ctrl + Shift 默认。" },
            new[]{ "Restored native third-person camera.", "已恢复原生第三人称镜头。" },
            new[]{ "Live First-Person POV active (on foot & in vehicles)!", "实时第一人称视角已启用（步行与载具内）！" },
            new[]{ "Restored Fat (0.00), ", "已恢复肥胖（0.00），" },
            new[]{ "Restored 1.00x Earth gravity (9.8 m/s^2).", "已恢复 1.00x 地球重力（9.8 m/s²）。" },
            new[]{ "Restored 1.00x real-time speed.", "已恢复 1.00x 实时速度。" },
            new[]{ "Gravity & physics restored.", "重力与物理已恢复。" },
            new[]{ "FreeCam No-Clip OFF", "自由镜头穿墙 关" },
            new[]{ "FreeCam No-Clip ON", "自由镜头穿墙 开" },
            new[]{ "Vanilla Sky Restored", "原始天空已恢复" },
            new[]{ "Water Restored", "水面已恢复" },
            new[]{ "Restored original water quad heights and default ocean wave state!", "已恢复原始水面高度与默认海浪状态！" },
            new[]{ "Traffic Unfrozen", "交通已解冻" },
            new[]{ "Unfroze nearby ", "已解冻附近 " },
            new[]{ "traffic within 60m.", "60 米内的交通。" },
            new[]{ "Peds Unfrozen", "Ped 已解冻" },
            new[]{ "Traffic Frozen", "交通已冻结" },
            new[]{ "Froze nearby ", "已冻结附近 " },
            new[]{ "traffic.", "交通。" },
            new[]{ "vehicles within 80m!", "80 米内的载具！" },
            new[]{ "Peds Frozen", "Ped 已冻结" },
            new[]{ "Ped density set to ", "Ped 密度已设为 " },
            new[]{ "Vehicle traffic density set to ", "载具交通密度已设为 " },
            new[]{ "density set to 0.00x ", "密度已设为 0.00x " },
            new[]{ "0.00x ped density & clearing nearby ", "0.00x Ped 密度并清除附近 " },
            new[]{ "0.00x traffic density & clearing nearby ", "0.00x 交通密度并清除附近 " },
            new[]{ "Black Hole OFF", "黑洞 关" },
            new[]{ "BLACK HOLE ON!", "黑洞 开！" },
            new[]{ "Vortex collapsed.", "涡旋已坍缩。" },
            new[]{ "Pulling nearby cars & ", "正在拉近附近车辆与 " },
            new[]{ "radially outward!", "径向向外！" },
            new[]{ "into a swirling vortex 18m ahead!", "进入前方 18 米的旋转涡旋！" },
            new[]{ "CAR-MAGEDDON!", "载具末日！" },
            new[]{ "Launched nearby Sandbox ", "已发射附近沙盒 " },
            new[]{ "vehicles within 65m!", "65 米内的载具！" },
            new[]{ "BOOM!", "轰！" },
            new[]{ "Exploded nearby ", "已引爆附近 " },
            new[]{ "vehicles, peds & props!", "载具、Ped 与道具！" },
            new[]{ "Skyfall!", "天降！" },
            new[]{ "Launched +26 m/s skyward!", "已以 +26 m/s 升空！" },
            new[]{ "vehicles +18 m/s skyward!", "载具以 +18 m/s 升空！" },
            new[]{ "Hands Up!", "举手！" },
            new[]{ "Ordered nearby ", "已命令附近 " },

            // ---------------- 玩家状态 / 开关标签
            new[]{ "Brake OFF.", "刹车 关。" },
            new[]{ "Horn Boost OFF.", "喇叭加速 关。" },
            new[]{ "Horn Boost ON", "喇叭加速 开" },
            new[]{ "Car Jump OFF.", "载具跳跃 关。" },
            new[]{ "Mouse-Look OFF", "鼠标视角 关" },
            new[]{ "Mouse-Look ON", "鼠标视角 开" },
            new[]{ "Punch OFF", "拳击 关" },
            new[]{ "Punch disabled.", "拳击已禁用。" },
            new[]{ "Drunk Mode OFF", "醉酒模式 关" },
            new[]{ "Drunk Mode ON", "醉酒模式 开" },
            new[]{ "Sobered up cleanly.", "已清醒。" },
            new[]{ "Staggered walking sway enabled!", "已启用踉跄行走摇摆！" },
            new[]{ "Rock-solid stance enabled.", "已启用稳如磐石站姿。" },
            new[]{ "Ragdoll physics restored.", "布娃娃物理已恢复。" },
            new[]{ "Windshield physics restored.", "挡风玻璃物理已恢复。" },
            new[]{ "Normal reloading restored.", "正常换弹已恢复。" },
            new[]{ "Restored normal damage multiplier.", "已恢复正常伤害倍率。" },
            new[]{ "Restored normal ped hit reactions.", "已恢复正常 Ped 受击反应。" },
            new[]{ "No Hit Reactions ON", "无受击反应 开" },
            new[]{ "Unflinchable OFF", "不屈 关" },
            new[]{ "Unflinchable ON", "不屈 开" },
            new[]{ "Auto-Sprint OFF", "自动冲刺 关" },
            new[]{ "Auto-Sprint ON", "自动冲刺 开" },
            new[]{ "Rainbow Vehicle Paint OFF.", "彩虹载具喷涂 关。" },
            new[]{ "Rainbow Vehicle Paint ON", "彩虹载具喷涂 开" },
            new[]{ "vehicles are cycling neon RGB paint!", "载具正在循环霓虹 RGB 喷涂！" },
            new[]{ "Live 30 Hz HSV shader cycle!", "实时 30 Hz HSV 着色器循环！" },
            new[]{ "Ped Riot OFF", "Ped 暴动 关" },
            new[]{ "PED RIOT ON!", "PED 暴动 开！" },
            new[]{ "are now brawling each other in the streets!", "现在在街上互相斗殴！" },
            new[]{ "riot loop disabled.", "暴动循环已禁用。" },
            new[]{ "Dismissed all spawned bodyguards.", "已解散所有生成的保镖。" },
            new[]{ "Dismissed all spawned hostile Attackers.", "已解散所有生成的敌对攻击者。" },
            new[]{ "Re-Armed", "已重新武装" },
            new[]{ "Metro PD remembers who you are.", "都会警局记得你是谁。" },
            new[]{ "Crime Heat Wiped", "犯罪热度已清除" },
            new[]{ "Regional Heat", "区域热度" },
            new[]{ "Clean Slate", "清白记录" },
            new[]{ "Heat Shield", "热度护盾" },
            new[]{ "Auto-Godmode Aquatic!", "自动无敌 水生！" },
            new[]{ "Hold E or L3 while driving to rocket boost!", "驾驶时按住 E 或 L3 进行火箭加速！" },
            new[]{ "Hold W + Shift on foot for Metro Flash speed!", "步行时按住 W + Shift 获得都会闪电速度！" },
            new[]{ "Press Space / X on foot for superhuman jump boost!", "步行时按空格 / X 获得超人跳跃！" },
            new[]{ "Press LMB / E / L3 while driving!", "驾驶时按 LMB / E / L3！" },
            new[]{ "Hold X while driving for instant stop!", "驾驶时按住 X 立即停车！" },
            new[]{ "Buckle up! Anti-eject & in-vehicle ragdoll protection active.", "系好安全带！防弹出与车内布娃娃保护已启用。" },
            new[]{ "Tap Spacebar or Gamepad A/Cross while playing as an animal to leap!", "扮演动物时按空格或手柄 A / 叉 跳跃！" },
            new[]{ "jump hotkey disabled.", "跳跃热键已禁用。" },
            new[]{ "Alert / Guard stance engaged!", "警戒 / 守卫姿态已启用！" },
            new[]{ "Crouch stance engaged!", "蹲伏姿态已启用！" },
            new[]{ "Prone / Commando crawl engaged!", "卧倒 / 突击匍匐已启用！" },
            new[]{ "Play Dead / Ragdoll collapse!", "装死 / 布娃娃瘫倒！" },
            new[]{ "Triggered ragdoll impulse on player ped!", "已对玩家 Ped 触发布娃娃冲量！" },
            new[]{ "Ragdoll!", "布娃娃！" },
            new[]{ "Restrained ", "已约束 " },
            new[]{ "into surrender & locked in place!", "进入投降并锁定在原地！" },
            new[]{ "Unrestrained ", "已解除约束 " },
            new[]{ "Removed handcuffs/ankle-binds & unfroze nearest restrained ", "已移除手铐 / 脚镣并解冻最近被约束的 " },
            new[]{ "tasks & stood up cleanly.", "任务并干净站起。" },
            new[]{ "Sent rumble pulse to Slot 0 pad.", "已向 0 号手柄发送震动脉冲。" },

            // ---------------- 传送 / 复制 / 状态提示
            new[]{ "Teleported to ", "已传送到 " },
            new[]{ "Warped to ", "已传送到 " },
            new[]{ "Warped player to ", "已将玩家传送到 " },
            new[]{ "Warped directly to ", "已直接传送到 " },
            new[]{ "Warped safely to ", "已安全传送到 " },
            new[]{ "Warped beside ", "已传送到旁边 " },
            new[]{ "Auto-teleported to ", "已自动传送到 " },
            new[]{ "Plotted GPS route to ", "已标出 GPS 路线到 " },
            new[]{ "Plotted GPS pin +", "已标出 GPS 标记 +" },
            new[]{ "Plotted map pin at (", "已在 ( 标出地图标记" },
            new[]{ "Target set to: ", "目标已设为：" },
            new[]{ "Copied item 0x", "已复制物品 0x" },
            new[]{ "Copied to ", "已复制到 " },
            new[]{ "Copied Single Part", "已复制单个部件" },
            new[]{ "Copied Global IPv6", "已复制全局 IPv6" },
            new[]{ "Copied LAN IPv4", "已复制局域网 IPv4" },
            new[]{ "Deleted bookmark \"", "已删除书签 \"" },
            new[]{ "Remove bookmark '", "移除书签 '" },
            new[]{ "Drop Waypoint At Landmark (", "在地标处放置航点（" },
            new[]{ "Teleport to ", "传送到 " },
            new[]{ "Detached component 0x", "已分离组件 0x" },
            new[]{ "EntityAlpha restored visibility.", "实体透明度已恢复可见。" },
            new[]{ "SetEntityAlpha(0) active!", "SetEntityAlpha(0) 已生效！" },
            new[]{ "Detached all attached entities & cleared attach lock.", "已分离所有附着实体并清除附着锁。" },
            new[]{ "Halted all active macro scripts cleanly.", "已干净停止所有活动宏脚本。" },
            new[]{ "Running", "运行中" },
            new[]{ "Applied Outfit #", "已应用服装 #" },
            new[]{ "Applied LOD ", "已应用 LOD " },
            new[]{ "Applied RGB(", "已应用 RGB(" },
            new[]{ "Applied Temperament (", "已应用性格（" },
            new[]{ "Painted vehicle: ", "已喷涂载具：" },
            new[]{ "Saved spot to menyooStuff/", "已保存地点到 menyooStuff/" },
            new[]{ "Saved Teleport ", "已保存传送点 " },
            new[]{ "Saved Spot #", "已保存地点 #" },
            new[]{ "Saved LOD ", "已保存 LOD " },
            new[]{ "Map Saved", "地图已保存" },
            new[]{ "Map Loaded", "地图已载入" },
            new[]{ "Scene Saved", "场景已保存" },
            new[]{ "Scene Loaded", "场景已载入" },
            new[]{ "Stunt Map #", "特技地图 #" },
            new[]{ "Metro Map #", "都会地图 #" },
            new[]{ "World Prop #", "世界道具 #" },
            new[]{ "Waypoint #", "航点 #" },
            new[]{ "Vice Outfit #", "罪恶都市服装 #" },
            new[]{ "Vice Ride #", "罪恶都市载具 #" },
            new[]{ "Vice Spot #", "罪恶都市地点 #" },
            new[]{ "Outfit Reroll #", "服装重随 #" },
            new[]{ "Part Set #", "部件组 #" },
            new[]{ "Weather ID #", "天气 ID #" },
            new[]{ "Restores all props, vehicles, peds, transforms, freeze/alpha/collision & attachments!", "恢复所有道具、载具、Ped、变换、冻结 / 透明度 / 碰撞与附着！" },
            new[]{ "Permanently deletes this saved map .json from menyooStuff/Maps/!", "永久删除 menyooStuff/Maps/ 中的这个已保存地图 .json！" },
            new[]{ "entities) to menyooStuff/Maps/!", "实体）到 menyooStuff/Maps/！" },
            new[]{ "Spawn some Spooner props first to share your stunt map!", "请先在 Spooner 生成一些道具再分享特技地图！" },
            new[]{ "stunt map props to friends!", "特技地图道具给好友！" },
            new[]{ "Menya-Car Builder", "Menyoo 载具构建器" },
            new[]{ "Attach Target", "附着目标" },
            new[]{ "Attach Bone", "附着骨骼" },

            // ---------------- 搜索 / 扫描 / 列表
            new[]{ "Search Missions...", "搜索任务..." },
            new[]{ "Search Vehicles...", "搜索载具..." },
            new[]{ "Search Weapons...", "搜索武器..." },
            new[]{ "Search Outfits...", "搜索服装..." },
            new[]{ "Search Tattoos...", "搜索纹身..." },
            new[]{ "Search Animations...", "搜索动画..." },
            new[]{ "Search Menu: \"", "搜索菜单：\"" },
            new[]{ "Search Menu Options... [Ctrl+F]", "搜索菜单选项... [Ctrl+F]" },
            new[]{ "Instant search across all available ", "即时搜索所有可用 " },
            new[]{ "Showing results for \"", "显示结果：\"" },
            new[]{ "Showing 240 of ", "显示 240 / " },
            new[]{ "Showing all missions.", "显示所有任务。" },
            new[]{ "Mission Search", "任务搜索" },
            new[]{ "Showing all tattoos.", "显示所有纹身。" },
            new[]{ "Showing all inventory items.", "显示所有物品栏物品。" },
            new[]{ "Mission Shuffle", "任务随机" },
            new[]{ "Catalog ", "目录 " },
            new[]{ "Rescan Live ", "重新扫描实时 " },
            new[]{ "Rescan Live Peds (", "重新扫描实时 Ped（" },
            new[]{ "Rescan Live Props (", "重新扫描实时道具（" },
            new[]{ "Rescan Live Skins (", "重新扫描实时皮肤（" },
            new[]{ "Rescan Live Vehicles (", "重新扫描实时载具（" },
            new[]{ "Rescan Live Weapons (", "重新扫描实时武器（" },
            new[]{ "Rescan Live Weathers (", "重新扫描实时天气（" },
            new[]{ "Scan Live ", "扫描实时 " },
            new[]{ "Scan Live Playable Ped Skins", "扫描实时可扮演 Ped 皮肤" },
            new[]{ "Scan Live Sandbox Engine Ped Table", "扫描实时沙盒引擎 Ped 表" },
            new[]{ "Scan Live Sandbox Engine Prop Table", "扫描实时沙盒引擎道具表" },
            new[]{ "Scan Live Sandbox Engine Weapon Table", "扫描实时沙盒引擎武器表" },
            new[]{ "Scan Live Sandbox Engine Vehicle Table", "扫描实时沙盒引擎载具表" },
            new[]{ "Scan / Refresh Live Engine Stats (", "扫描 / 刷新实时引擎属性（" },
            new[]{ "Scanning Vehicles (Background)...", "正在扫描载具（后台）..." },
            new[]{ "Engine Stats", "引擎属性" },
            new[]{ "Scanning CStatMap...", "正在扫描 CStatMap..." },
            new[]{ "Type to filter ped models by name, model name, or hex hash", "输入以按名称、模型名或十六进制哈希筛选 Ped 模型" },
            new[]{ "Clear Ped Search", "清除 Ped 搜索" },
            new[]{ "Show full ped catalog", "显示完整 Ped 目录" },
            new[]{ "Ped Category Filter", "Ped 类别筛选" },
            new[]{ "use Search/Stepper", "使用搜索 / 步进器" },
            new[]{ "use Zone/Search", "使用区域 / 搜索" },
            new[]{ "line preview mode (launch game to teleport)", "线预览模式（启动游戏以传送）" },
            new[]{ "Preview mode: launch title to scan live RAM", "预览模式：启动游戏以扫描实时 RAM" },
            new[]{ "launch Sandbox Engine to auto-populate all real models!", "启动沙盒引擎以自动填充所有真实模型！" },
            new[]{ "5: launch Sandbox Engine to auto-scan all real models.", "5：启动沙盒引擎以自动扫描所有真实模型。" },

            // ---------------- 输入 / 扫描器 / 转储
            new[]{ "First Scan", "首次扫描" },
            new[]{ "Next Scan", "下次扫描" },
            new[]{ "Write Blocked", "写入被阻止" },
            new[]{ "Address no longer writable.", "地址不再可写。" },
            new[]{ "Wrote target value to guest address.", "已将目标值写入客户机地址。" },
            new[]{ "No hits to refine (run First Scan first)", "没有可细化的结果（请先运行首次扫描）" },
            new[]{ "Invalid Amount", "无效金额" },
            new[]{ "Enter a positive whole dollar amount (e.g. 50000).", "请输入正整数美元金额（例如 50000）。" },
            new[]{ "Enter a whole dollar total (0 - 250000000).", "请输入整数美元总额（0 - 250000000）。" },
            new[]{ "Parse Error", "解析错误" },
            new[]{ "Enter 3 numbers: X, Y, Z", "请输入 3 个数字：X、Y、Z" },
            new[]{ "Enter 2 or 3 numbers: X, Y (e.g. 1420, -1840)", "请输入 2 或 3 个数字：X、Y（例如 1420, -1840）" },
            new[]{ "Enter a 64-bit hex model hash.", "请输入 64 位十六进制模型哈希。" },
            new[]{ "Missing closing ']' in '", "缺少闭合的 ']' 于 '" },
            new[]{ "Missing Hash", "缺少哈希" },
            new[]{ "Coordinates Set", "坐标已设置" },
            new[]{ "Script index out of range", "脚本索引越界" },
            new[]{ "Script Store Dump", "脚本存储转储" },
            new[]{ "TSV Dump Saved", "TSV 转储已保存" },
            new[]{ "Failed to write live_stats_dump.tsv: ", "写入 live_stats_dump.tsv 失败：" },
            new[]{ "Screenshots!", "截图！" },
            new[]{ "Screenshot", "截图" },
            new[]{ "Captured menyooStuff/Screenshots/", "已截图到 menyooStuff/Screenshots/" },
            new[]{ "Preview Snapper", "预览抓取器" },
            new[]{ "Vehicle Thumbnail", "载具缩略图" },
            new[]{ "320x180 PNG Saved", "320x180 PNG 已保存" },
            new[]{ "click Dump again in 1 second!", "1 秒后再点一次转储！" },
            new[]{ "or spawn an item first to copy its hex hash!", "或先生成一个物品以复制其十六进制哈希！" },

            // ---------------- 插件 / 语言包 / 配置
            new[]{ "0 plugins found.", "找到 0 个插件。" },
            new[]{ "Loaded plugin: ", "已载入插件：" },
            new[]{ "Could not create plugins dir ", "无法创建插件目录 " },
            new[]{ "check menyooStuff/plugins.log.", "请检查 menyooStuff/plugins.log。" },
            new[]{ "KiB script size limit", "KiB 脚本大小上限" },
            new[]{ "contains no executable commands", "不含可执行命令" },
            new[]{ "Native Menyoo DX12 plugin", "原生 Menyoo DX12 插件" },
            new[]{ "Native DirectX 12 Overlay Configuration", "原生 DirectX 12 覆盖层配置" },
            new[]{ "7 external language pack(s) from menyooStuff/languages/.", "来自 menyooStuff/languages/ 的 7 个外部语言包。" },
            new[]{ "Active language switched to ", "当前语言已切换到 " },
            new[]{ "Reloaded INI, ", "已重载 INI，" },
            new[]{ "Reload Complete", "重载完成" },
            new[]{ "Unloaded", "已卸载" },
            new[]{ "Saved menyooConfig.ini ", "已保存 menyooConfig.ini " },
            new[]{ "Saved menyooStuff\\Vehicles\\", "已保存 menyooStuff\\Vehicles\\" },
            new[]{ "Applied preset and saved to menyooConfig.ini.", "已应用预设并保存到 menyooConfig.ini。" },
            new[]{ "Theme Applied", "主题已应用" },
            new[]{ "Theme Loaded", "主题已载入" },
            new[]{ "Preset Loaded", "预设已载入" },
            new[]{ "Preset Saved", "预设已保存" },
            new[]{ "Preset Saved (Auto-Apply ON)", "预设已保存（自动应用 开）" },
            new[]{ "Startup Preset Applied", "启动预设已应用" },
            new[]{ "Failed to write startup_preset.ini: ", "写入 startup_preset.ini 失败：" },
            new[]{ "Clear All Custom Keybinds", "清除所有自定义按键绑定" },
            new[]{ "Unbinds all 10 custom feature hotkeys and saves menyooConfig.ini!", "解除全部 10 个自定义功能热键并保存 menyooConfig.ini！" },
            new[]{ "Menyoo Hot-Reload", "Menyoo 热重载" },
            new[]{ "Ctrl+F7 Live Reload", "Ctrl+F7 实时重载" },
            new[]{ "Menyoo SP sharp-rectangle UI.", "Menyoo SP 锐利矩形 UI。" },
            new[]{ "Switched to ", "已切换到 " },
            new[]{ "F7 vs F8", "F7 对 F8" },
            new[]{ "10 years of pressing F8 dies hard. F7 = Menyoo here, F8 = Host shader capture!", "按了十年 F8 难改。F7 = 这里的 Menyoo，F8 = 主机着色器抓取！" },
            new[]{ "Host Capture", "主机抓取" },
            new[]{ "Frame Dump", "帧转储" },
            new[]{ "Queued next frame + render target capture.", "已排队下一帧 + 渲染目标抓取。" },
            new[]{ "Enable Main-Thread Hook in ", "在下列位置启用主线程钩子 " },
            new[]{ "Mode & enable Main-Thread Hook first.", "模式并先启用主线程钩子。" },
            new[]{ "Mode & scan live weapons first.", "模式并先扫描实时武器。" },
            new[]{ "2\" is not currently available in this mode/submenu.", "2\" 在当前模式 / 子菜单下不可用。" },
            new[]{ "Installed 5-byte CALL rel32 dispatcher!", "已安装 5 字节 CALL rel32 调度器！" },
            new[]{ "Restored exact original CALL rel32 bytes.", "已恢复精确原始 CALL rel32 字节。" },
            new[]{ "Detached previous spawned vehicle handle (next spawn won't despawn it).", "已分离上一个生成载具句柄（下次生成不会消失）。" },
            new[]{ "Cutscene in progress ", "过场动画进行中 " },

            // ---------------- 任务 / 回放
            new[]{ "Mission Idle", "任务空闲" },
            new[]{ "Mission Active", "任务进行中" },
            new[]{ "Replay LIVE", "回放 实时" },
            new[]{ "& cancelled any pending Replay launch!", "并取消任何待定的回放启动！" },
            new[]{ "Launching Replay (Stage ", "正在启动回放（阶段 " },
            new[]{ "Launching '", "正在启动 '" },
            new[]{ "Launching Wave #", "正在启动波次 #" },
            new[]{ "Sent clean Mission ", "已发送干净任务 " },
            new[]{ "Sent Teleport Invite!", "已发送传送邀请！" },
            new[]{ "Restarted Mission", "任务已重启" },
            new[]{ "Aborted Mission", "任务已中止" },
            new[]{ "Checkpoint Retry", "检查点重试" },
            new[]{ "Active Mission Lock!", "活动任务锁定！" },
            new[]{ "Dispatched official Pause-Menu event on live Pause channel!", "已在实时暂停频道派发官方暂停菜单事件！" },
            new[]{ "-> Quit Active Mission.", "-> 退出当前任务。" },
            new[]{ "Zone Cleared", "区域已清空" },
            new[]{ "UNLOCKED", "已解锁" },
            new[]{ "LOCKED", "已锁定" },

            // ---------------- 联机 / 大厅
            new[]{ "Host Lobby (LAN + IPv6 :", "托管大厅（局域网 + IPv6 :" },
            new[]{ "Join by Address (", "按地址加入（" },
            new[]{ "Invite Addresses", "邀请地址" },
            new[]{ "Host Failed", "托管失败" },
            new[]{ "Lobby Closed", "大厅已关闭" },
            new[]{ "Saved Invite File", "已保存邀请文件" },
            new[]{ "Share code ", "分享码 " },
            new[]{ "Message Sent", "消息已发送" },
            new[]{ "Joined Room ", "已加入房间 " },
            new[]{ "Joined LAN Host", "已加入局域网主机" },
            new[]{ "LAN Join Failed", "局域网加入失败" },
            new[]{ "LAN Scan Complete", "局域网扫描完成" },
            new[]{ "Accepted Invite", "已接受邀请" },
            new[]{ "Hosting on ", "正在托管 " },
            new[]{ "Local relay on ", "本地中继 " },
            new[]{ "Connected to remote host: ", "已连接到远程主机：" },
            new[]{ "Connected UDP peer to ", "已连接 UDP 对端 " },
            new[]{ "Connected 1-click to \"", "已一键连接到 \"" },
            new[]{ "Could not join room ", "无法加入房间 " },
            new[]{ "Could not resolve '", "无法解析 '" },
            new[]{ "Could not resolve relay '", "无法解析中继 '" },
            new[]{ "Invalid address '", "无效地址 '" },
            new[]{ "Invalid relay address '", "无效中继地址 '" },
            new[]{ "UDP bind failed: ", "UDP 绑定失败：" },
            new[]{ "UDP bind failed on port ", "UDP 在端口绑定失败 " },
            new[]{ "UDP client bind failed: ", "UDP 客户端绑定失败：" },
            new[]{ "Configured MYRL relay: ", "已配置 MYRL 中继：" },
            new[]{ "Embedded relay start failed: ", "内嵌中继启动失败：" },
            new[]{ "1-click LAN join -> ", "一键局域网加入 -> " },
            new[]{ "LAN beacon active & saved menyooStuff/coop_invite.txt!", "局域网信标已启用并保存 menyooStuff/coop_invite.txt！" },
            new[]{ "click to copy to clipboard & coop_invite.txt!", "点击复制到剪贴板与 coop_invite.txt！" },
            new[]{ "& (also in menyooStuff/coop_invite.txt)", "（也在 menyooStuff/coop_invite.txt）" },
            new[]{ "$ nearby host(s) on your Wi-Fi / LAN.", "$ 个附近主机在你的 Wi-Fi / 局域网。" },
            new[]{ "/Paste (Ctrl+V) or type IPv4/[IPv6]:port. Last: ", "/粘贴（Ctrl+V）或输入 IPv4/[IPv6]:端口。上次：" },
            new[]{ "Disconnected cleanly, closed UDP socket & cleaned up remote peer proxies.", "已干净断开，关闭 UDP 套接字并清理远程对端代理。" },
            new[]{ "No active Host objective or peer position received yet.", "尚未收到主机目标或对端位置。" },
            new[]{ "Host or join a Co-Op lobby first to send Quick Chat!", "请先托管或加入合作大厅再发送快捷聊天！" },
            new[]{ "Host or join a lobby (or enable Loopback Test ", "请托管或加入大厅（或启用回环测试 " },
            new[]{ "Live RTT, Jitter, Loss %, Room Code & peers (0.00 ms CPU / 0 MB VRAM offline)!", "实时 RTT、抖动、丢包率、房间码与对端（离线 0.00 ms CPU / 0 MB VRAM）！" },
            new[]{ "Summoned all connected friends to your location!", "已把所有已连接好友召唤到你的位置！" },
            new[]{ "Street Race started! 3... 2... 1... GO!", "街头竞速开始！3... 2... 1... 出发！" },
            new[]{ "INFECTED TAG", "感染标签" },
            new[]{ "[IT] YOU ARE IT!", "[IT] 你是它！" },
            new[]{ "Passed [IT] to ", "已把 [IT] 传给 " },
            new[]{ "was caught [IT]! ", "被抓住了 [IT]！" },
            new[]{ "Skip vote (", "跳过投票（" },
            new[]{ "Finish line ", "终点线 " },
            new[]{ "Breaking News", "突发新闻" },
            new[]{ "METRO", "都会" },
            new[]{ "WAVE 1 STARTED!", "第 1 波开始！" },
            new[]{ "ESCORT DEPLOYED", "护卫已部署" },
            new[]{ "Auto-Pilot AI", "自动驾驶 AI" },
            new[]{ "Squad Convoy", "小队车队" },
            new[]{ "Car (Wander)!", "载具（游荡）！" },
            new[]{ "Pet Companion", "宠物伙伴" },
            new[]{ "Summoned!", "已召唤！" },
            new[]{ "To Waypoint", "到航点" },
            new[]{ "Streaming & becoming ", "正在流式载入并变成 " },
            new[]{ "Streaming & equipping ", "正在流式载入并装备 " },
            new[]{ "Streaming & equipping [", "正在流式载入并装备 [" },
            new[]{ "Streaming & spawning ", "正在流式载入并生成 " },
            new[]{ "Streaming & playing [", "正在流式载入并播放 [" },
            new[]{ "Streaming & placing prop 0x", "正在流式载入并放置道具 0x" },
            new[]{ "Streaming ", "正在流式载入 " },
            new[]{ "Streaming Donor Look...", "正在流式载入捐赠者外观..." },
            new[]{ "Streaming Prop", "正在流式载入道具" },
            new[]{ "Streaming & swapping into playable animal model!", "正在流式载入并换成可扮演动物模型！" },
            new[]{ "Swapping into aquatic animal (auto-godmode enabled; use Teleport to Deep Ocean!).", "正在换成水生动物（自动无敌已启用；用传送到深海！）。" },
            new[]{ "Variation Randomized", "变体已随机化" },
            new[]{ "Applied native SET_PED_RANDOM_VARIATION for new fur/scale/feather look!", "已应用原生 SET_PED_RANDOM_VARIATION 获得新毛皮 / 鳞片 / 羽毛外观！" },
            new[]{ "Deep Ocean", "深海" },
            new[]{ "Oceanfront Beach Sunset Spot", "海滨日落点" },
            new[]{ "Right in front of player", "玩家正前方" },
            new[]{ "Player Location", "玩家位置" },
            new[]{ "Host Location", "主机位置" },
            new[]{ "Host Objective", "主机目标" },
            new[]{ "Vehicle Added", "载具已添加" },
            new[]{ "Added current/last vehicle to Spooner!", "已将当前 / 上一辆载具加入 Spooner！" },
            new[]{ "Detached ", "已分离 " },
            new[]{ "Holding ", "持有 " },
            new[]{ "Taking ", "正在获取 " },
            new[]{ "No Active ", "无活动 " },
            new[]{ "No Vehicle", "无载具" },
            new[]{ "No Friend ", "无好友 " },
            new[]{ "No MetaPed Look on Model", "模型上无 MetaPed 外观" },
            new[]{ "No live player ped pointer yet.", "尚无实时玩家 ped 指针。" },

            // ---------------- 覆盖层 / 主题 / 显示
            new[]{ "4K UHD", "4K UHD" },
            new[]{ "4K DCI", "4K DCI" },
            new[]{ "1440p", "1440p" },
            new[]{ "1600p", "1600p" },
            new[]{ "UWQHD", "UWQHD" },
            new[]{ "DQHD", "DQHD" },
            new[]{ "1080p", "1080p" },
            new[]{ "1200p", "1200p" },
            new[]{ "HD", "HD" },
            new[]{ "1440p+", "1440p+" },
            new[]{ "4K+", "4K+" },
            new[]{ "scRGB HDR", "scRGB HDR" },
            new[]{ "HDR10", "HDR10" },
            new[]{ "SDR", "SDR" },
            new[]{ "18 FUN GUNS", "18 把趣味枪" },
            new[]{ "Fun Guns", "趣味枪" },
            new[]{ "Fun Gun mode disabled.", "趣味枪模式已禁用。" },
            new[]{ "Close menu & left-click to fire Fun Gun!", "关闭菜单并左键开火趣味枪！" },
            new[]{ "Close menu & fly with your ", "关闭菜单并飞行 " },
            new[]{ "HaxCar Jump", "Hax 载具跳跃" },
            new[]{ "CUSTOMSGTA GARAGEDELIVERED FASTER THAN GTA PC", "改装 GTA 车库交付快于 GTA PC" },
            new[]{ "SCHEMA v12.0", "架构 v12.0" },
            new[]{ "BOUNDARY MONITOR: ACTIVE", "边界监视：活动" },
            new[]{ "STAY INSIDE ZONE", "请留在区域内" },
            new[]{ "MENYOO DX12", "MENYOO DX12" },
            new[]{ "STREAMING PROP MODEL...", "正在流式载入道具模型..." },
            new[]{ "KEYS (MENU CLOSED):  I/J/K/L MOVE   |   U/O HEIGHT   |   N/M YAW   |   DEL DELETE", "按键（菜单关闭）：I/J/K/L 移动  |  U/O 高度  |  N/M 偏航  |  DEL 删除" },
            new[]{ "NO PROP SELECTED  (SPAWN OR GRAB IN MENU)", "未选择道具（在菜单中生成或抓取）" },
            new[]{ "DYNAMIC", "动态" },
            new[]{ "GOD", "无敌" },
            new[]{ "FROZEN", "冻结" },
            new[]{ "FROZEN | GOD", "冻结 | 无敌" },
            new[]{ "ATTACHED", "已附着" },
            new[]{ "(F=Frozen G=God A=Attached)", "（F=冻结 G=无敌 A=附着）" },
            new[]{ "OBJECT SPOONER", "物体 SPOONER" },
            new[]{ "3D OBJECT SPOONER", "3D 物体 SPOONER" },
            new[]{ "0.00ms GPU OVERHEAD WHEN CLOSED  |  16 BUILT-IN THEMES", "关闭时 0.00ms GPU 开销  |  16 个内置主题" },
            new[]{ "Large Object", "大型物体" },
            new[]{ "Furniture / Fixture", "家具 / 固定装置" },
            new[]{ "Medium Prop", "中型道具" },
            new[]{ "Small Prop", "小型道具" },
            new[]{ "[World]", "[世界]" },
            new[]{ "Wildlife", "野生动物" },
            new[]{ "Law", "执法" },
            new[]{ "Nightlife", "夜生活" },
            new[]{ "Club", "俱乐部" },
            new[]{ "ToggleL1 / R1R1 + ", "切换 L1 / R1R1 + " },
            new[]{ "Text_Arrive_Tone (Toast)", "Text_Arrive_Tone（提示音）" },
            new[]{ "ERROR (Denied)", "错误（拒绝）" },
            new[]{ "Menyoo PC", "Menyoo PC" },

            // ---------------- 天气名称（参照 GTA 官方中文）
            new[]{ "Extra Sunny", "晴朗无云" },
            new[]{ "Sunny", "晴" },
            new[]{ "Clouds", "云" },
            new[]{ "Cloudy", "多云" },
            new[]{ "Partly Cloudy", "局部多云" },
            new[]{ "Mostly Cloudy", "大部多云" },
            new[]{ "Light Clouds", "薄云" },
            new[]{ "Heavy Clouds", "厚云" },
            new[]{ "Overcast", "阴天" },
            new[]{ "Overcast Dark", "阴暗" },
            new[]{ "Clearing", "转晴" },
            new[]{ "Smog", "烟雾" },
            new[]{ "Smoggy", "烟雾" },
            new[]{ "Foggy", "雾" },
            new[]{ "Fog", "雾" },
            new[]{ "Misty", "薄雾" },
            new[]{ "Mist", "薄雾" },
            new[]{ "Haze", "霾" },
            new[]{ "Hazy", "朦胧" },
            new[]{ "Rain", "雨" },
            new[]{ "Rainy", "雨天" },
            new[]{ "Heavy Rain", "大雨" },
            new[]{ "Light Rain", "小雨" },
            new[]{ "Shower", "阵雨" },
            new[]{ "Showers", "阵雨" },
            new[]{ "Thunder", "雷" },
            new[]{ "Thunderstorm", "雷暴" },
            new[]{ "Storm", "风暴" },
            new[]{ "Stormy", "暴风雨" },
            new[]{ "Blizzard", "暴风雪" },
            new[]{ "Ground Blizzard", "地面暴风雪" },
            new[]{ "Whiteout", "白毛风" },
            new[]{ "Xmas", "圣诞" },
            new[]{ "Sleet", "雨夹雪" },
            new[]{ "Hail", "冰雹" },
            new[]{ "Downpour", "倾盆大雨" },
            new[]{ "Deluge", "洪水" },
            new[]{ "Sprinkle", "细雨" },
            new[]{ "Gale", "大风" },
            new[]{ "Cyclone", "气旋" },
            new[]{ "Typhoon", "台风" },
            new[]{ "Tornado", "龙卷风" },
            new[]{ "Waterspout", "水龙卷" },
            new[]{ "Tropical Storm", "热带风暴" },
            new[]{ "Dust Storm", "沙尘暴" },
            new[]{ "Dust", "尘土" },
            new[]{ "Heat Haze", "热浪" },
            new[]{ "Scattered Clouds", "零散云" },
            new[]{ "Broken Clouds", "碎云" },
            new[]{ "Cumulus", "积云" },
            new[]{ "Cirrus", "卷云" },
            new[]{ "Stratus", "层云" },
            new[]{ "Nimbus", "雨云" },
            new[]{ "Clear Night", "晴朗夜晚" },
            new[]{ "Cloudy Night", "多云夜晚" },
            new[]{ "Rainy Night", "雨夜" },
            new[]{ "Foggy Night", "雾夜" },
            new[]{ "Stormy Night", "暴风雨夜" },
            new[]{ "Underwater", "水下" },
            new[]{ "Underwater Deep", "深水下" },
            new[]{ "Sunset", "日落" },
            new[]{ "Sunrise", "日出" },
            new[]{ "Dusk", "黄昏" },
            new[]{ "Dawn", "黎明" },
            new[]{ "Smoke", "烟" },
            new[]{ "Ash", "灰" },
            new[]{ "Clear Sky", "晴空" },
            new[]{ "Interior", "室内" },
            new[]{ "Cutscene", "过场动画" },
            new[]{ "Cinematic", "电影" },
            new[]{ "Transition", "过渡" },
            new[]{ "Golden Hour", "黄金时刻" },
            new[]{ "Morning", "早晨" },
            new[]{ "Afternoon", "下午" },
            new[]{ "Evening", "傍晚" },
            new[]{ "Night", "夜晚" },
            new[]{ "Midnight", "午夜" },
            new[]{ "Twilight", "暮光" },
            new[]{ "Sunshine", "阳光" },
            new[]{ "Urban", "都市" },
            new[]{ "City", "城市" },
            new[]{ "Debug", "调试" },
            new[]{ "Default", "默认" },
        };

        /// <summary>表内条目数。</summary>
        public static int Count { get { return Table.Length; } }

        /// <summary>表里哪些英文键在给定语言包中已存在（用于报告新增量）。</summary>
        public static int CountAlreadyIn(string langPath)
        {
            try
            {
                if (string.IsNullOrEmpty(langPath) || !File.Exists(langPath)) return 0;
                string json = File.ReadAllText(langPath, Encoding.UTF8);
                int n = 0;
                foreach (string[] row in Table)
                {
                    if (row == null || row.Length < 2) continue;
                    string needle = "\"" + Escape(row[0]) + "\"";
                    if (json.IndexOf(needle, StringComparison.Ordinal) >= 0) n++;
                }
                return n;
            }
            catch { return 0; }
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        /// <summary>
        /// 合并外挂翻译进 zh-CN.json。官方包会被备份成 zh-CN.official.json（只备份一次）。
        /// 返回 (新增键数, 官方包是否可用)。
        /// </summary>
        public static int Apply(string langDir, Action<string> log)
        {
            if (string.IsNullOrEmpty(langDir) || !Directory.Exists(langDir)) return 0;

            string target = Path.Combine(langDir, TargetName);
            string official = Path.Combine(langDir, OfficialName);

            try
            {
                // 官方包备份：只在不存在时建立，避免把已经合并过的文件当官方包
                if (!File.Exists(official))
                {
                    if (!File.Exists(target)) return 0;
                    File.Copy(target, official, false);
                    if (log != null) log("已备份官方语言包 -> " + OfficialName);
                }
                if (!File.Exists(official)) return 0;

                string json = File.ReadAllText(official, Encoding.UTF8);

                // 定位 "strings": { ... } 的结束大括号
                int keyIdx = json.IndexOf("\"strings\"", StringComparison.Ordinal);
                if (keyIdx < 0) return 0;
                int open = json.IndexOf('{', keyIdx);
                if (open < 0) return 0;

                int depth = 0;
                int close = -1;
                bool inStr = false;
                bool esc = false;
                for (int i = open; i < json.Length; i++)
                {
                    char c = json[i];
                    if (inStr)
                    {
                        if (esc) { esc = false; continue; }
                        if (c == '\\') { esc = true; continue; }
                        if (c == '"') inStr = false;
                        continue;
                    }
                    if (c == '"') { inStr = true; continue; }
                    if (c == '{') depth++;
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0) { close = i; break; }
                    }
                }
                if (close < 0) return 0;

                // 收集要插到结尾的条目（官方包里已存在的键跳过，避免重复键）
                var sb = new StringBuilder();
                int added = 0;
                foreach (string[] row in Table)
                {
                    if (row == null || row.Length < 2) continue;
                    string en = row[0];
                    string zh = row[1];
                    if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(zh)) continue;
                    if (en == zh) continue;

                    string needle = "\"" + Escape(en) + "\"";
                    if (json.IndexOf(needle, StringComparison.Ordinal) >= 0) continue;

                    if (added > 0) sb.Append(',');
                    sb.Append("\n    ").Append(needle).Append(": \"").Append(Escape(zh)).Append('"');
                    added++;
                }

                if (added == 0) return 0;

                // 判断最后一个条目后面有没有逗号，避免生成非法 JSON
                int tail = close - 1;
                while (tail > open && char.IsWhiteSpace(json[tail])) tail--;
                bool needComma = json[tail] != '{' && json[tail] != ',';

                string merged = json.Substring(0, close)
                    + (needComma ? "," : "")
                    + sb.ToString()
                    + "\n  "
                    + json.Substring(close);

                File.WriteAllText(target, merged, new UTF8Encoding(false));
                if (log != null) log("外挂语言包已合并 " + added + " 条到 " + TargetName);
                return added;
            }
            catch (Exception ex)
            {
                if (log != null) log("外挂语言包合并失败：" + ex.Message);
                return 0;
            }
        }

        /// <summary>关掉开关时还原官方包。返回是否成功。</summary>
        public static bool Revert(string langDir, Action<string> log)
        {
            if (string.IsNullOrEmpty(langDir) || !Directory.Exists(langDir)) return false;
            string target = Path.Combine(langDir, TargetName);
            string official = Path.Combine(langDir, OfficialName);
            try
            {
                if (!File.Exists(official)) return false;
                File.Copy(official, target, true);
                if (log != null) log("已还原官方语言包 " + TargetName);
                return true;
            }
            catch (Exception ex)
            {
                if (log != null) log("还原官方语言包失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>当前 zh-CN.json 里有多少条来自外挂表（用于自检/界面显示）。</summary>
        public static int CountApplied(string langDir)
        {
            try
            {
                string target = Path.Combine(langDir, TargetName);
                if (!File.Exists(target)) return 0;
                string json = File.ReadAllText(target, Encoding.UTF8);
                int n = 0;
                foreach (string[] row in Table)
                {
                    if (row == null || row.Length < 2) continue;
                    string needle = "\"" + Escape(row[0]) + "\": \"" + Escape(row[1]) + "\"";
                    if (json.IndexOf(needle, StringComparison.Ordinal) >= 0) n++;
                }
                return n;
            }
            catch { return 0; }
        }

        /// <summary>自检：官方包备份是否在、合并后的包能否被解析。</summary>
        public static List<string> Validate(string langDir)
        {
            var errs = new List<string>();
            if (string.IsNullOrEmpty(langDir) || !Directory.Exists(langDir))
            {
                errs.Add("语言包目录不存在：" + langDir);
                return errs;
            }
            string target = Path.Combine(langDir, TargetName);
            string official = Path.Combine(langDir, OfficialName);

            if (!File.Exists(target)) errs.Add("缺少 " + TargetName);
            if (!File.Exists(official)) errs.Add("缺少官方包备份 " + OfficialName);

            // 重复键检查
            if (File.Exists(target))
            {
                try
                {
                    string json = File.ReadAllText(target, Encoding.UTF8);
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    int keyIdx = json.IndexOf("\"strings\"", StringComparison.Ordinal);
                    int open = keyIdx >= 0 ? json.IndexOf('{', keyIdx) : -1;
                    if (open < 0) { errs.Add("strings 段缺失"); return errs; }

                    int depth = 0; bool inStr = false; bool esc = false;
                    int close = -1;
                    for (int i = open; i < json.Length; i++)
                    {
                        char c = json[i];
                        if (inStr)
                        {
                            if (esc) { esc = false; continue; }
                            if (c == '\\') { esc = true; continue; }
                            if (c == '"') inStr = false;
                            continue;
                        }
                        if (c == '"') { inStr = true; continue; }
                        if (c == '{') depth++;
                        else if (c == '}')
                        {
                            depth--;
                            if (depth == 0) { close = i; break; }
                        }
                    }
                    if (close < 0) { errs.Add("strings 段未闭合"); return errs; }

                    // 逐个取键
                    int p = open + 1;
                    while (p < close)
                    {
                        int q = json.IndexOf('"', p);
                        if (q < 0 || q >= close) break;
                        int r = q + 1;
                        var kb = new StringBuilder();
                        bool e2 = false;
                        while (r < close)
                        {
                            char c = json[r];
                            if (e2) { kb.Append(c); e2 = false; r++; continue; }
                            if (c == '\\') { e2 = true; r++; continue; }
                            if (c == '"') break;
                            kb.Append(c); r++;
                        }
                        string key = kb.ToString();
                        if (!seen.Add(key)) errs.Add("重复键：" + key);
                        // 跳到值结束
                        int colon = json.IndexOf(':', r);
                        if (colon < 0 || colon >= close) break;
                        int vq = json.IndexOf('"', colon);
                        if (vq < 0 || vq >= close) break;
                        int vr = vq + 1; bool e3 = false;
                        while (vr < close)
                        {
                            char c = json[vr];
                            if (e3) { e3 = false; vr++; continue; }
                            if (c == '\\') { e3 = true; vr++; continue; }
                            if (c == '"') break;
                            vr++;
                        }
                        p = vr + 1;
                    }
                }
                catch (Exception ex) { errs.Add("解析失败：" + ex.Message); }
            }
            return errs;
        }
    }
}
