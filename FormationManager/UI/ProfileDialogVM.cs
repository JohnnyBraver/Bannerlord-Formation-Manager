using System;
using System.Collections.Generic;
using System.IO;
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
    internal enum ProfileDialogRowKind { Detail, Heading, Note, Warning }

    internal sealed class ProfileDialogRowVM : ViewModel
    {
        private readonly Action? _select;
        private readonly ProfileDialogRowKind _kind;
        private bool _selected;
        public ProfileDialogRowVM(string text, Action? select = null, ProfileDialogRowKind kind = ProfileDialogRowKind.Detail, string detail = "", string value = "")
        {
            Text = text;
            _select = select;
            _kind = kind;
            Detail = detail;
            Value = value;
        }
        [DataSourceProperty] public string Text { get; }
        [DataSourceProperty] public string Detail { get; }
        [DataSourceProperty] public string Value { get; }
        [DataSourceProperty] public bool HasDetailValue => IsInformational && Value.Length > 0;
        [DataSourceProperty] public bool IsSelectable => _select != null;
        [DataSourceProperty] public bool IsInformational => !IsSelectable && _kind == ProfileDialogRowKind.Detail;
        [DataSourceProperty] public bool IsHeading => _kind == ProfileDialogRowKind.Heading;
        [DataSourceProperty] public bool IsNote => _kind == ProfileDialogRowKind.Note;
        [DataSourceProperty] public bool IsWarning => _kind == ProfileDialogRowKind.Warning;
        [DataSourceProperty] public int RowHeight => IsSelectable ? 58 : IsHeading ? 44 : IsWarning ? 42 : 33;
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
        [DataSourceProperty] public int ReviewTop => ShowName ? 220 : 148;
        private int RowsHeight => Rows.Sum(row => row.RowHeight);
        [DataSourceProperty] public int ReviewHeight => Math.Min(RowsHeight, ShowSaveWarningToggle ? 490 : ShowName ? 420 : 532);
        [DataSourceProperty] public bool HasScrollbar => RowsHeight > ReviewHeight;
        public event Action<bool>? OpenChanged;
        public void CheckEscape(TaleWorlds.ScreenSystem.ScreenLayer layer) => _modal?.CheckEscape(layer);

        public ProfileDialogVM(OrderOfBattleVM? oob = null) { _oob = oob; }
        [DataSourceProperty] public bool IsOpen => _isOpen;
        [DataSourceProperty] public string Title { get; private set; } = string.Empty;
        [DataSourceProperty] public string Message { get; private set; } = string.Empty;
        [DataSourceProperty] public string PrimaryText { get; private set; } = "Continue";
        [DataSourceProperty] public bool HasPrimary => PrimaryText.Length > 0;
        [DataSourceProperty] public string SecondaryText { get; private set; } = string.Empty;
        [DataSourceProperty] public bool HasSecondary => _secondary != null;
        [DataSourceProperty] public bool HasBack => HasSecondary && SecondaryText == "Back";
        [DataSourceProperty] public bool HasOtherAction => HasSecondary && !HasBack;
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
            foreach (string property in new[] { nameof(IsOpen), nameof(Title), nameof(Message), nameof(PrimaryText), nameof(HasPrimary), nameof(SecondaryText), nameof(HasSecondary), nameof(HasBack), nameof(HasOtherAction), nameof(CanContinue), nameof(ShowName), nameof(ShowSaveWarningToggle), nameof(HasRows), nameof(DialogHeight), nameof(ReviewTop), nameof(ReviewHeight), nameof(HasScrollbar) }) OnPropertyChanged(property);
        }

        public void OpenLibrary() => ShowLibrary(null);

        private void BackToLibrary() => ShowLibrary(_selectedId);

        private void ShowLibrary(string? selectedId)
        {
            if (!ProfileManager.HasCampaign) { ProfileManager.ActivateCampaign(); if (!ProfileManager.HasCampaign) return; }
            if (_oob != null && !MissionGuards.HasFullPlayerCommand(Mission.Current)) return;
            _afterSave = null;
            _selectedId = null; _selectedName = "Blank";
            Show("Formation profiles", "Select a profile, then choose Review to see what it will apply.", "Review", Preview,
                secondary: _oob == null ? "Manage" : string.Empty, secondaryAction: _oob == null ? OpenManagement : (Action?)null);
            AddProfileRow(null, "Blank", "No saved assignments or splits");
            foreach (var profile in ProfileManager.Repository!.Database.Profiles.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var row = AddProfileRow(profile.Id, profile.Name, ProfileText.Summary(profile.Configuration, includeRules: false));
                if (profile.Id == selectedId) row.ExecuteSelect();
            }
            Rows[0].IsSelected = _selectedId == null;
            Notify();
        }

        private ProfileDialogRowVM AddProfileRow(string? id, string name, string detail)
        {
            ProfileDialogRowVM? row = null;
            row = new ProfileDialogRowVM(name, () =>
            {
                _selectedId = id; _selectedName = name;
                foreach (var item in Rows) item.IsSelected = item == row;
            }, detail: detail);
            Rows.Add(row);
            return row;
        }

        private void OpenManagement()
        {
            bool hasSelection = _selectedId != null && ProfileManager.Repository!.Database.Profiles.ContainsKey(_selectedId);
            Show(hasSelection ? "Manage “" + _selectedName + "”" : "Manage formation profiles",
                hasSelection ? "Share or delete this saved profile, or import a share code from your clipboard."
                    : "Import a share code from your clipboard. Select a named profile in the library to share or delete it.",
                "Import code", ImportFromClipboard, secondary: "Back", secondaryAction: BackToLibrary);
            Rows.Add(new ProfileDialogRowVM("View current campaign", () => Run(() => ShowProfilePreview(currentCampaign: true))));
            if (hasSelection)
            {
                Rows.Add(new ProfileDialogRowVM("Copy share code", () => Run(CopyShareCode)));
                Rows.Add(new ProfileDialogRowVM("Delete profile…", () => Run(ConfirmDelete)));
            }
            Notify();
        }

        private void CopyShareCode()
        {
            if (_selectedId == null) return;

            string code = ProfileManager.Repository!.ExportShareCode(_selectedId);
            TaleWorlds.InputSystem.Input.SetClipboardText(code);
            Show("Share code copied", "Send the code to another player. They can copy it and choose Profiles → Manage → Import code.",
                string.Empty, null, secondary: "Back", secondaryAction: OpenManagement);
        }

        private void ImportFromClipboard()
        {
            var profile = ProfileManager.Repository!.ImportShareCode(TaleWorlds.InputSystem.Input.GetClipboardText() ?? string.Empty);
            _selectedId = profile.Id;
            _selectedName = profile.Name;
            Show("Profile imported", "“" + profile.Name + "” is now in your profile library. Review it before applying it to your party.",
                "Review", Preview, secondary: "Back", secondaryAction: OpenLibrary);
        }

        private void ConfirmDelete()
        {
            if (_selectedId == null) return;

            string id = _selectedId;
            Show("Delete “" + _selectedName + "”?", "This removes the saved profile from the library. Campaigns using it keep their current assignments and drafts.",
                "Delete", () => { ProfileManager.DeleteNamed(id); OpenLibrary(); }, secondary: "Back", secondaryAction: OpenManagement);
        }

        private void Preview() => ShowProfilePreview(currentCampaign: false);

        private void ShowProfilePreview(bool currentCampaign)
        {
            var configuration = currentCampaign ? ProfileManager.CampaignState!.Working.Clone() : ProfileManager.GetProfile(_selectedId);
            if (currentCampaign) configuration.Rules = ProfileManager.CaptureRules();
            bool blank = !currentCampaign && _selectedId == null;
            var report = ProfileLoadReport.Create(configuration, Roster(configuration), id => MBObjectManager.Instance?.GetObject<CharacterObject>(id) != null,
                id => MBObjectManager.Instance?.GetObject<CharacterObject>(id)?.Name.ToString(), includeBlankPlacement: blank);
            var rows = new List<ProfileDialogRowVM>
            {
                new("Overview", kind: ProfileDialogRowKind.Heading),
                new(blank ? "No saved assignments or splits" : ProfileText.Summary(configuration, includeRules: false))
            };
            if (!currentCampaign && _selectedName.StartsWith("Imported ", StringComparison.Ordinal))
                rows.Add(new ProfileDialogRowVM(ProfileText.ImportedDescription, kind: ProfileDialogRowKind.Note));

            var savedRules = ProfileDiff.Describe(new ProfileConfiguration(), configuration, includeRules: false);
            foreach (ProfileReportCategory category in Enum.GetValues(typeof(ProfileReportCategory)))
            {
                if (category == ProfileReportCategory.DefaultPlacement && savedRules.Count > 0)
                {
                    rows.Add(new ProfileDialogRowVM(currentCampaign ? "Current assignments and splits" : "Saved assignments and splits", kind: ProfileDialogRowKind.Heading));
                    rows.AddRange(savedRules.Select(rule => new ProfileDialogRowVM(DisplayNames(rule.Replace(": role/default rules → ", ": ").Replace(": default → ", ": ")))));
                }
                var entries = report.Entries.Where(e => e.Category == category).ToArray();
                if (entries.Length == 0) continue;
                string heading = category == ProfileReportCategory.CannotLoad ? "Cannot load" : category == ProfileReportCategory.RulesNotApplied ? "Rules not applied" : category == ProfileReportCategory.UnavailableTroops ? "Unavailable troops" : "Default placement";
                rows.Add(new ProfileDialogRowVM(heading, kind: ProfileDialogRowKind.Heading));
                var kind = category == ProfileReportCategory.DefaultPlacement ? ProfileDialogRowKind.Detail : ProfileDialogRowKind.Warning;
                rows.AddRange(entries.Select(entry => new ProfileDialogRowVM(entry.Text, kind: kind,
                    value: entry.TroopCount is int count ? count + (count == 1 ? " troop" : " troops") : string.Empty)));
            }
            if (currentCampaign)
            {
                rows.Add(new ProfileDialogRowVM("Install-wide formation rules (MCM)", kind: ProfileDialogRowKind.Heading));
                foreach (string rule in FormationRuleSettings.Defaults.Keys)
                    rows.Add(new ProfileDialogRowVM(ProfileText.Label(rule), value: ProfileText.Value(rule, configuration.Rules.Get<int>(rule))));
            }

            string message = currentCampaign ? "Review this campaign’s committed assignments alongside the install-wide formation rules."
                : !report.CanApply ? "This profile cannot be loaded. Review the problems below."
                : blank ? (_oob == null ? "Loading Blank clears your current profile assignments, splits, and drafts." : "Applying Blank clears profile assignments and splits for this battle.")
                : (_oob == null ? "Loading this profile replaces your current profile assignments and splits." : "Applying this profile replaces the assignments and splits for this battle.");
            Show(currentCampaign ? "Current campaign" : (_oob == null ? "Load “" : "Apply “") + _selectedName + "”", message,
                currentCampaign ? string.Empty : _oob == null ? "Load profile" : "Apply to battle", !currentCampaign && report.CanApply ? RequestLoad : (Action?)null,
                secondary: "Back", secondaryAction: currentCampaign ? OpenManagement : BackToLibrary);
            foreach (var row in rows) Rows.Add(row);
            Notify();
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
            var roster = Campaign.Current == null ? null : MobileParty.MainParty?.MemberRoster;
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
            catch (InvalidDataException ex) { Message = ex.Message; OnPropertyChanged(nameof(Message)); }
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
