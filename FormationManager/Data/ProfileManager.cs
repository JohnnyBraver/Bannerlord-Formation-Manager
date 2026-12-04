using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FormationManager.Data
{
    /// <summary>Owns campaign state and a detached mission context; never writes a game save.</summary>
    internal static class ProfileManager
    {
        private static ProfileRepository? _repository;
        private static bool _initializationFailed;
        private static readonly ProfileConfiguration Fallback = new();
        private static string _sessionKey = "session:" + Guid.NewGuid().ToString("N");
        private static Mission? _battleMission;
        private static BattleProfileContext? _battle;
        private static Settings? _liveSettings;
        private static bool _pendingFlush;
        private static float _flushElapsed;
        private static Campaign? _campaignObject;

        public static event Action? Changed;
        public static event Action? Replaced;
        public static string? CampaignKey { get; private set; }
        public static ProfileRepository? Repository => _repository;
        public static CampaignProfileState? CampaignState => CampaignKey != null && _repository != null && _repository.Database.Campaigns.TryGetValue(CampaignKey, out var state) ? state : null;
        public static BattleProfileContext? Battle => _battleMission != null && _battleMission == Mission.Current ? _battle : null;
        public static ProfileConfiguration ActiveConfiguration => Battle?.Configuration ?? CampaignState?.Working ?? Fallback;
        public static bool HasCampaign => CampaignState != null;
        public static string ConfigDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mount and Blade II Bannerlord", "Configs", "FormationManager");
        public static string Caption => CampaignState == null ? "Profiles unavailable" :
            (CampaignState.ProfileId == null && CampaignState.HasLocalEdits ? "Unnamed profile" : CampaignState.LoadedName) +
            (CampaignState.HasLocalEdits ? " *" : string.Empty) +
            (_repository!.HasUpdate(CampaignKey!) ? " · Updated profile available" : string.Empty);

        public static FormationRuleSettings CaptureLegacySettings()
        {
            var rules = new FormationRuleSettings();
            var settings = Settings.Instance;
            foreach (string key in FormationRuleSettings.Defaults.Keys)
            {
                var property = typeof(Settings).GetProperty(key)!;
                int value = settings != null ? Convert.ToInt32(property.GetValue(settings)) : FormationRuleSettings.Defaults[key];
                if (settings == null && (key == "UsePartyManagerRoleDefaults" || key == "AutoReassignmentEnabled" || key == "BacklineReassignmentEnabled")) value = 1;
                rules.Set(key, value);
            }
            return rules;
        }

        public static void ActivateCampaign()
        {
            if (Campaign.Current == null || _initializationFailed) return;
            try
            {
                if (_repository == null)
                {
                    var legacySettings = CaptureLegacySettings();
                    _repository = new ProfileRepository(ConfigDirectory);
                    var errors = _repository.ImportLegacy(legacySettings);
                    if (errors.Count > 0) ReportError("Some legacy profiles could not be imported: " + string.Join("; ", errors));
                }
                _liveSettings = Settings.Instance;
                string key = ReferenceEquals(_campaignObject, Campaign.Current) && CampaignKey != null
                    ? CampaignKey : _repository.ResolveCampaign(Campaign.Current.UniqueGameId, MBSaveLoad.ActiveSaveSlotName, _sessionKey);
                bool switched = CampaignKey != key;
                int revision = CampaignState?.LoadedRevision ?? -1;
                _repository.Activate(key);
                CampaignKey = key;
                _campaignObject = Campaign.Current;
                if (switched || revision != CampaignState!.LoadedRevision) Replaced?.Invoke();
                Changed?.Invoke();
            }
            catch (Exception ex)
            {
                if (_repository == null) _initializationFailed = true;
                ReportError("Formation profiles could not be opened. Your stored profiles have not been replaced.", ex);
            }
        }

        public static bool TryGetSetting<T>(Settings owner, string name, out T value)
        {
            if (ReferenceEquals(owner, _liveSettings) && CampaignState is { } state)
            {
                value = state.Working.Rules.Get<T>(name);
                return true;
            }
            value = default!;
            return false;
        }

        public static void SetSetting<T>(Settings owner, string name, T value, ref T fallback)
        {
            // MCM constructs settings copies for defaults and serialization. Those must not edit the campaign.
            if (!ReferenceEquals(owner, _liveSettings) || CampaignState is not { } state) { fallback = value; return; }
            if (Equals(state.Working.Rules.Get<T>(name), value)) return;
            state.Working.Rules.Set(name, value);
            Battle?.Configuration.Rules.Set(name, value);
            _pendingFlush = true;
            PersistWorking();
        }

        public static void PersistWorking()
        {
            if (Battle == null && HasCampaign) _pendingFlush = true;
            Changed?.Invoke();
        }

        public static void Tick(float elapsed)
        {
            if (!_pendingFlush) return;
            _flushElapsed += elapsed;
            if (_flushElapsed >= 0.5f) FlushWorking();
        }

        public static void FlushWorking()
        {
            _flushElapsed = 0f;
            if (!_pendingFlush || !HasCampaign) return;
            try { _repository!.Flush(); _pendingFlush = false; }
            catch (Exception ex)
            {
                // Keep edits and back off; don't repeat an error on every campaign tick.
                _flushElapsed = -14.5f;
                ReportError("Formation edits could not be written to disk. They remain available in this session; do not exit until saving succeeds.", ex);
            }
        }

        public static void RefreshForDeployment()
        {
            if (Battle != null || !HasCampaign) return;
            try
            {
                if (_repository!.RefreshCleanCampaign(CampaignKey!)) { Replaced?.Invoke(); Changed?.Invoke(); }
            }
            catch (Exception ex) { ReportError("The shared profile could not be updated. This campaign is still using its previous settings.", ex); }
        }

        public static void LoadProfile(string? id)
        {
            if (!HasCampaign) throw new InvalidOperationException("No campaign is active.");
            _repository!.LoadProfile(CampaignKey!, id);
            Replaced?.Invoke();
            Changed?.Invoke();
        }

        public static void SaveNamed(string name, string? overwriteId)
        {
            if (!HasCampaign) throw new InvalidOperationException("No campaign is active.");
            _repository!.SaveProfile(CampaignKey!, name, overwriteId);
            Replaced?.Invoke();
            Changed?.Invoke();
        }

        public static ProfileConfiguration GetProfile(string? id)
        {
            var configuration = id == null ? new ProfileConfiguration() : _repository!.Database.Profiles[id].Configuration.Clone();
            if (CampaignState is { } state) configuration.Rules = state.Working.Rules.Clone();
            return configuration;
        }

        public static void StagePlan(string troopId, TroopDeploymentPlan? plan)
        {
            if (CampaignState == null) return;
            CampaignState.PendingPlans[troopId] = plan == null ? null : FormationPlanNormalizer.Clone(plan);
            PersistWorking();
        }

        public static void StageRole(string role, RoleAssignment? plan)
        {
            if (CampaignState == null) return;
            CampaignState.PendingRoles[role] = plan == null ? null : JsonConvert.DeserializeObject<RoleAssignment>(JsonConvert.SerializeObject(plan));
            PersistWorking();
        }

        public static void ClearPlanDraft(string troopId) => CampaignState?.PendingPlans.Remove(troopId);
        public static void ClearRoleDrafts() => CampaignState?.PendingRoles.Clear();

        public static BattleProfileContext EnsureBattle(Mission mission)
        {
            if (_battleMission == mission && _battle != null) return _battle;
            RefreshForDeployment();
            _battleMission = mission;
            _battle = new BattleProfileContext(CampaignState?.Working.Clone() ?? new ProfileConfiguration(), CampaignState?.LoadedName ?? "Blank");
            return _battle;
        }

        public static void SetBattle(Mission mission, BattleProfileContext context)
        {
            if (CampaignState is { } state) context.Configuration.Rules = state.Working.Rules.Clone();
            _battleMission = mission;
            _battle = context;
            Changed?.Invoke();
        }

        public static void EndBattle(Mission? mission)
        {
            if (mission != null && _battleMission != mission) return;
            _battleMission = null;
            _battle = null;
            Changed?.Invoke();
        }

        public static void OnSaveCompleted(bool success, string slot)
        {
            if (!success || !HasCampaign || string.IsNullOrWhiteSpace(slot)) return;
            try { _repository!.Commit(db => db.SaveSlotAliases[slot] = CampaignKey!); }
            catch (Exception ex) { ReportError("Formation Manager could not link the new save slot to this campaign's profile settings.", ex); }
        }

        public static void EndCampaign()
        {
            EndBattle(null);
            FlushWorking();
            CampaignKey = null;
            _campaignObject = null;
            _sessionKey = "session:" + Guid.NewGuid().ToString("N");
        }

        public static void ReportError(string text, Exception? error = null)
        {
            Logger.Log("[Profiles] " + text + (error == null ? string.Empty : Environment.NewLine + error));
            int detail = text.IndexOf(": ", StringComparison.Ordinal);
            string playerText = detail >= 0 ? text.Substring(0, detail) + ". See the Formation Manager log for details." : text;
            InformationManager.DisplayMessage(new InformationMessage("[Formation Manager] " + playerText, new Color(0.9f, 0.3f, 0.3f)));
        }
    }

    internal sealed class ProfileCampaignBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => ProfileManager.ActivateCampaign());
            CampaignEvents.TickEvent.AddNonSerializedListener(this, ProfileManager.Tick);
            CampaignEvents.OnBeforeSaveEvent.AddNonSerializedListener(this, ProfileManager.FlushWorking);
            CampaignEvents.OnSaveOverEvent.AddNonSerializedListener(this, ProfileManager.OnSaveCompleted);
            CampaignEvents.OnPlayerCharacterChangedEvent.AddNonSerializedListener(this, (_, __, ___, ____) => ProfileManager.ActivateCampaign());
        }

        public override void SyncData(IDataStore dataStore) { }
    }
}
