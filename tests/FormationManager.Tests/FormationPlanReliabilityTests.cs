using FormationManager.Data;
using FormationManager.UI;

namespace FormationManager.Tests;

public sealed class FormationPlanReliabilityTests
{
    [Theory]
    [InlineData(true, true, true, "AdvancedPerTroop")]
    [InlineData(false, true, true, "PerTroop")]
    [InlineData(false, false, true, "Role")]
    [InlineData(false, false, false, "None")]
    public void Assignment_source_obeys_precedence(
        bool hasAdvancedPlan,
        bool hasPerTroopAssignment,
        bool hasRoleAssignment,
        string expected)
    {
        Assert.Equal((FormationAssignmentSource)Enum.Parse(typeof(FormationAssignmentSource), expected), FormationAssignmentPrecedence.Select(hasAdvancedPlan, hasPerTroopAssignment, hasRoleAssignment));
    }

    [Fact]
    public void Untouched_formation_preview_can_be_saved_as_a_new_plan()
    {
        var draft = new AdvancedFormationPlanDraft();
        draft.Initialize(null, new[] { 0, 4 }, hasArchivedPlan: false);

        Assert.False(draft.IsDirty);
        Assert.True(draft.CanSave(hasSavedPlan: false));
        Assert.Equal(1, draft.GetTarget(0));
        Assert.Equal(1, draft.GetTarget(4));
        Assert.False(draft.CanSave(hasSavedPlan: true));
    }

    [Fact]
    public void Clearing_a_preview_keeps_it_empty_when_the_editor_initializes()
    {
        var draft = new AdvancedFormationPlanDraft();
        draft.Initialize(null, new[] { 0, 4 }, hasArchivedPlan: false);

        draft.Clear();
        draft.Initialize(null, new[] { 0, 4 }, hasArchivedPlan: false);

        Assert.True(draft.IsClearRequested);
        Assert.False(draft.IsActive(0));
        Assert.False(draft.IsActive(4));
        Assert.False(draft.CanSave(hasSavedPlan: false));
    }

    [Fact]
    public void An_archived_plan_can_be_saved_after_restoring_it_to_the_editor()
    {
        var draft = new AdvancedFormationPlanDraft();
        var archive = TroopDeploymentPlan.CreateEven(new[] { 1, 3 });
        draft.Initialize(null, new[] { 0 }, hasArchivedPlan: true);
        Assert.False(draft.CanSave(hasSavedPlan: false));
        Assert.True(draft.CanRestoreArchive(archive));

        draft.Load(archive);
        Assert.True(draft.CanSave(hasSavedPlan: false));
        Assert.False(draft.CanRestoreArchive(archive));
        Assert.True(draft.IsActive(1));
        Assert.True(draft.IsActive(3));

        draft.SetWeight(1, 3);
        Assert.True(draft.CanRestoreArchive(archive));
    }

    [Fact]
    public void A_pending_clear_can_be_saved_or_reverted_when_a_plan_is_active()
    {
        var savedPlan = TroopDeploymentPlan.CreateEven(new[] { 1, 3 });
        var draft = new AdvancedFormationPlanDraft();
        draft.Initialize(savedPlan, Array.Empty<int>(), hasArchivedPlan: false);
        draft.Clear();

        Assert.True(draft.IsClearRequested);
        Assert.True(draft.CanRestoreSaved(hasSavedPlan: true));
        Assert.True(draft.CanSave(hasSavedPlan: true));
        Assert.False(draft.CanSave(hasSavedPlan: false));

        draft.Reset();
        draft.Initialize(savedPlan, Array.Empty<int>(), hasArchivedPlan: false);
        Assert.False(draft.IsDirty);
        Assert.False(draft.CanSave(hasSavedPlan: true));
        Assert.False(draft.CanRestoreSaved(hasSavedPlan: true));
        Assert.True(draft.IsActive(1));
        Assert.True(draft.IsActive(3));
    }

    [Fact]
    public void An_edit_to_a_saved_plan_can_be_saved_or_restored()
    {
        var savedPlan = TroopDeploymentPlan.CreateCustom();
        savedPlan.FormationTargets[2] = 8;
        savedPlan.FormationWeights[2] = 2;
        var draft = new AdvancedFormationPlanDraft();
        draft.Initialize(savedPlan, Array.Empty<int>(), hasArchivedPlan: false);
        Assert.False(draft.CanRestoreArchive(savedPlan));

        draft.SetTarget(2, 4, 10);

        Assert.True(draft.CanSave(hasSavedPlan: true));
        Assert.True(draft.CanRestoreSaved(hasSavedPlan: true));
        Assert.True(draft.CanRestoreArchive(savedPlan));
    }

    [Fact]
    public void Empty_target_formation_is_filled_before_weighted_distribution()
    {
        int selected = Select(
            targets: new Dictionary<int, int> { [2] = 3 },
            weights: new Dictionary<int, int> { [2] = 1, [5] = 1 },
            current: new Dictionary<int, int>(),
            fallback: 0);

        Assert.Equal(2, selected);
    }

    [Fact]
    public void Largest_target_deficit_wins()
    {
        int selected = Select(
            targets: new Dictionary<int, int> { [1] = 5, [4] = 8 },
            weights: new Dictionary<int, int>(),
            current: new Dictionary<int, int> { [1] = 2, [4] = 1 },
            fallback: 0);

        Assert.Equal(4, selected);
    }

    [Fact]
    public void Equal_target_deficits_break_toward_lower_formation_index()
    {
        int selected = Select(
            targets: new Dictionary<int, int> { [3] = 6, [1] = 4 },
            weights: new Dictionary<int, int>(),
            current: new Dictionary<int, int> { [3] = 2, [1] = 0 },
            fallback: 0);

        Assert.Equal(1, selected);
    }

    [Fact]
    public void Met_targets_use_weighted_fair_share_from_current_counts()
    {
        int selected = Select(
            targets: new Dictionary<int, int> { [0] = 1, [1] = 1 },
            weights: new Dictionary<int, int> { [0] = 1, [1] = 3 },
            current: new Dictionary<int, int> { [0] = 2, [1] = 2 },
            fallback: 7);

        Assert.Equal(1, selected);
    }

    [Fact]
    public void Missing_weights_use_target_counts_as_proportions_after_targets_are_met()
    {
        int selected = Select(
            targets: new Dictionary<int, int> { [0] = 1, [2] = 3 },
            weights: new Dictionary<int, int>(),
            current: new Dictionary<int, int> { [0] = 2, [2] = 2 },
            fallback: 7);

        Assert.Equal(2, selected);
    }

    [Fact]
    public void Live_count_changes_can_change_the_weighted_reinforcement_destination()
    {
        var targets = new Dictionary<int, int>();
        var weights = new Dictionary<int, int> { [0] = 1, [1] = 1 };

        int whenBalanced = Select(targets, weights, new Dictionary<int, int> { [0] = 4, [1] = 4 }, 7);
        int after_manual_move = Select(targets, weights, new Dictionary<int, int> { [0] = 6, [1] = 4 }, 7);

        Assert.Equal(0, whenBalanced);
        Assert.Equal(1, after_manual_move);
    }

    [Fact]
    public void Empty_plan_uses_fallback()
    {
        Assert.Equal(6, Select(new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>(), 6));
    }

    private static int Select(
        IReadOnlyDictionary<int, int> targets,
        IReadOnlyDictionary<int, int> weights,
        IReadOnlyDictionary<int, int> current,
        int fallback)
        => FormationPlanAllocator.SelectReinforcementFormationIndex(targets, weights, current, fallback);
}
