using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.Core;

namespace FormationManager.Patches
{
    internal static class MissionGuards
    {
        // Native role, not team side, clan membership, or AI delegation. Never grant command here.
        public static bool HasFullPlayerCommand(Mission? mission)
            => IsSupportedRegularBattleMission(mission) && mission!.PlayerTeam.IsPlayerGeneral;

        public static bool CanAttachMissionBehavior(Mission? mission)
        {
            if (mission == null)
                return false;

            return mission.CombatType == Mission.MissionCombatType.Combat
                && IsBattleOrDeploymentStartup(mission.Mode);
        }

        public static bool IsSupportedRegularBattleMission(Mission? mission)
        {
            if (mission == null)
                return false;

            return mission.CombatType == Mission.MissionCombatType.Combat
                && IsBattleOrDeployment(mission.Mode)
                && mission.PlayerTeam != null
                && HasSupportedRegularBattleBehavior(mission);
        }

        public static bool IsCurrentMissionSupported()
        {
            return IsSupportedRegularBattleMission(Mission.Current);
        }

        /// <summary>
        /// Mid-battle reassignment must not run while the native deployment UI is
        /// still assigning agents. Moving an agent at that point can invalidate
        /// the deployment selection, especially when the configured destination
        /// formation is currently empty.
        /// </summary>
        public static bool IsCurrentBattleMission()
        {
            var mission = Mission.Current;
            return IsSupportedRegularBattleMission(mission)
                && mission!.Mode == MissionMode.Battle;
        }

        private static bool IsBattleOrDeploymentStartup(MissionMode mode)
        {
            return mode == MissionMode.StartUp
                || mode == MissionMode.Deployment
                || mode == MissionMode.Battle;
        }

        private static bool IsBattleOrDeployment(MissionMode mode)
        {
            return mode == MissionMode.Deployment
                || mode == MissionMode.Battle;
        }

        internal static bool HasRegularBattleDeploymentHandler(Mission mission)
        {
            // HasMissionBehavior<T> also matches derived handlers, including the siege handler.
            foreach (var behavior in mission.MissionBehaviors)
                if (behavior.GetType() == typeof(BattleDeploymentHandler))
                    return true;

            return false;
        }

        private static bool HasSupportedRegularBattleBehavior(Mission mission)
        {
            return HasRegularBattleDeploymentHandler(mission) ||
                mission.GetMissionBehavior<MissionTroopReassignmentBehavior>()?.CompletedRegularBattleDeployment == true;
        }
    }
}
