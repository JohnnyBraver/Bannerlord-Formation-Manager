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
        private ProfileDatabase? _library;
        private bool _selectedWorkingProfile;
        private string _selectedName = L.Blank;
        private string _name = string.Empty;
        private bool _isOpen;
        private bool _isLibrary;
        private bool _secondaryIsBack;
        private bool _dontShowAgain;
        private ProfileModalLayer? _modal;
        public static ProfileDialogVM? Active { get; private set; }
        [DataSourceProperty] public string ImportCodeLabel => L.Text("{=fm_label_import_code}Import code");
        [DataSourceProperty] public string ViewCurrentCampaignLabel => L.Text("{=fm_label_view_current_campaign}View current campaign");
        [DataSourceProperty] public string DontShowThisSaveWarningAgainLabel => L.Text("{=fm_label_don_t_show_this_save_warning_again}Don't show this save warning again");
        [DataSourceProperty] public string BackLabel => L.Text("{=fm_label_back}Back");
        [DataSourceProperty] public string CopyShareCodeLabel => L.Text("{=fm_label_copy_share_code}Copy share code");
        [DataSourceProperty] public string DeleteProfileLabel => L.Text("{=fm_label_delete_profile}Delete profile");
        [DataSourceProperty] public bool HasRows => Rows.Count > 0;
        [DataSourceProperty] public int ReviewTop => ShowName ? 220 : ShowLibraryTools ? 196 : 148;
        private int RowsHeight => Rows.Sum(row => row.RowHeight);
        [DataSourceProperty] public int ReviewHeight => Math.Min(RowsHeight, ShowSaveWarningToggle ? 490 : ShowName ? 420 : ShowLibraryTools ? 484 : 532);
        [DataSourceProperty] public bool HasScrollbar => RowsHeight > ReviewHeight;
        public event Action<bool>? OpenChanged;
        public void CheckEscape(TaleWorlds.ScreenSystem.ScreenLayer layer) => _modal?.CheckEscape(layer);

        public ProfileDialogVM(OrderOfBattleVM? oob = null) { _oob = oob; }
        [DataSourceProperty] public bool IsOpen => _isOpen;
        [DataSourceProperty] public string Title { get; private set; } = string.Empty;
        [DataSourceProperty] public string Message { get; private set; } = string.Empty;
        [DataSourceProperty] public string PrimaryText { get; private set; } = L.Text("{=fm_dialog_continue}Continue");
        [DataSourceProperty] public bool HasPrimary => PrimaryText.Length > 0;
        [DataSourceProperty] public string SecondaryText { get; private set; } = string.Empty;
        [DataSourceProperty] public bool HasSecondary => _secondary != null;
        [DataSourceProperty] public bool HasBack => HasSecondary && _secondaryIsBack;
        [DataSourceProperty] public bool HasOtherAction => HasSecondary && !HasBack;
        [DataSourceProperty] public bool ShowLibraryTools => _isLibrary && _oob == null;
        [DataSourceProperty] public bool CanManageSelectedProfile => ShowLibraryTools && _selectedId != null;
        [DataSourceProperty] public bool CanContinue { get; private set; } = true;
        [DataSourceProperty] public bool ShowName { get; private set; }
        [DataSourceProperty] public bool ShowSaveWarningToggle { get; private set; }
        [DataSourceProperty] public string Name { get => _name; set { _name = value; OnPropertyChanged(nameof(Name)); } }
        [DataSourceProperty] public bool DontShowAgain { get => _dontShowAgain; set { _dontShowAgain = value; OnPropertyChanged(nameof(DontShowAgain)); } }
        [DataSourceProperty] public MBBindingList<ProfileDialogRowVM> Rows { get; } = new();

        private void Show(string title, string message, string primary, Action? action, IEnumerable<string>? rows = null, string secondary = "", Action? secondaryAction = null, bool isLibrary = false, bool secondaryIsBack = false)
        {
            _isLibrary = isLibrary;
            _secondaryIsBack = secondaryIsBack;
            Title = title; Message = message; PrimaryText = primary; _primary = action;
            SecondaryText = secondary; _secondary = secondaryAction; CanContinue = action != null;
            ShowName = false; ShowSaveWarningToggle = false;
            Rows.Clear();
            if (rows != null) foreach (string row in rows) Rows.Add(new ProfileDialogRowVM(row));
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
            foreach (string property in new[] { nameof(IsOpen), nameof(Title), nameof(Message), nameof(PrimaryText), nameof(HasPrimary), nameof(SecondaryText), nameof(HasSecondary), nameof(HasBack), nameof(HasOtherAction), nameof(ShowLibraryTools), nameof(CanManageSelectedProfile), nameof(CanContinue), nameof(ShowName), nameof(ShowSaveWarningToggle), nameof(HasRows), nameof(ReviewTop), nameof(ReviewHeight), nameof(HasScrollbar) }) OnPropertyChanged(property);
        }

        public void OpenLibrary() => ShowLibrary(null);

        private void BackToLibrary() => ShowLibrary(_selectedId, _selectedWorkingProfile);

        private void ShowLibrary(string? selectedId, bool selectWorkingProfile = false)
        {
            if (_oob != null && !MissionGuards.HasFullPlayerCommand(Mission.Current)) return;
            if (_oob == null && !ProfileManager.HasCampaign) { ProfileManager.ActivateCampaign(); if (!ProfileManager.HasCampaign) return; }
            // Custom Battle can read shared profiles without activating a campaign.
            _library = ProfileManager.GetStoredProfiles();
            if (_library == null)
            {
                ProfileManager.ReportError(L.Text("{=fm_profiles_unavailable}Profiles unavailable"));
                return;
            }
            _afterSave = null;
            _selectedId = null; _selectedName = L.Blank;
            _selectedWorkingProfile = false;
            Show(L.Text("{=fm_dialog_formation_profiles}Formation profiles"), L.Text("{=fm_dialog_select_a_profile_then_choose_review_to}Select a profile, then choose Review to see what it will apply."), L.Text("{=fm_dialog_review}Review"), Preview, isLibrary: true);
            AddProfileRow(null, L.Blank, L.Text("{=fm_dialog_no_saved_assignments_or_splits}No saved assignments or splits")).ExecuteSelect();
            if (_oob != null && Campaign.Current != null && ProfileManager.HasCampaign)
            {
                var working = AddProfileRow(null, L.Text("{=fm_oob_campaign_setup}Current campaign setup"),
                    ProfileText.Summary(ProfileManager.GetWorkingProfile(), includeRules: false), workingProfile: true);
                if (selectWorkingProfile) working.ExecuteSelect();
            }
            foreach (var profile in _library.Profiles.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var row = AddProfileRow(profile.Id, profile.Name, ProfileText.Summary(profile.Configuration, includeRules: false));
                if (profile.Id == selectedId) row.ExecuteSelect();
            }
            Notify();
        }

        private ProfileDialogRowVM AddProfileRow(string? id, string name, string detail, bool workingProfile = false)
        {
            ProfileDialogRowVM? row = null;
            row = new ProfileDialogRowVM(name, () =>
            {
                _selectedId = id; _selectedName = name;
                _selectedWorkingProfile = workingProfile;
                foreach (var item in Rows) item.IsSelected = item == row;
                OnPropertyChanged(nameof(CanManageSelectedProfile));
            }, detail: detail);
            Rows.Add(row);
            return row;
        }

        [DataSourceMethod] public void ExecuteViewCurrentCampaign()
        {
            if (ShowLibraryTools) Run(() => ShowProfilePreview(currentCampaign: true));
        }

        [DataSourceMethod] public void ExecuteImportCode()
        {
            if (ShowLibraryTools) Run(ImportFromClipboard);
        }

        [DataSourceMethod] public void ExecuteCopyShareCode()
        {
            if (CanManageSelectedProfile) Run(CopyShareCode);
        }

        [DataSourceMethod] public void ExecuteConfirmDelete()
        {
            if (CanManageSelectedProfile) Run(ConfirmDelete);
        }

        private void CopyShareCode()
        {
            if (_selectedId == null) return;

            string code = ProfileManager.Repository!.ExportShareCode(_selectedId);
            TaleWorlds.InputSystem.Input.SetClipboardText(code);
            Show(L.Text("{=fm_dialog_share_code_copied}Share code copied"), L.Text("{=fm_dialog_send_the_code_to_another_player_they}Send the code to another player. They can copy it and choose Profiles → Import code."),
                string.Empty, null, secondary: L.Text("{=fm_dialog_back}Back"), secondaryAction: BackToLibrary, secondaryIsBack: true);
        }

        private void ImportFromClipboard()
        {
            ImportCode(TaleWorlds.InputSystem.Input.GetClipboardText() ?? string.Empty);
        }

        private void ImportCode(string code)
        {
            var profile = ProfileManager.Repository!.ImportShareCode(code);
            _selectedId = profile.Id;
            _selectedName = profile.Name;
            Show(L.Text("{=fm_dialog_profile_imported}Profile imported"), L.Text("{=fm_dialog_import_message}“{NAME}” was added as a new profile. Review it before applying it to your party.", ("NAME", profile.Name)),
                L.Text("{=fm_dialog_review}Review"), Preview, secondary: L.Text("{=fm_dialog_back}Back"), secondaryAction: BackToLibrary, secondaryIsBack: true);
        }

        private void ConfirmDelete()
        {
            if (_selectedId == null) return;

            string id = _selectedId;
            Show(L.Text("{=fm_dialog_delete_title}Delete “{NAME}”?", ("NAME", _selectedName)), L.Text("{=fm_dialog_this_removes_the_saved_profile_from_the}This removes the saved profile from the library. Campaigns using it keep their current assignments and drafts."),
                L.Text("{=fm_dialog_delete}Delete"), () => { ProfileManager.DeleteNamed(id); OpenLibrary(); }, secondary: L.Text("{=fm_dialog_back}Back"), secondaryAction: BackToLibrary, secondaryIsBack: true);
        }

        private void Preview() => ShowProfilePreview(currentCampaign: false);

        private ProfileConfiguration GetSelectedConfiguration()
            => _selectedWorkingProfile ? ProfileManager.GetWorkingProfile() : ProfileManager.GetProfile(_selectedId, _library!);

        private void ShowProfilePreview(bool currentCampaign)
        {
            var configuration = currentCampaign ? ProfileManager.GetWorkingProfile() : GetSelectedConfiguration();
            bool blank = !currentCampaign && !_selectedWorkingProfile && _selectedId == null;
            var roster = Roster(configuration).ToArray();
            var names = Campaign.Current == null ? roster.ToDictionary(t => t.TroopId, t => t.Name) : null;
            string? LookupName(string id) => names == null ? TroopName(id) : names.TryGetValue(id, out var name) ? name : null;
            var report = ProfileLoadReport.Create(configuration, roster, id => LookupName(id) != null,
                LookupName, includeBlankPlacement: blank);
            var rows = new List<ProfileDialogRowVM>
            {
                new(L.Text("{=fm_dialog_overview}Overview"), kind: ProfileDialogRowKind.Heading),
                new(blank ? L.Text("{=fm_dialog_no_saved_assignments_or_splits}No saved assignments or splits") : ProfileText.Summary(configuration, includeRules: false))
            };
            if (!currentCampaign && _selectedName.StartsWith("Imported ", StringComparison.Ordinal))
                rows.Add(new ProfileDialogRowVM(ProfileText.ImportedDescription, kind: ProfileDialogRowKind.Note));

            var savedRules = ProfileDiff.Describe(new ProfileConfiguration(), configuration, includeRules: false, troopName: LookupName, showResultOnly: true);
            foreach (ProfileReportCategory category in Enum.GetValues(typeof(ProfileReportCategory)))
            {
                if (category == ProfileReportCategory.DefaultPlacement && savedRules.Count > 0)
                {
                    rows.Add(new ProfileDialogRowVM(currentCampaign ? L.Text("{=fm_dialog_current_assignments_and_splits}Current assignments and splits") : L.Text("{=fm_dialog_saved_assignments_and_splits}Saved assignments and splits"), kind: ProfileDialogRowKind.Heading));
                    rows.AddRange(savedRules.Select(rule => new ProfileDialogRowVM(rule)));
                }
                var entries = report.Entries.Where(e => e.Category == category).ToArray();
                if (entries.Length == 0) continue;
                string heading = category == ProfileReportCategory.CannotLoad ? L.Text("{=fm_dialog_cannot_load}Cannot load") : category == ProfileReportCategory.RulesNotApplied ? L.Text("{=fm_dialog_rules_not_applied}Rules not applied") : category == ProfileReportCategory.UnavailableTroops ? L.Text("{=fm_dialog_unavailable_troops}Unavailable troops") : L.Text("{=fm_dialog_default_placement}Default placement");
                rows.Add(new ProfileDialogRowVM(heading, kind: ProfileDialogRowKind.Heading));
                var kind = category == ProfileReportCategory.DefaultPlacement ? ProfileDialogRowKind.Detail : ProfileDialogRowKind.Warning;
                rows.AddRange(entries.Select(entry => new ProfileDialogRowVM(entry.Text, kind: kind,
                    value: entry.TroopCount is int count ? (count == 1 ? L.Text("{=fm_dialog_one_troop}{COUNT} troop", ("COUNT", count)) : L.Text("{=fm_dialog_troop_count}{COUNT} troops", ("COUNT", count))) : string.Empty)));
            }
            if (currentCampaign)
            {
                rows.Add(new ProfileDialogRowVM(L.Text("{=fm_dialog_install_wide_formation_rules_mcm}Install-wide formation rules (MCM)"), kind: ProfileDialogRowKind.Heading));
                foreach (string rule in FormationRuleSettings.Defaults.Keys)
                    if (typeof(Settings).GetProperty(rule) != null)
                        rows.Add(new ProfileDialogRowVM(ProfileText.Label(rule), value: ProfileText.Value(rule, configuration.Rules.Get<int>(rule))));
            }

            string message = currentCampaign ? L.Text("{=fm_dialog_review_this_campaign_s_committed_assignments_alongside}Review this campaign’s committed assignments alongside the install-wide formation rules.")
                : !report.CanApply ? L.Text("{=fm_dialog_this_profile_cannot_be_loaded_review_the}This profile cannot be loaded. Review the problems below.")
                : blank ? (_oob == null ? L.Text("{=fm_dialog_loading_blank_clears_your_current_profile_assignments}Loading Blank clears your current profile assignments, splits, and drafts.") : L.Text("{=fm_dialog_applying_blank_clears_profile_assignments_and_splits}Applying Blank clears profile assignments and splits for this battle."))
                : (_oob == null ? L.Text("{=fm_dialog_loading_this_profile_replaces_your_current_profile}Loading this profile replaces your current profile assignments and splits.") : L.Text("{=fm_dialog_applying_this_profile_replaces_the_assignments_and}Applying this profile replaces the assignments and splits for this battle."));
            Show(currentCampaign ? L.Text("{=fm_dialog_current_campaign}Current campaign") : (_oob == null ? L.Text("{=fm_dialog_load_named}Load “{NAME}”", ("NAME", _selectedName)) : L.Text("{=fm_dialog_apply_named}Apply “{NAME}”", ("NAME", _selectedName))), message,
                currentCampaign ? string.Empty : _oob == null ? L.Text("{=fm_dialog_load_profile}Load profile") : L.Text("{=fm_dialog_apply_to_battle}Apply to battle"), !currentCampaign && report.CanApply ? RequestLoad : (Action?)null,
                secondary: L.Text("{=fm_dialog_back}Back"), secondaryAction: BackToLibrary, secondaryIsBack: true);
            foreach (var row in rows) Rows.Add(row);
            Notify();
        }

        private void RequestLoad()
        {
            if (_oob != null)
            {
                if (OobProfileSession.HasManualChanges)
                    Show(L.Text("{=fm_dialog_replace_manual_deployment_changes}Replace manual deployment changes?"), L.Text("{=fm_dialog_this_profile_replaces_the_current_troop_distribution}This profile replaces the current troop distribution for this battle. Formation placement is preserved where possible; Undo restores the previous deployment."), L.Text("{=fm_dialog_apply}Apply"), Apply, secondary: L.Text("{=fm_dialog_back}Back"), secondaryAction: Preview, secondaryIsBack: true);
                else Apply();
                return;
            }
            var state = ProfileManager.CampaignState!;
            if (!state.HasLocalEdits) { Apply(); return; }
            var changes = ProfileDiff.Describe(state.LoadedSnapshot, state.Candidate(), includeRules: false, troopName: TroopName);
            string message = state.ProfileId == null
                ? L.Text("{=fm_dialog_save_your_troop_assignments_and_splits_before}Save your troop assignments and splits before loading another profile, or discard the changes.")
                : L.Text("{=fm_dialog_changes_message}Changes since loading “{NAME}” are shown below, including unapplied editor drafts.", ("NAME", state.LoadedName));
            Show(L.Text("{=fm_dialog_replace_unsaved_configuration}Replace unsaved configuration?"), message, L.Text("{=fm_dialog_save_and_load}Save and load"), () => OpenSave(false, Apply), changes, L.Text("{=fm_dialog_discard_and_load}Discard and load"), Apply);
        }

        private void Apply()
        {
            if (_oob == null) ProfileManager.LoadProfile(_selectedId);
            else OobProfileSession.Apply(_oob, GetSelectedConfiguration(), _selectedWorkingProfile ? ProfileManager.WorkingProfileName : _selectedName);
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
            Show(L.Text("{=fm_dialog_save_formation_profile}Save formation profile"), L.Text("{=fm_dialog_choose_a_profile_name_editor_drafts_will}Choose a profile name. Editor drafts will be included and applied to your party."), L.Text("{=fm_dialog_save}Save"), SaveName,
                ProfileDiff.Describe(state.LoadedSnapshot, state.Candidate(), includeRules: false, troopName: TroopName));
            ShowName = true;
            Notify();
        }

        private void SaveName()
        {
            string name = Name.Trim();
            if (name.Length == 0 || name.Length > 100) { Message = L.Text("{=fm_dialog_choose_a_name_between_1_and_100}Choose a name between 1 and 100 characters."); OnPropertyChanged(nameof(Message)); return; }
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
                else Show(L.Text("{=fm_dialog_formation_profile}Formation profile"), L.Text("{=fm_dialog_no_changes_to_save}No changes to save."), L.Text("{=fm_dialog_close}Close"), ExecuteCancel);
                return;
            }
            if (Settings.Instance?.ShowProfileSaveWarnings == false) { Save(name, id); return; }
            DontShowAgain = false;
            Show(L.Text("{=fm_dialog_overwrite_shared_profile}Overwrite shared profile?"), L.Text("{=fm_dialog_update_message}Update “{NAME}” for every campaign using it? Campaigns without unsaved changes will use the update automatically. Campaigns with unsaved changes keep their current settings.", ("NAME", name)),
                L.Text("{=fm_dialog_overwrite}Overwrite"), () =>
                {
                    Save(name, id);
                    if (DontShowAgain && Settings.Instance != null)
                    {
                        Settings.Instance.ShowProfileSaveWarnings = false;
                        try { MCM.Abstractions.BaseSettingsProvider.Instance?.SaveSettings(Settings.Instance); }
                        catch (Exception ex) { ProfileManager.ReportError(L.Text("{=fm_dialog_your_profile_was_saved_but_the_save}Your profile was saved, but the save-warning preference could not be saved."), ex); }
                    }
                }, ProfileDiff.Describe(ProfileManager.Repository!.Database.Profiles[id].Configuration, ProfileManager.CampaignState!.Candidate(), includeRules: false, troopName: TroopName),
                L.Text("{=fm_dialog_save_as}Save as"), () => OpenSave(true, _afterSave));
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

        private static string? TroopName(string id)
            => MBObjectManager.Instance?.GetObject<CharacterObject>(id)?.Name.ToString();

        [DataSourceMethod] public void ExecutePrimary() => Run(_primary);
        [DataSourceMethod] public void ExecuteSecondary() => Run(_secondary);
        private void Run(Action? action)
        {
            try { action?.Invoke(); }
            catch (InvalidDataException ex) { Message = ex.Message; OnPropertyChanged(nameof(Message)); }
            catch (Exception ex) { Data.Logger.Log("[Profiles] Dialog operation failed: " + ex); Message = L.Text("{=fm_dialog_this_action_could_not_be_completed_check}This action could not be completed. Check the Formation Manager log for details."); OnPropertyChanged(nameof(Message)); }
        }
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
