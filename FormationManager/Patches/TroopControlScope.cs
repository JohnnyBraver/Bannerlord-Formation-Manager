using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FormationManager.Patches
{
    /// <summary>
    /// Regular troops in an army the player natively commands in full. Team side
    /// or clan membership alone never authorizes formation management.
    /// </summary>
    internal static class TroopControlScope
    {
        public static bool IsEligibleTroop(BasicCharacterObject? character)
            => character != null && !(character is CharacterObject campaignCharacter && campaignCharacter.HeroObject != null);

        public static bool ShouldManage(Agent? agent, Settings settings)
        {
            if (agent == null || !agent.IsHuman || agent.IsMount || agent.IsMainAgent || !IsEligibleTroop(agent.Character))
                return false;

            if (agent.Team == null || !agent.Team.IsPlayerTeam || !MissionGuards.HasFullPlayerCommand(agent.Mission))
                return false;
            return true;
        }

    }
}
