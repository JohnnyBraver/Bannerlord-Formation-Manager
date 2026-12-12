using System;
using System.Collections.Generic;
using System.Linq;

namespace FormationManager.Data
{
    public enum AssignmentRuleSource { NativeFallback, TroopAssignment, AdvancedPlan, RolePlan, WeaponRoleSetting, NativeClassSetting, ManualDeploymentOverride }

    public sealed class AssignmentResolution
    {
        public AssignmentRuleSource Source { get; }
        public string Detail { get; }
        public int? FormationIndex { get; }
        public bool IsCovered => Source != AssignmentRuleSource.NativeFallback;
        public AssignmentResolution(AssignmentRuleSource source, string detail, int? formationIndex = null) { Source = source; Detail = detail; FormationIndex = formationIndex; }
    }

    public sealed class ProfileTroopCoverage
    {
        public string TroopId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Count { get; set; }
        public int NativeFormation { get; set; }
        public string[] PossibleRoles { get; set; } = Array.Empty<string>();
    }

    public static class ProfileCoverage
    {
        public static readonly IReadOnlyDictionary<string, string> RoleSettings = new Dictionary<string, string>
        {
            ["LightInfantry"] = "LightInfantryFormation", ["ShieldInfantry"] = "ShieldInfantryFormation",
            ["ShockInfantry"] = "ShockInfantryFormation", ["PikeInfantry"] = "PikeInfantryFormation",
            ["SpearInfantry"] = "SpearInfantryFormation", ["Skirmisher"] = "SkirmisherFormation",
            ["FootArcher"] = "FootArcherFormation", ["Slinger"] = "SlingerFormation",
            ["Crossbowman"] = "CrossbowmanFormation", ["MountedCrossbowman"] = "MountedCrossbowmanFormation",
            ["MountedSlinger"] = "MountedSlingerFormation",
            ["MeleeCavalry"] = "MeleeCavalryRoleFormation", ["Lancer"] = "LancerFormation", ["HorseArcher"] = "HorseArcherRoleFormation",
            ["MountedSkirmisher"] = "MountedSkirmisherFormation"
        };

        public static AssignmentResolution Resolve(ProfileConfiguration config, ProfileTroopCoverage troop, FormationRuleSettings? rules = null)
        {
            rules ??= config.Rules;
            if (rules.Get<bool>("ShowAdvancedFormationEditor") && config.DeploymentPlans.TryGetValue(troop.TroopId, out var plan) && plan.IsValid())
                return new AssignmentResolution(AssignmentRuleSource.AdvancedPlan, L.Text("{=fm_report_advanced_troop_plan}Advanced troop plan"));
            if ((config.Assignments.TryGetValue(troop.TroopId, out int slot) && FormationPlanNormalizer.IsValidFormationIndex(slot)) ||
                (config.SecondaryAssignments.TryGetValue(troop.TroopId, out slot) && FormationPlanNormalizer.IsValidFormationIndex(slot)))
                return new AssignmentResolution(AssignmentRuleSource.TroopAssignment, L.Text("{=fm_report_explicit_troop_assignment}Explicit troop assignment"));
            foreach (string role in troop.PossibleRoles)
            {
                if (config.RoleAssignments.TryGetValue(role, out var assignment))
                {
                    var slots = assignment.FormationIndices ?? new List<int> { assignment.PrimaryFormation, assignment.SecondaryFormation };
                    if (slots.Any(FormationPlanNormalizer.IsValidFormationIndex))
                        return new AssignmentResolution(AssignmentRuleSource.RolePlan, L.Text("{=fm_report_role}{ROLE} rule", ("ROLE", ProfileText.Label(role))));
                }
                if (rules.Get<bool>("UsePartyManagerRoleDefaults") && RoleSettings.TryGetValue(role, out var setting))
                {
                    int target = rules.Get<int>(setting);
                    if (target >= 1 && target <= 8 && (rules.IsCustom(setting) || target - 1 != troop.NativeFormation))
                        return new AssignmentResolution(AssignmentRuleSource.WeaponRoleSetting, L.Text("{=fm_report_weapon_role}{ROLE} weapon/role setting", ("ROLE", ProfileText.Label(role))));
                }
            }
            if (!rules.Get<bool>("UsePartyManagerRoleDefaults"))
            {
                string setting = troop.NativeFormation == 1 ? "ArcherFormation" : troop.NativeFormation == 2 ? "CavalryFormation" :
                    troop.NativeFormation == 3 ? "HorseArcherRemountFormation" : "InfantryFormation";
                int target = rules.Get<int>(setting);
                if (rules.IsCustom(setting) && target >= 1 && target <= 8)
                    return new AssignmentResolution(AssignmentRuleSource.NativeClassSetting, L.Text("{=fm_report_custom_native_class_placement}Custom native-class placement"));
            }
            return new AssignmentResolution(AssignmentRuleSource.NativeFallback, L.Text("{=fm_report_will_use_default_placement}Will use default placement"));
        }
    }

    public enum ProfileReportCategory { CannotLoad, RulesNotApplied, UnavailableTroops, DefaultPlacement }

    public sealed class ProfileReportEntry
    {
        public ProfileReportCategory Category { get; }
        public string Text { get; }
        public int? TroopCount { get; }
        public ProfileReportEntry(ProfileReportCategory category, string text, int? troopCount = null) { Category = category; Text = text; TroopCount = troopCount; }
    }

    public sealed class ProfileLoadReport
    {
        public List<ProfileReportEntry> Entries { get; } = new();
        public IReadOnlyList<string> Messages => Entries.Select(e => e.Text).ToArray();
        public bool CanApply => Entries.All(e => e.Category != ProfileReportCategory.CannotLoad);
        private void Add(ProfileReportCategory category, string text) => Entries.Add(new ProfileReportEntry(category, text));

        public static ProfileLoadReport Create(ProfileConfiguration config, IEnumerable<ProfileTroopCoverage> troops, Func<string, bool>? definitionExists = null, Func<string, string?>? nameOf = null, bool includeBlankPlacement = false)
        {
            var report = new ProfileLoadReport();
            string TroopName(string id) => nameOf?.Invoke(id) ?? ProfileText.Label(id);
            if (config.IsBlank && !includeBlankPlacement) return report;
            foreach (var pair in config.Assignments.Concat(config.SecondaryAssignments))
                if (!FormationPlanNormalizer.IsValidFormationIndex(pair.Value)) report.Invalid(L.Text("{=fm_report_choose_formation}{TROOP}: choose a formation from I to VIII.", ("TROOP", TroopName(pair.Key))));
            foreach (var pair in config.DeploymentPlans)
            {
                var plan = pair.Value;
                if (!Enum.IsDefined(typeof(TroopDeploymentPlanMode), plan.Mode) || !plan.IsValid() || plan.FormationTargets.Concat(plan.FormationWeights).Any(p => !FormationPlanNormalizer.IsValidFormationIndex(p.Key) || p.Value < 0) ||
                    plan.FormationIndices.Any(i => !FormationPlanNormalizer.IsValidFormationIndex(i)))
                    report.Invalid(L.Text("{=fm_report_invalid_plan}{TROOP}: the advanced plan has invalid or missing formation targets or weights.", ("TROOP", TroopName(pair.Key))));
            }
            foreach (var pair in config.Rules.Values)
            {
                if (!FormationRuleSettings.Defaults.ContainsKey(pair.Key)) { report.Add(ProfileReportCategory.RulesNotApplied, L.Text("{=fm_report_unavailable_setting}Unavailable rule setting: {SETTING}", ("SETTING", ProfileText.Label(pair.Key)))); continue; }
                bool slot = pair.Key.EndsWith("Formation", StringComparison.Ordinal);
                int value = config.Rules.Get<int>(pair.Key);
                if (slot ? value < 1 || value > 8 : value < 0 || value > 1)
                    report.Invalid(L.Text("{=fm_report_invalid_setting}Invalid value for {SETTING}", ("SETTING", ProfileText.Label(pair.Key))));
            }
            foreach (var pair in config.RoleAssignments)
            {
                if (!ProfileCoverage.RoleSettings.ContainsKey(pair.Key)) { report.Add(ProfileReportCategory.RulesNotApplied, L.Text("{=fm_report_unavailable_role}Unavailable role: {ROLE}", ("ROLE", ProfileText.Label(pair.Key)))); continue; }
                if (pair.Value.FormationIndices?.Any(i => !FormationPlanNormalizer.IsValidFormationIndex(i)) == true)
                    report.Invalid(L.Text("{=fm_report_choose_role_formation}{ROLE}: choose formations from I to VIII.", ("ROLE", ProfileText.Label(pair.Key))));
                if ((pair.Value.PrimaryFormation != -1 && !FormationPlanNormalizer.IsValidFormationIndex(pair.Value.PrimaryFormation)) ||
                    (pair.Value.SecondaryFormation != -1 && !FormationPlanNormalizer.IsValidFormationIndex(pair.Value.SecondaryFormation)))
                    report.Invalid(L.Text("{=fm_report_invalid_role_formation}{ROLE}: a saved formation is outside I to VIII.", ("ROLE", ProfileText.Label(pair.Key))));
            }
            bool advancedOff = !config.Rules.Get<bool>("ShowAdvancedFormationEditor");
            bool rolesOff = !config.Rules.Get<bool>("UsePartyManagerRoleDefaults") && ProfileCoverage.RoleSettings.Values.Any(config.Rules.IsCustom);
            if (advancedOff && (config.DeploymentPlans.Count > 0 || config.PausedDeploymentPlans.Count > 0))
                report.Add(ProfileReportCategory.RulesNotApplied, L.Text("{=fm_report_advanced_plans_are_disabled_saved}Advanced plans are disabled. Saved advanced plans will not be applied."));
            if (rolesOff) report.Add(ProfileReportCategory.RulesNotApplied, L.Text("{=fm_report_custom_weapon_and_role_defaults}Custom weapon and role defaults are disabled for deployment. Troop assignments and role plans still apply."));
            foreach (var troop in troops.OrderBy(t => t.Name, StringComparer.CurrentCulture))
            {
                if (advancedOff && (config.DeploymentPlans.ContainsKey(troop.TroopId) || config.PausedDeploymentPlans.ContainsKey(troop.TroopId))) continue;
                if (rolesOff && troop.PossibleRoles.Any(role => ProfileCoverage.RoleSettings.TryGetValue(role, out var key) && config.Rules.IsCustom(key))) continue;
                if (!ProfileCoverage.Resolve(config, troop).IsCovered)
                    report.Entries.Add(new ProfileReportEntry(ProfileReportCategory.DefaultPlacement, troop.Name, troop.Count));
            }
            if (definitionExists != null)
                foreach (string id in config.Assignments.Keys.Concat(config.SecondaryAssignments.Keys).Concat(config.DeploymentPlans.Keys).Distinct().OrderBy(id => id))
                    if (!definitionExists(id)) report.Add(ProfileReportCategory.UnavailableTroops, L.Text("{=fm_report_unavailable_troop}Troop no longer available: {TROOP}. Its saved assignment is kept.", ("TROOP", ProfileText.Label(id))));
            return report;
        }

        private void Invalid(string message) => Add(ProfileReportCategory.CannotLoad, message);
    }
}
