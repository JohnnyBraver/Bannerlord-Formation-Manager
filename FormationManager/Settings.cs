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
        // The v0.6 controls replace the shared mid-battle switch with independent options.
        public override string Id => "FormationManager_v0_6";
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
                var property = typeof(Settings).GetProperty(key);
                if (property == null) continue;
                object value = property.PropertyType == typeof(bool) ? rules.Get<bool>(key) : rules.Get<int>(key);
                property.SetValue(preset, value);
            }
            return preset;
        }

        [SettingPropertyBool(
            "Enable Formation Manager",
            RequireRestart = false,
            HintText = "Apply Formation Manager in supported field battles when you have full army command. Followers and sergeants use Bannerlord’s formation rules.",
            Order = 0)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Use Role-Based Formation Defaults",
            RequireRestart = false,
            HintText = "Use the troop role slots below as deployment fallbacks. Switch this off to use Basic Formation Defaults. Saved Party assignments, splits, and role plans still apply.",
            Order = 0)]
        [SettingPropertyGroup("Deployment", GroupOrder = 1)]
        public bool UsePartyManagerRoleDefaults { get; set; } = true;

        [SettingPropertyBool(
            "Classify Each Soldier by Battle Equipment",
            RequireRestart = false,
            HintText = "Use each soldier’s actual battle loadout for deployment role defaults and role splits. Turn this off to use one role per troop type. Role-based mount changes always check the soldier’s equipment.",
            Order = 1)]
        [SettingPropertyGroup("Deployment", GroupOrder = 1)]
        public bool UseSpawnedEquipmentClassification { get; set; } = true;

        [SettingPropertyBool(
            "Lock Order of Battle Weight Sliders",
            RequireRestart = false,
            HintText = "Lock the weight sliders for formations managed by Formation Manager. Turn this off to adjust those weights manually in Order of Battle.",
            Order = 2)]
        [SettingPropertyGroup("Deployment", GroupOrder = 1)]
        public bool LockManagedOobSliders { get; set; } = true;

        [SettingPropertyBool(
            "Prefer Lowest-Tier Banner Bearers",
            RequireRestart = false,
            HintText = "During deployment, prefer the lowest-tier eligible soldier in each formation when choosing its banner bearer.",
            Order = 3)]
        [SettingPropertyGroup("Deployment", GroupOrder = 1)]
        public bool PreferLowestTierBannerBearers { get; set; } = true;

        [SettingPropertyInteger(
            "Light Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for unshielded, non-specialist foot melee troops.",
            Order = 0)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int LightInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Shield Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for shield-bearing infantry whose equipment does not qualify for a more specific role.",
            Order = 1)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int ShieldInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Shock Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for two-handed and offensive-polearm infantry.",
            Order = 2)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int ShockInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Spear Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops carrying a shield and a melee spear.",
            Order = 3)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int SpearInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Pike Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for anti-cavalry pike infantry.",
            Order = 4)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int PikeInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Foot Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for infantry whose javelin loadout qualifies them as foot skirmishers.",
            Order = 5)]
        [SettingPropertyGroup("Deployment/Role Defaults/Infantry", GroupOrder = 1)]
        public int SkirmisherFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Foot Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for bow-using foot archers and slingers.",
            Order = 0)]
        [SettingPropertyGroup("Deployment/Role Defaults/Foot Ranged", GroupOrder = 2)]
        public int FootArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Crossbowman Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for crossbow-using foot archers.",
            Order = 1)]
        [SettingPropertyGroup("Deployment/Role Defaults/Foot Ranged", GroupOrder = 2)]
        public int CrossbowmanFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Melee Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted melee troops.",
            Order = 0)]
        [SettingPropertyGroup("Deployment/Role Defaults/Mounted", GroupOrder = 3)]
        public int MeleeCavalryRoleFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "Lancer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted melee troops with a couchable lance.",
            Order = 1)]
        [SettingPropertyGroup("Deployment/Role Defaults/Mounted", GroupOrder = 3)]
        public int LancerFormation
        {
            get => _lancerFormation;
            set => _lancerFormation = value == 0 ? 3 : value;
        }

        private int _lancerFormation = 3;

        [SettingPropertyInteger(
            "Mounted Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted troops equipped with throwing weapons. Mounted bow, crossbow, and sling loadouts use Horse Archer.",
            Order = 2)]
        [SettingPropertyGroup("Deployment/Role Defaults/Mounted", GroupOrder = 3)]
        public int MountedSkirmisherFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted bow, crossbow, and sling troops. When role-based deployment defaults are off, the Horse Archer slot under Basic Formation Defaults applies.",
            Order = 3)]
        [SettingPropertyGroup("Deployment/Role Defaults/Mounted", GroupOrder = 3)]
        public int HorseArcherRoleFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default deployment slot for infantry when role-based deployment defaults are off. Also used for dismounted melee cavalry when role-based mount changes are off.",
            Order = 0)]
        [SettingPropertyGroup("Deployment/Basic Formation Defaults", GroupOrder = 4)]
        public int InfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "Foot Ranged Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default deployment slot for foot ranged troops when role-based deployment defaults are off. Also used for dismounted horse archers when role-based mount changes are off.",
            Order = 1)]
        [SettingPropertyGroup("Deployment/Basic Formation Defaults", GroupOrder = 4)]
        public int ArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default deployment slot for melee cavalry when role-based deployment defaults are off. Also used as the fallback for remounting melee cavalry when role-based mount changes are off.",
            Order = 2)]
        [SettingPropertyGroup("Deployment/Basic Formation Defaults", GroupOrder = 4)]
        public int CavalryFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Basic deployment slot for horse archers. Also the fallback on remount when role defaults for mount changes are off. Saved placements can take priority.",
            Order = 3)]
        [SettingPropertyGroup("Deployment/Basic Formation Defaults", GroupOrder = 4)]
        public int HorseArcherRemountFormation { get; set; } = 4;

        [SettingPropertyBool(
            "Reassign Troops When Mounts Change",
            RequireRestart = false,
            HintText = "Automatically move eligible troops after they mount or dismount. This stops for the rest of the battle if your character goes down. A player-issued Dismount order keeps troops in their formation while it is active. Switch to Basic Formation Defaults with the setting below.",
            Order = 0)]
        [SettingPropertyGroup("Mid-Battle Reassignment/Mount Changes", GroupOrder = 0)]
        public bool MountChangeReassignmentEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Use Role Defaults for Mount Changes",
            RequireRestart = false,
            HintText = "Classify the soldier again using their equipment and current mount state. For example, a horse archer on foot can use the Foot Archer slot. Turn this off to use Basic Formation Defaults. Saved placements can take priority on remount.",
            Order = 1)]
        [SettingPropertyGroup("Mid-Battle Reassignment/Mount Changes", GroupOrder = 0)]
        public bool UseTroopRoleDefaultsForMountChanges { get; set; } = true;

        [SettingPropertyBool(
            "Send Out-of-Ammo Troops to the Backline",
            RequireRestart = false,
            HintText = "Move troops in Bannerlord’s Ranged and Horse Archer classes when they have no usable bow, crossbow, or sling ammo. Running out of throwing weapons by itself does not trigger this. Automatic moves stop for the battle if your character goes down.",
            Order = 0)]
        [SettingPropertyGroup("Mid-Battle Reassignment/Out of Ammo", GroupOrder = 1)]
        public bool OutOfAmmoReassignmentEnabled { get; set; } = true;

        [SettingPropertyInteger(
            "Foot Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Destination for eligible ranged troops on foot who run out of ammo, including dismounted horse archers.",
            Order = 1)]
        [SettingPropertyGroup("Mid-Battle Reassignment/Out of Ammo", GroupOrder = 1)]
        public int BacklineFormation { get; set; } = 8;

        [SettingPropertyInteger(
            "Mounted Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Destination for eligible ranged troops who run out of ammo while mounted.",
            Order = 2)]
        [SettingPropertyGroup("Mid-Battle Reassignment/Out of Ammo", GroupOrder = 1)]
        public int MountedBacklineFormation { get; set; } = 8;

        [SettingPropertyBool(
            "Use Saved Advanced Troop Plans",
            RequireRestart = false,
            HintText = "Show the Target and Weight editor and use saved advanced troop plans. Turning this off suspends those plans until you enable it again.",
            Order = 0)]
        [SettingPropertyGroup("Formation Plan Editor", GroupOrder = 3)]
        public bool ShowAdvancedFormationEditor { get; set; } = true;

        [SettingPropertyBool(
            "Apply Troop and Role Plan Edits Automatically",
            RequireRestart = false,
            HintText = "Apply role and advanced troop plan edits immediately, including Clear and restoring an inactive plan. When off, use the editor’s Save button to apply the draft.",
            Order = 1)]
        [SettingPropertyGroup("Formation Plan Editor", GroupOrder = 3)]
        public bool AutosaveAdvancedFormationPlans { get; set; } = false;

        [SettingPropertyBool(
            "Split Proportionally When Troops Are Scarce",
            RequireRestart = false,
            HintText = "If there are too few troops for the targets, or the plan only uses weights, split proportionally right away. For example, two troops on a 4:1 split both go to the heavier formation. When off, give each active formation one troop in slot order first.",
            Order = 2)]
        [SettingPropertyGroup("Formation Plan Editor", GroupOrder = 3)]
        public bool PrioritizeWeightsInSmallStacks { get; set; } = false;

        [SettingPropertyBool("Warn Before Overwriting Shared Profiles", RequireRestart = false,
            HintText = "Confirm before overwriting a shared profile with changes. The prompt about discarding unsaved campaign edits remains enabled.", Order = 0)]
        [SettingPropertyGroup("Profiles", GroupOrder = 4)]
        public bool ShowProfileSaveWarnings { get; set; } = true;
    }
}
