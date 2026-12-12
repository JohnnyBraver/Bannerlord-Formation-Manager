using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FormationManager.Data
{
    /// <summary>Placement settings only. UI and safety preferences are never profile data.</summary>
    public sealed class FormationRuleSettings
    {
        public Dictionary<string, int> Values { get; set; } = new();

        public static readonly IReadOnlyDictionary<string, int> Defaults = new Dictionary<string, int>
        {
            ["UsePartyManagerRoleDefaults"] = 0, ["UseSpawnedEquipmentClassification"] = 1,
            ["LightInfantryFormation"] = 1, ["ShieldInfantryFormation"] = 1,
            ["ShockInfantryFormation"] = 1, ["PikeInfantryFormation"] = 1,
            ["SkirmisherFormation"] = 1, ["SpearInfantryFormation"] = 1,
            ["FootArcherFormation"] = 2, ["CrossbowmanFormation"] = 2,
            ["MeleeCavalryRoleFormation"] = 3, ["LancerFormation"] = 3, ["HorseArcherRoleFormation"] = 4,
            ["SlingerFormation"] = 1,
            ["MountedCrossbowmanFormation"] = 4,
            ["MountedSlingerFormation"] = 4,
            ["MountedSkirmisherFormation"] = 3, ["AutoReassignmentEnabled"] = 0,
            ["UseTroopRoleDefaultsForMountChanges"] = 0, ["HorseArcherRemountFormation"] = 4,
            ["InfantryFormation"] = 1, ["ArcherFormation"] = 2, ["CavalryFormation"] = 3,
            ["BacklineFormation"] = 8, ["MountedBacklineFormation"] = 8,
            ["BacklineReassignmentEnabled"] = 0, ["MountChangeReassignmentEnabled"] = 0, ["OutOfAmmoReassignmentEnabled"] = 0, ["PrioritizeWeightsInSmallStacks"] = 0,
            ["ShowAdvancedFormationEditor"] = 1
        };

        public T Get<T>(string name)
        {
            int value = Values.TryGetValue(name, out int stored) ? stored : name switch
            {
                "HorseArcherRemountFormation" => Get<int>("HorseArcherRoleFormation"),
                "MountChangeReassignmentEnabled" => Get<int>("AutoReassignmentEnabled"),
                "OutOfAmmoReassignmentEnabled" => Get<bool>("AutoReassignmentEnabled") && Get<bool>("BacklineReassignmentEnabled") ? 1 : 0,
                _ => Defaults[name]
            };
            if (name == "LancerFormation" && value == 0) value = Defaults[name];
            if (typeof(T) == typeof(bool)) return (T)(object)(value != 0);
            return (T)(object)value;
        }

        public void Set<T>(string name, T value)
        {
            int number = Convert.ToInt32(value);
            if (number == Defaults[name]) Values.Remove(name);
            else Values[name] = number;
        }

        public bool IsCustom(string name) => Defaults.TryGetValue(name, out var defaultValue) && Get<int>(name) != defaultValue;

        public FormationRuleSettings Clone() => new() { Values = new Dictionary<string, int>(Values) };
    }

    public class RoleAssignment
    {
        public int PrimaryFormation { get; set; } = -1;
        public int SecondaryFormation { get; set; } = -1;
        public List<int>? FormationIndices { get; set; }
        public int SplitSize { get; set; }
        public bool SplitEnabled { get; set; }
    }

    public sealed class ProfileConfiguration
    {
        public Dictionary<string, int> Assignments { get; set; } = new();
        public Dictionary<string, int> SecondaryAssignments { get; set; } = new();
        public Dictionary<string, TroopDeploymentPlan> DeploymentPlans { get; set; } = new();
        public Dictionary<string, TroopDeploymentPlan> ArchivedDeploymentPlans { get; set; } = new();
        public Dictionary<string, TroopDeploymentPlan> PausedDeploymentPlans { get; set; } = new();
        public Dictionary<string, RoleAssignment> RoleAssignments { get; set; } = new();
        public Dictionary<string, RoleAssignment> ArchivedRoleAssignments { get; set; } = new();
        public FormationRuleSettings Rules { get; set; } = new();

        public ProfileConfiguration Clone() => JsonConvert.DeserializeObject<ProfileConfiguration>(JsonConvert.SerializeObject(this))!;

        internal void ClearDeploymentPlan(string troopId)
        {
            if (DeploymentPlans.TryGetValue(troopId, out var plan))
            {
                ArchivedDeploymentPlans[troopId] = plan;
                DeploymentPlans.Remove(troopId);
            }
        }

        [JsonIgnore]
        public bool HasPlacementRules => HasPlacementAssignments(Rules.Get<bool>("ShowAdvancedFormationEditor")) ||
            Rules.Get<bool>("UsePartyManagerRoleDefaults") || Rules.Get<bool>("MountChangeReassignmentEnabled") || Rules.Get<bool>("OutOfAmmoReassignmentEnabled") ||
            Rules.IsCustom("InfantryFormation") || Rules.IsCustom("ArcherFormation") || Rules.IsCustom("CavalryFormation") ||
            Rules.IsCustom("HorseArcherRemountFormation");

        internal bool HasPlacementAssignments(bool advancedPlansEnabled) => Assignments.Count > 0 || SecondaryAssignments.Count > 0 ||
            (advancedPlansEnabled && DeploymentPlans.Count > 0) ||
            RoleAssignments.Values.Any(r => r.FormationIndices?.Any(FormationPlanNormalizer.IsValidFormationIndex) == true ||
                FormationPlanNormalizer.IsValidFormationIndex(r.PrimaryFormation) || FormationPlanNormalizer.IsValidFormationIndex(r.SecondaryFormation));

        public string Fingerprint(bool includeRules = true)
        {
            // Restore history is preserved on disk but is not an active formation edit.
            var plans = DeploymentPlans.ToDictionary(pair => pair.Key, pair =>
            {
                var plan = FormationPlanNormalizer.Clone(pair.Value);
                FormationPlanNormalizer.Normalize(plan);
                return new
                {
                    plan.Mode,
                    Slots = plan.Mode == TroopDeploymentPlanMode.Even ? plan.FormationIndices.Distinct().OrderBy(i => i).ToArray() : Array.Empty<int>(),
                    Targets = plan.Mode == TroopDeploymentPlanMode.Custom ? plan.FormationTargets.Where(p => p.Value > 0).ToDictionary(p => p.Key, p => p.Value) : new Dictionary<int, int>(),
                    Weights = plan.Mode == TroopDeploymentPlanMode.Custom ? plan.FormationWeights.Where(p => p.Value > 0).ToDictionary(p => p.Key, p => p.Value) : new Dictionary<int, int>()
                };
            });
            var roles = RoleAssignments.ToDictionary(pair => pair.Key, pair => new
            {
                Slots = RoleSlots(pair.Value),
                SplitEnabled = pair.Value.SplitEnabled || pair.Value.SplitSize > 0 || RoleSlots(pair.Value).Length > 0
            });
            var ruleValues = new Dictionary<string, int>();
            if (includeRules)
            {
                foreach (string key in FormationRuleSettings.Defaults.Keys) ruleValues[key] = Rules.Get<int>(key);
                foreach (var pair in Rules.Values) ruleValues[pair.Key] = pair.Value;
            }
            var token = JObject.FromObject(new
            {
                Assignments, SecondaryAssignments, DeploymentPlans = plans, RoleAssignments = roles,
                Rules = ruleValues
            });
            return Canonical(token).ToString(Formatting.None);
        }

        internal static JToken Canonical(JToken token)
        {
            if (token is JObject obj)
                return new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                    .Select(p => new JProperty(p.Name, Canonical(p.Value))));
            if (token is JArray array) return new JArray(array.Select(Canonical));
            return token.DeepClone();
        }

        [JsonIgnore] public bool IsBlank => Fingerprint() == new ProfileConfiguration().Fingerprint();

        internal static int[] RoleSlots(RoleAssignment role)
            => (role.FormationIndices != null && role.FormationIndices.Count > 0 ? role.FormationIndices : new List<int> { role.PrimaryFormation, role.SecondaryFormation })
                .Where(FormationPlanNormalizer.IsValidFormationIndex).Distinct().OrderBy(i => i).ToArray();
    }

    public sealed class ProfileSnapshot
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        public int Revision { get; set; } = 1;
        public ProfileConfiguration Configuration { get; set; } = new();
    }

    public sealed class CampaignProfileState
    {
        // Older campaign rules remain stored so they can be loaded as an MCM preset.
        public bool UsesInstallWideRules { get; set; }
        public string? ProfileId { get; set; }
        public string LoadedName { get; set; } = "Blank";
        public int LoadedRevision { get; set; }
        public ProfileConfiguration LoadedSnapshot { get; set; } = new();
        public ProfileConfiguration Working { get; set; } = new();
        // A null pending value means an intentional Clear, not a missing draft.
        public Dictionary<string, TroopDeploymentPlan?> PendingPlans { get; set; } = new();
        public Dictionary<string, RoleAssignment?> PendingRoles { get; set; } = new();

        public ProfileConfiguration Candidate()
        {
            var result = Working.Clone();
            foreach (var pair in PendingPlans)
            {
                if (pair.Value == null)
                    result.ClearDeploymentPlan(pair.Key);
                else
                {
                    result.DeploymentPlans[pair.Key] = FormationPlanNormalizer.Clone(pair.Value);
                    result.ArchivedDeploymentPlans.Remove(pair.Key);
                    result.PausedDeploymentPlans.Remove(pair.Key);
                }
            }
            ApplyPendingRoles(result);
            return result;
        }

        internal void ApplyPendingRoles(ProfileConfiguration configuration)
        {
            if (PendingRoles.Count == 0) return;

            var previous = configuration.RoleAssignments;
            var next = new Dictionary<string, RoleAssignment>(previous);
            foreach (var pair in PendingRoles)
            {
                if (pair.Value == null) next.Remove(pair.Key);
                else next[pair.Key] = JsonConvert.DeserializeObject<RoleAssignment>(JsonConvert.SerializeObject(pair.Value))!;
            }

            if (next.Count == 0 && previous.Count > 0)
                configuration.ArchivedRoleAssignments = previous;
            else if (next.Count > 0)
                configuration.ArchivedRoleAssignments.Clear();

            configuration.RoleAssignments = next;
        }

        [JsonIgnore] public bool HasLocalEdits => Candidate().Fingerprint(includeRules: false) != LoadedSnapshot.Fingerprint(includeRules: false);

        [JsonIgnore] public bool HasWorkingEditsWithoutName =>
            ProfileId == null && Working.Fingerprint(includeRules: false) != LoadedSnapshot.Fingerprint(includeRules: false);
    }

    public sealed class ProfileDatabase
    {
        public int SchemaVersion { get; set; } = 1;
        public Dictionary<string, ProfileSnapshot> Profiles { get; set; } = new();
        public Dictionary<string, CampaignProfileState> Campaigns { get; set; } = new();
        public Dictionary<string, string> SaveSlotAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ImportedLegacyFiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class ProfileDiff
    {
        public static IReadOnlyList<string> Describe(ProfileConfiguration before, ProfileConfiguration after, bool includeRules = true, Func<string, string?>? troopName = null, bool showResultOnly = false)
        {
            var rows = new List<string>();
            var troopIds = before.Assignments.Keys.Concat(before.SecondaryAssignments.Keys).Concat(before.DeploymentPlans.Keys)
                .Concat(after.Assignments.Keys).Concat(after.SecondaryAssignments.Keys).Concat(after.DeploymentPlans.Keys)
                .Distinct().OrderBy(id => id, StringComparer.Ordinal);
            foreach (string id in troopIds)
            {
                string oldPlan = TroopDescription(before, id), newPlan = TroopDescription(after, id);
                if (oldPlan == newPlan) continue;
                string label = troopName?.Invoke(id) ?? L.Text("{=fm_diff_troop}Troop {ID}", ("ID", id));
                rows.Add(DescribeChange(label, oldPlan, newPlan, showResultOnly));
            }
            foreach (string role in before.RoleAssignments.Keys.Concat(after.RoleAssignments.Keys).Distinct().OrderBy(id => id))
            {
                string oldRule = RoleDescription(before, role), newRule = RoleDescription(after, role);
                if (oldRule == newRule) continue;
                string label = L.Text("{=fm_diff_role}Role {ROLE}", ("ROLE", ProfileText.Label(role)));
                rows.Add(DescribeChange(label, oldRule, newRule, showResultOnly));
            }
            foreach (string key in includeRules ? FormationRuleSettings.Defaults.Keys : Array.Empty<string>())
            {
                int oldValue = before.Rules.Get<int>(key), newValue = after.Rules.Get<int>(key);
                if (oldValue != newValue) rows.Add(DescribeChange(ProfileText.Label(key), ProfileText.Value(key, oldValue), ProfileText.Value(key, newValue), showResultOnly));
            }
            return rows;
        }

        private static string DescribeChange(string label, string oldValue, string newValue, bool showResultOnly) => showResultOnly
            ? L.Text("{=fm_diff_result}{LABEL}: {NEW}", ("LABEL", label), ("NEW", newValue))
            : L.Text("{=fm_diff_change}{LABEL}: {OLD} → {NEW}", ("LABEL", label), ("OLD", oldValue), ("NEW", newValue));

        private static string TroopDescription(ProfileConfiguration config, string id)
        {
            if (config.DeploymentPlans.TryGetValue(id, out var plan))
            {
                if (plan.Mode == TroopDeploymentPlanMode.Even) return L.Text("{=fm_diff_even}even split {FORMATIONS}", ("FORMATIONS", string.Join(", ", plan.FormationIndices.OrderBy(i => i).Select(ProfileText.Formation))));
                return L.Text("{=fm_diff_targets_weights}targets {TARGETS}; weights {WEIGHTS}", ("TARGETS", Counts(plan.FormationTargets)), ("WEIGHTS", Counts(plan.FormationWeights)));
            }
            var slots = new List<string>();
            if (config.Assignments.TryGetValue(id, out int primary)) slots.Add(ProfileText.Formation(primary));
            if (config.SecondaryAssignments.TryGetValue(id, out int secondary)) slots.Add(ProfileText.Formation(secondary));
            return slots.Count == 0 ? L.Text("{=fm_diff_role_defaults}role/default rules") : string.Join(" / ", slots);
        }

        private static string RoleDescription(ProfileConfiguration config, string role)
        {
            if (!config.RoleAssignments.TryGetValue(role, out var rule)) return L.Text("{=fm_diff_default}default");
            var slots = rule.FormationIndices ?? new List<int> { rule.PrimaryFormation, rule.SecondaryFormation };
            return L.Text("{=fm_diff_formations}formations {FORMATIONS}", ("FORMATIONS", string.Join(", ", slots.Where(FormationPlanNormalizer.IsValidFormationIndex).Distinct().OrderBy(i => i).Select(ProfileText.Formation))));
        }

        private static string Counts(Dictionary<int, int> counts) => string.Join(", ", counts.Where(p => p.Value > 0).OrderBy(p => p.Key).Select(p => $"{ProfileText.Formation(p.Key)}: {p.Value}"));
    }

    public static class ProfileText
    {
        public static string Formation(int index) => index >= 0 && index < 8 ? new[] { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" }[index] : L.Text("{=fm_invalid_formation}Invalid formation");
        public static string Label(string key) => key switch
        {
            "ModEnabled" => L.Text("{=fm_mcm_mod_enabled}Enable Formation Manager"),
            "UsePartyManagerRoleDefaults" => L.Text("{=fm_rule_troop_role_defaults}Troop role defaults"),
            "UseSpawnedEquipmentClassification" => L.Text("{=fm_mcm_use_spawned_equipment_classification}Classify Each Soldier by Battle Equipment"),
            "LockManagedOobSliders" => L.Text("{=fm_mcm_lock_managed_oob_sliders}Lock Order of Battle Weight Sliders"),
            "PreferLowestTierBannerBearers" => L.Text("{=fm_mcm_prefer_lowest_tier_banner_bearers}Prefer Lowest-Tier Banner Bearers"),
            "LightInfantryFormation" => L.Text("{=fm_mcm_light_infantry_formation}Light Infantry Formation"),
            "ShieldInfantryFormation" => L.Text("{=fm_mcm_shield_infantry_formation}Shield Infantry Formation"),
            "ShockInfantryFormation" => L.Text("{=fm_mcm_shock_infantry_formation}Shock Infantry Formation"),
            "SpearInfantryFormation" => L.Text("{=fm_mcm_spear_infantry_formation}Spear Infantry Formation"),
            "PikeInfantryFormation" => L.Text("{=fm_mcm_pike_infantry_formation}Pike Infantry Formation"),
            "SkirmisherFormation" => L.Text("{=fm_mcm_skirmisher_formation}Foot Skirmisher Formation"),
            "FootArcherFormation" => L.Text("{=fm_mcm_foot_archer_formation}Foot Archer Formation"),
            "CrossbowmanFormation" => L.Text("{=fm_mcm_crossbowman_formation}Crossbowman Formation"),
            "MeleeCavalryRoleFormation" => L.Text("{=fm_mcm_melee_cavalry_role_formation}Melee Cavalry Formation"),
            "MountedSkirmisherFormation" => L.Text("{=fm_mcm_lancer_formation}Lancer Formation"),
            "HorseArcherRoleFormation" => L.Text("{=fm_mcm_horse_archer_role_formation}Horse Archer Formation"),
            "InfantryFormation" => L.Text("{=fm_mcm_infantry_formation}Infantry Formation"),
            "ArcherFormation" => L.Text("{=fm_mcm_archer_formation}Foot Ranged Formation"),
            "CavalryFormation" => L.Text("{=fm_mcm_cavalry_formation}Cavalry Formation"),
            "HorseArcherRemountFormation" => L.Text("{=fm_mcm_horse_archer_remount_formation}Horse Archer Formation"),
            "MountChangeReassignmentEnabled" => L.Text("{=fm_mcm_mount_change_reassignment_enabled}Reassign Troops When Mounts Change"),
            "UseTroopRoleDefaultsForMountChanges" => L.Text("{=fm_mcm_use_troop_role_defaults_for_mount_changes}Use Role Defaults for Mount Changes"),
            "OutOfAmmoReassignmentEnabled" => L.Text("{=fm_mcm_out_of_ammo_reassignment_enabled}Send Out-of-Ammo Troops to the Backline"),
            "BacklineFormation" => L.Text("{=fm_mcm_backline_formation}Foot Backline Formation"),
            "MountedBacklineFormation" => L.Text("{=fm_mcm_mounted_backline_formation}Mounted Backline Formation"),
            "ShowAdvancedFormationEditor" => L.Text("{=fm_mcm_show_advanced_formation_editor}Use Saved Advanced Troop Plans"),
            "AutosaveAdvancedFormationPlans" => L.Text("{=fm_mcm_autosave_advanced_formation_plans}Apply Troop and Role Plan Edits Automatically"),
            "PrioritizeWeightsInSmallStacks" => L.Text("{=fm_mcm_prioritize_weights_in_small_stacks}Split Proportionally When Troops Are Scarce"),
            "ShowProfileSaveWarnings" => L.Text("{=fm_mcm_show_profile_save_warnings}Warn Before Overwriting Shared Profiles"),
            "LightInfantry" => L.Text("{=fm_label_light_infantry}Light infantry"),
            "ShieldInfantry" => L.Text("{=fm_label_shield_infantry}Shield infantry"),
            "ShockInfantry" => L.Text("{=fm_label_shock_infantry}Shock infantry"),
            "SpearInfantry" => L.Text("{=fm_label_spear_infantry}Spear infantry"),
            "PikeInfantry" => L.Text("{=fm_label_pike_infantry}Pike infantry"),
            "Skirmisher" => L.Text("{=fm_label_foot_skirmisher}Foot skirmisher"),
            "FootArcher" => L.Text("{=fm_label_foot_archer}Foot archer"),
            "Crossbowman" => L.Text("{=fm_label_crossbowman}Crossbowman"),
            "MeleeCavalry" => L.Text("{=fm_label_melee_cavalry}Melee cavalry"),
            "Lancer" => L.Text("{=fm_label_lancer}Lancer"),
            "MountedSkirmisher" => L.Text("{=fm_label_mounted_skirmisher}Mounted skirmisher"),
            "HorseArcher" => L.Text("{=fm_label_horse_archer}Horse archer"),
            "Slinger" => L.Text("{=fm_role_slinger}Slinger"),
            "MountedSlinger" => L.Text("{=fm_role_mounted_slinger}Mounted slinger"),
            "MountedCrossbowman" => L.Text("{=fm_role_mounted_crossbowman}Mounted crossbowman"),
            _ => System.Text.RegularExpressions.Regex.Replace(key.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ")
        };
        public static string Value(string key, int value)
        {
            if (key.EndsWith("Formation", StringComparison.Ordinal))
                return Formation(value - 1);
            return value == 0 ? L.Text("{=fm_value_off}Off") : value == 1 ? L.Text("{=fm_value_on}On") : L.Text("{=fm_invalid_value}Invalid value");
        }
        public static string Summary(ProfileConfiguration config, bool includeRules = true)
        {
            int troopPlans = config.Assignments.Keys.Concat(config.SecondaryAssignments.Keys).Concat(config.DeploymentPlans.Keys).Distinct().Count();
            int roleRules = config.RoleAssignments.Count;
            int ruleChanges = config.Rules.Values.Count(p => !FormationRuleSettings.Defaults.ContainsKey(p.Key) || config.Rules.IsCustom(p.Key));
            return includeRules
                ? L.Text("{=fm_profile_summary_rules}{PLANS} troop plans · {ROLES} role rules · {SETTINGS} changed settings", ("PLANS", troopPlans), ("ROLES", roleRules), ("SETTINGS", ruleChanges))
                : L.Text("{=fm_profile_summary}{PLANS} troop plans · {ROLES} role rules", ("PLANS", troopPlans), ("ROLES", roleRules));
        }

        public static string ImportedDescription => L.Text("{=fm_profile_imported_legacy}Imported from older per-character settings. The original campaign is unknown.");
    }
}
