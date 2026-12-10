using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Menyoo DX12 的「游戏内操作提示 / 通知」外挂汉化。
    ///
    /// 上游 v3.2.4 起自带 6 国语言，菜单里绝大部分文字都由 menyooStuff\languages\*.json 覆盖；
    /// 但还有一批字符串是直接写死在 dxgi.dll 里的（加载提示、传送/扫描/保存之类的通知、少数菜单说明），
    /// 语言包里根本没有对应条目，所以切到简体中文也还是英文。这里只补这一层：
    /// 把这些硬编码英文在二进制里原位等长替换成中文，不动官方语言包，也不碰菜单结构。
    ///
    /// 做法和手柄补丁共用一条流水线：每次都从 pristine 副本重新生成，所以
    /// 「改键」「开关汉化」「还原上游原版」互不干扰，可以反复来回切。
    /// 中文一律不翻译术语（Menyoo / Metro / F6 / F7 / RAM / GPS / 文件名 / 按键名）。
    /// </summary>
    internal static class MenyooHints
    {
        public sealed class Entry
        {
            public string Group;
            public string English;
            public string Chinese;

            public Entry(string group, string english, string chinese)
            {
                Group = group;
                English = english;
                Chinese = chinese;
            }
        }

        /// <summary>
        /// 硬编码英文 → 中文。中文的 UTF-8 字节数必须 ≤ 英文的字节数（不够会补空格，超了会截断成「…」）。
        /// 顺序有讲究：整句在前、碎片在后，靠 <see cref="Patch"/> 里的重叠保护避免同一段字节被改两次。
        /// </summary>
        public static readonly Entry[] Table =
        {
            // ---------------- 屏幕通知 / 操作提示
            new Entry("提示", "Menyoo PC (Metro) loaded. Press ", "Menyoo PC(Metro) 已加载 按"),
            new Entry("提示", " (Still not F8!)", "（非 F8！）"),
            new Entry("提示", "press Skip in game to skip together!", "游戏内按跳过键一起跳过"),
            new Entry("提示", "Safe HeightMap Ground-Z! Press Enter or F6 anytime!", "安全高度图地面Z！随时按回车或 F6！"),
            new Entry("提示", "[Press F6 to warp!]", "[按 F6 传送！]"),
            new Entry("提示", "press F6 to teleport!", "按 F6 传送！"),
            new Entry("提示", "press F6 to warp!", "按 F6 传送！"),
            new Entry("提示", "press Enter to jump right to any option!", "按回车直接跳到任意选项！"),
            new Entry("提示", "press Refresh Live Balances to verify!", "按刷新实时余额来确认！"),
            new Entry("提示", "(toggle Show Previews in Settings)!", "(在设置里开预览)！"),
            new Entry("提示", "Add 2+ then toggle Play.", "再加2个后播放。"),
            new Entry("提示", "Applied official BodyShapePreset across mesh, MetaPed expressions & stats!", "已把官方体型预设应用到网格、MetaPed 表情与属性！"),
            new Entry("提示", "Unbound all custom feature keybinds and saved menyooConfig.ini.", "已解除全部自定义功能热键并保存 menyooConfig.ini"),
            new Entry("提示", "Cleared hotkey (saved).", "已清除热键(已存)"),
            new Entry("提示", "Cleared hotkey (Unbound).", "已清除热键(解绑)"),
            new Entry("提示", "Bound to ", "绑定 "),
            new Entry("提示", "Speedometer unit switched to MPH (saved).", "速度表单位已切到 MPH（已存）"),
            new Entry("提示", "Speedometer unit switched to KM/H (saved).", "速度表单位已切到 KM/H（已存）"),
            new Entry("提示", "No Last Vehicle", "无上一辆车"),
            new Entry("提示", "Spawn any vehicle from Vehicle Spawner first.", "先在载具生成器里生成任意载具。"),
            new Entry("提示", "Missing rvas.json", "缺少 rvas.json"),
            new Entry("提示", "Direct RAM Toggle", "RAM 直接开关"),
            new Entry("提示", "Waypoint Set", "已设航点"),
            new Entry("提示", "Waypoint Cleared", "已清除航点"),
            new Entry("提示", "Waiting for live player coordinates", "正在等待实时玩家坐标"),
            new Entry("提示", "Waiting for live player ped pointer.", "正在等待实时玩家 ped 指针"),
            new Entry("提示", "Plot GPS Waypoint", "标出GPS航点"),
            new Entry("提示", "Plotted GPS route to ", "标出GPS路线到 "),
            new Entry("提示", "Warped To Waypoint", "已传送到航点"),
            new Entry("提示", "Cleared active map/GPS waypoint.", "已清除地图/GPS航点。"),
            new Entry("提示", "Geo-fence boundary alert! (Warped +5m anyway.)", "地理围栏越界！（仍然传送+5m）"),
            new Entry("提示", "Copied all live parts to clipboard", "已复制全部实时部件"),
            new Entry("提示", "press Apply Clipboard -> Player!", "按应用剪贴板→玩家！"),
            new Entry("提示", "Auto-Teleport OFF", "自动传送 关"),
            new Entry("提示", "Auto-Teleport ON", "自动传送 开"),
            new Entry("提示", "Menyoo Hot-Reload", "Menyoo 热重载"),

            // ---------------- 后台扫描通知
            new Entry("通知", "Scanning live props in background...", "后台扫描实时 prop 中..."),
            new Entry("通知", "Scanning live ped skins in background...", "后台扫描实时 ped 皮肤中..."),
            new Entry("通知", "Scanning Story outfits in background...", "后台扫描剧情服装中..."),
            new Entry("通知", "Scanning live weapons in background...", "后台扫描实时武器中..."),
            new Entry("通知", "Scanning vehicles in background...", "后台扫描载具中..."),
            new Entry("通知", "Scanning live weather catalog in background...", "后台扫描实时天气目录中..."),
            new Entry("通知", "Scanning weapon attachments in background...", "后台扫描武器配件中..."),

            // ---------------- 官方语言包漏掉的菜单说明
            new Entry("菜单", "Launch game to scan live ped table.", "进入游戏扫描实时 ped 表。"),
            new Entry("菜单", "Launch game to scan live prop table.", "进入游戏扫描实时 prop 表。"),
            new Entry("菜单", "Launch game to scan live MetaPed Story outfits.", "进入游戏扫描实时 MetaPed 剧情服装"),
            new Entry("菜单", "Launch game to scan live Sandbox Engine arsenal.", "进入游戏扫描实时Sandbox引擎武器库"),
            new Entry("菜单", "Launch game to scan live vehicle table.", "进入游戏扫描实时载具表。"),
            new Entry("菜单", "Launch game to scan live Sandbox Engine weathers.", "进入游戏扫描实时Sandbox引擎天气"),
            new Entry("菜单", "Launch game to scan live Sandbox Engine attachments.", "进入游戏扫描实时Sandbox引擎武器配件"),
            new Entry("菜单", "Launch game & drop a map waypoint to warp live", "进游戏并放下地图航点即可传送"),

            // ---------------- 官方语言包也覆盖不到的状态标签 / 开关提示（第二批）
            // 注意：中文 UTF-8 字节数必须 ≤ 英文字节数，放不下的已经改用更短的说法。
            new Entry("状态", "UNLOCKED", "解锁"),
            new Entry("状态", "LOCKED", "锁定"),
            new Entry("状态", "Zone Cleared", "已清场"),
            new Entry("状态", "Missing Hash", "缺少哈希"),
            new Entry("状态", "Map Saved", "存地图"),
            new Entry("状态", "Map Loaded", "载入"),
            new Entry("状态", "Scene Saved", "存场景"),
            new Entry("状态", "Scene Loaded", "载入场景"),
            new Entry("状态", "Deleted Outfit", "已删服装"),
            new Entry("状态", "Deleted Ride", "已删载具"),
            new Entry("状态", "Saved Loadout", "已存配装"),
            new Entry("状态", "Loaded Outfit", "已载服装"),
            new Entry("状态", "Reload Complete", "重载完成"),
            new Entry("状态", "Unloaded", "卸载"),
            new Entry("状态", "Theme Applied", "主题已用"),
            new Entry("状态", "Theme Loaded", "主题载入"),
            new Entry("状态", "Preset Loaded", "预设载入"),
            new Entry("状态", "Preset Saved", "预设已存"),
            new Entry("状态", "Preset Saved (Auto-Apply ON)", "预设已存(自动应用)"),
            new Entry("状态", "Startup Preset Applied", "启动预设已应用"),
            new Entry("状态", "Bookmark Saved", "书签已存"),
            new Entry("状态", "Mission Idle", "任务空闲"),
            new Entry("状态", "Mission Active", "任务进行"),
            new Entry("状态", "Checkpoint Retry", "检查点重试"),
            new Entry("状态", "Restarted Mission", "任务已重启"),
            new Entry("状态", "Aborted Mission", "任务已中止"),
            new Entry("状态", "Active Mission Lock!", "任务已锁定！"),
            new Entry("状态", "Cutscene in progress ", "过场进行中 "),
            new Entry("状态", "Coordinates Set", "坐标已设置"),
            new Entry("状态", "Parse Error", "解析错"),
            new Entry("状态", "Invalid Amount", "无效金额"),
            new Entry("状态", "Missing closing ']' in '", "缺少闭合的']'于'"),
            new Entry("状态", "No hits to refine (run First Scan first)", "无可细化(先运行首次扫描)"),
            new Entry("状态", "Address no longer writable.", "地址不再可写。"),
            new Entry("状态", "Wrote target value to guest address.", "已将目标值写入客户机地址"),
            new Entry("状态", "Script index out of range", "脚本索引越界"),
            new Entry("状态", "TSV Dump Saved", "TSV转储存"),
            new Entry("状态", "Screenshots!", "截图！"),
            new Entry("状态", "Screenshot", "截图"),
            new Entry("状态", "Captured menyooStuff/Screenshots/", "截图menyooStuff/Screenshots/"),
            new Entry("状态", "Preview Snapper", "预览抓取器"),
            new Entry("状态", "Vehicle Thumbnail", "载具缩略图"),
            new Entry("状态", "320x180 PNG Saved", "320x180 PNG已存"),
            new Entry("状态", "Engine Stats", "引擎属性"),
            new Entry("状态", "Scanning CStatMap...", "扫描CStatMap..."),
            new Entry("状态", "click Dump again in 1 second!", "1秒后再点一次转储！"),
            new Entry("状态", "or spawn an item first to copy its hex hash!", "或先生成物品以复制其哈希！"),
            new Entry("状态", "0 plugins found.", "0个插件。"),
            new Entry("状态", "Loaded plugin: ", "载入插件："),
            new Entry("状态", "Could not create plugins dir ", "无法创建插件目录 "),
            new Entry("状态", "check menyooStuff/plugins.log.", "查menyooStuff/plugins.log"),
            new Entry("状态", "KiB script size limit", "KiB脚本大小上限"),
            new Entry("状态", "contains no executable commands", "不含可执行命令"),
            new Entry("状态", "7 external language pack(s) from menyooStuff/languages/.", "来自menyooStuff/languages/的7个外部语言包。"),
            new Entry("状态", "Active language switched to ", "当前语言已切换到 "),
            new Entry("状态", "Reloaded INI, ", "重载INI，"),
            new Entry("状态", "Saved menyooConfig.ini ", "存menyooConfig.ini "),
            new Entry("状态", "Applied preset and saved to menyooConfig.ini.", "已应用预设并存到menyooConfig.ini"),
            new Entry("状态", "Failed to write startup_preset.ini: ", "写入startup_preset.ini失败："),
            new Entry("状态", "Ctrl+F7 Live Reload", "Ctrl+F7实时重载"),
            new Entry("状态", "Switched to ", "切换到 "),
            new Entry("状态", "F7 vs F8", "F7对F8"),
            new Entry("状态", "10 years of pressing F8 dies hard. F7 = Menyoo here, F8 = Host shader capture!", "按了十年F8难改。F7=这里的Menyoo，F8=主机着色器抓取！"),
            new Entry("状态", "Host Capture", "主机抓取"),
            new Entry("状态", "Frame Dump", "帧转储"),
            new Entry("状态", "Queued next frame + render target capture.", "已排队下一帧+渲染目标抓取。"),
            new Entry("状态", "Installed 5-byte CALL rel32 dispatcher!", "已安装5字节CALL rel32调度器！"),
            new Entry("状态", "Restored exact original CALL rel32 bytes.", "已恢复精确原始CALL rel32字节。"),
            new Entry("状态", "Detached previous spawned vehicle handle (next spawn won't despawn it).", "已分离上一个生成载具句柄(下次生成不会消失)。"),
            new Entry("状态", "Enable Main-Thread Hook in ", "启用主线程钩子于 "),
            new Entry("状态", "Mode & enable Main-Thread Hook first.", "模式并先启用主线程钩子。"),
            new Entry("状态", "Mode & scan live weapons first.", "模式并先扫描武器。"),

            // ---------------- 传送 / 复制 / 应用类提示（第二批）
            new Entry("提示", "Teleported to ", "已传送到 "),
            new Entry("提示", "Warped to ", "传送到 "),
            new Entry("提示", "Warped player to ", "玩家传送到 "),
            new Entry("提示", "Warped directly to ", "直接传送到 "),
            new Entry("提示", "Warped safely to ", "安全传送到 "),
            new Entry("提示", "Warped beside ", "传到旁边 "),
            new Entry("提示", "Auto-teleported to ", "自动传送到 "),
            new Entry("提示", "Teleport to ", "传送到 "),
            new Entry("提示", "Plotted GPS pin +", "标出GPS标记+"),
            new Entry("提示", "Plotted map pin at (", "标出地图标记("),
            new Entry("提示", "Target set to: ", "目标设为："),
            new Entry("提示", "Copied item 0x", "复制物品0x"),
            new Entry("提示", "Copied to ", "复制到 "),
            new Entry("提示", "Copied Single Part", "已复制部件"),
            new Entry("提示", "Copied Global IPv6", "复制全局IPv6"),
            new Entry("提示", "Copied LAN IPv4", "复制LAN IPv4"),
            new Entry("提示", "Deleted bookmark \"", "已删除书签\""),
            new Entry("提示", "Remove bookmark '", "移除书签'"),
            new Entry("提示", "Drop Waypoint At Landmark (", "在地标处放置航点("),
            new Entry("提示", "Detached component 0x", "已分离组件0x"),
            new Entry("提示", "Applied Outfit #", "已应用服装#"),
            new Entry("提示", "Applied LOD ", "应用LOD "),
            new Entry("提示", "Applied RGB(", "应用RGB("),
            new Entry("提示", "Applied Temperament (", "已应用性格("),
            new Entry("提示", "Painted vehicle: ", "喷涂载具："),
            new Entry("提示", "Saved spot to menyooStuff/", "存到menyooStuff/"),
            new Entry("提示", "Saved Teleport ", "存传送点 "),
            new Entry("提示", "Saved Spot #", "存地点#"),
            new Entry("提示", "Saved LOD ", "已存LOD "),
            new Entry("提示", "Stunt Map #", "特技图#"),
            new Entry("提示", "Metro Map #", "都会图#"),
            new Entry("提示", "World Prop #", "世界物#"),
            new Entry("提示", "Waypoint #", "航点#"),
            new Entry("提示", "Vice Outfit #", "罪恶服装#"),
            new Entry("提示", "Vice Ride #", "罪恶车#"),
            new Entry("提示", "Vice Spot #", "罪恶点#"),
            new Entry("提示", "Outfit Reroll #", "服装重随#"),
            new Entry("提示", "Part Set #", "部件组#"),
            new Entry("提示", "Weather ID #", "天气ID#"),
            new Entry("提示", "Vehicle Extra #", "载具附加#"),
            new Entry("提示", "Mod Slot 0x", "改装槽0x"),
            new Entry("提示", "3D Weapon Component [0x", "3D武器组件[0x"),
            new Entry("提示", "3D Component Detached", "3D组件已分离"),
            new Entry("提示", "Remove Last 3D Component (0x", "移除最后3D组件(0x"),
            new Entry("提示", "3D physical component", "3D实体组件"),
            new Entry("提示", "Equip Item First", "先装备物品"),
            new Entry("提示", "No Removable Parts", "无可移除部件"),
            new Entry("提示", "No Parts Copied", "未复制部件"),
            new Entry("提示", "No Saved Loadout", "无保存配装"),
            new Entry("提示", "No Saved Preset", "无保存预设"),
            new Entry("提示", "Choose '", "选择'"),
            new Entry("提示", "Saved Part Preset", "存部件预设"),
            new Entry("提示", "Saved Wardrobe Outfit", "已存衣橱服装"),
            new Entry("提示", "WardrobeOutfit Saved", "衣橱服装已存"),
            new Entry("提示", "Wardrobe Outfit #", "衣橱服装#"),
            new Entry("提示", "Click To Delete Outfit", "点击删除服装"),
            new Entry("提示", "Copy Single Part", "复制部件"),
            new Entry("提示", "Remove Part", "移除件"),
            new Entry("提示", "Removed Category", "已移除类别"),
            new Entry("提示", "Removed MetaPed category 0x", "已移除MetaPed类别0x"),
            new Entry("提示", "Removed Slot", "已移除槽"),
            new Entry("提示", "Removed from ", "已从移除 "),
            new Entry("提示", "Removed -$", "移除-$"),
            new Entry("提示", "Removed / ", "已移除/"),
            new Entry("提示", "Atomic 1-call removal across all 140 tattoo slots on ", "在所有140个纹身槽位上一次调用移除 "),
            new Entry("提示", "Remove Current Zone Tattoos (", "移除当前区域纹身("),
            new Entry("提示", "tattoos cleanly!", "纹身移除！"),
            new Entry("提示", "EntityAlpha restored visibility.", "实体透明度恢复可见。"),
            new Entry("提示", "SetEntityAlpha(0) active!", "SetEntityAlpha(0)生效"),
            new Entry("提示", "Detached all attached entities & cleared attach lock.", "已分离所有附着实体并清除附着锁。"),
            new Entry("提示", "Halted all active macro scripts cleanly.", "已干净停止所有活动宏脚本。"),

            // ---------------- 开关 / 状态标签（第二批）
            new Entry("状态", "Traffic Frozen", "交通冻结"),
            new Entry("状态", "Traffic Unfrozen", "交通已解冻"),
            new Entry("状态", "Peds Frozen", "Ped冻结"),
            new Entry("状态", "Peds Unfrozen", "Ped已解冻"),
            new Entry("状态", "Ghost Town ON", "鬼城 开"),
            new Entry("状态", "Traffic Disabled", "交通已禁用"),
            new Entry("状态", "Mayhem ON!", "混乱开"),
            new Entry("状态", "PED RIOT ON!", "暴动开！"),
            new Entry("状态", "BLACK HOLE ON!", "黑洞 开！"),
            new Entry("状态", "CAR-MAGEDDON!", "载具末日"),
            new Entry("状态", "WAVE 1 STARTED!", "第1波开始"),
            new Entry("状态", "3v3 Shootout!", "3v3枪战！"),
            new Entry("状态", "Summoned!", "召唤！"),
            new Entry("状态", "Skyfall!", "天降"),
            new Entry("状态", "Hands Up!", "举手！"),
            new Entry("状态", "Water Restored", "水面恢复"),
            new Entry("状态", "Vanilla Sky Restored", "原始天空恢复"),
            new Entry("状态", "Crime Heat Wiped", "热度已清除"),
            new Entry("状态", "Regional Heat", "区域热度"),
            new Entry("状态", "Clean Slate", "清白"),
            new Entry("状态", "Heat Shield", "热度盾"),
            new Entry("状态", "Metro PD remembers who you are.", "都会警局记得你是谁。"),
            new Entry("状态", "Street Randomized", "街头已随机"),
            new Entry("状态", "Randomized!", "已随机"),
            new Entry("状态", "Ammo Refilled", "弹药补满"),
            new Entry("状态", "Mod Removed", "已移除"),
            new Entry("状态", "Mod Installed", "改装已装"),
            new Entry("状态", "Engine Ignited!", "引擎点燃！"),
            new Entry("状态", "siren & beacon ON!", "警笛警灯开！"),
            new Entry("状态", "siren OFF.", "警笛关"),
            new Entry("状态", "Brake OFF.", "刹车关"),
            new Entry("状态", "Horn Boost OFF.", "喇叭加速关"),
            new Entry("状态", "Horn Boost ON", "喇叭开"),
            new Entry("状态", "Car Jump OFF.", "跳跃 关。"),
            new Entry("状态", "Mouse-Look OFF", "鼠视角关"),
            new Entry("状态", "Mouse-Look ON", "鼠视角开"),
            new Entry("状态", "Punch OFF", "拳击关"),
            new Entry("状态", "Punch disabled.", "拳击禁用。"),
            new Entry("状态", "Drunk Mode OFF", "醉酒关"),
            new Entry("状态", "Drunk Mode ON", "醉酒开"),
            new Entry("状态", "Sobered up cleanly.", "已清醒。"),
            new Entry("状态", "Staggered walking sway enabled!", "已启用踉跄摇摆！"),
            new Entry("状态", "Rock-solid stance enabled.", "已启用磐石站姿。"),
            new Entry("状态", "Ragdoll physics restored.", "布娃娃物理恢复。"),
            new Entry("状态", "Windshield physics restored.", "挡风玻璃物理恢复。"),
            new Entry("状态", "Normal reloading restored.", "正常换弹已恢复。"),
            new Entry("状态", "Restored normal damage multiplier.", "已恢复正常伤害倍率。"),
            new Entry("状态", "Restored normal ped hit reactions.", "已恢复正常Ped受击反应。"),
            new Entry("状态", "No Hit Reactions ON", "无受击反应 开"),
            new Entry("状态", "Unflinchable OFF", "不屈 关"),
            new Entry("状态", "Unflinchable ON", "不屈 开"),
            new Entry("状态", "Auto-Sprint OFF", "自动冲刺关"),
            new Entry("状态", "Auto-Sprint ON", "冲刺开"),
            new Entry("状态", "Triggerbot OFF", "扳机关"),
            new Entry("状态", "Triggerbot ON", "扳机开"),
            new Entry("状态", "Triggerbot disabled.", "自瞄扳机禁用"),
            new Entry("状态", "Car Launch Gun OFF", "载具发射枪关"),
            new Entry("状态", "Car Launch Gun ON", "载具枪开"),
            new Entry("状态", "Tranq Rounds OFF", "麻醉弹 关"),
            new Entry("状态", "Tranq Rounds ON", "麻醉弹 开"),
            new Entry("状态", "Bullet Time OFF", "子弹时间关"),
            new Entry("状态", "1.00x Real-Time", "1.00x 实时"),
            new Entry("状态", "Rainbow Vehicle Paint OFF.", "彩虹载具喷涂 关。"),
            new Entry("状态", "Rainbow Vehicle Paint ON", "彩虹载具喷涂 开"),
            new Entry("状态", "Physique Lock OFF", "体格锁定 关"),
            new Entry("状态", "Physique Lock ON", "体格锁定 开"),
            new Entry("状态", "Unlocked physique auto-reapply.", "已解锁体格自动重应用"),
            new Entry("状态", "World Strip OFF", "世界剥除关"),
            new Entry("状态", "World Strip ON", "剥除开"),
            new Entry("状态", "Outfits ON", "服装 开"),
            new Entry("状态", "Outfits OFF", "服装 关"),
            new Entry("状态", "FreeCam No-Clip OFF", "穿墙关"),
            new Entry("状态", "FreeCam No-Clip ON", "穿墙开"),
            new Entry("状态", "Max Lv. 5 Applied", "最高5级已用"),
            new Entry("状态", "Clean Ped", "清理Ped"),
            new Entry("状态", "Fresh Face", "新面孔"),
            new Entry("状态", "World clock resumed.", "时钟已恢复。"),
            new Entry("状态", "World clock paused.", "时钟已暂停。"),
            new Entry("状态", "Restored normal traffic & pedestrian density (1.00x).", "已恢复正常交通与行人密度(1.00x)。"),
            new Entry("状态", "Restored ped density to 1.00x.", "已恢复Ped密度到1.00x。"),
            new Entry("状态", "Restored traffic density to 1.00x.", "已恢复交通密度到1.00x。"),
            new Entry("状态", "Restored native vehicle camera auto-centering.", "已恢复原生载具镜头自动回中。"),
            new Entry("状态", "Restored original Chapter 1 vanilla cash limits.", "已恢复第一章原始现金上限。"),
            new Entry("状态", "Restored stock 0.00 ms bypass.", "已恢复原生0.00ms旁路。"),
            new Entry("状态", "Restored your active character model's exact vanilla walk style!", "已恢复当前角色模型的原始行走风格！"),
            new Entry("状态", "Restored WASD + Space/Ctrl + Shift defaults.", "已恢复WASD+空格/Ctrl+Shift默认。"),
            new Entry("状态", "Restored native third-person camera.", "已恢复原生第三人称镜头。"),
            new Entry("状态", "Live First-Person POV active (on foot & in vehicles)!", "第一人称已启用(步行与载具)！"),
            new Entry("状态", "Restored 1.00x Earth gravity (9.8 m/s^2).", "已恢复1.00x地球重力(9.8m/s²)。"),
            new Entry("状态", "Restored 1.00x real-time speed.", "已恢复1.00x实时速度。"),
            new Entry("状态", "Gravity & physics restored.", "重力与物理已恢复。"),
            new Entry("状态", "Restored original water quad heights and default ocean wave state!", "已恢复原始水面高度与默认海浪状态！"),
            new Entry("状态", "Replenished Health, Armor, Cores, Metabolism, Stamina & Special Ability!", "已补满生命、护甲、核心、代谢、体力与特殊能力！"),

            // ---------------- 操作提示（第二批）
            new Entry("提示", "Every shot ignites a live fire on impact!", "每发子弹命中都会点燃火焰！"),
            new Entry("提示", "Every shot triggers a live explosion on impact!", "每发子弹命中都会引发爆炸！"),
            new Entry("提示", "Live 30 Hz HSV shader cycle!", "30Hz HSV着色器循环！"),
            new Entry("提示", "vehicles are cycling neon RGB paint!", "载具正在循环霓虹RGB喷涂！"),
            new Entry("提示", "Hold E or L3 while driving to rocket boost!", "驾驶时按住E或L3进行火箭加速！"),
            new Entry("提示", "Hold W + Shift on foot for Metro Flash speed!", "步行按住W+Shift得闪电速度！"),
            new Entry("提示", "Press Space / X on foot for superhuman jump boost!", "步行时按空格/X获得超人跳跃！"),
            new Entry("提示", "Press LMB / E / L3 while driving!", "驾驶时按LMB/E/L3！"),
            new Entry("提示", "Hold X while driving for instant stop!", "驾驶时按住X立即停车！"),
            new Entry("提示", "Buckle up! Anti-eject & in-vehicle ragdoll protection active.", "系好安全带！防弹出与车内布娃娃保护启用"),
            new Entry("提示", "Tap Spacebar or Gamepad A/Cross while playing as an animal to leap!", "扮演动物时按空格或手柄A/叉跳跃！"),
            new Entry("提示", "jump hotkey disabled.", "跳跃热键禁用。"),
            new Entry("提示", "Randomizing nearby street pedestrian outfits & accessories cleanly!", "正在随机化附近街头行人的服装与配饰！"),
            new Entry("提示", "Replacing nearby ambient vehicles & street ", "正在替换附近环境载具与街头 "),
            new Entry("提示", "Swapping to a random loaded human ped + random wardrobe variation!", "正在换成随机已载入人类Ped+随机衣橱变体！"),
            new Entry("提示", "Restoring Original Skin", "恢复原始皮肤"),
            new Entry("提示", "Swapping back to your original ", "正在换回你的原始 "),
            new Entry("提示", "Streaming & becoming ", "流式载入变成 "),
            new Entry("提示", "Streaming & equipping ", "流式载入并装备 "),
            new Entry("提示", "Streaming & spawning ", "流式载入生成 "),
            new Entry("提示", "Streaming & playing [", "流式载入播放["),
            new Entry("提示", "Streaming & placing prop 0x", "流式载入放置道具0x"),
            new Entry("提示", "Streaming Donor Look...", "载入捐赠外观..."),
            new Entry("提示", "Streaming Prop", "载入道具"),
            new Entry("提示", "Vehicle Added", "载具已加"),
            new Entry("提示", "Added current/last vehicle to Spooner!", "已加当前载具到Spooner！"),
            new Entry("提示", "No MetaPed Look on Model", "无MetaPed外观"),
            new Entry("提示", "No live player ped pointer yet.", "尚无实时玩家ped指针。"),
            new Entry("提示", "No Vehicle", "无载具"),
            new Entry("提示", "No Friend ", "无好友 "),
            new Entry("提示", "No Active ", "无活动 "),
            new Entry("提示", "Detached ", "分离 "),
            new Entry("提示", "Holding ", "持有 "),
            new Entry("提示", "Taking ", "获取 "),

            // ---------------- 碎片（必须放在最后：整句已经改过的位置会被重叠保护跳过）
            new Entry("提示", " (saved).", "（存）"),
        };

        public const string PrefEnabled = "menyoo_hint_zh";

        public static bool Enabled(LauncherPrefs prefs)
        {
            return prefs == null || prefs.GetBool(PrefEnabled, true);
        }

        public static void SetEnabled(LauncherPrefs prefs, bool on)
        {
            if (prefs != null) prefs.SetBool(PrefEnabled, on);
        }

        // ---------------------------------------------------------------- 二进制补丁

        /// <summary>
        /// 汉化分三类，可以单独开、单独关、单独剔除：
        ///   Menu    = 菜单里硬编码的那几行（改键提示等）
        ///   Message = 屏幕通知 + 状态消息（加载完成、保存成功、已切换……）
        ///   Hint    = 操作提示（按键说明、屏幕底部的提示胶囊等）
        /// 以后官方把某一类补全了，只要把那一类关掉就行，不用整套重来。
        /// </summary>
        [Flags]
        public enum Zh
        {
            None = 0,
            Menu = 1,
            Message = 2,
            Hint = 4,
            All = Menu | Message | Hint
        }

        /// <summary>表里的 Group 归到哪一类。</summary>
        public static Zh CategoryOf(string group)
        {
            switch (group)
            {
                case "菜单": return Zh.Menu;
                case "状态":
                case "通知": return Zh.Message;
                default: return Zh.Hint;
            }
        }

        /// <summary>某一类在表里有多少条。</summary>
        public static int CountOf(Zh only)
        {
            int n = 0;
            foreach (Entry e in Table) if ((CategoryOf(e.Group) & only) != 0) n++;
            return n;
        }

        /// <summary>把 data 里所有硬编码英文提示原位等长换成中文，返回替换处数。</summary>
        public static int Patch(byte[] data, Action<string> log)
        {
            return Patch(data, log, Zh.All);
        }

        /// <summary>只汉化指定的那几类。</summary>
        public static int Patch(byte[] data, Action<string> log, Zh only)
        {
            if (data == null || only == Zh.None) return 0;

            var taken = new List<long>();   // 高 32 位 = 偏移，低 32 位 = 长度
            int sites = 0;

            foreach (Entry e in Table)
            {
                if ((CategoryOf(e.Group) & only) == 0) continue;
                byte[] needle = Encoding.UTF8.GetBytes(e.English);
                if (needle.Length == 0) continue;
                byte[] repl = MenyooPad.FitBytes(e.Chinese, needle.Length);

                int at = 0;
                while (true)
                {
                    int idx = MenyooPad.IndexOf(data, needle, at);
                    if (idx < 0) break;
                    at = idx + 1;
                    if (Overlaps(taken, idx, needle.Length)) continue;
                    Array.Copy(repl, 0, data, idx, needle.Length);
                    taken.Add(((long)idx << 32) | (uint)needle.Length);
                    sites++;
                }
            }

            if (log != null && sites > 0) log("游戏内汉化已替换 " + sites + " 处（" + Describe(only) + "）");
            return sites;
        }

        public static string Describe(Zh only)
        {
            var parts = new List<string>();
            if ((only & Zh.Menu) != 0) parts.Add("菜单");
            if ((only & Zh.Message) != 0) parts.Add("消息");
            if ((only & Zh.Hint) != 0) parts.Add("提示");
            return parts.Count == 0 ? "（都没开）" : string.Join(" / ", parts.ToArray());
        }

        /// <summary>data 里还剩多少处英文原文（未汉化时等于命中总数）。</summary>
        public static int CountEnglish(byte[] data)
        {
            return CountEnglish(data, Zh.All);
        }

        public static int CountEnglish(byte[] data, Zh only)
        {
            if (data == null || only == Zh.None) return 0;
            int n = 0;
            foreach (Entry e in Table)
            {
                if ((CategoryOf(e.Group) & only) == 0) continue;
                byte[] needle = Encoding.UTF8.GetBytes(e.English);
                int at = 0;
                while (true)
                {
                    int idx = MenyooPad.IndexOf(data, needle, at);
                    if (idx < 0) break;
                    at = idx + 1;
                    n++;
                }
            }
            return n;
        }

        /// <summary>提示汉化覆盖率：这张表里有多少条能在这个 dll 里找到原文。
        /// 上游改过某句英文时，那一条就找不到了，会列在 missing 里。</summary>
        public static int Coverage(byte[] data, out List<string> missing)
        {
            return Coverage(data, out missing, Zh.All);
        }

        public static int Coverage(byte[] data, out List<string> missing, Zh only)
        {
            missing = new List<string>();
            if (data == null || only == Zh.None) return 0;
            int hit = 0;
            foreach (Entry e in Table)
            {
                if ((CategoryOf(e.Group) & only) == 0) continue;
                byte[] needle = Encoding.UTF8.GetBytes(e.English);
                if (needle.Length == 0) continue;
                if (MenyooPad.IndexOf(data, needle, 0) >= 0) hit++;
                else missing.Add(e.Group + "：" + e.English);
            }
            return hit;
        }

        public static int TableCount { get { return Table.Length; } }

        /// <summary>data 里已经是中文的处数。</summary>
        public static int CountChinese(byte[] data)
        {
            if (data == null) return 0;
            int n = 0;
            foreach (Entry e in Table)
            {
                byte[] needle = Encoding.UTF8.GetBytes(e.English);
                if (needle.Length == 0) continue;
                byte[] repl = MenyooPad.FitBytes(e.Chinese, needle.Length);
                int at = 0;
                while (true)
                {
                    int idx = MenyooPad.IndexOf(data, repl, at);
                    if (idx < 0) break;
                    at = idx + 1;
                    n++;
                }
            }
            return n;
        }

        /// <summary>表本身的自检：中文放不下 / 英文重复 / 英文为空。</summary>
        public static List<string> Validate()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Entry e in Table)
            {
                if (string.IsNullOrEmpty(e.English))
                {
                    problems.Add("有一条英文是空的");
                    continue;
                }
                int en = Encoding.UTF8.GetByteCount(e.English);
                int zh = Encoding.UTF8.GetByteCount(e.Chinese ?? string.Empty);
                if (zh > en) problems.Add("中文比英文长（" + zh + " > " + en + "）：" + e.English);
                if (!seen.Add(e.English)) problems.Add("英文重复：" + e.English);
            }
            return problems;
        }

        private static bool Overlaps(List<long> taken, int offset, int length)
        {
            foreach (long t in taken)
            {
                int o = (int)(t >> 32);
                int l = (int)(t & 0xFFFFFFFF);
                if (offset < o + l && o < offset + length) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- 语言包里的组合键文字

        private const string ComboKey = "Keyboard toggle hotkey (Gamepad: RB/R1 + D-Pad Left)";

        private static readonly Regex ComboValueRx =
            new Regex("\"" + Regex.Escape(ComboKey) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);

        /// <summary>上游语言包里这一条的值（还原时写回去用）。</summary>
        private static readonly Dictionary<string, string> Original =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "en-US", "Keyboard toggle hotkey (Gamepad: RB/R1 + D-Pad Left)" },
                { "zh-CN", "键盘开关热键（手柄：RB/R1 + 方向键左）" },
                { "es-ES", "Tecla para abrir/cerrar (Mando: RB/R1 + Cruceta Izquierda)" },
                { "fr-FR", "Touche clavier de bascule (Manette : RB/R1 + D-Pad Gauche)" },
                { "pt-BR", "Tecla de alternância no teclado (Controle: RB/R1 + D-Pad Esquerda)" },
                { "tr-TR", "Klavye aç/kapat kısayolu (Gamepad: RB/R1 + D-Pad Sol)" },
            };

        /// <summary>
        /// 菜单里 Open Keybind 那一行的介绍文字走官方语言包（不在二进制里），
        /// 所以改了组合键必须把语言包里这一条的值一起改掉，否则菜单写的和实际生效的不一致。
        /// </summary>
        public static int SyncComboText(AppPaths paths, uint mask, Action<string> log)
        {
            return RewriteComboText(paths, code => Template(code, mask), log);
        }

        /// <summary>还原上游原版时把语言包里这一条写回上游原值。</summary>
        public static int RevertComboText(AppPaths paths, Action<string> log)
        {
            return RewriteComboText(paths, code =>
            {
                string original;
                return Original.TryGetValue(code, out original) ? original : null;
            }, log);
        }

        private static int RewriteComboText(AppPaths paths, Func<string, string> value, Action<string> log)
        {
            if (paths == null) return 0;
            string dir;
            try { dir = MenyooUpdate.LanguageDir(paths); }
            catch { return 0; }
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;

            int changed = 0;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                string code = Path.GetFileNameWithoutExtension(file);
                string want = value(code);
                if (string.IsNullOrEmpty(want)) continue;

                string text;
                try { text = File.ReadAllText(file, Encoding.UTF8); }
                catch { continue; }

                Match m = ComboValueRx.Match(text);
                if (!m.Success) continue;
                if (string.Equals(m.Groups[1].Value, want, StringComparison.Ordinal)) continue;

                string updated = text.Substring(0, m.Groups[1].Index) + want +
                                 text.Substring(m.Groups[1].Index + m.Groups[1].Length);
                try
                {
                    WriteKeepingBom(file, updated);
                    changed++;
                    if (log != null) log("语言包 " + code + " 里的组合键文字已同步为「" + want + "」");
                }
                catch (Exception ex)
                {
                    if (log != null) log("语言包 " + code + " 写不进去：" + ex.Message);
                }
            }
            return changed;
        }

        private static void WriteKeepingBom(string file, string text)
        {
            byte[] head = new byte[3];
            bool bom = false;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int n = fs.Read(head, 0, 3);
                bom = n == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
            }
            File.WriteAllText(file, text, new UTF8Encoding(bom));
        }

        private static string Template(string code, uint mask)
        {
            bool zh = string.Equals(code, "zh-CN", StringComparison.OrdinalIgnoreCase);
            string combo = zh ? ComboZh(mask) : ComboEn(mask);
            switch (code)
            {
                case "zh-CN": return "键盘开关热键（手柄：" + combo + "）";
                case "es-ES": return "Tecla para abrir/cerrar (Mando: " + combo + ")";
                case "fr-FR": return "Touche clavier de bascule (Manette : " + combo + ")";
                case "pt-BR": return "Tecla de alternância no teclado (Controle: " + combo + ")";
                case "tr-TR": return "Klavye aç/kapat kısayolu (Gamepad: " + combo + ")";
                default: return "Keyboard toggle hotkey (Gamepad: " + combo + ")";
            }
        }

        // 文字顺序：肩键在前、十字键其次，和上游写死的「RB/R1 + D-Pad Left」保持一致
        private static readonly uint[] TextOrder =
        {
            0x0800, 0x0400,                       // RB, LB
            0x0040, 0x0080, 0x0100, 0x0200,       // 十字键 上/下/左/右
            0x0004, 0x0008, 0x0010, 0x0020,       // A B X Y
            0x1000, 0x2000,                       // L3 R3
            0x0001, 0x0002,                       // Start Back
        };

        public static string ComboEn(uint mask)
        {
            var parts = new List<string>();
            foreach (uint bit in TextOrder)
            {
                if ((mask & bit) == 0) continue;
                switch (bit)
                {
                    case 0x0800: parts.Add("RB/R1"); break;
                    case 0x0400: parts.Add("LB/L1"); break;
                    default:
                        foreach (var b in MenyooPad.Buttons)
                            if (b.Bit == bit) { parts.Add(b.Name); break; }
                        break;
                }
            }
            return parts.Count == 0 ? "（未选择）" : string.Join(" + ", parts);
        }

        public static string ComboZh(uint mask)
        {
            var parts = new List<string>();
            foreach (uint bit in TextOrder)
            {
                if ((mask & bit) == 0) continue;
                switch (bit)
                {
                    case 0x0800: parts.Add("RB/R1"); break;
                    case 0x0400: parts.Add("LB/L1"); break;
                    case 0x0040: parts.Add("方向键上"); break;
                    case 0x0080: parts.Add("方向键下"); break;
                    case 0x0100: parts.Add("方向键左"); break;
                    case 0x0200: parts.Add("方向键右"); break;
                    default:
                        foreach (var b in MenyooPad.Buttons)
                            if (b.Bit == bit) { parts.Add(b.Name); break; }
                        break;
                }
            }
            return parts.Count == 0 ? "（未选择）" : string.Join(" + ", parts);
        }
    }
}
