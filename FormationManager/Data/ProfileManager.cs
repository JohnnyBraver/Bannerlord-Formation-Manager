using System;
using System.IO;
using System.Linq;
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

        public static FormationRuleSettings CaptureRules()
        {
            var rules = new FormationRuleSettings();
            var settings = Settings.Instance ?? new Settings();
            foreach (string key in FormationRuleSettings.Defaults.Keys)
            {
                var property = typeof(Settings).GetProperty(key);
                if (property == null) continue;
                int value = Convert.ToInt32(property.GetValue(settings));
                if (key == nameof(Settings.MountChangeReassignmentEnabled) || key == nameof(Settings.OutOfAmmoReassignmentEnabled) ||
                    key == nameof(Settings.HorseArcherRemountFormation))
                    rules.Values[key] = value;
                else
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
                    var legacySettings = CaptureRules();
                    _repository = new ProfileRepository(ConfigDirectory);
                    var errors = _repository.ImportLegacy(legacySettings);
                    if (errors.Count > 0) ReportError("Some legacy profiles could not be imported: " + string.Join("; ", errors));
                }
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

        public static ProfileDatabase? GetStoredProfiles()
        {
            if (_repository != null) return _repository.Database;
            try { return new ProfileRepository(ConfigDirectory).Database; }
            catch (Exception ex)
            {
                Logger.Log("[Profiles] Could not read legacy presets: " + ex.Message);
                return null;
            }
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

        public static void DeleteNamed(string id)
        {
            _repository!.DeleteProfile(id);
            Changed?.Invoke();
        }

        public static ProfileConfiguration GetProfile(string? id)
        {
            var configuration = id == null ? new ProfileConfiguration() : _repository!.Database.Profiles[id].Configuration.Clone();
            configuration.Rules = CaptureRules();
            return configuration;
        }

        public static void StagePlan(string troopId, TroopDeploymentPlan? plan)
        {
            if (CampaignState == null) return;
            CampaignState.PendingPlans[troopId] = plan == null ? null : FormationPlanNormalizer.Clone(plan);
            PersistWorking();
        }

        public static void ClearPlanDraft(string troopId) => CampaignState?.PendingPlans.Remove(troopId);

        public static BattleProfileContext EnsureBattle(Mission mission)
        {
            if (_battleMission == mission && _battle != null) return _battle;
            RefreshForDeployment();
            _battleMission = mission;
            var configuration = CampaignState?.Working.Clone() ?? new ProfileConfiguration();
            configuration.Rules = CaptureRules();
            _battle = new BattleProfileContext(configuration, CampaignState?.LoadedName ?? "Blank");
            return _battle;
        }

        public static void SetBattle(Mission mission, BattleProfileContext context)
        {
            context.Configuration.Rules = CaptureRules();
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
