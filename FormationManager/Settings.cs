using System.Collections.Generic;
using MCM.Abstractions;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using FormationManager.Data;

namespace FormationManager
{
    public class Settings : AttributeGlobalSettings<Settings>
    {
        private bool _showAdvancedFormationEditor = true;
        private bool _profileUsePartyManagerRoleDefaults = true;
        private bool _profileUseSpawnedEquipmentClassification = true;
        private int _profileLightInfantryFormation = 1;
        private int _profileShieldInfantryFormation = 1;
        private int _profileShockInfantryFormation = 1;
        private int _profilePikeInfantryFormation = 1;
        private int _profileSkirmisherFormation = 1;
        private int _profileSpearInfantryFormation = 1;
        private int _profileFootArcherFormation = 2;
        private int _profileCrossbowmanFormation = 2;
        private int _profileMeleeCavalryRoleFormation = 3;
        private int _profileHorseArcherRoleFormation = 4;
        private int _profileMountedSkirmisherFormation = 3;
        private bool _profileAutoReassignmentEnabled = true;
        private bool _profileUseTroopRoleDefaultsForMountChanges;
        private int _profileInfantryFormation = 1;
        private int _profileArcherFormation = 2;
        private int _profileCavalryFormation = 3;
        private int _profileHorseArcherRemountFormation = 4;
        private int _profileBacklineFormation = 8;
        private int _profileMountedBacklineFormation = 8;
        private bool _profileBacklineReassignmentEnabled = true;
        private bool _profilePrioritizeWeightsInSmallStacks = false;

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
            if (ProfileManager.Repository == null) yield break;

            foreach (var profile in ProfileManager.Repository.Database.Profiles.Values)
            {
                var rules = profile.Configuration.Rules;
                if (rules.Values.Count == 0) continue;
                yield return new MemorySettingsPreset(Id, "legacy-rules-" + profile.Id, "Formation rules from " + profile.Name,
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
            HintText = "Apply this campaign's formation rules when you have full army command. Army followers and sergeants keep the game's normal troop allocation. Disable to use the game's normal formation handling.",
            Order = 0)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyBool(
            "Enable Troop Role Defaults",
            RequireRestart = false,
            HintText = "Choose initial formations by troop equipment and role. Individual troop assignments take priority. Manual changes on the deployment screen affect only the current battle.",
            Order = 0)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public bool UsePartyManagerRoleDefaults
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(UsePartyManagerRoleDefaults), out var current) ? current : _profileUsePartyManagerRoleDefaults;
            set => ProfileManager.SetSetting(this, nameof(UsePartyManagerRoleDefaults), value, ref _profileUsePartyManagerRoleDefaults);
        }

        [SettingPropertyBool(
            "Use Spawned Equipment Classification",
            RequireRestart = false,
            HintText = "Determine each soldier's role from their actual battle equipment. Turn this off to classify the troop type from its standard equipment sets instead.",
            Order = 1)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public bool UseSpawnedEquipmentClassification
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(UseSpawnedEquipmentClassification), out var current) ? current : _profileUseSpawnedEquipmentClassification;
            set => ProfileManager.SetSetting(this, nameof(UseSpawnedEquipmentClassification), value, ref _profileUseSpawnedEquipmentClassification);
        }

        [SettingPropertyInteger(
            "Light Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for unshielded, non-specialist foot melee troops.",
            Order = 2)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int LightInfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(LightInfantryFormation), out var current) ? current : _profileLightInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(LightInfantryFormation), value, ref _profileLightInfantryFormation);
        }

        [SettingPropertyInteger(
            "Shield Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops carrying a shield.",
            Order = 3)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int ShieldInfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(ShieldInfantryFormation), out var current) ? current : _profileShieldInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(ShieldInfantryFormation), value, ref _profileShieldInfantryFormation);
        }

        [SettingPropertyInteger(
            "Shock Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for two-handed and offensive-polearm infantry.",
            Order = 4)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int ShockInfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(ShockInfantryFormation), out var current) ? current : _profileShockInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(ShockInfantryFormation), value, ref _profileShockInfantryFormation);
        }

        [SettingPropertyInteger(
            "Pike Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for anti-cavalry pike infantry.",
            Order = 5)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int PikeInfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(PikeInfantryFormation), out var current) ? current : _profilePikeInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(PikeInfantryFormation), value, ref _profilePikeInfantryFormation);
        }

        [SettingPropertyInteger(
            "Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops whose primary role is throwing weapons.",
            Order = 6)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int SkirmisherFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(SkirmisherFormation), out var current) ? current : _profileSkirmisherFormation;
            set => ProfileManager.SetSetting(this, nameof(SkirmisherFormation), value, ref _profileSkirmisherFormation);
        }

        [SettingPropertyInteger(
            "Spear Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for foot troops carrying a shield and a melee spear.",
            Order = 6)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int SpearInfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(SpearInfantryFormation), out var current) ? current : _profileSpearInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(SpearInfantryFormation), value, ref _profileSpearInfantryFormation);
        }

        [SettingPropertyInteger(
            "Foot Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for bow-using foot archers and slingers.",
            Order = 7)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int FootArcherFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(FootArcherFormation), out var current) ? current : _profileFootArcherFormation;
            set => ProfileManager.SetSetting(this, nameof(FootArcherFormation), value, ref _profileFootArcherFormation);
        }

        [SettingPropertyInteger(
            "Crossbowman Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for crossbow-using foot archers.",
            Order = 8)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int CrossbowmanFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(CrossbowmanFormation), out var current) ? current : _profileCrossbowmanFormation;
            set => ProfileManager.SetSetting(this, nameof(CrossbowmanFormation), value, ref _profileCrossbowmanFormation);
        }

        [SettingPropertyInteger(
            "Melee Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted melee troops.",
            Order = 9)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int MeleeCavalryRoleFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(MeleeCavalryRoleFormation), out var current) ? current : _profileMeleeCavalryRoleFormation;
            set => ProfileManager.SetSetting(this, nameof(MeleeCavalryRoleFormation), value, ref _profileMeleeCavalryRoleFormation);
        }

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for mounted bow, crossbow, or sling troops.",
            Order = 10)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int HorseArcherRoleFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(HorseArcherRoleFormation), out var current) ? current : _profileHorseArcherRoleFormation;
            set => ProfileManager.SetSetting(this, nameof(HorseArcherRoleFormation), value, ref _profileHorseArcherRoleFormation);
        }

        [SettingPropertyInteger(
            "Mounted Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for riders who skirmish with javelins or other throwing weapons.",
            Order = 11)]
        [SettingPropertyGroup("Troop Role Defaults", GroupOrder = 1)]
        public int MountedSkirmisherFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(MountedSkirmisherFormation), out var current) ? current : _profileMountedSkirmisherFormation;
            set => ProfileManager.SetSetting(this, nameof(MountedSkirmisherFormation), value, ref _profileMountedSkirmisherFormation);
        }

        [SettingPropertyBool(
            "Enable Mid-Battle Reassignment",
            RequireRestart = false,
            HintText = "Automatically move troops between configured formations as their mount or ammo state changes. Troops ordered to dismount stay in their formation while that order is active.",
            Order = 0)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool AutoReassignmentEnabled
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(AutoReassignmentEnabled), out var current) ? current : _profileAutoReassignmentEnabled;
            set => ProfileManager.SetSetting(this, nameof(AutoReassignmentEnabled), value, ref _profileAutoReassignmentEnabled);
        }

        [SettingPropertyBool(
            "Use Troop Role Defaults for Mount Changes",
            RequireRestart = false,
            HintText = "Use the troop's equipment and current mount state to pick a role default when it mounts or dismounts. Saved assignments still take priority on remount. The backline settings still apply when a troop runs out of ammo.",
            Order = 1)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool UseTroopRoleDefaultsForMountChanges
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(UseTroopRoleDefaultsForMountChanges), out var current) ? current : _profileUseTroopRoleDefaultsForMountChanges;
            set => ProfileManager.SetSetting(this, nameof(UseTroopRoleDefaultsForMountChanges), value, ref _profileUseTroopRoleDefaultsForMountChanges);
        }

        [SettingPropertyInteger(
            "Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for infantry and dismounted melee cavalry.",
            Order = 2)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int InfantryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(InfantryFormation), out var current) ? current : _profileInfantryFormation;
            set => ProfileManager.SetSetting(this, nameof(InfantryFormation), value, ref _profileInfantryFormation);
        }

        [SettingPropertyInteger(
            "Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for active ranged troops and dismounted horse archers.",
            Order = 3)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int ArcherFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(ArcherFormation), out var current) ? current : _profileArcherFormation;
            set => ProfileManager.SetSetting(this, nameof(ArcherFormation), value, ref _profileArcherFormation);
        }

        [SettingPropertyInteger(
            "Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for remounting cavalry when role defaults for mount changes are off. Also used at deployment when deployment role defaults are off.",
            Order = 4)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int CavalryFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(CavalryFormation), out var current) ? current : _profileCavalryFormation;
            set => ProfileManager.SetSetting(this, nameof(CavalryFormation), value, ref _profileCavalryFormation);
        }

        [SettingPropertyInteger(
            "Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Default slot for horse archers that remount with ammo when role defaults for mount changes are off.",
            Order = 5)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int HorseArcherRemountFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(HorseArcherRemountFormation), out var current) ? current : _profileHorseArcherRemountFormation;
            set => ProfileManager.SetSetting(this, nameof(HorseArcherRemountFormation), value, ref _profileHorseArcherRemountFormation);
        }

        [SettingPropertyInteger(
            "Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for foot ranged troops that are out of ammo. Used only when backline reassignment is enabled.",
            Order = 6)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int BacklineFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(BacklineFormation), out var current) ? current : _profileBacklineFormation;
            set => ProfileManager.SetSetting(this, nameof(BacklineFormation), value, ref _profileBacklineFormation);
        }

        [SettingPropertyInteger(
            "Mounted Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "Formation slot (1-8) for mounted ranged troops that are out of ammo. Used only when backline reassignment is enabled.",
            Order = 7)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public int MountedBacklineFormation
        {
            get => ProfileManager.TryGetSetting<int>(this, nameof(MountedBacklineFormation), out var current) ? current : _profileMountedBacklineFormation;
            set => ProfileManager.SetSetting(this, nameof(MountedBacklineFormation), value, ref _profileMountedBacklineFormation);
        }

        [SettingPropertyBool(
            "Enable Out-of-Ammo Backline Reassignment",
            RequireRestart = false,
            HintText = "Move ranged troops with no ammunition to the selected backline formations. Requires Mid-Battle Reassignment and full army command. This setting belongs to the current profile.",
            Order = 8)]
        [SettingPropertyGroup("Mid-Battle Reassignment", GroupOrder = 3)]
        public bool BacklineReassignmentEnabled
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(BacklineReassignmentEnabled), out var current) ? current : _profileBacklineReassignmentEnabled;
            set => ProfileManager.SetSetting(this, nameof(BacklineReassignmentEnabled), value, ref _profileBacklineReassignmentEnabled);
        }

        [SettingPropertyBool(
            "Prioritize Weights in Small Stacks",
            RequireRestart = false,
            HintText = "When there are too few troops to satisfy every custom target, distribute by weight first. Disabled by default: give one troop to each active formation from I to VIII before distributing the remainder.",
            Order = 0)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool PrioritizeWeightsInSmallStacks
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(PrioritizeWeightsInSmallStacks), out var current) ? current : _profilePrioritizeWeightsInSmallStacks;
            set => ProfileManager.SetSetting(this, nameof(PrioritizeWeightsInSmallStacks), value, ref _profilePrioritizeWeightsInSmallStacks);
        }

        [SettingPropertyBool(
            "Enable Advanced Formation Plans",
            RequireRestart = false,
            HintText = "Show the Target/Weight editor and use saved advanced plans. Turn this off to use simple assignments and role rules. Turning it back on applies the saved advanced plans again.",
            Order = 1)]
        [SettingPropertyGroup("Multi-Formation Splits", GroupOrder = 2)]
        public bool ShowAdvancedFormationEditor
        {
            get => ProfileManager.TryGetSetting<bool>(this, nameof(ShowAdvancedFormationEditor), out var current) ? current : _showAdvancedFormationEditor;
            set
            {
                ProfileManager.SetSetting(this, nameof(ShowAdvancedFormationEditor), value, ref _showAdvancedFormationEditor);
            }
        }

        [SettingPropertyBool(
            "Autosave Advanced Formation Plans",
            RequireRestart = false,
            HintText = "Apply advanced plan edits immediately, including clearing a plan or restoring an inactive plan. With autosave off, use Save to apply your draft. This preference applies across campaigns.",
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
