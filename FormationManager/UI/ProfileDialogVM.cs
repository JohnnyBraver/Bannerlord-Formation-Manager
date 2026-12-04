using System;
using System.Collections.Generic;
using System.Linq;
using Bannerlord.UIExtenderEx.Attributes;
using FormationManager.Data;
using FormationManager.Patches;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;
using TaleWorlds.ObjectSystem;
using TroopClassifier;

namespace FormationManager.UI
{
    internal sealed class ProfileDialogRowVM : ViewModel
    {
        private readonly Action? _select;
        private bool _selected;
        public ProfileDialogRowVM(string text, Action? select = null) { Text = text; _select = select; }
        [DataSourceProperty] public string Text { get; }
        [DataSourceProperty] public bool IsSelectable => _select != null;
        [DataSourceProperty] public bool IsInformational => _select == null;
        [DataSourceProperty] public bool IsSelected { get => _selected; set { _selected = value; OnPropertyChanged(nameof(IsSelected)); } }
        [DataSourceMethod] public void ExecuteSelect() => _select?.Invoke();
    }

    /// <summary>One shared, scrollable loader/review/save dialog for both screen contexts.</summary>
    internal sealed class ProfileDialogVM : ViewModel
    {
        private readonly OrderOfBattleVM? _oob;
        private Action? _primary;
        private Action? _secondary;
        private Action? _afterSave;
        private string? _selectedId;
        private string _selectedName = "Blank";
        private string _name = string.Empty;
        private bool _isOpen;
        private bool _dontShowAgain;
        private ProfileModalLayer? _modal;
        public static ProfileDialogVM? Active { get; private set; }
        [DataSourceProperty] public bool HasRows => Rows.Count > 0;
        [DataSourceProperty] public int DialogHeight => HasRows ? 760 : ShowName ? 340 : 380;
        [DataSourceProperty] public int ReviewHeight => ShowSaveWarningToggle ? 360 : 420;
        [DataSourceProperty] public bool HasScrollbar => Rows.Count * 66 > ReviewHeight;
        public event Action<bool>? OpenChanged;
        public void CheckEscape(TaleWorlds.ScreenSystem.ScreenLayer layer) => _modal?.CheckEscape(layer);

        public ProfileDialogVM(OrderOfBattleVM? oob = null) { _oob = oob; }
        [DataSourceProperty] public bool IsOpen => _isOpen;
        [DataSourceProperty] public string Title { get; private set; } = string.Empty;
        [DataSourceProperty] public string Message { get; private set; } = string.Empty;
        [DataSourceProperty] public string PrimaryText { get; private set; } = "Continue";
        [DataSourceProperty] public string SecondaryText { get; private set; } = string.Empty;
        [DataSourceProperty] public bool HasSecondary => _secondary != null;
        [DataSourceProperty] public bool CanContinue { get; private set; } = true;
        [DataSourceProperty] public bool ShowName { get; private set; }
        [DataSourceProperty] public bool ShowSaveWarningToggle { get; private set; }
        [DataSourceProperty] public string Name { get => _name; set { _name = value; OnPropertyChanged(nameof(Name)); } }
        [DataSourceProperty] public bool DontShowAgain { get => _dontShowAgain; set { _dontShowAgain = value; OnPropertyChanged(nameof(DontShowAgain)); OnPropertyChanged(nameof(SaveWarningLabel)); } }
        [DataSourceProperty] public string SaveWarningLabel => (DontShowAgain ? "[x] " : "[ ] ") + "Don't show again";
        [DataSourceProperty] public MBBindingList<ProfileDialogRowVM> Rows { get; } = new();

        private void Show(string title, string message, string primary, Action? action, IEnumerable<string>? rows = null, string secondary = "", Action? secondaryAction = null)
        {
            Title = title; Message = message; PrimaryText = primary; _primary = action;
            SecondaryText = secondary; _secondary = secondaryAction; CanContinue = action != null;
            ShowName = false; ShowSaveWarningToggle = false;
            Rows.Clear();
            if (rows != null) foreach (string row in rows) Rows.Add(new ProfileDialogRowVM(DisplayNames(row)));
            if (!_isOpen)
            {
                _isOpen = true; Active = this;
                try
                {
                    if (TaleWorlds.ScreenSystem.ScreenManager.TopScreen != null) _modal = new ProfileModalLayer(this);
                    OpenChanged?.Invoke(true);
                }
                catch { ExecuteCancel(); throw; }
            }
            Notify();
        }

        private void Notify()
        {
            foreach (string property in new[] { nameof(IsOpen), nameof(Title), nameof(Message), nameof(PrimaryText), nameof(SecondaryText), nameof(HasSecondary), nameof(CanContinue), nameof(ShowName), nameof(ShowSaveWarningToggle), nameof(HasRows), nameof(DialogHeight), nameof(ReviewHeight), nameof(HasScrollbar) }) OnPropertyChanged(property);
        }

        public void OpenLibrary()
        {
            if (!ProfileManager.HasCampaign) { ProfileManager.ActivateCampaign(); if (!ProfileManager.HasCampaign) return; }
            if (_oob != null && !MissionGuards.HasFullPlayerCommand(Mission.Current)) return;
            _afterSave = null;
            _selectedId = null; _selectedName = "Blank";
            Show("Formation profiles", _oob == null ? "Choose saved troop assignments and splits for this campaign. Manage formation settings in Mod Options." : "Choose troop assignments and splits for this battle and its reinforcements. The battle uses your current formation settings.", "Review", Preview);
            AddProfileRow(null, "Blank", "No saved assignments or splits");
            foreach (var profile in ProfileManager.Repository!.Database.Profiles.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                AddProfileRow(profile.Id, profile.Name, "Revision " + profile.Revision);
            Rows[0].IsSelected = true;
            Notify();
        }

        private void AddProfileRow(string? id, string name, string detail)
        {
            ProfileDialogRowVM? row = null;
            row = new ProfileDialogRowVM(name + " · " + detail, () =>
            {
                _selectedId = id; _selectedName = name;
                foreach (var item in Rows) item.IsSelected = item == row;
            });
            Rows.Add(row);
        }

        private void Preview()
        {
            var configuration = ProfileManager.GetProfile(_selectedId);
            var report = ProfileLoadReport.Create(configuration, Roster(configuration), id => MBObjectManager.Instance.GetObject<CharacterObject>(id) != null,
                id => MBObjectManager.Instance.GetObject<CharacterObject>(id)?.Name.ToString());
            var rows = new List<string> { ProfileText.Summary(configuration, includeRules: false) };
            if (_selectedName.StartsWith("Imported ", StringComparison.Ordinal)) rows.Add(ProfileText.ImportedDescription);
            foreach (ProfileReportCategory category in Enum.GetValues(typeof(ProfileReportCategory)))
            {
                var entries = report.Entries.Where(e => e.Category == category).ToArray();
                if (entries.Length == 0) continue;
                rows.Add(category == ProfileReportCategory.CannotLoad ? "Cannot load" : category == ProfileReportCategory.RulesNotApplied ? "Rules not applied" : category == ProfileReportCategory.UnavailableTroops ? "Unavailable troops" : "Default placement");
                rows.AddRange(entries.Select(e => e.Text));
            }
            int defaults = report.Entries.Count(e => e.Category == ProfileReportCategory.DefaultPlacement);
            var savedRules = ProfileDiff.Describe(new ProfileConfiguration(), configuration, includeRules: false);
            if (savedRules.Count > 0) { rows.Add("Saved assignments and splits"); rows.AddRange(savedRules); }
            string message = !report.CanApply ? "This profile cannot be loaded. Review the problems below." : defaults > 0
                ? defaults + (defaults == 1 ? " troop type will" : " troop types will") + " use default placement with these assignments and your current formation rules."
                : "Review this profile's saved assignments and splits.";
            Show("Load “" + _selectedName + "”", message,
                _oob == null ? "Load profile" : "Apply to battle", report.CanApply ? RequestLoad : (Action?)null, rows, "Back", OpenLibrary);
        }

        private void RequestLoad()
        {
            if (_oob != null)
            {
                if (OobProfileSession.HasManualChanges)
                    Show("Replace manual deployment changes?", "This profile replaces the current troop distribution for this battle. Formation placement is preserved where possible; Undo restores the previous deployment.", "Apply", Apply, secondary: "Back", secondaryAction: Preview);
                else Apply();
                return;
            }
            var state = ProfileManager.CampaignState!;
            if (!state.HasLocalEdits) { Apply(); return; }
            var changes = ProfileDiff.Describe(state.LoadedSnapshot, state.Candidate(), includeRules: false);
            string message = state.ProfileId == null
                ? "Save your troop assignments and splits before loading another profile, or discard the changes."
                : "Changes since loading “" + state.LoadedName + "” are shown below, including unapplied editor drafts.";
            Show("Replace unsaved configuration?", message, "Save and load", () => OpenSave(false, Apply), changes, "Discard and load", Apply);
        }

        private void Apply()
        {
            if (_oob == null) ProfileManager.LoadProfile(_selectedId);
            else OobProfileSession.Apply(_oob, _selectedId, _selectedName);
            ExecuteCancel();
        }

        public void OpenSave(bool saveAs, Action? afterSave = null)
        {
            if (_oob != null || !ProfileManager.HasCampaign) return;
            _afterSave = afterSave;
            var state = ProfileManager.CampaignState!;
            string? id = !saveAs ? state.ProfileId : null;
            if (id != null && ProfileManager.Repository!.Database.Profiles.TryGetValue(id, out var original))
            {
                ConfirmOverwrite(original.Id, original.Name);
                return;
            }
            Name = string.Empty;
            Show("Save formation profile", "Choose a profile name. Editor drafts will be included and applied to your party.", "Save", SaveName,
                ProfileDiff.Describe(state.LoadedSnapshot, state.Candidate(), includeRules: false));
            ShowName = true;
            Notify();
        }

        private void SaveName()
        {
            string name = Name.Trim();
            if (name.Length == 0 || name.Length > 100) { Message = "Choose a name between 1 and 100 characters."; OnPropertyChanged(nameof(Message)); return; }
            var existing = ProfileManager.Repository!.Database.Profiles.Values.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null) ConfirmOverwrite(existing.Id, existing.Name);
            else Save(name, null);
        }

        private void ConfirmOverwrite(string id, string name)
        {
            if (ProfileManager.Repository!.Database.Profiles[id].Configuration.Fingerprint(includeRules: false) == ProfileManager.CampaignState!.Candidate().Fingerprint(includeRules: false))
            {
                ProfileManager.SaveNamed(name, id);
                var continuation = _afterSave; _afterSave = null;
                if (continuation != null) continuation();
                else Show("Formation profile", "No changes to save.", "Close", ExecuteCancel);
                return;
            }
            if (Settings.Instance?.ShowProfileSaveWarnings == false) { Save(name, id); return; }
            DontShowAgain = false;
            Show("Overwrite shared profile?", "Update “" + name + "” for every campaign using it? Campaigns without unsaved changes will use the update automatically. Campaigns with unsaved changes keep their current settings.",
                "Overwrite", () =>
                {
                    Save(name, id);
                    if (DontShowAgain && Settings.Instance != null)
                    {
                        Settings.Instance.ShowProfileSaveWarnings = false;
                        try { MCM.Abstractions.BaseSettingsProvider.Instance?.SaveSettings(Settings.Instance); }
                        catch (Exception ex) { ProfileManager.ReportError("Your profile was saved, but the save-warning preference could not be saved.", ex); }
                    }
                }, ProfileDiff.Describe(ProfileManager.Repository!.Database.Profiles[id].Configuration, ProfileManager.CampaignState!.Candidate(), includeRules: false),
                "Save as", () => OpenSave(true, _afterSave));
            ShowSaveWarningToggle = true;
            Notify();
        }

        private void Save(string name, string? id)
        {
            ProfileManager.SaveNamed(name, id);
            var continuation = _afterSave;
            _afterSave = null;
            if (continuation != null) continuation();
            else ExecuteCancel();
        }

        private IEnumerable<ProfileTroopCoverage> Roster(ProfileConfiguration configuration)
        {
            if (_oob != null && Settings.Instance != null)
            {
                return Mission.Current.PlayerTeam.ActiveAgents.Where(a => TroopControlScope.ShouldManage(a, Settings.Instance))
                    .GroupBy(a => a.Character.StringId).Select(group => new ProfileTroopCoverage
                    {
                        TroopId = group.Key, Name = group.First().Character.Name.ToString(), Count = group.Count(),
                        NativeFormation = NativeSlot(group.First().Character.DefaultFormationClass),
                        PossibleRoles = group.Select(a => (configuration.Rules.Get<bool>("UseSpawnedEquipmentClassification") ? TroopRoleClassifier.Classify(a) : TroopRoleClassifier.Classify(a.Character)).ToString()).Distinct().ToArray()
                    }).ToArray();
            }
            var roster = MobileParty.MainParty?.MemberRoster;
            if (roster == null) return Array.Empty<ProfileTroopCoverage>();
            return roster.GetTroopRoster().Where(t => t.Character != null && TroopControlScope.IsEligibleTroop(t.Character) && t.Number > 0)
                .Select(t => new ProfileTroopCoverage { TroopId = t.Character.StringId, Name = t.Character.Name.ToString(), Count = t.Number,
                    NativeFormation = NativeSlot(t.Character.DefaultFormationClass), PossibleRoles = (configuration.Rules.Get<bool>("UseSpawnedEquipmentClassification") ? TroopRoleClassifier.ClassifyAll(t.Character) : new[] { TroopRoleClassifier.Classify(t.Character) }).Select(r => r.ToString()).ToArray() }).ToArray();
        }

        private static int NativeSlot(TaleWorlds.Core.FormationClass formation)
            => formation == TaleWorlds.Core.FormationClass.Ranged ? 1 : formation == TaleWorlds.Core.FormationClass.HorseArcher ? 3 :
                formation == TaleWorlds.Core.FormationClass.Cavalry || formation == TaleWorlds.Core.FormationClass.LightCavalry || formation == TaleWorlds.Core.FormationClass.HeavyCavalry ? 2 : 0;

        private static string DisplayNames(string row)
        {
            if (!row.StartsWith("Troop ", StringComparison.Ordinal)) return row;
            if (MBObjectManager.Instance == null) return row;
            int separator = row.IndexOf(':');
            if (separator < 6) return row;
            var troop = MBObjectManager.Instance.GetObject<CharacterObject>(row.Substring(6, separator - 6));
            return troop == null ? row : troop.Name + row.Substring(separator);
        }

        [DataSourceMethod] public void ExecutePrimary() => Run(_primary);
        [DataSourceMethod] public void ExecuteSecondary() => Run(_secondary);
        private void Run(Action? action)
        {
            try { action?.Invoke(); }
            catch (Exception ex) { Data.Logger.Log("[Profiles] Dialog operation failed: " + ex); Message = "This action could not be completed. Check the Formation Manager log for details."; OnPropertyChanged(nameof(Message)); }
        }
        [DataSourceMethod] public void ExecuteToggleWarning() { DontShowAgain = !DontShowAgain; }
        [DataSourceMethod] public void ExecuteCancel()
        {
            bool wasOpen = _isOpen;
            _isOpen = false; _afterSave = null;
            if (Active == this) Active = null;
            try { _modal?.Dispose(); }
            finally
            {
                _modal = null;
                OnPropertyChanged(nameof(IsOpen));
                if (wasOpen) OpenChanged?.Invoke(false);
            }
        }
    }
}
