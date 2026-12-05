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
        public static IReadOnlyList<string> Describe(ProfileConfiguration before, ProfileConfiguration after, bool includeRules = true)
        {
            var rows = new List<string>();
            var troopIds = before.Assignments.Keys.Concat(before.SecondaryAssignments.Keys).Concat(before.DeploymentPlans.Keys)
                .Concat(after.Assignments.Keys).Concat(after.SecondaryAssignments.Keys).Concat(after.DeploymentPlans.Keys)
                .Distinct().OrderBy(id => id, StringComparer.Ordinal);
            foreach (string id in troopIds)
            {
                string oldPlan = TroopDescription(before, id), newPlan = TroopDescription(after, id);
                if (oldPlan != newPlan) rows.Add($"Troop {id}: {oldPlan} → {newPlan}");
            }
            foreach (string role in before.RoleAssignments.Keys.Concat(after.RoleAssignments.Keys).Distinct().OrderBy(id => id))
            {
                string oldRule = RoleDescription(before, role), newRule = RoleDescription(after, role);
                if (oldRule != newRule) rows.Add($"Role {ProfileText.Label(role)}: {oldRule} → {newRule}");
            }
            foreach (string key in includeRules ? FormationRuleSettings.Defaults.Keys : Array.Empty<string>())
            {
                int oldValue = before.Rules.Get<int>(key), newValue = after.Rules.Get<int>(key);
                if (oldValue != newValue) rows.Add($"{ProfileText.Label(key)}: {ProfileText.Value(key, oldValue)} → {ProfileText.Value(key, newValue)}");
            }
            return rows;
        }

        private static string TroopDescription(ProfileConfiguration config, string id)
        {
            if (config.DeploymentPlans.TryGetValue(id, out var plan))
            {
                if (plan.Mode == TroopDeploymentPlanMode.Even) return "even split " + string.Join(", ", plan.FormationIndices.OrderBy(i => i).Select(ProfileText.Formation));
                return "targets " + Counts(plan.FormationTargets) + "; weights " + Counts(plan.FormationWeights);
            }
            var slots = new List<string>();
            if (config.Assignments.TryGetValue(id, out int primary)) slots.Add(ProfileText.Formation(primary));
            if (config.SecondaryAssignments.TryGetValue(id, out int secondary)) slots.Add(ProfileText.Formation(secondary));
            return slots.Count == 0 ? "role/default rules" : string.Join(" / ", slots);
        }

        private static string RoleDescription(ProfileConfiguration config, string role)
        {
            if (!config.RoleAssignments.TryGetValue(role, out var rule)) return "default";
            var slots = rule.FormationIndices ?? new List<int> { rule.PrimaryFormation, rule.SecondaryFormation };
            return "formations " + string.Join(", ", slots.Where(FormationPlanNormalizer.IsValidFormationIndex).Distinct().OrderBy(i => i).Select(ProfileText.Formation));
        }

        private static string Counts(Dictionary<int, int> counts) => string.Join(", ", counts.Where(p => p.Value > 0).OrderBy(p => p.Key).Select(p => $"{ProfileText.Formation(p.Key)}: {p.Value}"));
    }

    public static class ProfileText
    {
        public static string Formation(int index) => index >= 0 && index < 8 ? new[] { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" }[index] : "Invalid formation";
        public static string Label(string key) => System.Text.RegularExpressions.Regex.Replace(key.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ")
            .Replace("Use Party Manager Role Defaults", "Troop role defaults").Replace("Show Advanced Formation Editor", "Advanced formation plans")
            .Replace("Mount Change Reassignment Enabled", "Mount-change reassignment").Replace("Out Of Ammo Reassignment Enabled", "Out-of-ammunition routing")
            .Replace("Horse Archer Remount Formation", "Basic horse archer formation");
        public static string Value(string key, int value) => key.EndsWith("Formation", StringComparison.Ordinal) ? Formation(value - 1) : value == 0 ? "Off" : value == 1 ? "On" : "Invalid value";
        public static string Summary(ProfileConfiguration config, bool includeRules = true) =>
            $"{config.Assignments.Keys.Concat(config.SecondaryAssignments.Keys).Concat(config.DeploymentPlans.Keys).Distinct().Count()} troop plans · {config.RoleAssignments.Count} role rules" +
            (includeRules ? $" · {config.Rules.Values.Count(p => !FormationRuleSettings.Defaults.ContainsKey(p.Key) || config.Rules.IsCustom(p.Key))} changed settings" : string.Empty);
        public const string ImportedDescription = "Imported from older per-character settings. The original campaign is unknown.";
    }
}
