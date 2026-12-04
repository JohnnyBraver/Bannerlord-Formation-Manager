using System;
using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.Prefabs2;
using Bannerlord.UIExtenderEx.ViewModels;
using FormationManager.Data;
using FormationManager.Patches;
using HarmonyLib;
using TaleWorlds.CampaignSystem.ViewModelCollection.Party;
using TaleWorlds.Library;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace FormationManager.UI
{
    [ViewModelMixin(nameof(PartyVM.RefreshValues))]
    internal sealed class PartyProfileMixin : BaseViewModelMixin<PartyVM>
    {
        public PartyProfileMixin(PartyVM vm) : base(vm)
        {
            ProfileManager.ActivateCampaign();
            ProfileManager.Changed += Refresh;
        }
        [DataSourceProperty] public string FormationProfileCaption => ProfileManager.Caption;
        [DataSourceProperty] public HintViewModel FormationProfileHint => new HintViewModel(new TaleWorlds.Localization.TextObject(ProfileManager.Caption));
        [DataSourceProperty] public bool AreFormationProfilesAvailable => ProfileManager.HasCampaign && Settings.Instance?.ModEnabled == true;
        [DataSourceProperty] public ProfileDialogVM FormationProfileDialog { get; } = new();
        [DataSourceMethod] public void ExecuteFormationProfiles() => FormationProfileDialog.OpenLibrary();
        [DataSourceMethod] public void ExecuteSaveFormationProfile() => FormationProfileDialog.OpenSave(false);
        [DataSourceMethod] public void ExecuteSaveFormationProfileAs() => FormationProfileDialog.OpenSave(true);
        private void Refresh()
        {
            OnPropertyChanged(nameof(FormationProfileCaption));
            OnPropertyChanged(nameof(FormationProfileHint));
            OnPropertyChanged(nameof(AreFormationProfilesAvailable));
        }
        public override void OnRefresh() => Refresh();
        public override void OnFinalize()
        {
            FormationProfileDialog.ExecuteCancel();
            ProfileManager.FlushWorking();
            ProfileManager.Changed -= Refresh;
        }
    }

    [ViewModelMixin(nameof(OrderOfBattleVM.RefreshValues))]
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
        [DataSourceProperty] public ProfileDialogVM FormationProfileDialog { get; }
        [DataSourceProperty] public string FormationProfileCaption => !MissionGuards.HasFullPlayerCommand(Mission.Current)
            ? "Profiles require full army command" : "This battle: " + (ProfileManager.Battle?.Name ?? ProfileManager.CampaignState?.LoadedName ?? "Blank");
        [DataSourceProperty] public bool AreFormationProfilesAvailable => ProfileManager.HasCampaign && Settings.Instance?.ModEnabled == true && Mission.Current?.Mode == MissionMode.Deployment && MissionGuards.HasFullPlayerCommand(Mission.Current);
        [DataSourceProperty] public bool CanUndoFormationProfile => AreFormationProfilesAvailable && OobProfileSession.CanUndo;
        [DataSourceMethod] public void ExecuteFormationProfiles() => FormationProfileDialog.OpenLibrary();
        [DataSourceMethod] public void ExecuteUndoFormationProfile()
        {
            try { if (ViewModel != null) OobProfileSession.Undo(ViewModel); Refresh(); }
            catch (Exception ex) { ProfileManager.ReportError("The previous deployment could not be fully restored. Check troop placement before starting the battle.", ex); }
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

    [PrefabExtension("PartyScreen", "descendant::BrushWidget[@Id='MainPartyPanel']/Children/PartySortController")]
    public sealed class PartyProfileToolbarPatch : PrefabExtensionInsertPatch
    {
        // Keep the native sort dropdown above the profile controls when it opens.
        public override InsertType Type => InsertType.Prepend;
        [PrefabExtensionFileName(true)] public string Content => "PartyProfileToolbar";
    }

    [PrefabExtension("PartyScreen", "descendant::ScrollablePanel[@Id='MainPartyScrollablePanel']")]
    public sealed class ProfileRosterOffsetPatch : PrefabExtensionSetAttributePatch
    {
        public override System.Collections.Generic.List<Attribute> Attributes => new() { new Attribute("MarginTop", "150") };
    }
    [PrefabExtension("PartyScreen", "descendant::Standard.VerticalScrollbar[@Id='MainPartyScrollbar']")]
    public sealed class ProfileScrollbarOffsetPatch : PrefabExtensionSetAttributePatch
    {
        public override System.Collections.Generic.List<Attribute> Attributes => new() { new Attribute("MarginTop", "150") };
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
