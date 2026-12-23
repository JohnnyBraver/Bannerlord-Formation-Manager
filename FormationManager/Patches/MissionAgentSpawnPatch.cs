using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using FormationManager.Data;

namespace FormationManager.Patches
{
    /// <summary>
    /// Postfix patch on Mission.SpawnTroop.
    /// After an agent is spawned, move it to its explicit assignment or role default.
    /// This fires for both initial spawns (including OOB preview setup) and reinforcement waves.
    /// </summary>
    [HarmonyPatch(typeof(Mission), "SpawnTroop")]
    internal static class MissionAgentSpawnPatch
    {
        [HarmonyPostfix]
        private static void Postfix(
            Mission __instance,
            IAgentOriginBase troopOrigin,
            bool isPlayerSide,
            bool isReinforcement,
            Agent __result)
        {
            if (__result == null)
                return;

            if (__result.IsMainAgent)
                return;

            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled)
                return;

            if (!MissionGuards.HasFullPlayerCommand(__instance)) return;
            ProfileManager.EnsureBattle(__instance);

            if (!isPlayerSide || !TroopControlScope.ShouldManage(__result, settings))
                return;

            __instance.GetMissionBehavior<MissionTroopReassignmentBehavior>()?.TrackSpawn(__result);
            if (isReinforcement)
                Logger.Log($"[BattleEvent] Reinforcement {MissionTroopReassignmentBehavior.Describe(__result)} mounted={__result.HasMount}.");

            if (!FormationAssignmentResolver.HasCustomDefaults(settings))
                return;

            var character = troopOrigin.Troop;
            if (character == null)
                return;

            var assignment = FormationAssignmentResolver.ResolveWithSource(__result, character, settings);
            int assignedIndex = assignment.FormationIndex!.Value;
            if (assignedIndex < 0 || assignedIndex > 7)
                return;

            var team = __instance.PlayerTeam;
            if (team == null)
                return;

            var formation = team.GetFormation((FormationClass)assignedIndex);
            if (formation == null || formation.Team != team || __result.Formation == formation)
                return;

            try
            {
                string before = MissionTroopReassignmentBehavior.Describe(__result);
                __result.Formation = formation;
                Logger.Log($"[MissionAgentSpawnPatch] Assigned {before} to formation {assignedIndex + 1} (source: {assignment.Source}, reinforcement: {isReinforcement}).");
            }
            catch (System.Exception ex)
            {
                Logger.Log($"[MissionAgentSpawnPatch] Could not move {character.StringId} to formation {assignedIndex + 1}: {ex}");
            }
        }
    }
}
