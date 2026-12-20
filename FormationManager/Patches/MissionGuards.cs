using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.Core;

namespace FormationManager.Patches
{
    internal static class MissionGuards
    {
        // Native role, not team side, clan membership, or AI delegation. Never grant command here.
        public static bool HasFullPlayerCommand(Mission? mission)
            => IsSupportedBattleMission(mission) && mission!.PlayerTeam.IsPlayerGeneral;

        public static bool CanAttachMissionBehavior(Mission? mission)
        {
            if (mission == null)
                return false;

            return mission.CombatType == Mission.MissionCombatType.Combat
                && IsBattleOrDeploymentStartup(mission.Mode);
        }

        public static bool IsSupportedBattleMission(Mission? mission)
        {
            if (mission == null)
                return false;

            return mission.CombatType == Mission.MissionCombatType.Combat
                && IsBattleOrDeployment(mission.Mode)
                && mission.PlayerTeam != null
                && HasSupportedBattleBehavior(mission);
        }

        public static bool IsCurrentMissionSupported()
        {
            return IsSupportedBattleMission(Mission.Current);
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
            return IsSupportedBattleMission(mission)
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

        internal static bool HasSupportedDeploymentHandler(Mission mission)
        {
            foreach (var behavior in mission.MissionBehaviors)
                if (behavior.GetType() == typeof(BattleDeploymentHandler) ||
                    behavior.GetType() == typeof(SiegeDeploymentHandler))
                    return true;

            return false;
        }

        private static bool HasSupportedBattleBehavior(Mission mission)
        {
            return HasSupportedDeploymentHandler(mission) ||
                mission.GetMissionBehavior<MissionTroopReassignmentBehavior>()?.CompletedSupportedDeployment == true;
        }
    }
}
