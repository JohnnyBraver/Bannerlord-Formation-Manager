using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.ViewModels;
using FormationManager.Data;
using FormationManager.Patches;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.ViewModelCollection.Party;
using TaleWorlds.Library;
using TroopClassifier;

namespace FormationManager.UI
{
    /// <summary>
    /// Adds quick formation controls to a party row and supplies the dedicated
    /// target-and-weight editor that appears in its native expanded section.
    /// </summary>
    [ViewModelMixin(nameof(PartyCharacterVM.RefreshValues))]
    internal sealed class PartyCharacterVMMixin : BaseViewModelMixin<PartyCharacterVM>
    {
        private static readonly string[] Labels = { "—", "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };
        [DataSourceProperty] public TaleWorlds.Core.ViewModelCollection.Information.HintViewModel FormationBadgeHint { get; } =
            new(new TaleWorlds.Localization.TextObject("{=fm_party_i_viii_assigned_formation_use_role_or}I–VIII: assigned formation. —: use role or default rules. A: advanced plan; expand the troop row to edit it. Click to cycle a simple assignment; right-click to clear it."));
        [DataSourceProperty] public TaleWorlds.Core.ViewModelCollection.Information.HintViewModel SecondaryFormationBadgeHint { get; } =
            new(new TaleWorlds.Localization.TextObject("{=fm_party_add_a_second_formation_to_split_this}Add a second formation to split this troop type evenly. Click to cycle formations; right-click to remove the second assignment."));
        [DataSourceProperty] public TaleWorlds.Core.ViewModelCollection.Information.HintViewModel RoleBadgeHint { get; } =
            new(new TaleWorlds.Localization.TextObject("{=fm_party_r_role_formation_rules_expand_this_row}R: role formation rules. Expand this row to edit equipment-role assignments."));
        private static readonly ConditionalWeakTable<PartyCharacterVM, PartyCharacterVMMixin> Instances = new();
        private static readonly List<WeakReference<PartyCharacterVMMixin>> ActiveMixins = new();
        private static WeakReference<PartyCharacterVMMixin>? LastSelectedMixin;
        private static bool _autosaveHintShown;
        private static PartyCharacterVMMixin? _pendingSliderEdit;
        private static int _lastSliderEditTick;
        private readonly string[] _targetTexts = new string[8];
        private readonly string[] _assignedTexts = new string[8];
        private readonly string[] _weightTexts = new string[8];
        private readonly (int Target, int Assigned, int Weight)[] _displayedAllocations = new (int, int, int)[8];
        private readonly bool[] _editorFormationActive = new bool[8];
        private readonly AdvancedFormationPlanDraft _draft = new();
        private readonly Dictionary<TroopRole, int[]> _rolePlanDraft = new();
        private readonly Dictionary<TroopRole, bool> _roleSplitEnabledDraft = new();
        private string _formationLabel = "—";
        private string _secondaryFormationLabel = "+";
        private bool _isFormationBadgeVisible;
        private bool _isSecondaryFormationBadgeVisible;
        private int _selectedCustomFormationIndex = -1;
        private bool _lastKnownSelected;
        private ProfileDialogVM? _profileDialog;

        [DataSourceProperty] public bool IsHeroProfileToolbarVisible => IsPlayerHeroRow &&
            ViewModel?.IsSelected == true && ProfileManager.HasCampaign && Settings.Instance?.ModEnabled == true;
        [DataSourceProperty] public string CampaignProfileLabel => L.Text("{=fm_label_campaign_profile}Campaign profile");
        [DataSourceProperty] public string FormationProfileCaption
            => L.Text("{=fm_party_active_profile}Active profile: {PROFILE}", ("PROFILE", ProfileManager.Caption));
        [DataSourceProperty] public TaleWorlds.Core.ViewModelCollection.Information.HintViewModel FormationProfileHint =>
            new(new TaleWorlds.Localization.TextObject(FormationProfileCaption));

        [DataSourceMethod] public void ExecuteFormationProfiles()
        {
            if (!IsHeroProfileToolbarVisible) return;
            FlushPendingSliderEdit();
            (_profileDialog ??= new ProfileDialogVM()).OpenLibrary();
        }

        [DataSourceMethod] public void ExecuteSaveFormationProfile() => OpenProfileSave(false);
        [DataSourceMethod] public void ExecuteSaveFormationProfileAs() => OpenProfileSave(true);

        private void OpenProfileSave(bool saveAs)
        {
            if (!IsHeroProfileToolbarVisible) return;
            FlushPendingSliderEdit();
            (_profileDialog ??= new ProfileDialogVM()).OpenSave(saveAs);
        }

        private void RefreshHeroProfileToolbar()
        {
            if (!IsPlayerHeroRow) return;
            OnPropertyChanged(nameof(IsHeroProfileToolbarVisible));
            OnPropertyChanged(nameof(FormationProfileCaption));
            OnPropertyChanged(nameof(FormationProfileHint));
        }


        public PartyCharacterVMMixin(PartyCharacterVM vm) : base(vm)
        {
            Instances.Remove(vm);
            Instances.Add(vm, this);
            ActiveMixins.RemoveAll(reference => !reference.TryGetTarget(out var existing) || ReferenceEquals(existing, this));
            ActiveMixins.Add(new WeakReference<PartyCharacterVMMixin>(this));
            vm.PropertyChanged += OnViewModelPropertyChanged;
            _lastKnownSelected = vm.IsSelected;
            ProfileManager.Replaced += OnProfileReplaced;
            if (IsPlayerHeroRow) ProfileManager.Changed += RefreshHeroProfileToolbar;
            RestorePendingRoles();
            Refresh();
        }

        private void OnProfileReplaced()
        {
            CancelPendingSliderEdit();
            _draft.Reset();
            _selectedCustomFormationIndex = -1;
            RestorePendingRoles();
            Refresh();
            if (IsPlayerHeroRow) RefreshRolePlanBindings();
        }

        private void RestorePendingRoles()
        {
            _rolePlanDraft.Clear();
            _roleSplitEnabledDraft.Clear();
            if (ProfileManager.CampaignState == null) return;
            foreach (var pair in ProfileManager.CampaignState.PendingRoles)
            {
                if (!Enum.TryParse(pair.Key, out TroopRole role)) continue;
                int[] slots = pair.Value == null ? Array.Empty<int>() : ProfileConfiguration.RoleSlots(pair.Value);
                _roleSplitEnabledDraft[role] = pair.Value != null && (pair.Value.SplitEnabled || pair.Value.SplitSize > 0 || slots.Length > 0);
                _rolePlanDraft[role] = slots;
            }
        }

        private void PersistRoleDraft(TroopRole role)
        {
            int[] slots = GetDisplayedRoleAssignments(role);
            var state = ProfileManager.CampaignState;
            if (state == null) return;

            string key = role.ToString();
            if (GetDisplayedRoleSplitEnabled(role))
                state.PendingRoles[key] = new RoleAssignment
                {
                    SplitEnabled = true,
                    FormationIndices = slots.ToList(),
                    PrimaryFormation = slots.Length > 0 ? slots[0] : -1,
                    SecondaryFormation = slots.Length > 1 ? slots[1] : -1
                };
            else if (state.Working.RoleAssignments.ContainsKey(key))
                state.PendingRoles[key] = null;
            else
                state.PendingRoles.Remove(key);

            FinishRoleEdit();
        }

        [DataSourceProperty]
        public string FormationLabel
        {
            get => _formationLabel;
            set { if (_formationLabel != value) { _formationLabel = value; OnPropertyChanged(nameof(FormationLabel)); } }
        }

        [DataSourceProperty]
        public bool IsFormationBadgeVisible
        {
            get => _isFormationBadgeVisible;
            set { if (_isFormationBadgeVisible != value) { _isFormationBadgeVisible = value; OnPropertyChanged(nameof(IsFormationBadgeVisible)); } }
        }

        [DataSourceProperty]
        public string SecondaryFormationLabel
        {
            get => _secondaryFormationLabel;
            set { if (_secondaryFormationLabel != value) { _secondaryFormationLabel = value; OnPropertyChanged(nameof(SecondaryFormationLabel)); } }
        }

        [DataSourceProperty]
        public bool IsSecondaryFormationBadgeVisible
        {
            get => _isSecondaryFormationBadgeVisible;
            set { if (_isSecondaryFormationBadgeVisible != value) { _isSecondaryFormationBadgeVisible = value; OnPropertyChanged(nameof(IsSecondaryFormationBadgeVisible)); } }
        }

        [DataSourceProperty] public bool IsRolePlanBadgeVisible => IsPlayerHeroRow && FormationAssignmentStore.HasAnyRoleAssignments;
        [DataSourceProperty] public bool IsRolePlanEditorVisible => IsPlayerHeroRow && (ViewModel?.IsSelected ?? false);
        [DataSourceProperty] public bool CanSaveRolePlan => ProfileManager.CampaignState?.PendingRoles.Count > 0;
        [DataSourceProperty] public bool CanClearRolePlan => ProfileManager.HasCampaign;

        [DataSourceProperty]
        public bool CanRestoreRolePlan
        {
            get
            {
                if (ProfileManager.CampaignState is not { } state) return false;
                if (state.Working.RoleAssignments.Count > 0) return state.PendingRoles.Count > 0;

                var archive = state.Working.ArchivedRoleAssignments;
                return archive.Count > 0 && (state.PendingRoles.Count != archive.Count || archive.Any(pair =>
                    !state.PendingRoles.TryGetValue(pair.Key, out var draft) || draft == null ||
                    !ProfileConfiguration.RoleSlots(pair.Value).OrderBy(slot => slot).SequenceEqual(ProfileConfiguration.RoleSlots(draft).OrderBy(slot => slot))));
            }
        }
        [DataSourceProperty] public string LightInfantryRoleSplitLabel => GetRoleSplitLabel(TroopRole.LightInfantry);
        [DataSourceProperty] public bool IsLightInfantryRoleGridVisible => IsRoleGridVisible(TroopRole.LightInfantry);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 0);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 1);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 2);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 3);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 4);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 5);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 6);
        [DataSourceProperty] public bool IsLightInfantryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.LightInfantry, 7);
        [DataSourceProperty] public string ShieldInfantryRoleSplitLabel => GetRoleSplitLabel(TroopRole.ShieldInfantry);
        [DataSourceProperty] public bool IsShieldInfantryRoleGridVisible => IsRoleGridVisible(TroopRole.ShieldInfantry);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 0);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 1);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 2);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 3);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 4);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 5);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 6);
        [DataSourceProperty] public bool IsShieldInfantryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.ShieldInfantry, 7);
        [DataSourceProperty] public string ShockInfantryRoleSplitLabel => GetRoleSplitLabel(TroopRole.ShockInfantry);
        [DataSourceProperty] public bool IsShockInfantryRoleGridVisible => IsRoleGridVisible(TroopRole.ShockInfantry);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 0);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 1);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 2);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 3);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 4);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 5);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 6);
        [DataSourceProperty] public bool IsShockInfantryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.ShockInfantry, 7);
        [DataSourceProperty] public string PikeInfantryRoleSplitLabel => GetRoleSplitLabel(TroopRole.PikeInfantry);
        [DataSourceProperty] public bool IsPikeInfantryRoleGridVisible => IsRoleGridVisible(TroopRole.PikeInfantry);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 0);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 1);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 2);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 3);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 4);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 5);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 6);
        [DataSourceProperty] public bool IsPikeInfantryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.PikeInfantry, 7);
        [DataSourceProperty] public string SpearInfantryRoleSplitLabel => GetRoleSplitLabel(TroopRole.SpearInfantry);
        [DataSourceProperty] public bool IsSpearInfantryRoleGridVisible => IsRoleGridVisible(TroopRole.SpearInfantry);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 0);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 1);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 2);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 3);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 4);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 5);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 6);
        [DataSourceProperty] public bool IsSpearInfantryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.SpearInfantry, 7);
        [DataSourceProperty] public string SkirmisherRoleSplitLabel => GetRoleSplitLabel(TroopRole.Skirmisher);
        [DataSourceProperty] public bool IsSkirmisherRoleGridVisible => IsRoleGridVisible(TroopRole.Skirmisher);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation1Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 0);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation2Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 1);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation3Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 2);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation4Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 3);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation5Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 4);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation6Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 5);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation7Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 6);
        [DataSourceProperty] public bool IsSkirmisherRoleFormation8Selected => IsRoleFormationMarked(TroopRole.Skirmisher, 7);
        [DataSourceProperty] public string SlingerRoleSplitLabel => GetRoleSplitLabel(TroopRole.Slinger);
        [DataSourceProperty] public bool IsSlingerRoleGridVisible => IsRoleGridVisible(TroopRole.Slinger);
        [DataSourceProperty] public bool IsSlingerRoleFormation1Selected => IsRoleFormationMarked(TroopRole.Slinger, 0);
        [DataSourceProperty] public bool IsSlingerRoleFormation2Selected => IsRoleFormationMarked(TroopRole.Slinger, 1);
        [DataSourceProperty] public bool IsSlingerRoleFormation3Selected => IsRoleFormationMarked(TroopRole.Slinger, 2);
        [DataSourceProperty] public bool IsSlingerRoleFormation4Selected => IsRoleFormationMarked(TroopRole.Slinger, 3);
        [DataSourceProperty] public bool IsSlingerRoleFormation5Selected => IsRoleFormationMarked(TroopRole.Slinger, 4);
        [DataSourceProperty] public bool IsSlingerRoleFormation6Selected => IsRoleFormationMarked(TroopRole.Slinger, 5);
        [DataSourceProperty] public bool IsSlingerRoleFormation7Selected => IsRoleFormationMarked(TroopRole.Slinger, 6);
        [DataSourceProperty] public bool IsSlingerRoleFormation8Selected => IsRoleFormationMarked(TroopRole.Slinger, 7);
        [DataSourceProperty] public string FootArcherRoleSplitLabel => GetRoleSplitLabel(TroopRole.FootArcher);
        [DataSourceProperty] public bool IsFootArcherRoleGridVisible => IsRoleGridVisible(TroopRole.FootArcher);
        [DataSourceProperty] public bool IsFootArcherRoleFormation1Selected => IsRoleFormationMarked(TroopRole.FootArcher, 0);
        [DataSourceProperty] public bool IsFootArcherRoleFormation2Selected => IsRoleFormationMarked(TroopRole.FootArcher, 1);
        [DataSourceProperty] public bool IsFootArcherRoleFormation3Selected => IsRoleFormationMarked(TroopRole.FootArcher, 2);
        [DataSourceProperty] public bool IsFootArcherRoleFormation4Selected => IsRoleFormationMarked(TroopRole.FootArcher, 3);
        [DataSourceProperty] public bool IsFootArcherRoleFormation5Selected => IsRoleFormationMarked(TroopRole.FootArcher, 4);
        [DataSourceProperty] public bool IsFootArcherRoleFormation6Selected => IsRoleFormationMarked(TroopRole.FootArcher, 5);
        [DataSourceProperty] public bool IsFootArcherRoleFormation7Selected => IsRoleFormationMarked(TroopRole.FootArcher, 6);
        [DataSourceProperty] public bool IsFootArcherRoleFormation8Selected => IsRoleFormationMarked(TroopRole.FootArcher, 7);
        [DataSourceProperty] public string CrossbowmanRoleSplitLabel => GetRoleSplitLabel(TroopRole.Crossbowman);
        [DataSourceProperty] public bool IsCrossbowmanRoleGridVisible => IsRoleGridVisible(TroopRole.Crossbowman);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation1Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 0);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation2Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 1);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation3Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 2);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation4Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 3);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation5Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 4);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation6Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 5);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation7Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 6);
        [DataSourceProperty] public bool IsCrossbowmanRoleFormation8Selected => IsRoleFormationMarked(TroopRole.Crossbowman, 7);
        [DataSourceProperty] public string MeleeCavalryRoleSplitLabel => GetRoleSplitLabel(TroopRole.MeleeCavalry);
        [DataSourceProperty] public bool IsMeleeCavalryRoleGridVisible => IsRoleGridVisible(TroopRole.MeleeCavalry);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation1Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 0);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation2Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 1);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation3Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 2);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation4Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 3);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation5Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 4);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation6Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 5);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation7Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 6);
        [DataSourceProperty] public bool IsMeleeCavalryRoleFormation8Selected => IsRoleFormationMarked(TroopRole.MeleeCavalry, 7);
        [DataSourceProperty] public string LancerRoleSplitLabel => GetRoleSplitLabel(TroopRole.Lancer);
        [DataSourceProperty] public bool IsLancerRoleGridVisible => IsRoleGridVisible(TroopRole.Lancer);
        [DataSourceProperty] public bool IsLancerRoleFormation1Selected => IsRoleFormationMarked(TroopRole.Lancer, 0);
        [DataSourceProperty] public bool IsLancerRoleFormation2Selected => IsRoleFormationMarked(TroopRole.Lancer, 1);
        [DataSourceProperty] public bool IsLancerRoleFormation3Selected => IsRoleFormationMarked(TroopRole.Lancer, 2);
        [DataSourceProperty] public bool IsLancerRoleFormation4Selected => IsRoleFormationMarked(TroopRole.Lancer, 3);
        [DataSourceProperty] public bool IsLancerRoleFormation5Selected => IsRoleFormationMarked(TroopRole.Lancer, 4);
        [DataSourceProperty] public bool IsLancerRoleFormation6Selected => IsRoleFormationMarked(TroopRole.Lancer, 5);
        [DataSourceProperty] public bool IsLancerRoleFormation7Selected => IsRoleFormationMarked(TroopRole.Lancer, 6);
        [DataSourceProperty] public bool IsLancerRoleFormation8Selected => IsRoleFormationMarked(TroopRole.Lancer, 7);
        [DataSourceProperty] public string MountedCrossbowmanRoleSplitLabel => GetRoleSplitLabel(TroopRole.MountedCrossbowman);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleGridVisible => IsRoleGridVisible(TroopRole.MountedCrossbowman);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation1Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 0);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation2Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 1);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation3Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 2);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation4Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 3);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation5Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 4);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation6Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 5);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation7Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 6);
        [DataSourceProperty] public bool IsMountedCrossbowmanRoleFormation8Selected => IsRoleFormationMarked(TroopRole.MountedCrossbowman, 7);
        [DataSourceProperty] public string MountedSlingerRoleSplitLabel => GetRoleSplitLabel(TroopRole.MountedSlinger);
        [DataSourceProperty] public bool IsMountedSlingerRoleGridVisible => IsRoleGridVisible(TroopRole.MountedSlinger);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation1Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 0);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation2Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 1);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation3Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 2);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation4Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 3);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation5Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 4);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation6Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 5);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation7Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 6);
        [DataSourceProperty] public bool IsMountedSlingerRoleFormation8Selected => IsRoleFormationMarked(TroopRole.MountedSlinger, 7);
        [DataSourceProperty] public string HorseArcherRoleSplitLabel => GetRoleSplitLabel(TroopRole.HorseArcher);
        [DataSourceProperty] public bool IsHorseArcherRoleGridVisible => IsRoleGridVisible(TroopRole.HorseArcher);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation1Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 0);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation2Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 1);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation3Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 2);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation4Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 3);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation5Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 4);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation6Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 5);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation7Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 6);
        [DataSourceProperty] public bool IsHorseArcherRoleFormation8Selected => IsRoleFormationMarked(TroopRole.HorseArcher, 7);
        [DataSourceProperty] public string MountedSkirmisherRoleSplitLabel => GetRoleSplitLabel(TroopRole.MountedSkirmisher);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleGridVisible => IsRoleGridVisible(TroopRole.MountedSkirmisher);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation1Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 0);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation2Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 1);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation3Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 2);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation4Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 3);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation5Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 4);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation6Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 5);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation7Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 6);
        [DataSourceProperty] public bool IsMountedSkirmisherRoleFormation8Selected => IsRoleFormationMarked(TroopRole.MountedSkirmisher, 7);

        [DataSourceProperty] public bool IsCustomEditorVisible => IsFormationBadgeVisible;
        [DataSourceProperty] public bool IsFormationEditorVisible => IsFormationBadgeVisible &&
            (Settings.Instance?.ShowAdvancedFormationEditor ?? true) && (ViewModel?.IsSelected ?? false);
        [DataSourceProperty] public bool HasAdvancedFormationPlan => AdvancedPlansEnabled && ViewModel?.Character != null &&
            FormationAssignmentStore.TryGetDeploymentPlan(ViewModel.Character.StringId, out _);
        [DataSourceProperty] public bool CanClearAdvancedFormationPlan => IsFormationBadgeVisible && AdvancedPlansEnabled;
        [DataSourceProperty] public bool CanRestoreAdvancedFormationPlan => IsFormationBadgeVisible && AdvancedPlansEnabled &&
            (CanRestoreSavedFormationPlan || CanRestoreArchivedFormationPlan);
        [DataSourceProperty] public bool CanSaveAdvancedFormationPlan => IsFormationBadgeVisible && AdvancedPlansEnabled && _draft.CanSave(HasAdvancedFormationPlan);
        [DataSourceProperty] public string AdvancedFormationEditorTitle
        {
            get
            {
                bool hasSavedPlan = HasAdvancedFormationPlan;
                if (_draft.IsClearRequested)
                    return hasSavedPlan ? L.Text("{=fm_party_clear_pending_plan_active}Clear pending · plan active") : L.Text("{=fm_party_empty_advanced_draft}Empty advanced draft");
                if (_draft.IsDirty)
                    return L.Text("{=fm_party_advanced_plan_draft}Advanced plan draft");
                if (hasSavedPlan)
                    return L.Text("{=fm_party_advanced_formation_plan}Advanced formation plan");
                if (CanRestoreArchivedFormationPlan)
                    return L.Text("{=fm_party_inactive_formation_plan}Inactive formation plan");
                return _draft.CanSave(hasSavedPlan: false) ? L.Text("{=fm_party_formation_split_preview}Formation split preview") : L.Text("{=fm_party_no_advanced_plan}No advanced plan");
            }
        }
        private bool CanRestoreSavedFormationPlan => _draft.CanRestoreSaved(HasAdvancedFormationPlan);
        private bool CanRestoreArchivedFormationPlan => !HasAdvancedFormationPlan && ViewModel?.Character != null &&
            FormationAssignmentStore.TryGetRestorableDeploymentPlan(ViewModel.Character.StringId, out var archive) &&
            _draft.CanRestoreArchive(archive);
        [DataSourceProperty] public bool IsFormationEditorSliderVisible => IsFormationEditorVisible && _selectedCustomFormationIndex >= 0;
        [DataSourceProperty] public bool IsCustomFormationSelected => _selectedCustomFormationIndex >= 0;
        [DataSourceProperty] public bool IsFormation1Selected => _selectedCustomFormationIndex == 0;
        [DataSourceProperty] public bool IsFormation2Selected => _selectedCustomFormationIndex == 1;
        [DataSourceProperty] public bool IsFormation3Selected => _selectedCustomFormationIndex == 2;
        [DataSourceProperty] public bool IsFormation4Selected => _selectedCustomFormationIndex == 3;
        [DataSourceProperty] public bool IsFormation5Selected => _selectedCustomFormationIndex == 4;
        [DataSourceProperty] public bool IsFormation6Selected => _selectedCustomFormationIndex == 5;
        [DataSourceProperty] public bool IsFormation7Selected => _selectedCustomFormationIndex == 6;
        [DataSourceProperty] public bool IsFormation8Selected => _selectedCustomFormationIndex == 7;
        [DataSourceProperty] public bool IsFormation1Active => _editorFormationActive[0];
        [DataSourceProperty] public bool IsFormation2Active => _editorFormationActive[1];
        [DataSourceProperty] public bool IsFormation3Active => _editorFormationActive[2];
        [DataSourceProperty] public bool IsFormation4Active => _editorFormationActive[3];
        [DataSourceProperty] public bool IsFormation5Active => _editorFormationActive[4];
        [DataSourceProperty] public bool IsFormation6Active => _editorFormationActive[5];
        [DataSourceProperty] public bool IsFormation7Active => _editorFormationActive[6];
        [DataSourceProperty] public bool IsFormation8Active => _editorFormationActive[7];
        [DataSourceProperty] public string Formation1ButtonLabel => GetFormationButtonLabel(0, "I");
        [DataSourceProperty] public string Formation2ButtonLabel => GetFormationButtonLabel(1, "II");
        [DataSourceProperty] public string Formation3ButtonLabel => GetFormationButtonLabel(2, "III");
        [DataSourceProperty] public string Formation4ButtonLabel => GetFormationButtonLabel(3, "IV");
        [DataSourceProperty] public string Formation5ButtonLabel => GetFormationButtonLabel(4, "V");
        [DataSourceProperty] public string Formation6ButtonLabel => GetFormationButtonLabel(5, "VI");
        [DataSourceProperty] public string Formation7ButtonLabel => GetFormationButtonLabel(6, "VII");
        [DataSourceProperty] public string Formation8ButtonLabel => GetFormationButtonLabel(7, "VIII");
        [DataSourceProperty] public string Formation1TargetText => _targetTexts[0];
        [DataSourceProperty] public string Formation2TargetText => _targetTexts[1];
        [DataSourceProperty] public string Formation3TargetText => _targetTexts[2];
        [DataSourceProperty] public string Formation4TargetText => _targetTexts[3];
        [DataSourceProperty] public string Formation5TargetText => _targetTexts[4];
        [DataSourceProperty] public string Formation6TargetText => _targetTexts[5];
        [DataSourceProperty] public string Formation7TargetText => _targetTexts[6];
        [DataSourceProperty] public string Formation8TargetText => _targetTexts[7];
        [DataSourceProperty] public string Formation1AssignedText => _assignedTexts[0];
        [DataSourceProperty] public string Formation2AssignedText => _assignedTexts[1];
        [DataSourceProperty] public string Formation3AssignedText => _assignedTexts[2];
        [DataSourceProperty] public string Formation4AssignedText => _assignedTexts[3];
        [DataSourceProperty] public string Formation5AssignedText => _assignedTexts[4];
        [DataSourceProperty] public string Formation6AssignedText => _assignedTexts[5];
        [DataSourceProperty] public string Formation7AssignedText => _assignedTexts[6];
        [DataSourceProperty] public string Formation8AssignedText => _assignedTexts[7];
        [DataSourceProperty] public string Formation1WeightText => _weightTexts[0];
        [DataSourceProperty] public string Formation2WeightText => _weightTexts[1];
        [DataSourceProperty] public string Formation3WeightText => _weightTexts[2];
        [DataSourceProperty] public string Formation4WeightText => _weightTexts[3];
        [DataSourceProperty] public string Formation5WeightText => _weightTexts[4];
        [DataSourceProperty] public string Formation6WeightText => _weightTexts[5];
        [DataSourceProperty] public string Formation7WeightText => _weightTexts[6];
        [DataSourceProperty] public string Formation8WeightText => _weightTexts[7];

        [DataSourceProperty] public string SelectedFormationLabel => _selectedCustomFormationIndex < 0
            ? L.Text("{=fm_party_select_an_active_formation_or_click_add}Select an active formation, or click + Add formation")
            : L.Text("{=fm_party_formation}Formation {VALUE} — click its numeral again to remove", ("VALUE", Labels[_selectedCustomFormationIndex + 1]));
        [DataSourceProperty] public string SaveLabel => L.Text("{=fm_label_save}Save");
        [DataSourceProperty] public string ClearLabel => L.Text("{=fm_label_clear}Clear");
        [DataSourceProperty] public string RestoreLabel => L.Text("{=fm_label_restore}Restore");
        [DataSourceProperty] public string WeightShareOfSurplusTroopsLabel => L.Text("{=fm_label_weight_share_of_surplus_troops}Weight (share of surplus troops)");
        [DataSourceProperty] public string ProfilesLabel => L.Text("{=fm_label_profiles}Profiles");
        [DataSourceProperty] public string SaveProfileLabel => L.Text("{=fm_label_save_profile}Save profile");
        [DataSourceProperty] public string SaveAsLabel => L.Text("{=fm_label_save_as}Save as");
        [DataSourceProperty] public string RoleFormationPlansLabel => L.Text("{=fm_label_role_formation_plans}Role formation plans");
        [DataSourceProperty] public string ModeLabel => L.Text("{=fm_label_mode}Mode");
        [DataSourceProperty] public string ToggleFormationsToSplitEvenlyLabel => L.Text("{=fm_label_toggle_formations_to_split_evenly}Toggle formations to split evenly");
        [DataSourceProperty] public string LightInfantryLabel => L.Text("{=fm_label_light_infantry}Light infantry");
        [DataSourceProperty] public string ShieldInfantryLabel => L.Text("{=fm_label_shield_infantry}Shield infantry");
        [DataSourceProperty] public string ShockInfantryLabel => L.Text("{=fm_label_shock_infantry}Shock infantry");
        [DataSourceProperty] public string SpearInfantryLabel => L.Text("{=fm_label_spear_infantry}Spear infantry");
        [DataSourceProperty] public string PikeInfantryLabel => L.Text("{=fm_label_pike_infantry}Pike infantry");
        [DataSourceProperty] public string FootSkirmisherLabel => L.Text("{=fm_label_foot_skirmisher}Foot skirmisher");
        [DataSourceProperty] public string SlingerLabel => ProfileText.Label(nameof(TroopRole.Slinger));
        [DataSourceProperty] public string MountedCrossbowmanLabel => ProfileText.Label(nameof(TroopRole.MountedCrossbowman));
        [DataSourceProperty] public string MountedSlingerLabel => ProfileText.Label(nameof(TroopRole.MountedSlinger));
        [DataSourceProperty] public string FootArcherLabel => L.Text("{=fm_label_foot_archer}Foot archer");
        [DataSourceProperty] public string CrossbowmanLabel => L.Text("{=fm_label_crossbowman}Crossbowman");
        [DataSourceProperty] public string MeleeCavalryLabel => L.Text("{=fm_label_melee_cavalry}Melee cavalry");
        [DataSourceProperty] public string LancerLabel => L.Text("{=fm_label_lancer}Lancer");
        [DataSourceProperty] public string MountedSkirmisherLabel => L.Text("{=fm_label_mounted_skirmisher}Mounted skirmisher");
        [DataSourceProperty] public string HorseArcherLabel => L.Text("{=fm_label_horse_archer}Horse archer");
        [DataSourceProperty] public string SelectedFormationTargetText => L.Text("{=fm_party_target_selected}Target: {VALUE}", ("VALUE", SelectedFormationTarget));
        [DataSourceProperty] public string SelectedFormationWeightText => L.Text("{=fm_party_weight_selected}Weight: {VALUE}", ("VALUE", SelectedFormationWeight));
        [DataSourceProperty] public int SelectedFormationTargetMax => GetSelectedTargetMaximum();

        [DataSourceProperty]
        public int SelectedFormationTarget
        {
            get => _selectedCustomFormationIndex < 0 ? 0 : _draft.GetTarget(_selectedCustomFormationIndex);
            set => SetSelectedTarget(value);
        }

        [DataSourceProperty]
        public int SelectedFormationWeight
        {
            get => _selectedCustomFormationIndex < 0 ? 0 : _draft.GetWeight(_selectedCustomFormationIndex);
            set => SetSelectedWeight(value);
        }

        [DataSourceMethod]
        public void ExecuteCycleFormation()
        {
            var character = ViewModel?.Character;
            if (character == null) return;
            if (AdvancedPlansEnabled && FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out _))
            {
                ShowCustomPlanHint();
                return;
            }

            int next = FormationAssignmentStore.GetAssignment(character.StringId) + 1;
            if (next > 7) next = -1;
            if (next < 0) FormationAssignmentStore.ClearAssignment(character.StringId);
            else FormationAssignmentStore.SetAssignment(character.StringId, next);
            FormationAssignmentStore.Save();
            Refresh();
        }

        [DataSourceMethod] public void ExecuteCycleLightInfantryRoleSplit() => CycleRoleSplit(TroopRole.LightInfantry);
        [DataSourceMethod] public void ExecuteCycleShieldInfantryRoleSplit() => CycleRoleSplit(TroopRole.ShieldInfantry);
        [DataSourceMethod] public void ExecuteCycleShockInfantryRoleSplit() => CycleRoleSplit(TroopRole.ShockInfantry);
        [DataSourceMethod] public void ExecuteCyclePikeInfantryRoleSplit() => CycleRoleSplit(TroopRole.PikeInfantry);
        [DataSourceMethod] public void ExecuteCycleSkirmisherRoleSplit() => CycleRoleSplit(TroopRole.Skirmisher);
        [DataSourceMethod] public void ExecuteCycleSpearInfantryRoleSplit() => CycleRoleSplit(TroopRole.SpearInfantry);
        [DataSourceMethod] public void ExecuteCycleSlingerRoleSplit() => CycleRoleSplit(TroopRole.Slinger);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation1() => ToggleRoleFormation(TroopRole.Slinger, 0);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation2() => ToggleRoleFormation(TroopRole.Slinger, 1);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation3() => ToggleRoleFormation(TroopRole.Slinger, 2);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation4() => ToggleRoleFormation(TroopRole.Slinger, 3);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation5() => ToggleRoleFormation(TroopRole.Slinger, 4);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation6() => ToggleRoleFormation(TroopRole.Slinger, 5);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation7() => ToggleRoleFormation(TroopRole.Slinger, 6);
        [DataSourceMethod] public void ExecuteToggleSlingerRoleFormation8() => ToggleRoleFormation(TroopRole.Slinger, 7);
        [DataSourceMethod] public void ExecuteCycleFootArcherRoleSplit() => CycleRoleSplit(TroopRole.FootArcher);
        [DataSourceMethod] public void ExecuteCycleCrossbowmanRoleSplit() => CycleRoleSplit(TroopRole.Crossbowman);
        [DataSourceMethod] public void ExecuteCycleMeleeCavalryRoleSplit() => CycleRoleSplit(TroopRole.MeleeCavalry);
        [DataSourceMethod] public void ExecuteCycleLancerRoleSplit() => CycleRoleSplit(TroopRole.Lancer);
        [DataSourceMethod] public void ExecuteCycleMountedCrossbowmanRoleSplit() => CycleRoleSplit(TroopRole.MountedCrossbowman);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation1() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 0);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation2() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 1);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation3() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 2);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation4() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 3);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation5() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 4);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation6() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 5);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation7() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 6);
        [DataSourceMethod] public void ExecuteToggleMountedCrossbowmanRoleFormation8() => ToggleRoleFormation(TroopRole.MountedCrossbowman, 7);
        [DataSourceMethod] public void ExecuteCycleMountedSlingerRoleSplit() => CycleRoleSplit(TroopRole.MountedSlinger);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation1() => ToggleRoleFormation(TroopRole.MountedSlinger, 0);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation2() => ToggleRoleFormation(TroopRole.MountedSlinger, 1);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation3() => ToggleRoleFormation(TroopRole.MountedSlinger, 2);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation4() => ToggleRoleFormation(TroopRole.MountedSlinger, 3);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation5() => ToggleRoleFormation(TroopRole.MountedSlinger, 4);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation6() => ToggleRoleFormation(TroopRole.MountedSlinger, 5);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation7() => ToggleRoleFormation(TroopRole.MountedSlinger, 6);
        [DataSourceMethod] public void ExecuteToggleMountedSlingerRoleFormation8() => ToggleRoleFormation(TroopRole.MountedSlinger, 7);
        [DataSourceMethod] public void ExecuteCycleHorseArcherRoleSplit() => CycleRoleSplit(TroopRole.HorseArcher);
        [DataSourceMethod] public void ExecuteCycleMountedSkirmisherRoleSplit() => CycleRoleSplit(TroopRole.MountedSkirmisher);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation1() => ToggleRoleFormation(TroopRole.LightInfantry, 0);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation2() => ToggleRoleFormation(TroopRole.LightInfantry, 1);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation3() => ToggleRoleFormation(TroopRole.LightInfantry, 2);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation4() => ToggleRoleFormation(TroopRole.LightInfantry, 3);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation5() => ToggleRoleFormation(TroopRole.LightInfantry, 4);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation6() => ToggleRoleFormation(TroopRole.LightInfantry, 5);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation7() => ToggleRoleFormation(TroopRole.LightInfantry, 6);
        [DataSourceMethod] public void ExecuteToggleLightInfantryRoleFormation8() => ToggleRoleFormation(TroopRole.LightInfantry, 7);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation1() => ToggleRoleFormation(TroopRole.ShieldInfantry, 0);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation2() => ToggleRoleFormation(TroopRole.ShieldInfantry, 1);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation3() => ToggleRoleFormation(TroopRole.ShieldInfantry, 2);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation4() => ToggleRoleFormation(TroopRole.ShieldInfantry, 3);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation5() => ToggleRoleFormation(TroopRole.ShieldInfantry, 4);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation6() => ToggleRoleFormation(TroopRole.ShieldInfantry, 5);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation7() => ToggleRoleFormation(TroopRole.ShieldInfantry, 6);
        [DataSourceMethod] public void ExecuteToggleShieldInfantryRoleFormation8() => ToggleRoleFormation(TroopRole.ShieldInfantry, 7);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation1() => ToggleRoleFormation(TroopRole.ShockInfantry, 0);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation2() => ToggleRoleFormation(TroopRole.ShockInfantry, 1);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation3() => ToggleRoleFormation(TroopRole.ShockInfantry, 2);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation4() => ToggleRoleFormation(TroopRole.ShockInfantry, 3);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation5() => ToggleRoleFormation(TroopRole.ShockInfantry, 4);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation6() => ToggleRoleFormation(TroopRole.ShockInfantry, 5);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation7() => ToggleRoleFormation(TroopRole.ShockInfantry, 6);
        [DataSourceMethod] public void ExecuteToggleShockInfantryRoleFormation8() => ToggleRoleFormation(TroopRole.ShockInfantry, 7);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation1() => ToggleRoleFormation(TroopRole.PikeInfantry, 0);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation2() => ToggleRoleFormation(TroopRole.PikeInfantry, 1);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation3() => ToggleRoleFormation(TroopRole.PikeInfantry, 2);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation4() => ToggleRoleFormation(TroopRole.PikeInfantry, 3);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation5() => ToggleRoleFormation(TroopRole.PikeInfantry, 4);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation6() => ToggleRoleFormation(TroopRole.PikeInfantry, 5);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation7() => ToggleRoleFormation(TroopRole.PikeInfantry, 6);
        [DataSourceMethod] public void ExecuteTogglePikeInfantryRoleFormation8() => ToggleRoleFormation(TroopRole.PikeInfantry, 7);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation1() => ToggleRoleFormation(TroopRole.SpearInfantry, 0);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation2() => ToggleRoleFormation(TroopRole.SpearInfantry, 1);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation3() => ToggleRoleFormation(TroopRole.SpearInfantry, 2);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation4() => ToggleRoleFormation(TroopRole.SpearInfantry, 3);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation5() => ToggleRoleFormation(TroopRole.SpearInfantry, 4);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation6() => ToggleRoleFormation(TroopRole.SpearInfantry, 5);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation7() => ToggleRoleFormation(TroopRole.SpearInfantry, 6);
        [DataSourceMethod] public void ExecuteToggleSpearInfantryRoleFormation8() => ToggleRoleFormation(TroopRole.SpearInfantry, 7);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation1() => ToggleRoleFormation(TroopRole.Skirmisher, 0);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation2() => ToggleRoleFormation(TroopRole.Skirmisher, 1);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation3() => ToggleRoleFormation(TroopRole.Skirmisher, 2);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation4() => ToggleRoleFormation(TroopRole.Skirmisher, 3);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation5() => ToggleRoleFormation(TroopRole.Skirmisher, 4);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation6() => ToggleRoleFormation(TroopRole.Skirmisher, 5);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation7() => ToggleRoleFormation(TroopRole.Skirmisher, 6);
        [DataSourceMethod] public void ExecuteToggleSkirmisherRoleFormation8() => ToggleRoleFormation(TroopRole.Skirmisher, 7);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation1() => ToggleRoleFormation(TroopRole.FootArcher, 0);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation2() => ToggleRoleFormation(TroopRole.FootArcher, 1);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation3() => ToggleRoleFormation(TroopRole.FootArcher, 2);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation4() => ToggleRoleFormation(TroopRole.FootArcher, 3);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation5() => ToggleRoleFormation(TroopRole.FootArcher, 4);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation6() => ToggleRoleFormation(TroopRole.FootArcher, 5);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation7() => ToggleRoleFormation(TroopRole.FootArcher, 6);
        [DataSourceMethod] public void ExecuteToggleFootArcherRoleFormation8() => ToggleRoleFormation(TroopRole.FootArcher, 7);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation1() => ToggleRoleFormation(TroopRole.Crossbowman, 0);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation2() => ToggleRoleFormation(TroopRole.Crossbowman, 1);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation3() => ToggleRoleFormation(TroopRole.Crossbowman, 2);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation4() => ToggleRoleFormation(TroopRole.Crossbowman, 3);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation5() => ToggleRoleFormation(TroopRole.Crossbowman, 4);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation6() => ToggleRoleFormation(TroopRole.Crossbowman, 5);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation7() => ToggleRoleFormation(TroopRole.Crossbowman, 6);
        [DataSourceMethod] public void ExecuteToggleCrossbowmanRoleFormation8() => ToggleRoleFormation(TroopRole.Crossbowman, 7);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation1() => ToggleRoleFormation(TroopRole.MeleeCavalry, 0);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation2() => ToggleRoleFormation(TroopRole.MeleeCavalry, 1);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation3() => ToggleRoleFormation(TroopRole.MeleeCavalry, 2);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation4() => ToggleRoleFormation(TroopRole.MeleeCavalry, 3);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation5() => ToggleRoleFormation(TroopRole.MeleeCavalry, 4);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation6() => ToggleRoleFormation(TroopRole.MeleeCavalry, 5);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation7() => ToggleRoleFormation(TroopRole.MeleeCavalry, 6);
        [DataSourceMethod] public void ExecuteToggleMeleeCavalryRoleFormation8() => ToggleRoleFormation(TroopRole.MeleeCavalry, 7);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation1() => ToggleRoleFormation(TroopRole.Lancer, 0);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation2() => ToggleRoleFormation(TroopRole.Lancer, 1);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation3() => ToggleRoleFormation(TroopRole.Lancer, 2);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation4() => ToggleRoleFormation(TroopRole.Lancer, 3);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation5() => ToggleRoleFormation(TroopRole.Lancer, 4);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation6() => ToggleRoleFormation(TroopRole.Lancer, 5);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation7() => ToggleRoleFormation(TroopRole.Lancer, 6);
        [DataSourceMethod] public void ExecuteToggleLancerRoleFormation8() => ToggleRoleFormation(TroopRole.Lancer, 7);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation1() => ToggleRoleFormation(TroopRole.HorseArcher, 0);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation2() => ToggleRoleFormation(TroopRole.HorseArcher, 1);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation3() => ToggleRoleFormation(TroopRole.HorseArcher, 2);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation4() => ToggleRoleFormation(TroopRole.HorseArcher, 3);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation5() => ToggleRoleFormation(TroopRole.HorseArcher, 4);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation6() => ToggleRoleFormation(TroopRole.HorseArcher, 5);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation7() => ToggleRoleFormation(TroopRole.HorseArcher, 6);
        [DataSourceMethod] public void ExecuteToggleHorseArcherRoleFormation8() => ToggleRoleFormation(TroopRole.HorseArcher, 7);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation1() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 0);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation2() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 1);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation3() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 2);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation4() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 3);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation5() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 4);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation6() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 5);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation7() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 6);
        [DataSourceMethod] public void ExecuteToggleMountedSkirmisherRoleFormation8() => ToggleRoleFormation(TroopRole.MountedSkirmisher, 7);
        [DataSourceMethod] public void ExecuteSaveRolePlan() => SaveRolePlan();
        [DataSourceMethod] public void ExecuteClearRolePlan() => ClearRolePlan();
        [DataSourceMethod] public void ExecuteRestoreRolePlan() => RestoreRolePlan();

        private bool IsPlayerHeroRow => ViewModel?.Character is CharacterObject character &&
                                        character.HeroObject != null && ReferenceEquals(character.HeroObject, Hero.MainHero);

        private bool IsRoleFormationMarked(TroopRole role, int formationIndex)
        {
            int[] assignments = GetDisplayedRoleAssignments(role);
            return assignments.Contains(formationIndex);
        }

        private bool IsRoleGridVisible(TroopRole role)
            => GetDisplayedRoleSplitEnabled(role);

        private string GetRoleSplitLabel(TroopRole role)
            => GetDisplayedRoleSplitEnabled(role) ? L.Text("{=fm_party_split}Split") : L.Text("{=fm_party_default}Default");

        private void CycleRoleSplit(TroopRole role)
        {
            SetRoleSplitEnabledDraft(role, !GetDisplayedRoleSplitEnabled(role));
        }

        private void ToggleRoleFormation(TroopRole role, int formationIndex)
        {
            var assignments = GetDisplayedRoleAssignments(role).ToList();
            if (!GetDisplayedRoleSplitEnabled(role))
                return;

            if (!assignments.Remove(formationIndex))
                assignments.Add(formationIndex);

            SetRolePlanDraft(role, assignments);
        }

        private int[] GetDisplayedRoleAssignments(TroopRole role)
            => _rolePlanDraft.TryGetValue(role, out int[]? assignments)
                ? assignments
                : FormationAssignmentStore.GetRoleAssignments(role);

        private bool GetDisplayedRoleSplitEnabled(TroopRole role)
            => _roleSplitEnabledDraft.TryGetValue(role, out bool enabled)
                ? enabled
                : FormationAssignmentStore.GetRoleSplitEnabled(role);

        private void SetRolePlanDraft(TroopRole role, IEnumerable<int> assignments)
        {
            _rolePlanDraft[role] = assignments
                .Where(FormationPlanNormalizer.IsValidFormationIndex)
                .Distinct()
                .OrderBy(index => index)
                .ToArray();
            PersistRoleDraft(role);
        }

        private void SetRoleSplitEnabledDraft(TroopRole role, bool enabled)
        {
            _roleSplitEnabledDraft[role] = enabled;
            PersistRoleDraft(role);
        }

        private void SaveRolePlan()
        {
            if (ProfileManager.CampaignState is not { } state || !CanSaveRolePlan) return;

            state.ApplyPendingRoles(state.Working);
            state.PendingRoles.Clear();
            RestorePendingRoles();
            FormationAssignmentStore.Save();
            RefreshRolePlanBindings();
        }

        private void ClearRolePlan()
        {
            if (ProfileManager.CampaignState is not { } state) return;

            state.PendingRoles.Clear();
            foreach (string key in state.Working.RoleAssignments.Keys)
                state.PendingRoles[key] = null;

            RestorePendingRoles();
            FinishRoleEdit();
        }

        private void RestoreRolePlan()
        {
            if (ProfileManager.CampaignState is not { } state || !CanRestoreRolePlan) return;

            state.PendingRoles.Clear();
            if (state.Working.RoleAssignments.Count == 0)
            {
                foreach (var pair in state.Working.ArchivedRoleAssignments)
                    state.PendingRoles[pair.Key] = pair.Value;

                RestorePendingRoles();
                FinishRoleEdit();
                return;
            }

            RestorePendingRoles();
            FormationAssignmentStore.Save();
            RefreshRolePlanBindings();
        }

        private void FinishRoleEdit()
        {
            if (Settings.Instance?.AutosaveAdvancedFormationPlans == true && CanSaveRolePlan)
            {
                SaveRolePlan();
                return;
            }

            FormationAssignmentStore.Save();
            RefreshRolePlanBindings();
        }

        private void RefreshRolePlanBindings()
        {
            OnPropertyChanged(nameof(IsRolePlanBadgeVisible));
            OnPropertyChanged(nameof(CanSaveRolePlan));
            OnPropertyChanged(nameof(CanClearRolePlan));
            OnPropertyChanged(nameof(CanRestoreRolePlan));
            foreach (TroopRole role in TroopRoleCatalog.All)
            {
                string roleName = role.ToString();
                OnPropertyChanged($"{roleName}RoleSplitLabel");
                OnPropertyChanged($"Is{roleName}RoleGridVisible");
                for (int formation = 1; formation <= 8; formation++)
                    OnPropertyChanged($"Is{roleName}RoleFormation{formation}Selected");
            }
        }

        [DataSourceMethod]
        public void ExecuteClearFormation()
        {
            var character = ViewModel?.Character;
            if (character == null) return;
            if (AdvancedPlansEnabled && FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out _))
            {
                ShowCustomPlanHint();
                return;
            }
            FormationAssignmentStore.ClearAssignment(character.StringId);
            FormationAssignmentStore.Save();
            Refresh();
        }

        [DataSourceMethod]
        public void ExecuteCycleSecondaryFormation()
        {
            var character = ViewModel?.Character;
            if (character == null) return;
            if (AdvancedPlansEnabled && FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out _))
            {
                ShowCustomPlanHint();
                return;
            }

            int primary = FormationAssignmentStore.GetAssignment(character.StringId);
            if (primary < 0)
            {
                FormationAssignmentStore.SetAssignment(character.StringId, 0);
            }
            else
            {
                int next = FormationAssignmentStore.GetSecondaryAssignment(character.StringId);
                do { next++; if (next > 7) { next = -1; break; } } while (next == primary);
                if (next < 0) FormationAssignmentStore.ClearSecondaryAssignment(character.StringId);
                else FormationAssignmentStore.SetSecondaryAssignment(character.StringId, next);
            }
            FormationAssignmentStore.Save();
            Refresh();
        }

        [DataSourceMethod]
        public void ExecuteClearSecondaryFormation()
        {
            var character = ViewModel?.Character;
            if (character == null) return;
            if (AdvancedPlansEnabled && FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out _))
            {
                ShowCustomPlanHint();
                return;
            }
            FormationAssignmentStore.ClearSecondaryAssignment(character.StringId);
            FormationAssignmentStore.Save();
            Refresh();
        }

        [DataSourceMethod]
        public void ExecuteClearAdvancedFormationPlan()
        {
            if (!CanClearAdvancedFormationPlan) return;

            _draft.Clear();
            _selectedCustomFormationIndex = -1;
            MarkDraftChanged();
            RefreshEditorValues();
        }

        [DataSourceMethod]
        public void ExecuteRestoreAdvancedFormationPlan()
        {
            var character = ViewModel?.Character;
            if (character == null || !CanRestoreAdvancedFormationPlan) return;

            CancelPendingSliderEdit();
            _selectedCustomFormationIndex = -1;
            if (CanRestoreSavedFormationPlan)
            {
                ProfileManager.ClearPlanDraft(character.StringId);
                _draft.Reset();
                FormationAssignmentStore.Save();
                Refresh();
                return;
            }

            if (!FormationAssignmentStore.TryGetArchivedDeploymentPlanCopy(character.StringId, out var plan))
                return;

            _draft.Load(plan!);
            MarkDraftChanged();
            RefreshEditorValues();
        }

        [DataSourceMethod]
        public void ExecuteSaveAdvancedFormationPlan()
        {
            var character = ViewModel?.Character;
            if (character == null || !CanSaveAdvancedFormationPlan) return;

            CancelPendingSliderEdit();
            if (_draft.IsClearRequested)
                FormationAssignmentStore.ClearDeploymentPlan(character.StringId);
            else
                FormationAssignmentStore.SaveCustomPlan(character.StringId, _draft.Targets, _draft.Weights);
            ProfileManager.ClearPlanDraft(character.StringId);
            FormationAssignmentStore.Save();
            _draft.MarkSaved();
            Refresh();
        }

        [DataSourceMethod] public void ExecuteSelectCustomFormation1() => SelectCustomFormation(0);
        [DataSourceMethod] public void ExecuteSelectCustomFormation2() => SelectCustomFormation(1);
        [DataSourceMethod] public void ExecuteSelectCustomFormation3() => SelectCustomFormation(2);
        [DataSourceMethod] public void ExecuteSelectCustomFormation4() => SelectCustomFormation(3);
        [DataSourceMethod] public void ExecuteSelectCustomFormation5() => SelectCustomFormation(4);
        [DataSourceMethod] public void ExecuteSelectCustomFormation6() => SelectCustomFormation(5);
        [DataSourceMethod] public void ExecuteSelectCustomFormation7() => SelectCustomFormation(6);
        [DataSourceMethod] public void ExecuteSelectCustomFormation8() => SelectCustomFormation(7);

        private void SelectCustomFormation(int formationIndex)
        {
            if (!_editorFormationActive[formationIndex])
            {
                SelectOrActivateFormation(formationIndex);
                return;
            }
            if (_selectedCustomFormationIndex == formationIndex)
            {
                DeactivateFormation(formationIndex);
                return;
            }
            _selectedCustomFormationIndex = formationIndex;
            NotifyEditorSelectionChanged();
        }

        private string GetFormationButtonLabel(int formationIndex, string numeral)
            => !_editorFormationActive[formationIndex] ? "+" : _selectedCustomFormationIndex == formationIndex ? "×" : numeral;

        private void SetSelectedTarget(int value)
        {
            if (_selectedCustomFormationIndex < 0) return;
            EnsureDraftInitialized();
            int readyCount = GetReadyTroopCount();
            var previous = GetSliderEditorState();
            if (!_draft.SetTarget(_selectedCustomFormationIndex, value, readyCount)) return;
            RefreshSliderEdit(previous, readyCount);
            OnPropertyChanged(nameof(SelectedFormationTargetText));
        }

        private void SetSelectedWeight(int value)
        {
            if (_selectedCustomFormationIndex < 0) return;
            EnsureDraftInitialized();
            var previous = GetSliderEditorState();
            if (!_draft.SetWeight(_selectedCustomFormationIndex, value)) return;
            RefreshSliderEdit(previous, GetReadyTroopCount());
            OnPropertyChanged(nameof(SelectedFormationWeightText));
        }

        private (bool Dirty, bool Clear, bool CanSave, bool CanRestore) GetSliderEditorState()
            => (_draft.IsDirty, _draft.IsClearRequested, CanSaveAdvancedFormationPlan, CanRestoreAdvancedFormationPlan);

        private void RefreshSliderEdit((bool Dirty, bool Clear, bool CanSave, bool CanRestore) previous, int readyCount)
        {
            if (_pendingSliderEdit != this) FlushPendingSliderEdit();
            _pendingSliderEdit = this;
            _lastSliderEditTick = Environment.TickCount;

            if (!_draft.IsActive(_selectedCustomFormationIndex))
            {
                RefreshEditorValues();
                return;
            }

            RefreshAllocationValues(readyCount, refreshFormationSlots: false);
            if (previous.Dirty != _draft.IsDirty || previous.Clear != _draft.IsClearRequested)
                OnPropertyChanged(nameof(AdvancedFormationEditorTitle));
            if (previous.CanSave != CanSaveAdvancedFormationPlan)
                OnPropertyChanged(nameof(CanSaveAdvancedFormationPlan));
            if (previous.CanRestore != CanRestoreAdvancedFormationPlan)
                OnPropertyChanged(nameof(CanRestoreAdvancedFormationPlan));
        }

        internal static void TickSliderEdit()
        {
            if (_pendingSliderEdit != null && unchecked(Environment.TickCount - _lastSliderEditTick) >= 150)
                FlushPendingSliderEdit();
        }

        internal static void FlushPendingSliderEdit()
        {
            var editor = _pendingSliderEdit;
            _pendingSliderEdit = null;
            editor?.MarkDraftChanged();
        }

        private void CancelPendingSliderEdit()
        {
            if (_pendingSliderEdit == this) _pendingSliderEdit = null;
        }

        private int GetSelectedTargetMaximum()
        {
            if (_selectedCustomFormationIndex < 0) return 0;
            return _draft.GetTargetMaximum(_selectedCustomFormationIndex, GetReadyTroopCount());
        }

        private int GetReadyTroopCount()
        {
            var character = ViewModel?.Character;
            var roster = MobileParty.MainParty?.MemberRoster;
            if (character == null || roster == null) return 0;
            for (int i = 0; i < roster.Count; i++)
            {
                var element = roster.GetElementCopyAtIndex(i);
                if (element.Character == character)
                    return Math.Max(0, element.Number - element.WoundedNumber);
            }
            return 0;
        }

        [DataSourceMethod] public void ExecuteSelectOrActivateFormation1() => SelectOrActivateFormation(0);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation2() => SelectOrActivateFormation(1);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation3() => SelectOrActivateFormation(2);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation4() => SelectOrActivateFormation(3);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation5() => SelectOrActivateFormation(4);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation6() => SelectOrActivateFormation(5);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation7() => SelectOrActivateFormation(6);
        [DataSourceMethod] public void ExecuteSelectOrActivateFormation8() => SelectOrActivateFormation(7);
        [DataSourceMethod] public void ExecuteDeactivateFormation1() => DeactivateFormation(0);
        [DataSourceMethod] public void ExecuteDeactivateFormation2() => DeactivateFormation(1);
        [DataSourceMethod] public void ExecuteDeactivateFormation3() => DeactivateFormation(2);
        [DataSourceMethod] public void ExecuteDeactivateFormation4() => DeactivateFormation(3);
        [DataSourceMethod] public void ExecuteDeactivateFormation5() => DeactivateFormation(4);
        [DataSourceMethod] public void ExecuteDeactivateFormation6() => DeactivateFormation(5);
        [DataSourceMethod] public void ExecuteDeactivateFormation7() => DeactivateFormation(6);
        [DataSourceMethod] public void ExecuteDeactivateFormation8() => DeactivateFormation(7);

        private void SelectOrActivateFormation(int formationIndex)
        {
            if (ViewModel?.Character == null) return;
            EnsureDraftInitialized();
            if (!_editorFormationActive[formationIndex])
            {
                _draft.Activate(formationIndex);
                MarkDraftChanged();
                RefreshEditorValues();
            }
            _selectedCustomFormationIndex = formationIndex;
            NotifyEditorSelectionChanged();
        }

        private void DeactivateFormation(int formationIndex)
        {
            if (ViewModel?.Character == null || !_editorFormationActive[formationIndex]) return;
            EnsureDraftInitialized();
            _draft.Deactivate(formationIndex);
            MarkDraftChanged();
            if (_selectedCustomFormationIndex == formationIndex) _selectedCustomFormationIndex = -1;
            RefreshEditorValues();
        }

        private void EnsureDraftInitialized()
        {
            if (_draft.IsInitialized)
                return;

            var character = ViewModel?.Character;
            TroopDeploymentPlan? plan = null;
            bool hasArchivedPlan = false;
            if (character != null)
            {
                FormationAssignmentStore.TryGetDeploymentPlan(character.StringId, out plan);
                hasArchivedPlan = FormationAssignmentStore.CanRestoreDeploymentPlan(character.StringId);
            }
            int[] baseline = character != null && plan == null && !hasArchivedPlan
                ? FormationAssignmentResolver.GetActivePlanFormationIndices(character, Settings.Instance)
                : Array.Empty<int>();
            _draft.Initialize(plan, baseline, hasArchivedPlan);
            if (character != null && ProfileManager.CampaignState != null &&
                ProfileManager.CampaignState.PendingPlans.TryGetValue(character.StringId, out var pending))
            {
                if (pending == null) _draft.Clear();
                else _draft.Load(pending);
            }
        }

        private void MarkDraftChanged()
        {
            CancelPendingSliderEdit();
            bool autoApply = Settings.Instance?.AutosaveAdvancedFormationPlans ?? false;
            if (autoApply && CanSaveAdvancedFormationPlan)
            {
                ExecuteSaveAdvancedFormationPlan();
                return;
            }

            if (ViewModel?.Character != null)
            {
                TroopDeploymentPlan? pending = null;
                if (!_draft.IsClearRequested)
                {
                    pending = TroopDeploymentPlan.CreateCustom();
                    foreach (var pair in _draft.Targets.Where(p => p.Value > 0)) pending.FormationTargets[pair.Key] = pair.Value;
                    foreach (var pair in _draft.Weights.Where(p => p.Value > 0)) pending.FormationWeights[pair.Key] = pair.Value;
                }
                ProfileManager.StagePlan(ViewModel.Character.StringId, pending);
            }
            if (!autoApply && !_autosaveHintShown)
            {
                _autosaveHintShown = true;
                InformationManager.DisplayMessage(new InformationMessage(
                    L.Text("{=fm_party_formation_manager_draft_edits_are_kept_for}[Formation Manager] Draft edits are kept for this campaign but are not applied yet. Use this editor's Save button, save the complete profile, or enable 'Apply Troop and Role Plan Edits Automatically' to apply each edit immediately.")));
            }
        }

        private static void ShowCustomPlanHint()
            => InformationManager.DisplayMessage(new InformationMessage(L.Text("{=fm_party_formation_manager_advanced_formation_allocation_expand_this}[Formation Manager] Advanced formation allocation: expand this troop row to edit it or clear it.")));

        private static bool AdvancedPlansEnabled => Settings.Instance?.ShowAdvancedFormationEditor ?? true;

        private void Refresh()
        {
            bool modEnabled = Settings.Instance?.ModEnabled ?? true;
            bool isEligibleTroop = TroopControlScope.IsEligibleTroop(ViewModel?.Character);
            IsFormationBadgeVisible = modEnabled && ViewModel != null && !ViewModel.IsPrisoner && isEligibleTroop;
            if (ViewModel?.Character == null || !modEnabled || !isEligibleTroop)
            {
                FormationLabel = "—";
                SecondaryFormationLabel = "+";
                IsSecondaryFormationBadgeVisible = false;
                _selectedCustomFormationIndex = -1;
                RefreshEditorValues();
                return;
            }

            string troopId = ViewModel.Character.StringId;
            bool hasDeploymentPlan = AdvancedPlansEnabled && FormationAssignmentStore.TryGetDeploymentPlan(troopId, out _);
            // Refresh clean editors from the current saved plan or assignment.
            if (!_draft.IsDirty)
                _draft.Reset();

            int primary = FormationAssignmentStore.GetAssignment(troopId);
            int secondary = FormationAssignmentStore.GetSecondaryAssignment(troopId);
            FormationLabel = hasDeploymentPlan ? "A" : primary is >= 0 and <= 7 ? Labels[primary + 1] : "—";
            SecondaryFormationLabel = secondary is >= 0 and <= 7 ? Labels[secondary + 1] : "+";
            IsSecondaryFormationBadgeVisible = IsFormationBadgeVisible && !hasDeploymentPlan && primary >= 0;
            RefreshEditorValues();
        }

        private void RefreshEditorValues()
        {
            EnsureDraftInitialized();
            OnPropertyChanged(nameof(HasAdvancedFormationPlan));
            OnPropertyChanged(nameof(CanClearAdvancedFormationPlan));
            OnPropertyChanged(nameof(CanRestoreAdvancedFormationPlan));
            OnPropertyChanged(nameof(CanSaveAdvancedFormationPlan));
            OnPropertyChanged(nameof(AdvancedFormationEditorTitle));
            RefreshAllocationValues(GetReadyTroopCount(), refreshFormationSlots: true);
            if (_selectedCustomFormationIndex >= 0 && !_editorFormationActive[_selectedCustomFormationIndex])
                _selectedCustomFormationIndex = -1;
            NotifyEditorSelectionChanged();
        }

        private void RefreshAllocationValues(int readyCount, bool refreshFormationSlots)
        {
            var character = ViewModel?.Character;
            var allocation = character == null
                ? new System.Collections.Generic.Dictionary<int, int>()
                : FormationAssignmentResolver.GetAllocatedCustomPlanCounts(
                    character,
                    readyCount,
                    _draft.Targets,
                    _draft.Weights,
                    Settings.Instance);

            for (int i = 0; i < 8; i++)
            {
                if (refreshFormationSlots)
                {
                    _editorFormationActive[i] = _draft.IsActive(i);
                    OnPropertyChanged($"IsFormation{i + 1}Active");
                    OnPropertyChanged($"Formation{i + 1}ButtonLabel");
                }
                if (!refreshFormationSlots && !_editorFormationActive[i]) continue;
                int assigned = allocation.TryGetValue(i, out int count) ? count : 0;
                int target = _draft.GetTarget(i);
                int weight = _draft.GetWeight(i);
                var previous = _displayedAllocations[i];
                bool active = _editorFormationActive[i];
                _displayedAllocations[i] = (target, assigned, weight);
                if (refreshFormationSlots || target != previous.Target)
                    UpdateAllocationText(ref _targetTexts[i], active ? L.Text("{=fm_party_target}Target {VALUE}", ("VALUE", target)) : string.Empty, $"Formation{i + 1}TargetText");
                if (refreshFormationSlots || assigned != previous.Assigned)
                    UpdateAllocationText(ref _assignedTexts[i], active ? L.Text("{=fm_party_assigned}Assigned {VALUE}", ("VALUE", assigned)) : L.Text("{=fm_party_add_formation}+ Add formation"), $"Formation{i + 1}AssignedText");
                if (refreshFormationSlots || weight != previous.Weight)
                    UpdateAllocationText(ref _weightTexts[i], active ? L.Text("{=fm_party_weight}Weight {VALUE}", ("VALUE", weight)) : string.Empty, $"Formation{i + 1}WeightText");
            }
        }

        private void UpdateAllocationText(ref string current, string next, string property)
        {
            if (current == next) return;
            current = next;
            OnPropertyChanged(property);
        }

        private void NotifyEditorSelectionChanged()
        {
            OnPropertyChanged(nameof(IsCustomFormationSelected));
            for (int i = 1; i <= 8; i++) OnPropertyChanged($"IsFormation{i}Selected");
            OnPropertyChanged(nameof(SelectedFormationLabel));
            OnPropertyChanged(nameof(SelectedFormationTarget));
            OnPropertyChanged(nameof(SelectedFormationTargetMax));
            OnPropertyChanged(nameof(SelectedFormationTargetText));
            OnPropertyChanged(nameof(SelectedFormationWeight));
            OnPropertyChanged(nameof(SelectedFormationWeightText));
            OnPropertyChanged(nameof(IsCustomEditorVisible));
            OnPropertyChanged(nameof(IsFormationEditorVisible));
            OnPropertyChanged(nameof(IsFormationEditorSliderVisible));
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PartyCharacterVM.IsSelected))
                HandleSelectionChanged();
        }

        internal static void NotifySelectionChanged(PartyCharacterVM viewModel)
        {
            // Bannerlord only invokes ExecuteSetSelected on the newly selected row,
            // while it silently clears every other row. Refresh only the previous
            // and current rows; refreshing every live troop row was the dominant
            // cost of opening a role editor.
            ActiveMixins.RemoveAll(reference => !reference.TryGetTarget(out _));
            if (LastSelectedMixin?.TryGetTarget(out var previous) == true &&
                previous.ViewModel != null && Instances.TryGetValue(previous.ViewModel, out var previousMixin))
            {
                previousMixin.HandleSelectionChanged();
            }
            if (Instances.TryGetValue(viewModel, out var currentMixin))
            {
                currentMixin.HandleSelectionChanged();
                LastSelectedMixin = new WeakReference<PartyCharacterVMMixin>(currentMixin);
            }
        }

        private void HandleSelectionChanged()
        {
            bool isSelected = ViewModel?.IsSelected ?? false;
            if (_lastKnownSelected == isSelected)
                return;

            _lastKnownSelected = isSelected;
            if (!isSelected)
            {
                if (_pendingSliderEdit == this) FlushPendingSliderEdit();
                _selectedCustomFormationIndex = -1;
            }
            OnPropertyChanged(nameof(IsFormationEditorVisible));
            OnPropertyChanged(nameof(IsFormationEditorSliderVisible));
            if (IsPlayerHeroRow)
            {
                OnPropertyChanged(nameof(IsRolePlanEditorVisible));
                OnPropertyChanged(nameof(IsHeroProfileToolbarVisible));
                RefreshRolePlanBindings();
            }
            NotifyEditorSelectionChanged();
        }

        public override void OnRefresh()
        {
            Refresh();
            RefreshHeroProfileToolbar();
        }

        public override void OnFinalize()
        {
            if (_pendingSliderEdit == this) FlushPendingSliderEdit();
            _profileDialog?.ExecuteCancel();
            ProfileManager.Changed -= RefreshHeroProfileToolbar;
            ProfileManager.Replaced -= OnProfileReplaced;
            if (ViewModel != null)
            {
                ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
                Instances.Remove(ViewModel);
            }
            ActiveMixins.RemoveAll(reference => !reference.TryGetTarget(out var mixin) || ReferenceEquals(mixin, this));
            if (LastSelectedMixin?.TryGetTarget(out var selected) == true && ReferenceEquals(selected, this))
                LastSelectedMixin = null;
        }
    }
}
