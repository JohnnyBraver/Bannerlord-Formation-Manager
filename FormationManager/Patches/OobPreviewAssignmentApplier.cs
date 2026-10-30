using System;
using FormationManager.Data;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FormationManager.Patches
{
    /// <summary>Reapplies exact agents after native OOB class-pool distribution.</summary>
    internal static class OobPreviewAssignmentApplier
    {
        public static void Apply(Team team, OobFormationLayout layout, Settings settings, string stage)
        {
            int rejected = 0;
            foreach (var agent in team.ActiveAgents)
            {
                var character = agent.Character;
                if (character == null || !TroopControlScope.ShouldManage(agent, settings))
                    continue;
                int assignedIndex = layout.GetFormationIndex(agent, character, settings);
                if (assignedIndex is < 0 or > 7) { rejected++; continue; }

                var targetFormation = team.GetFormation((FormationClass)assignedIndex);
                if (targetFormation == null || targetFormation.Team != team) { rejected++; continue; }
                if (agent.Formation == targetFormation) continue;

                try
                {
                    agent.Formation = targetFormation;
                    Logger.Log($"[OobPreviewAssignmentApplier] Applied {stage}: {character.StringId} -> formation {assignedIndex + 1} (Name: {character.Name})");
                }
                catch (Exception ex)
                {
                    rejected++;
                    Logger.Log($"[OobPreviewAssignmentApplier] Could not apply {stage} for {character.StringId}: {ex.GetType().Name}: {ex.Message}");
                }
            }
            if (rejected > 0) throw new InvalidOperationException($"Bannerlord rejected {rejected} troop assignments during {stage}.");
        }
    }
}
