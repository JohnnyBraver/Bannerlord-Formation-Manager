using System;
using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.Prefabs2;
using Bannerlord.UIExtenderEx.ViewModels;
using FormationManager.Data;
using FormationManager.Patches;
using HarmonyLib;
using TaleWorlds.CampaignSystem.ViewModelCollection.Party;
using TaleWorlds.Library;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace FormationManager.UI
{
    [ViewModelMixin(nameof(PartyVM.RefreshValues))]
    internal sealed class PartyProfileMixin : BaseViewModelMixin<PartyVM>
    {
        public PartyProfileMixin(PartyVM vm) : base(vm) => ProfileManager.ActivateCampaign();

        public override void OnFinalize()
        {
            PartyCharacterVMMixin.FlushPendingSliderEdit();
            ProfileManager.FlushWorking();
        }
    }

    // The campaign uses a derived Order of Battle view model.
    [ViewModelMixin(nameof(OrderOfBattleVM.RefreshValues), true)]
    internal sealed class OobProfileMixin : BaseViewModelMixin<OrderOfBattleVM>
    {
        private bool _camera;
        private bool _hotkeys;
        public OobProfileMixin(OrderOfBattleVM vm) : base(vm)
        {
            FormationProfileDialog = new ProfileDialogVM(vm);
            FormationProfileDialog.OpenChanged += OnDialogChanged;
            ProfileManager.Changed += Refresh;
        }
        [DataSourceProperty] public string ProfilesLabel => L.Text("{=fm_label_profiles}Profiles");
        [DataSourceProperty] public string UndoLabel => L.Text("{=fm_oob_undo_profile}Undo profile");
        [DataSourceProperty] public ProfileDialogVM FormationProfileDialog { get; }
        [DataSourceProperty] public bool IsFormationProfileToolbarVisible => Settings.Instance?.ModEnabled == true && MissionGuards.IsCurrentMissionSupported();
        [DataSourceProperty] public string FormationProfileCaption => !MissionGuards.HasFullPlayerCommand(Mission.Current)
            ? L.Text("{=fm_oob_full_command}Profiles require full army command") : L.Text("{=fm_oob_caption}This battle: {PROFILE}", ("PROFILE", ProfileManager.Battle?.Name ?? ProfileManager.WorkingProfileName));
        [DataSourceProperty] public bool AreFormationProfilesAvailable => Settings.Instance?.ModEnabled == true && Mission.Current?.Mode == MissionMode.Deployment && MissionGuards.HasFullPlayerCommand(Mission.Current);
        [DataSourceProperty] public bool CanUndoFormationProfile => AreFormationProfilesAvailable && OobProfileSession.CanUndo;
        [DataSourceMethod] public void ExecuteFormationProfiles() => FormationProfileDialog.OpenLibrary();
        [DataSourceMethod] public void ExecuteUndoFormationProfile()
        {
            try { if (ViewModel != null) OobProfileSession.Undo(ViewModel); Refresh(); }
            catch (Exception ex) { ProfileManager.ReportError(L.Text("{=fm_error_the_previous_deployment_could_not_be_fully}The previous deployment could not be fully restored. Check troop placement before starting the battle."), ex); }
        }
        private void OnDialogChanged(bool open)
        {
            if (ViewModel == null) return;
            if (open)
            {
                _camera = ViewModel.AreCameraControlsEnabled;
                _hotkeys = ViewModel.AreHotkeysEnabled;
                ViewModel.AreCameraControlsEnabled = false;
                ViewModel.AreHotkeysEnabled = false;
            }
            else
            {
                ViewModel.AreCameraControlsEnabled = _camera;
                ViewModel.AreHotkeysEnabled = _hotkeys;
                Refresh();
            }
        }
        private void Refresh()
        {
            OnPropertyChanged(nameof(IsFormationProfileToolbarVisible));
            OnPropertyChanged(nameof(FormationProfileCaption));
            OnPropertyChanged(nameof(AreFormationProfilesAvailable));
            OnPropertyChanged(nameof(CanUndoFormationProfile));
        }
        public override void OnRefresh() => Refresh();
        public override void OnFinalize()
        {
            FormationProfileDialog.ExecuteCancel();
            FormationProfileDialog.OpenChanged -= OnDialogChanged;
            ProfileManager.Changed -= Refresh;
        }
    }

    [PrefabExtension("OrderOfBattle", "descendant::OrderOfBattleScreenWidget/Children")]
    public sealed class OobProfileToolbarPatch : PrefabExtensionInsertPatch
    {
        public override InsertType Type => InsertType.Child;
        public override int Index => int.MaxValue;
        [PrefabExtensionFileName(true)] public string Content => "OobProfileToolbar";
    }

    [HarmonyPatch(typeof(OrderOfBattleVM), "OnEscape")]
    internal static class ProfileOobEscapePatch
    {
        [HarmonyPrefix] private static bool Prefix(ref bool __result)
        {
            if (ProfileDialogVM.Active?.IsOpen != true) return true;
            ProfileDialogVM.Active.ExecuteCancel(); __result = true; return false;
        }
    }

    [HarmonyPatch(typeof(PartyVM), "ExecuteCancel", new Type[] { typeof(bool) })]
    internal static class ProfilePartyEscapePatch
    {
        [HarmonyPrefix] private static bool Prefix()
        {
            if (ProfileDialogVM.Active?.IsOpen != true) return true;
            ProfileDialogVM.Active.ExecuteCancel(); return false;
        }
    }

    [HarmonyPatch(typeof(PartyVM), "ExecuteDone")]
    internal static class ProfilePartyDonePatch
    {
        [HarmonyPrefix] private static bool Prefix() => ProfileDialogVM.Active?.IsOpen != true;
    }
}
