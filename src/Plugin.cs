using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using WK_huoyan1231COMLib;

namespace WK_UnlimitBackPack
{
    // ====================================================================
    //  WK_UnlimitBackPack — White Knuckle 无限背包 Mod
    //
    //  游戏内背包（bagItems）本身没有硬性数量上限，物品都能存进去；
    //  真正的“软限制”是 *负重（encumbrance）* 系统：
    //    - Inventory.GetUnencumberanceAmount() 决定“无负担容量”
    //      （默认 unencumberedItems = 5，按物品重量计算）
    //    - 当 GetInventoryWeight() 超过该值后，encumberance 会被压低到 0.1~1，
    //      进而在 ENT_Player 中降低移动速度（* GetEncumberance()）与跳跃高度 —— 即“减益效果”。
    //
    //  本 Mod 的做法：
    //    1. 让 GetUnencumberanceAmount() 始终返回一个极大值，使重量永远不超标，
    //       从而彻底移除负重减益 —— 实现“无限背包容量”（仍可继续存放任意物品，且不再有惩罚）。
    //    2. 在 Mod 加载时通过 WK_huoyan1231COMLib 的 LeaderboardManager
    //       关闭本局排行榜成绩上传（并在每局开始时重新确认）。
    // ====================================================================
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    // 依赖 COMLib：BepInEx 会保证它在 ourselves 之前加载，
    // 这样 COMLib 的 Plugin.Logger 已初始化，调用其 API 不会空引用。
    [BepInDependency("huoyan1231.whiteknuckle.comlib", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        internal static new ManualLogSource Logger = null!;

        /// <summary>“无负担容量”被替换成的极大值（单位：重量）。远大于任何实际负重，等效于无限背包。</summary>
        internal const float UnlimitedCapacity = 1E+09f;

        internal static ConfigEntry<bool> EnableUnlimitedBackpack = null!;
        internal static ConfigEntry<bool> DisableLeaderboardOnLoad = null!;

        private void Awake()
        {
            Logger = base.Logger;

            EnableUnlimitedBackpack = Config.Bind(
                "General",
                "EnableUnlimitedBackpack",
                true,
                "When true, the backpack encumbrance soft-limit is removed so you can carry unlimited items with no movement/jump debuff."
            );

            DisableLeaderboardOnLoad = Config.Bind(
                "General",
                "DisableLeaderboardOnLoad",
                true,
                "When true, this mod asks WK_huoyan1231COMLib to disable leaderboard score upload while it is loaded."
            );

            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            harmony.PatchAll();

            Logger.LogInfo($"[{MyPluginInfo.PLUGIN_NAME}] v{MyPluginInfo.PLUGIN_VERSION} loaded. UnlimitedBackpack={EnableUnlimitedBackpack.Value}, DisableLeaderboard={DisableLeaderboardOnLoad.Value}");

            // 按用户要求：Mod 被加载时即通过 COMLib 关闭排行榜成绩上传。
            if (DisableLeaderboardOnLoad.Value)
            {
                DisableLeaderboardsForThisRun();
            }
        }

        /// <summary>
        /// 通过 WK_huoyan1231COMLib 的公共 API 关闭本局排行榜上传。
        /// 防御性 try/catch：COMLib 为硬依赖，理论上一定存在，但避免意外抛错导致本 Mod 崩溃。
        /// </summary>
        internal static void DisableLeaderboardsForThisRun()
        {
            try
            {
                LeaderboardManager.DisableForThisRun(MyPluginInfo.PLUGIN_GUID);
                Logger.LogInfo($"[{MyPluginInfo.PLUGIN_NAME}] Requested leaderboard disable via COMLib.");
            }
            catch (System.Exception ex)
            {
                Logger.LogWarning($"[{MyPluginInfo.PLUGIN_NAME}] Failed to disable leaderboard via COMLib: {ex.Message}");
            }
        }
    }

    // ====================================================================
    // Patch 1: Inventory.GetUnencumberanceAmount — Prefix
    //   把“无负担容量”直接替换成极大值，使物品总重量永远不超标，
    //   从而 encumberance 恒为 1（无减益），实现无限背包。
    // ====================================================================
    [HarmonyPatch(typeof(Inventory), "GetUnencumberanceAmount")]
    internal static class Patch_UnlimitBackpack
    {
        static bool Prefix(ref float __result)
        {
            if (Plugin.EnableUnlimitedBackpack.Value)
            {
                __result = Plugin.UnlimitedCapacity;
                return false; // 跳过原方法，直接返回极大值
            }
            return true; // 未启用则保持原版逻辑
        }
    }

    // ====================================================================
    // Patch 2: M_Gamemode.StartFreshGamemode — Postfix
    //   COMLib 会在每局结束（M_Gamemode.Finish）时重置排行榜禁用状态，
    //   因此在每局开始时重新申请禁用，保证任意一局都不会上传成绩。
    // ====================================================================
    [HarmonyPatch(typeof(M_Gamemode), "StartFreshGamemode")]
    internal static class Patch_DisableLeaderboardOnRunStart
    {
        static void Postfix()
        {
            if (Plugin.DisableLeaderboardOnLoad.Value)
            {
                Plugin.DisableLeaderboardsForThisRun();
            }
        }
    }
}
