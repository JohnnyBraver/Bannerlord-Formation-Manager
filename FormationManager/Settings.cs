using System.Collections.Generic;
using System.Linq;
using MCM.Abstractions;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using FormationManager.Data;

namespace FormationManager
{
    public class Settings : AttributeGlobalSettings<Settings>
    {
        // New MCM identity intentionally starts a clean v0.5 profile. The role
        // vocabulary and its defaults changed enough that loading v0.4 options
        // would be misleading.
        public override string Id => "FormationManager_v0_5";
        public override string DisplayName => "Stop Shuffling, You Fools - Formation Manager";
        public override string FolderName => "FormationManager";
        public override string FormatType => "json";

        public override IEnumerable<ISettingsPreset> GetBuiltInPresets()
        {
            foreach (var preset in base.GetBuiltInPresets()) yield return preset;
            var database = ProfileManager.GetStoredProfiles();
            if (database == null) yield break;

            foreach (var profile in database.Profiles.Values)
            {
                var rules = profile.Configuration.Rules;
                if (rules.Values.Count == 0) continue;
                yield return new MemorySettingsPreset(Id, "legacy-rules-" + profile.Id, "Formation rules from " + profile.Name,
                    () => CreateLegacyRulesPreset(rules));
            }

            foreach (var entry in database.Campaigns)
            {
                var key = entry.Key;
                var campaign = entry.Value;
                if (campaign.UsesInstallWideRules) continue;

                var rules = campaign.Working.Rules;
                string name = database.SaveSlotAliases.LastOrDefault(alias => alias.Value == key).Key ?? key;
                yield return new MemorySettingsPreset(Id, "legacy-campaign-rules-" + key, "Formation rules from campaign " + name,
                    () => CreateLegacyRulesPreset(rules));
            }
        }

        private Settings CreateLegacyRulesPreset(FormationRuleSettings rules)
        {
            var preset = new Settings
            {
                ModEnabled = ModEnabled,
                AutosaveAdvancedFormationPlans = AutosaveAdvancedFormationPlans,
                LockManagedOobSliders = LockManagedOobSliders,
                ShowProfileSaveWarnings = ShowProfileSaveWarnings
            };
            foreach (string key in FormationRuleSettings.Defaults.Keys)
            {
                var property = typeof(Settings).GetProperty(key)!;
                object value = property.PropertyType == typeof(bool) ? rules.Get<bool>(key) : rules.Get<int>(key);
                property.SetValue(preset, value);
            }
            return preset;
        }

        [SettingPropertyBool(
            "Enable Formation Manager",
            RequireRestart = false,
            HintText = "Apply Formation Manager’s rules when you have full army command. Army followers and sergeants keep the game's normal troop allocation. Disable to use the game's normal formation handling.",
            Order = 0)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Enable Troop Role Defaults",
            RequireRestart = false,
            HintText = "Choose initial formations by troop equipment and role. Individual troop assignments take priority. Manual changes on the deployment screen affect only the current battle.",
            Order = 0)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public bool UsePartyManagerRoleDefaults { get; set; } = true;

        [SettingPropertyBool(
            "Use Spawned Equipment Classification",
            RequireRestart = false,
            HintText = "Determine each soldier's role from their actual battle equipment. Turn this off to classify the troop type from its standard equipment sets instead.",
            Order = 1)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public bool UseSpawnedEquipmentClassification { get; set; } = true;

        [SettingPropertyInteger(
            "Light Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for unshielded, non-specialist foot melee troops.",
            Order = 2)]
        [SettingPropertyGroup("Troop Role Defaults/Infantry", GroupOrder = 0)]
        public int LightInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Shield Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops carrying a shield.",
            Order = 3)]
        [SettingPropertyGroup("Troop Role Defaults/Infantry", GroupOrder = 0)]
        public int ShieldInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Shock Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for two-handed and offensive-polearm infantry.",
            Order = 4)]
        [SettingPropertyGroup("Troop Role Defaults/Infantry", GroupOrder = 0)]
        public int ShockInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Spear Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops carrying a shield and a melee spear.",
            Order = 5)]
        [SettingPropertyGroup("Troop Role Defaults/Infantry", GroupOrder = 0)]
        public int SpearInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Pike Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for anti-cavalry pike infantry.",
            Order = 6)]
        [SettingPropertyGroup("Troop Role Defaults/Infantry", GroupOrder = 0)]
        public int PikeInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Foot Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for bow-using foot archers and slingers.",
            Order = 7)]
        [SettingPropertyGroup("Troop Role Defaults/Foot Ranged", GroupOrder = 1)]
        public int FootArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Crossbowman Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for crossbow-using foot archers.",
            Order = 8)]
        [SettingPropertyGroup("Troop Role Defaults/Foot Ranged", GroupOrder = 1)]
        public int CrossbowmanFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Foot Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops whose primary role is throwing weapons.",
            Order = 9)]
        [SettingPropertyGroup("Troop Role Defaults/Foot Ranged", GroupOrder = 1)]
        public int SkirmisherFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Melee Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted melee troops.",
            Order = 10)]
        [SettingPropertyGroup("Troop Role Defaults/Mounted", GroupOrder = 2)]
        public int MeleeCavalryRoleFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "Lancer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted melee troops with a couchable lance.",
            Order = 11)]
        [SettingPropertyGroup("Troop Role Defaults/Mounted", GroupOrder = 2)]
        public int LancerFormation
        {
            get => _lancerFormation;
            set => _lancerFormation = value == 0 ? 3 : value;
        }

        private int _lancerFormation = 3;

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted bow, crossbow, or sling troops.",
            Order = 12)]
        [SettingPropertyGroup("Troop Role Defaults/Mounted", GroupOrder = 2)]
        public int HorseArcherRoleFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "Mounted Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for riders who skirmish with javelins or other throwing weapons.",
            Order = 13)]
        [SettingPropertyGroup("Troop Role Defaults/Mounted", GroupOrder = 2)]
        public int MountedSkirmisherFormation { get; set; } = 3;

        [SettingPropertyBool(
            "Enable Mid-Battle Reassignment",
            RequireRestart = false,
            HintText = "Automatically move troops between configured formations as their mount or ammo state changes. Troops ordered to dismount stay in their formation while that order is active.",
            Order = 0)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool AutoReassignmentEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Use Troop Role Defaults for Mount Changes",
            RequireRestart = false,
            HintText = "Use the troop's equipment and current mount state to pick a role default when it mounts or dismounts. Saved assignments still take priority on remount. The backline settings still apply when a troop runs out of ammo.",
            Order = 1)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool UseTroopRoleDefaultsForMountChanges { get; set; } = false;

        [SettingPropertyInteger(
            "Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for infantry and dismounted melee cavalry.",
            Order = 2)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int InfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for active ranged troops and dismounted horse archers.",
            Order = 3)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int ArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for remounting cavalry when role defaults for mount changes are off. Also used at deployment when deployment role defaults are off.",
            Order = 4)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int CavalryFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for horse archers that remount with ammo when role defaults for mount changes are off.",
            Order = 5)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int HorseArcherRemountFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for foot ranged troops that are out of ammo. Used only when backline reassignment is enabled.",
            Order = 6)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int BacklineFormation { get; set; } = 8;

        [SettingPropertyInteger(
            "Mounted Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for mounted ranged troops that are out of ammo. Used only when backline reassignment is enabled.",
            Order = 7)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int MountedBacklineFormation { get; set; } = 8;

        [SettingPropertyBool(
            "Enable Out-of-Ammo Backline Reassignment",
            RequireRestart = false,
            HintText = "Move ranged troops with no ammunition to the selected backline formations. Requires Mid-Battle Reassignment and full army command. This setting belongs to the current profile.",
            Order = 8)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool BacklineReassignmentEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Prioritize Weights in Small Stacks",
            RequireRestart = false,
            HintText = "When there are too few troops to satisfy every custom target, distribute by weight first. Disabled by default: give one troop to each active formation from I to VIII before distributing the remainder.",
            Order = 0)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool PrioritizeWeightsInSmallStacks { get; set; } = false;

        [SettingPropertyBool(
            "Enable Advanced Formation Plans",
            RequireRestart = false,
            HintText = "Show the Target/Weight editor and use saved advanced plans. Turn this off to use simple assignments and role rules. Turning it back on applies the saved advanced plans again.",
            Order = 1)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool ShowAdvancedFormationEditor { get; set; } = true;

        [SettingPropertyBool(
            "Autosave Formation Plans",
            RequireRestart = false,
            HintText = "Apply troop and role plan edits immediately, including clearing a plan or restoring an inactive plan. With autosave off, use the editor’s Save button to apply your draft. This preference applies across campaigns.",
            Order = 2)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool AutosaveAdvancedFormationPlans { get; set; } = false;

        [SettingPropertyBool(
            "Lock Managed Deployment Sliders",
            RequireRestart = false,
            HintText = "Lock Bannerlord's native weight sliders on formation cards seeded by Formation Manager. Turn this off to manually rebalance those cards in the Order of Battle screen.",
            Order = 3)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool LockManagedOobSliders { get; set; } = true;

        [SettingPropertyBool("Show save warnings", RequireRestart = false,
            HintText = "Confirm before overwriting a shared profile used by other campaigns. Protection against discarding unsaved work always remains enabled.", Order = 0)]
        [SettingPropertyGroup("Profiles", GroupOrder = 4)]
        public bool ShowProfileSaveWarnings { get; set; } = true;
    }
}
