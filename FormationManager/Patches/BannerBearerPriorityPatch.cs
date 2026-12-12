using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ComponentInterfaces;

namespace FormationManager.Patches
{
    [HarmonyPatch]
    internal static class BannerBearerPriorityPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.Method(AccessTools.TypeByName("SandBox.SandboxBattleBannerBearersModel"),
                nameof(BattleBannerBearersModel.GetAgentBannerBearingPriority));

        [HarmonyPostfix]
        private static void Postfix(Agent agent, ref int __result)
        {
            // Native zero priority excludes a candidate, and maximum priority retains a current bearer.
            if (__result <= 0 || __result == int.MaxValue ||
                Settings.Instance is not { ModEnabled: true, PreferLowestTierBannerBearers: true } settings ||
                agent.Mission.Mode != MissionMode.Deployment ||
                agent.Formation == null || agent.Character is not CharacterObject character ||
                !TroopControlScope.ShouldManage(agent, settings))
                return;

            __result = int.MaxValue - 1 - character.Tier;
        }
    }
}
