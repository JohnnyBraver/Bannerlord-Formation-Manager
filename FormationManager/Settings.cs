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
        internal const string MidBattleGroup = "{=fm_mcm_group_mid_battle_reassignment}Mid-Battle Reassignment";

        // The v0.6 controls replace the shared mid-battle switch with independent options.
        public override string Id => "FormationManager_v0_6";
        public override string DisplayName => L.Text("{=fm_mcm_title}Stop Shuffling, You Fools - Formation Manager");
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
                yield return new MemorySettingsPreset(Id, "legacy-rules-" + profile.Id, L.Text("{=fm_mcm_profile_preset}Formation rules from {NAME}", ("NAME", profile.Name)),
                    () => CreateLegacyRulesPreset(rules));
            }

            foreach (var entry in database.Campaigns)
            {
                var key = entry.Key;
                var campaign = entry.Value;
                if (campaign.UsesInstallWideRules) continue;

                var rules = campaign.Working.Rules;
                string name = database.SaveSlotAliases.LastOrDefault(alias => alias.Value == key).Key ?? key;
                yield return new MemorySettingsPreset(Id, "legacy-campaign-rules-" + key, L.Text("{=fm_mcm_campaign_preset}Formation rules from campaign {NAME}", ("NAME", name)),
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
            "{=fm_mcm_mod_enabled}Enable Formation Manager",
            RequireRestart = false,
            HintText = "{=fm_mcm_mod_enabled_hint}Apply Formation Manager in supported field battles and sieges when you have full army command. Followers and sergeants use Bannerlord’s formation rules.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_general}General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_use_party_manager_role_defaults}Use Role-Based Formation Defaults",
            RequireRestart = false,
            HintText = "{=fm_mcm_use_party_manager_role_defaults_hint}Use the troop role slots below as deployment fallbacks. Switch this off to use Basic Formation Defaults. Saved Party assignments, splits, and role plans still apply.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment", GroupOrder = 1)]
        public bool UsePartyManagerRoleDefaults { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_use_spawned_equipment_classification}Classify Each Soldier by Battle Equipment",
            RequireRestart = false,
            HintText = "{=fm_mcm_use_spawned_equipment_classification_hint}Use each soldier’s actual battle loadout for deployment role defaults and role splits. Turn this off to use one role per troop type. Role-based mount changes always check the soldier’s equipment.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment", GroupOrder = 1)]
        public bool UseSpawnedEquipmentClassification { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_lock_managed_oob_sliders}Lock Order of Battle Weight Sliders",
            RequireRestart = false,
            HintText = "{=fm_mcm_lock_managed_oob_sliders_hint}Lock the weight sliders for formations managed by Formation Manager. Turn this off to adjust those weights manually in Order of Battle.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment", GroupOrder = 1)]
        public bool LockManagedOobSliders { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_prefer_lowest_tier_banner_bearers}Prefer Lowest-Tier Banner Bearers",
            RequireRestart = false,
            HintText = "{=fm_mcm_prefer_lowest_tier_banner_bearers_hint}During deployment, prefer the lowest-tier eligible soldier in each formation when choosing its banner bearer.",
            Order = 3)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment", GroupOrder = 1)]
        public bool PreferLowestTierBannerBearers { get; set; } = true;

        [SettingPropertyInteger(
            "{=fm_mcm_light_infantry_formation}Light Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_light_infantry_formation_hint}Default slot for unshielded, non-specialist foot melee troops.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int LightInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_shield_infantry_formation}Shield Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_shield_infantry_formation_hint}Default slot for shield-bearing infantry whose equipment does not qualify for a more specific role.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int ShieldInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_shock_infantry_formation}Shock Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_shock_infantry_formation_hint}Default slot for two-handed and offensive-polearm infantry.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int ShockInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_spear_infantry_formation}Spear Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_spear_infantry_formation_hint}Default slot for foot troops carrying a shield and a melee spear.",
            Order = 3)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int SpearInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_pike_infantry_formation}Pike Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_pike_infantry_formation_hint}Default slot for anti-cavalry pike infantry.",
            Order = 4)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int PikeInfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_skirmisher_formation}Foot Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_skirmisher_formation_hint}Default slot for infantry whose javelin loadout qualifies them as foot skirmishers.",
            Order = 5)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_infantry}Infantry", GroupOrder = 1)]
        public int SkirmisherFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_foot_archer_formation}Foot Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_foot_archer_formation_hint}Default slot for bow-using foot archers.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_foot_ranged}Foot Ranged", GroupOrder = 2)]
        public int FootArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "{=fm_mcm_crossbowman_formation}Crossbowman Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_crossbowman_formation_hint}Default slot for crossbow-using foot archers.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_foot_ranged}Foot Ranged", GroupOrder = 2)]
        public int CrossbowmanFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "{=fm_mcm_slinger_formation}Slinger Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_slinger_formation_hint}Default slot for troops using slings on foot.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_foot_ranged}Foot Ranged", GroupOrder = 2)]
        public int SlingerFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_melee_cavalry_role_formation}Melee Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_melee_cavalry_role_formation_hint}Default slot for mounted melee troops.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int MeleeCavalryRoleFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "{=fm_mcm_lancer_formation}Lancer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_lancer_formation_hint}Default slot for mounted melee troops with a couchable lance.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int LancerFormation
        {
            get => _lancerFormation;
            set => _lancerFormation = value == 0 ? 3 : value;
        }

        private int _lancerFormation = 3;

        [SettingPropertyInteger(
            "{=fm_mcm_mounted_skirmisher_formation}Mounted Skirmisher Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_mounted_skirmisher_formation_hint}Default slot for mounted troops equipped with throwing weapons.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int MountedSkirmisherFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "{=fm_mcm_horse_archer_role_formation}Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_horse_archer_role_formation_hint}Default slot for mounted bow troops. When role-based deployment defaults are off, the Horse Archer slot under Basic Formation Defaults applies.",
            Order = 3)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int HorseArcherRoleFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "{=fm_mcm_mounted_crossbowman_formation}Mounted Crossbowman Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_mounted_crossbowman_formation_hint}Default slot for mounted crossbow troops.",
            Order = 4)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int MountedCrossbowmanFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "{=fm_mcm_mounted_slinger_formation}Mounted Slinger Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_mounted_slinger_formation_hint}Default slot for mounted sling troops.",
            Order = 5)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_role_defaults}Role Defaults/{=fm_mcm_group_mounted}Mounted", GroupOrder = 3)]
        public int MountedSlingerFormation { get; set; } = 4;

        [SettingPropertyInteger(
            "{=fm_mcm_infantry_formation}Infantry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_infantry_formation_hint}Default deployment slot for infantry when role-based deployment defaults are off. Also used for dismounted melee cavalry when role-based mount changes are off.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_basic_formation_defaults}Basic Formation Defaults", GroupOrder = 4)]
        public int InfantryFormation { get; set; } = 1;

        [SettingPropertyInteger(
            "{=fm_mcm_archer_formation}Foot Ranged Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_archer_formation_hint}Default deployment slot for foot ranged troops when role-based deployment defaults are off. Also used for dismounted horse archers when role-based mount changes are off.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_basic_formation_defaults}Basic Formation Defaults", GroupOrder = 4)]
        public int ArcherFormation { get; set; } = 2;

        [SettingPropertyInteger(
            "{=fm_mcm_cavalry_formation}Cavalry Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_cavalry_formation_hint}Default deployment slot for melee cavalry when role-based deployment defaults are off. Also used as the fallback for remounting melee cavalry when role-based mount changes are off.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_basic_formation_defaults}Basic Formation Defaults", GroupOrder = 4)]
        public int CavalryFormation { get; set; } = 3;

        [SettingPropertyInteger(
            "{=fm_mcm_horse_archer_remount_formation}Horse Archer Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_horse_archer_remount_formation_hint}Basic deployment slot for horse archers. Also the fallback on remount when role defaults for mount changes are off. Saved placements can take priority.",
            Order = 3)]
        [SettingPropertyGroup("{=fm_mcm_group_deployment}Deployment/{=fm_mcm_group_basic_formation_defaults}Basic Formation Defaults", GroupOrder = 4)]
        public int HorseArcherRemountFormation { get; set; } = 4;

        [SettingPropertyBool(
            "{=fm_mcm_mount_change_reassignment_enabled}Reassign Troops When Mounts Change",
            RequireRestart = false,
            HintText = "{=fm_mcm_mount_change_reassignment_enabled_hint}Automatically move eligible troops after they mount or dismount. This stops for the rest of the battle if your character goes down. A player-issued Dismount order keeps troops in their formation while it is active. Switch to Basic Formation Defaults with the setting below.",
            Order = 0)]
        [SettingPropertyGroup(MidBattleGroup + "/{=fm_mcm_group_mount_changes}Mount Changes", GroupOrder = 0)]
        public bool MountChangeReassignmentEnabled { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_use_troop_role_defaults_for_mount_changes}Use Role Defaults for Mount Changes",
            RequireRestart = false,
            HintText = "{=fm_mcm_use_troop_role_defaults_for_mount_changes_hint}Classify the soldier again using their equipment and current mount state. For example, a horse archer on foot can use the Foot Archer slot. Turn this off to use Basic Formation Defaults. Saved placements can take priority on remount.",
            Order = 1)]
        [SettingPropertyGroup(MidBattleGroup + "/{=fm_mcm_group_mount_changes}Mount Changes", GroupOrder = 0)]
        public bool UseTroopRoleDefaultsForMountChanges { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_out_of_ammo_reassignment_enabled}Send Out-of-Ammo Troops to the Backline",
            RequireRestart = false,
            HintText = "{=fm_mcm_out_of_ammo_reassignment_enabled_hint}Move troops in Bannerlord’s Ranged and Horse Archer classes when they have no usable bow, crossbow, or sling ammo. Running out of throwing weapons by itself does not trigger this. Automatic moves stop for the battle if your character goes down.",
            Order = 0)]
        [SettingPropertyGroup(MidBattleGroup + "/{=fm_mcm_group_out_of_ammo}Out of Ammo", GroupOrder = 1)]
        public bool OutOfAmmoReassignmentEnabled { get; set; } = true;

        [SettingPropertyInteger(
            "{=fm_mcm_backline_formation}Foot Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_backline_formation_hint}Destination for eligible ranged troops on foot who run out of ammo, including dismounted horse archers.",
            Order = 1)]
        [SettingPropertyGroup(MidBattleGroup + "/{=fm_mcm_group_out_of_ammo}Out of Ammo", GroupOrder = 1)]
        public int BacklineFormation { get; set; } = 8;

        [SettingPropertyInteger(
            "{=fm_mcm_mounted_backline_formation}Mounted Backline Formation",
            1, 8,
            "0",
            RequireRestart = false,
            HintText = "{=fm_mcm_mounted_backline_formation_hint}Destination for eligible ranged troops who run out of ammo while mounted.",
            Order = 2)]
        [SettingPropertyGroup(MidBattleGroup + "/{=fm_mcm_group_out_of_ammo}Out of Ammo", GroupOrder = 1)]
        public int MountedBacklineFormation { get; set; } = 8;

        [SettingPropertyBool(
            "{=fm_mcm_show_advanced_formation_editor}Use Saved Advanced Troop Plans",
            RequireRestart = false,
            HintText = "{=fm_mcm_show_advanced_formation_editor_hint}Show the Target and Weight editor and use saved advanced troop plans. Turning this off suspends those plans until you enable it again.",
            Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_formation_plan_editor}Formation Plan Editor", GroupOrder = 3)]
        public bool ShowAdvancedFormationEditor { get; set; } = true;

        [SettingPropertyBool(
            "{=fm_mcm_autosave_advanced_formation_plans}Apply Troop and Role Plan Edits Automatically",
            RequireRestart = false,
            HintText = "{=fm_mcm_autosave_advanced_formation_plans_hint}Apply role and advanced troop plan edits immediately, including Clear and restoring an inactive plan. When off, use the editor’s Save button to apply the draft.",
            Order = 1)]
        [SettingPropertyGroup("{=fm_mcm_group_formation_plan_editor}Formation Plan Editor", GroupOrder = 3)]
        public bool AutosaveAdvancedFormationPlans { get; set; } = false;

        [SettingPropertyBool(
            "{=fm_mcm_prioritize_weights_in_small_stacks}Split Proportionally When Troops Are Scarce",
            RequireRestart = false,
            HintText = "{=fm_mcm_prioritize_weights_in_small_stacks_hint}If there are too few troops for the targets, or the plan only uses weights, split proportionally right away. For example, two troops on a 4:1 split both go to the heavier formation. When off, give each active formation one troop in slot order first.",
            Order = 2)]
        [SettingPropertyGroup("{=fm_mcm_group_formation_plan_editor}Formation Plan Editor", GroupOrder = 3)]
        public bool PrioritizeWeightsInSmallStacks { get; set; } = false;

        [SettingPropertyBool("{=fm_mcm_show_profile_save_warnings}Warn Before Overwriting Shared Profiles", RequireRestart = false,
            HintText = "{=fm_mcm_show_profile_save_warnings_hint}Confirm before overwriting a shared profile with changes. The prompt about discarding unsaved campaign edits remains enabled.", Order = 0)]
        [SettingPropertyGroup("{=fm_mcm_group_profiles}Profiles", GroupOrder = 4)]
        public bool ShowProfileSaveWarnings { get; set; } = true;
    }
}
