using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TroopClassifier;
using FormationManager.Patches;

namespace FormationManager.Data
{
    /// <summary>
    /// Resolves a troop's advanced plan, persistent explicit assignment, role default, or native
    /// formation default in that order. Explicit assignments may contain two slots
    /// so one roster stack can be split evenly before the player fine-tunes it in OOB.
    /// </summary>
    internal static class FormationAssignmentResolver
    {
        public static bool HasCustomDefaults(Settings? settings)
            => HasPlacementRules(settings) || ProfileManager.Battle?.ReinforcementProportions.Count > 0;

        private static bool HasPlacementRules(Settings? settings)
            => ProfileManager.ActiveConfiguration.HasPlacementAssignments(settings?.ShowAdvancedFormationEditor ?? true) ||
                (settings != null && (settings.UsePartyManagerRoleDefaults || settings.AutoReassignmentEnabled ||
                    settings.InfantryFormation != 1 || settings.ArcherFormation != 2 || settings.CavalryFormation != 3 ||
                    settings.HorseArcherRoleFormation != 4));

        /// <summary>
        /// Returns only formations explicitly active in the troop's plan. For a
        /// custom advanced plan this deliberately excludes its role/default
        /// fallback, which is used only when an individual reinforcement arrives
        /// without the OOB stack context.
        /// </summary>
        public static int[] GetActivePlanFormationIndices(BasicCharacterObject character, Settings? settings)
        {
            if (character == null)
                return Array.Empty<int>();

            var source = GetAssignmentSource(character, settings, out var deploymentPlan, out var explicitAssignments, out var roleAssignments);
            if (source == FormationAssignmentSource.AdvancedPerTroop)
            {
                if (deploymentPlan!.Mode == TroopDeploymentPlanMode.Even)
                    return deploymentPlan.FormationIndices.ToArray();

                return deploymentPlan.FormationTargets.Keys
                    .Concat(deploymentPlan.FormationWeights.Keys)
                    .Where(FormationPlanNormalizer.IsValidFormationIndex)
                    .Distinct()
                    .OrderBy(index => index)
                    .ToArray();
            }

            if (source == FormationAssignmentSource.PerTroop)
                return explicitAssignments;

            if (source == FormationAssignmentSource.Role)
                return roleAssignments;

            return Array.Empty<int>();
        }

        /// <summary>
        /// Returns the actual managed slots for card classification. Unlike an
        /// advanced custom plan's fallback, configured role/class defaults are a
        /// direct placement and are therefore included when no plan is active.
        /// </summary>
        public static int[] GetEffectiveFormationIndices(BasicCharacterObject character, Settings? settings)
        {
            int[] activeIndices = GetActivePlanFormationIndices(character, settings);
            return activeIndices.Length > 0 ? activeIndices : new[] { GetDefaultFormationIndex(character, settings) };
        }

        /// <summary>Compatibility alias for callers that need effective slots.</summary>
        public static int[] GetFormationIndices(BasicCharacterObject character, Settings? settings)
            => GetEffectiveFormationIndices(character, settings);

        public static int ResolveFormationIndex(Agent? agent, BasicCharacterObject character, Settings? settings, int? unassignedFormationIndex = null)
        {
            if (agent != null && ProfileManager.Battle != null && TroopControlScope.ShouldManage(agent, settings!))
            {
                int? observed = OobProfileSession.ResolveReinforcementOverride(agent);
                if (observed.HasValue) return observed.Value;
            }
            var source = GetAssignmentSource(character, settings, out var deploymentPlan, out _, out _, agent);
            if (source == FormationAssignmentSource.AdvancedPerTroop && deploymentPlan!.Mode == TroopDeploymentPlanMode.Custom)
            {
                GetCustomPlanEntries(deploymentPlan, out var targets, out var weights);
                var currentCounts = GetCurrentTroopFormationCounts(agent, character);
                return FormationPlanAllocator.SelectReinforcementFormationIndex(
                    targets,
                    weights,
                    currentCounts,
                    GetDefaultFormationIndex(agent, character, settings));
            }

            if (TryGetEvenSplitTargets(character, out int[] evenTargets, settings, agent))
            {
                if (agent == null)
                    return evenTargets[0];
                var liveCounts = GetCurrentTroopFormationCounts(agent, character, source == FormationAssignmentSource.Role);
                return FormationPlanAllocator.SelectReinforcementFormationIndex(new Dictionary<int, int>(), evenTargets.ToDictionary(i => i, _ => 1), liveCounts, evenTargets[0]);
            }

            if (source == FormationAssignmentSource.Role) return GetDefaultFormationIndex(agent, character, settings);

            int[] formationIndices = GetActivePlanFormationIndices(character, settings);
            if (formationIndices.Length == 0)
                return unassignedFormationIndex ?? GetDefaultFormationIndex(agent, character, settings);

            if (formationIndices.Length == 1 || agent == null)
                return formationIndices[0];

            int agentIndex = agent.Index;
            if (agentIndex == int.MinValue)
                agentIndex = 0;

            return formationIndices[Math.Abs(agentIndex) % formationIndices.Length];
        }

        public static int GetDefaultFormationIndex(BasicCharacterObject character, Settings? settings)
            => GetDefaultFormationIndex(null, character, settings);

        public static AssignmentResolution ResolveWithSource(Agent? agent, BasicCharacterObject character, Settings? settings)
        {
            if (agent != null && settings != null && TroopControlScope.ShouldManage(agent, settings))
            {
                int? observed = OobProfileSession.ResolveReinforcementOverride(agent);
                if (observed.HasValue)
                    return new AssignmentResolution(AssignmentRuleSource.ManualDeploymentOverride, "Temporary manual OOB proportions", observed.Value);
            }
            var role = agent != null && settings?.UseSpawnedEquipmentClassification == true ? OobProfileSession.RoleOf(agent) : TroopRoleClassifier.Classify(character);
            var source = ProfileCoverage.Resolve(ProfileManager.ActiveConfiguration, new ProfileTroopCoverage
            {
                TroopId = character.StringId, NativeFormation = GetVanillaFormationIndex(character.DefaultFormationClass), PossibleRoles = new[] { role.ToString() }
            }, ProfileManager.Battle?.Configuration.Rules ?? ProfileManager.CaptureRules());
            return new AssignmentResolution(source.Source, source.Detail, ResolveFormationIndex(agent, character, settings));
        }

        public static int GetDefaultFormationIndex(Agent? agent, BasicCharacterObject character, Settings? settings)
        {
            if (character == null)
                return 0;
            if (!HasPlacementRules(settings))
                return GetVanillaFormationIndex(character.DefaultFormationClass);

            if (TryGetConfiguredDefaultFormationIndex(agent, character, settings, out int formationIndex))
                return formationIndex;

            return GetVanillaFormationIndex(character.DefaultFormationClass);
        }

        public static int GetAssignedCountForFormation(BasicCharacterObject character, int troopCount, int formationIndex, Settings? settings)
        {
            return GetAllocatedFormationCounts(character, troopCount, settings)
                .TryGetValue(formationIndex, out int assignedCount)
                ? assignedCount
                : 0;
        }

        public static bool TryGetEvenSplitTargets(BasicCharacterObject character, out int[] formationIndices, Settings? settings = null, Agent? agent = null)
        {
            formationIndices = Array.Empty<int>();
            if (character == null)
                return false;

            var source = GetAssignmentSource(character, settings, out var deploymentPlan, out var legacyAssignments, out var roleAssignments, agent);
            if (source == FormationAssignmentSource.AdvancedPerTroop)
            {
                if (deploymentPlan!.Mode == TroopDeploymentPlanMode.Even)
                {
                    formationIndices = deploymentPlan.FormationIndices.ToArray();
                    return formationIndices.Length >= 2;
                }

                // A custom advanced troop plan outranks all legacy and role splits.
                return false;
            }

            if (source == FormationAssignmentSource.PerTroop)
            {
                if (legacyAssignments.Length >= 2)
                {
                    formationIndices = legacyAssignments;
                    return true;
                }

                // A single explicit troop assignment also suppresses lower-priority role splits.
                return false;
            }

            if (source != FormationAssignmentSource.Role || roleAssignments.Length < 2)
                return false;

            formationIndices = roleAssignments;
            return true;
        }

        /// <summary>
        /// Exposes the target-filled portion of a custom plan to the OOB planner so
        /// it can balance weighted rounding across equivalent odd-sized stacks.
        /// </summary>
        public static bool TryGetWeightedCustomSurplus(
            BasicCharacterObject character,
            int troopCount,
            out Dictionary<int, int> targets,
            out Dictionary<int, int> weights,
            out int surplus,
            Settings? settings = null)
        {
            targets = new Dictionary<int, int>();
            weights = new Dictionary<int, int>();
            surplus = 0;
            if (character == null || !AdvancedPlansEnabled(settings) || !FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out var plan) ||
                plan!.Mode != TroopDeploymentPlanMode.Custom)
                return false;

            foreach (var pair in plan.FormationTargets.Where(pair => pair.Key >= 0 && pair.Key <= 7 && pair.Value > 0))
                targets[pair.Key] = pair.Value;
            foreach (var pair in plan.FormationWeights.Where(pair => pair.Key >= 0 && pair.Key <= 7 && pair.Value > 0))
                weights[pair.Key] = pair.Value;

            int targetTotal = targets.Values.Sum();
            surplus = troopCount - targetTotal;
            return surplus > 0 && weights.Count > 0;
        }

        public static Dictionary<int, int> GetAllocatedFormationCounts(
            BasicCharacterObject character,
            int troopCount,
            Settings? settings,
            IFormationRemainderStrategy? remainderStrategy = null)
        {
            var allocation = new Dictionary<int, int>();
            if (character == null || troopCount <= 0)
                return allocation;

            var source = GetAssignmentSource(character, settings, out var deploymentPlan, out var explicitAssignments, out _);
            if (source == FormationAssignmentSource.AdvancedPerTroop && deploymentPlan!.Mode == TroopDeploymentPlanMode.Custom)
            {
                return FormationPlanAllocator.AllocateCustom(
                    deploymentPlan,
                    troopCount,
                    GetDefaultFormationIndex(character, settings),
                    settings?.PrioritizeWeightsInSmallStacks ?? false,
                    remainderStrategy);
            }

            if (TryGetEvenSplitTargets(character, out int[] evenTargets, settings))
            {
                return FormationPlanAllocator.AllocateEvenly(evenTargets, troopCount, remainderStrategy);
            }

            if (source == FormationAssignmentSource.PerTroop && explicitAssignments.Length == 1)
            {
                allocation[explicitAssignments[0]] = troopCount;
                return allocation;
            }

            allocation[GetDefaultFormationIndex(character, settings)] = troopCount;
            return allocation;
        }

        public static Dictionary<int, int> GetAllocatedCustomPlanCounts(
            BasicCharacterObject character,
            int troopCount,
            IReadOnlyDictionary<int, int> targets,
            IReadOnlyDictionary<int, int> weights,
            Settings? settings)
        {
            var allocation = new Dictionary<int, int>();
            if (character == null || troopCount <= 0)
                return allocation;

            var plan = TroopDeploymentPlan.CreateCustom();
            foreach (var pair in targets)
                plan.FormationTargets[pair.Key] = pair.Value;
            foreach (var pair in weights)
                plan.FormationWeights[pair.Key] = pair.Value;
            return FormationPlanAllocator.AllocateCustom(
                plan,
                troopCount,
                GetDefaultFormationIndex(character, settings),
                settings?.PrioritizeWeightsInSmallStacks ?? false);
        }

        private static bool AdvancedPlansEnabled(Settings? settings)
            => settings?.ShowAdvancedFormationEditor ?? Settings.Instance?.ShowAdvancedFormationEditor ?? true;

        private static FormationAssignmentSource GetAssignmentSource(
            BasicCharacterObject character,
            Settings? settings,
            out TroopDeploymentPlan? deploymentPlan,
            out int[] explicitAssignments,
            out int[] roleAssignments,
            Agent? agent = null)
        {
            deploymentPlan = null;
            if (AdvancedPlansEnabled(settings))
                FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out deploymentPlan);

            explicitAssignments = FormationAssignmentStore.GetAssignments(character.StringId);
            bool hasHigherPrioritySource = deploymentPlan != null || explicitAssignments.Length > 0;
            roleAssignments = hasHigherPrioritySource
                ? Array.Empty<int>()
                : FormationAssignmentStore.GetRoleAssignments(agent != null && settings?.UseSpawnedEquipmentClassification == true ? OobProfileSession.RoleOf(agent) : TroopRoleClassifier.Classify(character));
            return FormationAssignmentPrecedence.Select(deploymentPlan != null, explicitAssignments.Length > 0, roleAssignments.Length > 0);
        }

        private static void GetCustomPlanEntries(
            TroopDeploymentPlan plan,
            out Dictionary<int, int> targets,
            out Dictionary<int, int> weights)
        {
            targets = plan.FormationTargets
                .Where(pair => FormationPlanNormalizer.IsValidFormationIndex(pair.Key) && pair.Value > 0)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            weights = plan.FormationWeights
                .Where(pair => FormationPlanNormalizer.IsValidFormationIndex(pair.Key) && pair.Value > 0)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        }

        private static Dictionary<int, int> GetCurrentTroopFormationCounts(Agent? reinforcement, BasicCharacterObject character, bool sameRoleOnly = false)
        {
            var counts = new Dictionary<int, int>();
            var team = reinforcement?.Team;
            if (team == null || character == null)
                return counts;

            foreach (Agent activeAgent in team.ActiveAgents)
            {
                if ((ReferenceEquals(activeAgent, reinforcement) || (reinforcement != null && activeAgent.Index == reinforcement.Index)) ||
                    Settings.Instance == null || !Patches.TroopControlScope.ShouldManage(activeAgent, Settings.Instance) ||
                    activeAgent.Character == null ||
                    !string.Equals(activeAgent.Character.StringId, character.StringId, StringComparison.Ordinal) ||
                    activeAgent.Formation == null || !FormationPlanNormalizer.IsValidFormationIndex(activeAgent.Formation.Index))
                    continue;

                if (sameRoleOnly && Settings.Instance.UseSpawnedEquipmentClassification && reinforcement != null && OobProfileSession.RoleOf(activeAgent) != OobProfileSession.RoleOf(reinforcement)) continue;

                int index = activeAgent.Formation.Index;
                counts[index] = counts.TryGetValue(index, out int existing) ? existing + 1 : 1;
            }

            return counts;
        }

        private static bool HasConfiguredDefaultFormations(Settings? settings)
        {
            if (settings == null)
                return false;

            if (settings.UsePartyManagerRoleDefaults)
                return TroopRoleCatalog.All.Any(role =>
                    IsValidConfiguredFormation(TroopRoleCatalog.GetConfiguredFormation(role, settings)));

            return IsValidConfiguredFormation(settings.InfantryFormation) ||
                   IsValidConfiguredFormation(settings.ArcherFormation) ||
                   IsValidConfiguredFormation(settings.CavalryFormation);
        }

        internal static bool UsesAgentRoleDefaults(BasicCharacterObject character, Settings? settings)
        {
            if (character == null || settings?.UseSpawnedEquipmentClassification != true)
                return false;
            if ((AdvancedPlansEnabled(settings) && FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out _)) || FormationAssignmentStore.GetAssignments(character.StringId).Length > 0)
                return false;
            return settings.UsePartyManagerRoleDefaults || FormationAssignmentStore.HasAnyRoleAssignments;
        }

        private static bool TryGetConfiguredDefaultFormationIndex(Agent? agent, BasicCharacterObject character, Settings? settings, out int formationIndex)
        {
            formationIndex = 0;
            if (settings == null)
                return false;

            TroopRole role = settings.UseSpawnedEquipmentClassification && agent != null
                ? OobProfileSession.RoleOf(agent)
                : TroopRoleClassifier.Classify(character);
            int[] roleAssignments = FormationAssignmentStore.GetRoleAssignments(role);
            if (roleAssignments.Length > 0)
            {
                formationIndex = roleAssignments[0];
                return true;
            }

            int configuredFormation = settings.UsePartyManagerRoleDefaults
                ? GetRoleFormation(role, settings)
                : GetNativeClassFormation(character.DefaultFormationClass, settings);
            if (!IsValidConfiguredFormation(configuredFormation))
                return false;

            formationIndex = configuredFormation - 1;
            return true;
        }

        private static bool IsValidConfiguredFormation(int configuredFormation)
            => configuredFormation >= 1 && configuredFormation <= 8;

        private static int GetVanillaFormationIndex(FormationClass formationClass)
        {
            switch (formationClass)
            {
                case FormationClass.Ranged:
                    return 1;
                case FormationClass.Cavalry:
                case FormationClass.LightCavalry:
                case FormationClass.HeavyCavalry:
                    return 2;
                case FormationClass.HorseArcher:
                    return 3;
                default:
                    return 0;
            }
        }

        private static int GetRoleFormation(TroopRole role, Settings settings)
            => TroopRoleCatalog.GetConfiguredFormation(role, settings);

        private static int GetNativeClassFormation(FormationClass formationClass, Settings? settings)
        {
            switch (formationClass)
            {
                case FormationClass.Ranged:
                    return settings?.ArcherFormation ?? 0;
                case FormationClass.HorseArcher:
                    return settings?.HorseArcherRoleFormation ?? 4;
                case FormationClass.Cavalry:
                case FormationClass.LightCavalry:
                case FormationClass.HeavyCavalry:
                    return settings?.CavalryFormation ?? 0;
                default:
                    return settings?.InfantryFormation ?? 0;
            }
        }

        public static int ToFormationIndex(int configuredFormation)
        {
            if (configuredFormation < 1)
                return 0;

            if (configuredFormation > 8)
                return 7;

            return configuredFormation - 1;
        }
    }
}
