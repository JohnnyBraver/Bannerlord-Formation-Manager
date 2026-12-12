using FormationManager.Data;
using Newtonsoft.Json;

namespace FormationManager.Tests;

public sealed class ProfileReliabilityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "fm-profiles-" + Guid.NewGuid().ToString("N"));
    private ProfileRepository Repository() => new(_directory);
    private static void Assign(CampaignProfileState state, int slot) => state.Working.Assignments["legionnaire"] = slot;

    [Theory]
    [InlineData("Slinger", "SlingerFormation", 0)]
    [InlineData("MountedCrossbowman", "MountedCrossbowmanFormation", 3)]
    [InlineData("MountedSlinger", "MountedSlingerFormation", 3)]
    public void Profile_review_uses_each_ranged_roles_own_default(string role, string setting, int nativeSlot)
    {
        var configuration = new ProfileConfiguration();
        configuration.Rules.Set("UsePartyManagerRoleDefaults", true);
        configuration.Rules.Set("FootArcherFormation", 7);
        configuration.Rules.Set("HorseArcherRoleFormation", 8);
        var troop = new ProfileTroopCoverage { NativeFormation = nativeSlot, PossibleRoles = new[] { role } };

        Assert.Equal(AssignmentRuleSource.NativeFallback, ProfileCoverage.Resolve(configuration, troop).Source);
        configuration.Rules.Set(setting, 6);
        Assert.Equal(AssignmentRuleSource.WeaponRoleSetting, ProfileCoverage.Resolve(configuration, troop).Source);
    }

    [Fact]
    public void Working_profile_name_reflects_applied_edits_and_keeps_library_names()
    {
        var state = new CampaignProfileState();
        Assert.False(state.HasWorkingEditsWithoutName);

        state.PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 1, 5 });
        Assert.True(state.HasLocalEdits);
        Assert.False(state.HasWorkingEditsWithoutName);

        Assign(state, 2);
        Assert.True(state.HasWorkingEditsWithoutName);

        state.ProfileId = "saved-profile";
        state.LoadedName = "My Formation";
        Assert.False(state.HasWorkingEditsWithoutName);
    }

    [Fact]
    public void Share_codes_import_assignments_without_campaign_options_or_overwriting_profiles()
    {
        var repository = Repository();
        var state = repository.Activate("a");
        Assign(state, 4);
        state.Working.DeploymentPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 1, 5 });
        string original = repository.SaveProfile("a", "Shared", null);
        repository.Commit(db => db.Profiles[original].Configuration.Rules.Set("ArcherFormation", 7));

        var imported = repository.ImportShareCode(repository.ExportShareCode(original));

        Assert.Equal("Shared (2)", imported.Name);
        Assert.Equal(4, imported.Configuration.Assignments["legionnaire"]);
        Assert.Equal(new[] { 1, 5 }, imported.Configuration.DeploymentPlans["recruit"].FormationIndices);
        Assert.Empty(imported.Configuration.Rules.Values);
        Assert.Equal(original, repository.Database.Campaigns["a"].ProfileId);
        Assert.Throws<InvalidDataException>(() => repository.ImportShareCode("FM1-???"));
        Assert.Equal(2, repository.Database.Profiles.Count);
    }

    [Fact]
    public void Deleting_a_profile_keeps_each_campaigns_working_copy_and_drafts()
    {
        var repository = Repository();
        Assign(repository.Activate("a"), 4);
        string id = repository.SaveProfile("a", "Shared", null);
        repository.Activate("b");
        repository.LoadProfile("b", id);
        repository.Database.Campaigns["b"].PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 0, 3 });

        repository.DeleteProfile(id);

        Assert.Empty(repository.Database.Profiles);
        Assert.All(repository.Database.Campaigns.Values, state =>
        {
            Assert.Null(state.ProfileId);
            Assert.Equal(4, state.Working.Assignments["legionnaire"]);
        });
        Assert.NotNull(repository.Database.Campaigns["b"].PendingPlans["recruit"]);
    }

    [Fact]
    public void Unknown_campaigns_start_blank_and_are_isolated()
    {
        var repository = Repository();
        Assert.False(repository.Activate("campaign:a").HasLocalEdits);
        Assign(repository.Database.Campaigns["campaign:a"], 4);
        Assert.True(repository.Database.Campaigns["campaign:a"].HasLocalEdits);
        Assert.True(repository.Activate("campaign:b").Working.IsBlank);
        Assert.False(repository.Database.Campaigns["campaign:b"].HasLocalEdits);
    }

    [Fact]
    public void Clean_campaigns_follow_shared_updates_but_local_edits_survive()
    {
        var repository = Repository();
        Assign(repository.Activate("author"), 0);
        string id = repository.SaveProfile("author", "Field army", null);
        repository.Activate("clean"); repository.LoadProfile("clean", id);
        repository.Activate("edited"); repository.LoadProfile("edited", id);
        Assign(repository.Database.Campaigns["edited"], 5);
        Assign(repository.Database.Campaigns["author"], 3);
        repository.SaveProfile("author", "Field army", id);
        Assert.False(repository.Database.Campaigns["clean"].HasLocalEdits);
        Assert.True(repository.RefreshCleanCampaign("clean"));
        Assert.Equal(3, repository.Database.Campaigns["clean"].Working.Assignments["legionnaire"]);
        Assert.False(repository.RefreshCleanCampaign("edited"));
        Assert.Equal(5, repository.Database.Campaigns["edited"].Working.Assignments["legionnaire"]);
        Assert.Equal(0, repository.Database.Campaigns["edited"].LoadedSnapshot.Assignments["legionnaire"]);
        Assert.True(repository.HasUpdate("edited"));
    }

    [Fact]
    public void Pending_drafts_survive_restart_and_are_included_in_save()
    {
        var repository = Repository();
        var state = repository.Activate("a");
        state.PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 0, 4 });
        state.PendingRoles["ShockInfantry"] = new RoleAssignment { FormationIndices = new() { 4 }, SplitEnabled = true };
        repository.Flush();
        repository = Repository();
        Assert.True(repository.Activate("a").HasLocalEdits);
        string id = repository.SaveProfile("a", "Drafts", null);
        Assert.Equal(new[] { 0, 4 }, repository.Database.Profiles[id].Configuration.DeploymentPlans["recruit"].FormationIndices);
        Assert.True(repository.Database.Profiles[id].Configuration.RoleAssignments.ContainsKey("ShockInfantry"));
        Assert.Empty(repository.Database.Campaigns["a"].PendingPlans);
        Assert.False(repository.Database.Campaigns["a"].HasLocalEdits);
    }

    [Fact]
    public void Role_clear_and_restore_drafts_only_change_active_roles_when_applied()
    {
        var state = new CampaignProfileState();
        const string role = "Lancer";
        state.Working.RoleAssignments[role] = new RoleAssignment { SplitEnabled = true, FormationIndices = new() { 2, 4 } };
        state.PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 0, 3 });
        state.PendingRoles[role] = null;

        var cleared = state.Candidate();
        Assert.Empty(cleared.RoleAssignments);
        Assert.Contains(role, cleared.ArchivedRoleAssignments.Keys);
        Assert.Contains(role, state.Working.RoleAssignments.Keys);
        Assert.Empty(state.Working.ArchivedRoleAssignments);

        state.ApplyPendingRoles(state.Working);
        Assert.Empty(state.Working.RoleAssignments);
        Assert.Empty(state.Working.DeploymentPlans);
        state.PendingRoles[role] = state.Working.ArchivedRoleAssignments[role];

        var restored = state.Candidate();
        Assert.Equal(new[] { 2, 4 }, restored.RoleAssignments[role].FormationIndices);
        Assert.Empty(restored.ArchivedRoleAssignments);
        Assert.Empty(state.Working.RoleAssignments);
        Assert.Contains(role, state.Working.ArchivedRoleAssignments.Keys);
    }

    [Fact]
    public void Saving_a_profile_with_a_pending_clear_archives_only_the_advanced_plan()
    {
        var repository = Repository();
        var state = repository.Activate("a");
        const string troopId = "legionnaire";
        state.Working.Assignments[troopId] = 0;
        state.Working.SecondaryAssignments[troopId] = 2;
        state.Working.DeploymentPlans[troopId] = TroopDeploymentPlan.CreateEven(new[] { 1, 3 });
        state.PendingPlans[troopId] = null;
        repository.Flush();

        repository = Repository();
        var reloaded = repository.Activate("a");
        Assert.True(reloaded.PendingPlans.ContainsKey(troopId));
        Assert.Equal(new[] { 1, 3 }, reloaded.Working.DeploymentPlans[troopId].FormationIndices);
        Assert.Empty(reloaded.Working.ArchivedDeploymentPlans);

        string profileId = repository.SaveProfile("a", "Cleared plan", null);
        var saved = Repository().Database.Profiles[profileId].Configuration;
        Assert.False(saved.DeploymentPlans.ContainsKey(troopId));
        Assert.Equal(new[] { 1, 3 }, saved.ArchivedDeploymentPlans[troopId].FormationIndices);
        Assert.Equal(0, saved.Assignments[troopId]);
        Assert.Equal(2, saved.SecondaryAssignments[troopId]);
    }

    [Fact]
    public void A_cleared_preview_survives_restarting_as_an_empty_draft()
    {
        const string troopId = "legionnaire";
        var repository = Repository();
        var state = repository.Activate("a");
        state.Working.Assignments[troopId] = 2;
        state.PendingPlans[troopId] = null;
        repository.Flush();

        var reloaded = Repository().Activate("a");
        Assert.True(reloaded.PendingPlans.TryGetValue(troopId, out var draft));
        Assert.Null(draft);
        Assert.Equal(2, reloaded.Candidate().Assignments[troopId]);
        Assert.Empty(reloaded.Candidate().DeploymentPlans);
    }

    [Fact]
    public void Reverted_changes_are_clean_and_archive_history_is_not_a_profile_edit()
    {
        var state = new CampaignProfileState();
        Assign(state, 0);
        state.Working.Assignments.Remove("legionnaire");
        state.Working.Rules.Set("ShieldInfantryFormation", 5);
        state.Working.Rules.Set("ShieldInfantryFormation", 1);
        state.Working.ArchivedDeploymentPlans["old"] = TroopDeploymentPlan.CreateEven(new[] { 0, 1 });
        Assert.False(state.HasLocalEdits);
    }

    [Fact]
    public void Equivalent_legacy_and_editor_role_plans_do_not_trigger_discard_warning()
    {
        var state = new CampaignProfileState();
        state.LoadedSnapshot.RoleAssignments["ShieldInfantry"] = new RoleAssignment { PrimaryFormation = 0, SecondaryFormation = 4 };
        state.Working = state.LoadedSnapshot.Clone();
        state.PendingRoles["ShieldInfantry"] = new RoleAssignment { FormationIndices = new() { 4, 0 }, SplitEnabled = true };
        Assert.False(state.HasLocalEdits);
    }

    [Fact]
    public void Equivalent_even_plan_order_is_not_a_local_edit()
    {
        var state = new CampaignProfileState();
        state.LoadedSnapshot.DeploymentPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 4, 0 });
        state.Working = state.LoadedSnapshot.Clone();
        state.Working.DeploymentPlans["recruit"].FormationIndices.Reverse();
        Assert.False(state.HasLocalEdits);
    }

    [Fact]
    public void Loading_blank_clears_assignments_and_drafts_but_keeps_campaign_rules()
    {
        var repository = Repository();
        Assign(repository.Activate("a"), 4);
        string id = repository.SaveProfile("a", "Original", null);
        repository.Database.Campaigns["a"].PendingPlans["other"] = null;
        repository.Database.Campaigns["a"].Working.Rules.Set("ArcherFormation", 6);
        repository.LoadProfile("a", null);
        Assert.Empty(repository.Database.Campaigns["a"].Working.Assignments);
        Assert.Equal(6, repository.Database.Campaigns["a"].Working.Rules.Get<int>("ArcherFormation"));
        Assert.Null(repository.Database.Campaigns["a"].ProfileId);
        Assert.Empty(repository.Database.Campaigns["a"].PendingPlans);
        Assert.Equal(4, repository.Database.Profiles[id].Configuration.Assignments["legionnaire"]);
    }

    [Fact]
    public void Failed_overwrite_does_not_replace_shared_profile_or_discard_edits()
    {
        var good = Repository();
        Assign(good.Activate("a"), 0);
        string id = good.SaveProfile("a", "Shared", null);
        var failing = new ProfileRepository(_directory, (_, _) => throw new IOException("Read only"));
        Assign(failing.Database.Campaigns["a"], 5);
        Assert.Throws<IOException>(() => failing.SaveProfile("a", "Shared", id));
        Assert.Equal(0, failing.Database.Profiles[id].Configuration.Assignments["legionnaire"]);
        Assert.Equal(5, failing.Database.Campaigns["a"].Working.Assignments["legionnaire"]);
        Assert.True(failing.Database.Campaigns["a"].HasLocalEdits);
        Assert.Equal(0, Repository().Database.Profiles[id].Configuration.Assignments["legionnaire"]);
    }

    [Fact]
    public void Campaign_identity_survives_successors_and_legacy_aliases_follow_observed_saves()
    {
        var repository = Repository();
        string key = repository.ResolveCampaign("game123", "before succession", "session:x");
        Assert.Equal(key, repository.ResolveCampaign("game123", "successor save", "session:y"));
        string legacy = repository.ResolveCampaign("oldSave", "legacy save", "session:x");
        Assert.Equal(legacy, repository.ResolveCampaign("oldSave", "legacy save", "session:y"));
        repository.Commit(db => db.SaveSlotAliases["successor"] = legacy);
        Assert.Equal(legacy, Repository().ResolveCampaign(null, "successor", "session:z"));
        Assert.NotEqual(legacy, repository.ResolveCampaign("oldSave", "different legacy campaign", "session:z"));
    }

    [Fact]
    public void Legacy_import_is_idempotent_preserves_original_and_does_not_bind_campaign()
    {
        Directory.CreateDirectory(_directory);
        string legacyFile = Path.Combine(_directory, "main_hero.json");
        string original = "{\"Assignments\":{\"recruit\":4}}";
        File.WriteAllText(legacyFile, original);
        var repository = Repository();
        Assert.Empty(repository.ImportLegacy(new FormationRuleSettings()));
        Assert.Empty(repository.ImportLegacy(new FormationRuleSettings()));
        Assert.Single(repository.Database.Profiles);
        Assert.Equal(original, File.ReadAllText(legacyFile));
        Assert.True(repository.Activate("unassociated").Working.IsBlank);
    }

    [Fact]
    public void Unsupported_library_version_is_never_replaced()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, "profiles-v1.json");
        File.WriteAllText(path, "{\"SchemaVersion\":99}");
        Assert.Throws<InvalidDataException>(() => Repository());
        Assert.Contains("99", File.ReadAllText(path));
    }

    [Fact]
    public void Corrupt_nested_configuration_is_rejected_without_overwriting_the_library()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, "profiles-v1.json");
        string contents = "{\"SchemaVersion\":1,\"Profiles\":{},\"Campaigns\":{\"a\":{\"Working\":{\"Assignments\":null}}}}";
        File.WriteAllText(path, contents);
        Assert.Throws<InvalidDataException>(() => Repository());
        Assert.Equal(contents, File.ReadAllText(path));
    }

    [Fact]
    public void Legacy_exact_count_plans_are_migrated_into_targets()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "old_hero.json"), "{\"DeploymentPlans\":{\"recruit\":{\"Mode\":1,\"FormationCounts\":{\"4\":7}}}}");
        var repository = Repository();
        Assert.Empty(repository.ImportLegacy(new FormationRuleSettings()));
        var config = Assert.Single(repository.Database.Profiles.Values).Configuration;
        Assert.Equal(7, config.DeploymentPlans["recruit"].FormationTargets[4]);
        Assert.True(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>()).CanApply);
    }

    [Fact]
    public void Unknown_rules_are_reported_instead_of_being_mistaken_for_blank()
    {
        var config = new ProfileConfiguration(); config.Rules.Values["FutureWeaponRule"] = 1;
        Assert.False(config.IsBlank);
        Assert.Contains(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>()).Messages, m => m.Contains("Unavailable rule"));
    }

    [Fact]
    public void Explicit_native_slot_assignment_is_covered_but_stock_fallback_is_not()
    {
        var config = new ProfileConfiguration();
        var troop = Troop("recruit", "LightInfantry");
        Assert.False(ProfileCoverage.Resolve(config, troop).IsCovered);
        config.Assignments["recruit"] = 0;
        Assert.Equal(AssignmentRuleSource.TroopAssignment, ProfileCoverage.Resolve(config, troop).Source);
        Assert.Empty(ProfileLoadReport.Create(config, new[] { troop }).Messages);
    }

    [Theory]
    [InlineData("InfantryFormation", 0)]
    [InlineData("ArcherFormation", 1)]
    [InlineData("CavalryFormation", 2)]
    [InlineData("HorseArcherRoleFormation", 3)]
    public void Custom_native_class_rules_count_as_coverage(string setting, int nativeFormation)
    {
        var config = new ProfileConfiguration(); config.Rules.Set(setting, 5);
        var troop = Troop("troop", "LightInfantry"); troop.NativeFormation = nativeFormation;
        Assert.True(config.HasPlacementRules);
        Assert.Equal(AssignmentRuleSource.NativeClassSetting, ProfileCoverage.Resolve(config, troop).Source);
        Assert.DoesNotContain(ProfileLoadReport.Create(config, new[] { troop }).Entries, e => e.Category == ProfileReportCategory.DefaultPlacement);
    }

    [Fact]
    public void Mount_change_rules_persist_in_the_campaign_without_entering_the_party_profile()
    {
        const string useRoleDefaults = "UseTroopRoleDefaultsForMountChanges";
        const string remountSlot = "HorseArcherRemountFormation";
        var repository = Repository();
        var rules = repository.Activate("a").Working.Rules;
        Assert.False(rules.Get<bool>(useRoleDefaults));
        Assert.Equal(4, rules.Get<int>(remountSlot));

        rules.Set(useRoleDefaults, true);
        rules.Set(remountSlot, 6);
        string profileId = repository.SaveProfile("a", "Mount changes", null);

        var reopened = Repository();
        var saved = reopened.Database.Profiles[profileId].Configuration;
        var campaign = reopened.Database.Campaigns["a"];
        Assert.Empty(saved.Rules.Values);
        Assert.True(campaign.Working.Rules.Get<bool>(useRoleDefaults));
        Assert.Equal(6, campaign.Working.Rules.Get<int>(remountSlot));
        Assert.False(campaign.HasLocalEdits);
        Assert.False(saved.HasPlacementRules);
        Assert.Empty(ProfileLoadReport.Create(saved, Array.Empty<ProfileTroopCoverage>()).Entries);
    }

    [Fact]
    public void Legacy_profile_rules_survive_as_presets_without_being_applied_on_load_or_overwrite()
    {
        var repository = Repository();
        Assign(repository.Activate("author"), 0);
        string id = repository.SaveProfile("author", "Legacy", null);
        repository.Commit(db => db.Profiles[id].Configuration.Rules.Set("ArcherFormation", 6));
        repository.Activate("reader").Working.Rules.Set("ArcherFormation", 3);
        repository.LoadProfile("reader", id);
        Assert.Equal(3, repository.Database.Campaigns["reader"].Working.Rules.Get<int>("ArcherFormation"));

        Assign(repository.Database.Campaigns["author"], 2);
        repository.SaveProfile("author", "Legacy", id);
        Assert.True(repository.RefreshCleanCampaign("reader"));
        Assert.Equal(2, repository.Database.Campaigns["reader"].Working.Assignments["legionnaire"]);
        Assert.Equal(3, repository.Database.Campaigns["reader"].Working.Rules.Get<int>("ArcherFormation"));
        Assert.Equal(6, repository.Database.Profiles[id].Configuration.Rules.Get<int>("ArcherFormation"));
    }

    [Fact]
    public void Any_matching_custom_equipment_variant_suppresses_unassigned_warning()
    {
        var config = new ProfileConfiguration();
        config.Rules.Set("UsePartyManagerRoleDefaults", true);
        config.Rules.Set("ShockInfantryFormation", 5);
        var troop = Troop("mixed", "LightInfantry", "ShockInfantry");
        Assert.Equal(AssignmentRuleSource.WeaponRoleSetting, ProfileCoverage.Resolve(config, troop).Source);
        Assert.Empty(ProfileLoadReport.Create(config, new[] { troop }).Messages);
    }

    [Theory]
    [InlineData(0, 3, false)]
    [InlineData(3, 3, false)]
    [InlineData(7, 7, true)]
    public void Lancer_coverage_uses_its_own_slot_and_maps_legacy_zero_to_three(int lancerSlot, int effectiveSlot, bool covered)
    {
        var config = new ProfileConfiguration();
        config.Rules.Set("UsePartyManagerRoleDefaults", true);
        config.Rules.Set("MeleeCavalryRoleFormation", 5);
        config.Rules.Values["LancerFormation"] = lancerSlot;
        Assert.Equal(effectiveSlot, config.Rules.Get<int>("LancerFormation"));
        var troop = Troop("lancer", "Lancer");
        troop.NativeFormation = 2;

        Assert.Equal(covered, ProfileCoverage.Resolve(config, troop).IsCovered);
        Assert.True(ProfileLoadReport.Create(config, new[] { troop }).CanApply);
    }

    [Fact]
    public void Blank_preview_can_show_default_placement_with_separate_counts()
    {
        var troop = Troop("recruit", "LightInfantry");
        troop.Count = 160;
        var report = ProfileLoadReport.Create(new ProfileConfiguration(), new[] { troop }, includeBlankPlacement: true);

        var entry = Assert.Single(report.Entries);
        Assert.Equal(ProfileReportCategory.DefaultPlacement, entry.Category);
        Assert.Equal(troop.Name, entry.Text);
        Assert.Equal(160, entry.TroopCount);
        Assert.True(report.CanApply);
    }

    [Fact]
    public void Blank_is_quiet_and_absent_troops_are_not_reported_as_unavailable()
    {
        Assert.Empty(ProfileLoadReport.Create(new ProfileConfiguration(), new[] { Troop("recruit", "LightInfantry") }).Messages);
        var config = new ProfileConfiguration(); config.Assignments["not_in_party"] = 4;
        Assert.Empty(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>(), _ => true).Messages);
        Assert.Single(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>(), _ => false).Messages);
    }

    [Fact]
    public void Disabled_rules_are_explained_once_and_invalid_destinations_block_loading()
    {
        var config = new ProfileConfiguration();
        config.DeploymentPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 0, 4 });
        config.Rules.Set("ShowAdvancedFormationEditor", false);
        Assert.Single(ProfileLoadReport.Create(config, new[] { Troop("recruit", "LightInfantry") }).Messages);
        config.Assignments["bad"] = 9;
        Assert.False(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>()).CanApply);
    }

    [Fact]
    public void Zero_targets_and_weight_entries_do_not_create_false_local_edits()
    {
        var state = new CampaignProfileState();
        var plan = TroopDeploymentPlan.CreateCustom(); plan.FormationTargets[0] = 4; plan.FormationTargets[4] = 0;
        state.LoadedSnapshot.DeploymentPlans["recruit"] = plan;
        state.Working = state.LoadedSnapshot.Clone();
        state.Working.DeploymentPlans["recruit"].FormationTargets.Remove(4);
        Assert.False(state.HasLocalEdits);
    }

    [Fact]
    public void Disabled_weapon_rules_are_explained_without_spamming_affected_troop_types()
    {
        var config = new ProfileConfiguration(); config.Rules.Set("ShockInfantryFormation", 5);
        var report = ProfileLoadReport.Create(config, new[] { Troop("a", "ShockInfantry"), Troop("b", "ShockInfantry") });
        Assert.Single(report.Messages);
        Assert.Contains("disabled", report.Messages[0]);
    }

    [Fact]
    public void Battle_snapshot_is_isolated_and_only_changed_groups_get_proportion_overrides()
    {
        var config = new ProfileConfiguration(); config.Assignments["recruit"] = 0;
        var battle = new BattleProfileContext(config, "Field army");
        config.Assignments["recruit"] = 5;
        Assert.Equal(0, battle.Configuration.Assignments["recruit"]);
        battle.SetBaseline(new() { ["recruit"] = new() { [0] = 10 }, ["archer"] = new() { [1] = 8 } });
        battle.CaptureManualChanges(new() { ["recruit"] = new() { [0] = 2, [4] = 8 }, ["archer"] = new() { [1] = 8 } });
        Assert.Single(battle.ReinforcementProportions);
        Assert.Equal(4, battle.ResolveOverride("recruit", new Dictionary<int, int> { [0] = 2, [4] = 4 }));
        Assert.Null(battle.ResolveOverride("archer", new Dictionary<int, int>()));
        var undo = battle.Clone();
        battle.Configuration.Assignments["recruit"] = 7;
        Assert.Equal(0, undo.Configuration.Assignments["recruit"]);
    }

    private static ProfileTroopCoverage Troop(string id, params string[] roles) => new() { TroopId = id, Name = id, Count = 20, NativeFormation = 0, PossibleRoles = roles };
    [Fact]
    public void Identical_save_does_not_write_or_increment_revision()
    {
        var repository = Repository(); Assign(repository.Activate("a"), 0);
        string id = repository.SaveProfile("a", "Shared", null);
        var readOnly = new ProfileRepository(_directory, (_, _) => throw new IOException("Unexpected write"));
        Assert.Equal(id, readOnly.SaveProfile("a", "Shared", id));
        Assert.Equal(1, readOnly.Database.Profiles[id].Revision);
    }

    [Fact]
    public void Identical_existing_profile_adopts_it_and_applies_drafts_without_new_revision()
    {
        var repository = Repository();
        repository.Activate("author").PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 0, 4 });
        string id = repository.SaveProfile("author", "Drafts", null);
        repository.Activate("other").PendingPlans["recruit"] = TroopDeploymentPlan.CreateEven(new[] { 4, 0 });
        repository.SaveProfile("other", "Drafts", id);
        Assert.Equal(1, repository.Database.Profiles[id].Revision);
        Assert.Equal(id, repository.Database.Campaigns["other"].ProfileId);
        Assert.Empty(repository.Database.Campaigns["other"].PendingPlans);
        Assert.True(repository.Database.Campaigns["other"].Working.DeploymentPlans.ContainsKey("recruit"));
    }

    [Fact]
    public void Noop_detection_uses_latest_shared_revision_not_loaded_baseline()
    {
        var repository = Repository(); Assign(repository.Activate("a"), 0);
        string id = repository.SaveProfile("a", "Shared", null);
        repository.Activate("b"); repository.LoadProfile("b", id);
        Assign(repository.Database.Campaigns["a"], 4); repository.SaveProfile("a", "Shared", id);
        repository.SaveProfile("b", "Shared", id);
        Assert.Equal(3, repository.Database.Profiles[id].Revision);
        Assert.Equal(0, repository.Database.Profiles[id].Configuration.Assignments["legionnaire"]);
    }

    [Fact]
    public void Save_as_keeps_identical_profiles_distinct()
    {
        var repository = Repository(); Assign(repository.Activate("a"), 0);
        string first = repository.SaveProfile("a", "First", null);
        string copy = repository.SaveProfile("a", "Copy", null);
        Assert.NotEqual(first, copy);
        Assert.Equal(2, repository.Database.Profiles.Count);
    }

    [Fact]
    public void Reports_have_typed_blockers_and_explicit_troop_counts()
    {
        var config = new ProfileConfiguration(); config.Assignments["other"] = 4;
        var report = ProfileLoadReport.Create(config, new[] { new ProfileTroopCoverage { TroopId = "recruit", Name = "Recruit", Count = 1 } });
        Assert.True(report.CanApply);
        Assert.Equal(ProfileReportCategory.DefaultPlacement, Assert.Single(report.Entries).Category);
        Assert.Equal("Recruit", report.Entries[0].Text);
        config.Assignments["bad"] = 8;
        Assert.Contains(ProfileLoadReport.Create(config, Array.Empty<ProfileTroopCoverage>()).Entries, e => e.Category == ProfileReportCategory.CannotLoad);
    }

    [Fact]
    public void Readable_summary_and_diffs_do_not_require_a_party()
    {
        var config = new ProfileConfiguration(); config.Rules.Set("ShockInfantryFormation", 5);
        config.Rules.Set("UsePartyManagerRoleDefaults", true);
        Assert.Contains("2 changed settings", ProfileText.Summary(config));
        var rows = ProfileDiff.Describe(new ProfileConfiguration(), config);
        Assert.Contains(rows, r => r.Contains("Shock Infantry Formation: I → V"));
        Assert.Contains(rows, r => r.Contains("Troop role defaults: Off → On"));
        Assert.Contains("original campaign is unknown", ProfileText.ImportedDescription);
    }

    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
