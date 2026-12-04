using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FormationManager.Data
{
    /// <summary>Single atomic document keeps shared revisions and campaign baselines consistent.</summary>
    public sealed class ProfileRepository
    {
        private readonly string _directory;
        private readonly Action<string, string> _write;
        public ProfileDatabase Database { get; private set; }
        public string Path => System.IO.Path.Combine(_directory, "profiles-v1.json");

        public ProfileRepository(string directory, Action<string, string>? writer = null)
        {
            _directory = directory;
            _write = writer ?? AtomicWrite;
            Database = File.Exists(Path) ? Deserialize(File.ReadAllText(Path)) : new ProfileDatabase();
        }

        private static ProfileDatabase Deserialize(string json)
        {
            var document = JObject.Parse(json);
            if (document["SchemaVersion"] == null || document["Profiles"] == null || document["Campaigns"] == null)
                throw new InvalidDataException("Incomplete profile library. The original file has been preserved.");
            var result = JsonConvert.DeserializeObject<ProfileDatabase>(json) ?? throw new InvalidDataException("Empty profile library.");
            if (result.SchemaVersion != 1 || result.Profiles == null || result.Campaigns == null || result.SaveSlotAliases == null || result.ImportedLegacyFiles == null)
                throw new InvalidDataException("Unsupported or incomplete profile library. The original file has been preserved.");
            foreach (var pair in result.Profiles)
            {
                if (pair.Value == null || pair.Value.Configuration == null || pair.Key != pair.Value.Id || string.IsNullOrWhiteSpace(pair.Value.Name) || pair.Value.Revision < 1)
                    throw new InvalidDataException("Invalid profile library entry. The original file has been preserved.");
                ValidateConfiguration(pair.Value.Configuration);
            }
            foreach (var state in result.Campaigns.Values)
            {
                if (state == null || state.PendingPlans == null || state.PendingRoles == null)
                    throw new InvalidDataException("Invalid campaign configuration. The original file has been preserved.");
                ValidateConfiguration(state.Working);
                ValidateConfiguration(state.LoadedSnapshot);
                foreach (var plan in state.PendingPlans.Values) if (plan != null) ValidatePlan(plan);
            }
            return result;
        }

        private static void ValidateConfiguration(ProfileConfiguration config)
        {
            if (config == null || config.Assignments == null || config.SecondaryAssignments == null || config.DeploymentPlans == null ||
                config.ArchivedDeploymentPlans == null || config.PausedDeploymentPlans == null || config.RoleAssignments == null ||
                config.ArchivedRoleAssignments == null || config.Rules?.Values == null || config.RoleAssignments.Values.Any(r => r == null) || config.ArchivedRoleAssignments.Values.Any(r => r == null))
                throw new InvalidDataException("Incomplete formation configuration. The original file has been preserved.");
            foreach (var plan in config.DeploymentPlans.Values.Concat(config.ArchivedDeploymentPlans.Values).Concat(config.PausedDeploymentPlans.Values)) ValidatePlan(plan);
        }

        private static void ValidatePlan(TroopDeploymentPlan plan)
        {
            if (plan == null || plan.FormationTargets == null || plan.FormationWeights == null || plan.FormationIndices == null || plan.FormationCounts == null)
                throw new InvalidDataException("Incomplete troop plan. The original file has been preserved.");
        }

        public void Commit(Action<ProfileDatabase> change)
        {
            var candidate = Deserialize(JsonConvert.SerializeObject(Database));
            change(candidate);
            Deserialize(JsonConvert.SerializeObject(candidate));
            _write(Path, JsonConvert.SerializeObject(candidate, Formatting.Indented));
            Database = candidate;
        }

        // The caller has already edited its working copy; a failed write does not discard it.
        public void Flush() => _write(Path, JsonConvert.SerializeObject(Database, Formatting.Indented));

        public string ResolveCampaign(string? campaignId, string? saveSlot, string sessionKey)
        {
            if (!string.IsNullOrWhiteSpace(campaignId) && !string.Equals(campaignId, "oldSave", StringComparison.OrdinalIgnoreCase))
                return "campaign:" + campaignId;
            if (string.IsNullOrWhiteSpace(saveSlot)) return sessionKey;
            if (Database.SaveSlotAliases.TryGetValue(saveSlot!, out var existing)) return existing;
            string key = "legacy:" + Guid.NewGuid().ToString("N");
            string aliasKey = key;
            Commit(db => db.SaveSlotAliases[saveSlot!] = aliasKey);
            return key;
        }

        public CampaignProfileState Activate(string key)
        {
            if (!Database.Campaigns.ContainsKey(key)) Commit(db => db.Campaigns[key] = new CampaignProfileState());
            RefreshCleanCampaign(key);
            return Database.Campaigns[key];
        }

        public bool RefreshCleanCampaign(string key)
        {
            var state = Database.Campaigns[key];
            if (state.ProfileId == null || !Database.Profiles.TryGetValue(state.ProfileId, out var profile) ||
                state.LoadedRevision == profile.Revision || state.HasLocalEdits) return false;
            Commit(db => SetLoaded(db.Campaigns[key], db.Profiles[state.ProfileId]));
            return true;
        }

        public bool HasUpdate(string key)
        {
            var state = Database.Campaigns[key];
            return state.ProfileId != null && Database.Profiles.TryGetValue(state.ProfileId, out var profile) && profile.Revision != state.LoadedRevision;
        }

        public void LoadProfile(string campaignKey, string? profileId)
            => Commit(db => SetLoaded(db.Campaigns[campaignKey], profileId == null ? null : db.Profiles[profileId]));

        public string SaveProfile(string campaignKey, string name, string? overwriteId)
        {
            name = name.Trim();
            if (name.Length == 0 || name.Length > 100) throw new ArgumentException("Choose a profile name between 1 and 100 characters.");
            string id = overwriteId ?? Guid.NewGuid().ToString("N");
            if (overwriteId != null && Database.Profiles.TryGetValue(id, out var unchanged) &&
                unchanged.Configuration.Fingerprint(includeRules: false) == Database.Campaigns[campaignKey].Candidate().Fingerprint(includeRules: false))
            {
                var state = Database.Campaigns[campaignKey];
                if (state.ProfileId != id || state.LoadedRevision != unchanged.Revision || state.HasLocalEdits || state.PendingPlans.Count > 0 || state.PendingRoles.Count > 0)
                    Commit(db => SetLoaded(db.Campaigns[campaignKey], db.Profiles[id]));
                return id;
            }
            Commit(db =>
            {
                if (db.Profiles.Values.Any(p => p.Id != id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("A profile with that name already exists. Select it explicitly to overwrite it.");
                var state = db.Campaigns[campaignKey];
                var configuration = state.Candidate();
                // Preserve rules from old profiles as MCM presets.
                configuration.Rules = db.Profiles.TryGetValue(id, out var previous) ? previous.Configuration.Rules : new FormationRuleSettings();
                var profile = new ProfileSnapshot
                {
                    Id = id, Name = name,
                    Revision = previous != null ? checked(previous.Revision + 1) : 1,
                    Configuration = configuration
                };
                db.Profiles[id] = profile;
                SetLoaded(state, profile);
            });
            return id;
        }

        public IReadOnlyList<string> ImportLegacy(FormationRuleSettings settings)
        {
            var failures = new List<string>();
            if (!Directory.Exists(_directory)) return failures;
            foreach (string file in Directory.GetFiles(_directory, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string fileName = System.IO.Path.GetFileName(file);
                if (string.Equals(file, Path, StringComparison.OrdinalIgnoreCase) || Database.ImportedLegacyFiles.Contains(fileName)) continue;
                try
                {
                    var json = JObject.Parse(File.ReadAllText(file));
                    if (json["Assignments"] == null && json["DeploymentPlans"] == null && json["RoleAssignments"] == null) continue;
                    var configuration = json.ToObject<ProfileConfiguration>() ?? throw new InvalidDataException("Empty legacy data.");
                    ValidateConfiguration(configuration);
                    foreach (var plan in configuration.DeploymentPlans.Values.Concat(configuration.ArchivedDeploymentPlans.Values).Concat(configuration.PausedDeploymentPlans.Values))
                        FormationPlanNormalizer.Normalize(plan);
                    configuration.Rules = JsonConvert.DeserializeObject<FormationRuleSettings>(JsonConvert.SerializeObject(settings))!;
                    string name = "Imported " + System.IO.Path.GetFileNameWithoutExtension(file);
                    Commit(db =>
                    {
                        string uniqueName = name;
                        for (int suffix = 2; db.Profiles.Values.Any(p => string.Equals(p.Name, uniqueName, StringComparison.OrdinalIgnoreCase)); suffix++) uniqueName = name + " (" + suffix + ")";
                        var profile = new ProfileSnapshot { Name = uniqueName, Configuration = configuration };
                        db.Profiles[profile.Id] = profile;
                        db.ImportedLegacyFiles.Add(fileName);
                    });
                }
                catch (Exception ex) { failures.Add(fileName + ": " + ex.Message); }
            }
            return failures;
        }

        private static void SetLoaded(CampaignProfileState state, ProfileSnapshot? profile)
        {
            var campaignRules = state.Working.Rules;
            state.ProfileId = profile?.Id;
            state.LoadedName = profile?.Name ?? "Blank";
            state.LoadedRevision = profile?.Revision ?? 0;
            state.LoadedSnapshot = profile?.Configuration.Clone() ?? new ProfileConfiguration();
            state.Working = state.LoadedSnapshot.Clone();
            state.Working.Rules = campaignRules;
            state.PendingPlans.Clear();
            state.PendingRoles.Clear();
        }

        private static void AtomicWrite(string path, string contents)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(contents);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
