using System;
using System.Collections.Generic;
using TroopClassifier;

namespace FormationManager.Data
{
    /// <summary>
    /// Profile-backed assignment facade shared by the party editor and battle resolver.
    /// The active campaign or detached battle context owns the dictionaries.
    /// </summary>
    public static class FormationAssignmentStore
    {
        private static Dictionary<string, int> _assignments => ProfileManager.ActiveConfiguration.Assignments;
        private static Dictionary<string, int> _secondaryAssignments => ProfileManager.ActiveConfiguration.SecondaryAssignments;
        private static Dictionary<string, TroopDeploymentPlan> _deploymentPlans => ProfileManager.ActiveConfiguration.DeploymentPlans;
        private static Dictionary<string, TroopDeploymentPlan> _archivedDeploymentPlans => ProfileManager.ActiveConfiguration.ArchivedDeploymentPlans;
        private static Dictionary<string, TroopDeploymentPlan> _pausedDeploymentPlans => ProfileManager.ActiveConfiguration.PausedDeploymentPlans;
        private static Dictionary<string, RoleAssignment> _roleAssignments
        {
            get => ProfileManager.ActiveConfiguration.RoleAssignments;
            set => ProfileManager.ActiveConfiguration.RoleAssignments = value;
        }
        private static Dictionary<string, RoleAssignment> _archivedRoleAssignments
        {
            get => ProfileManager.ActiveConfiguration.ArchivedRoleAssignments;
            set => ProfileManager.ActiveConfiguration.ArchivedRoleAssignments = value;
        }
        public static void Load(string heroId)
        {
            // Kept as a compatibility entry point; hero IDs no longer identify campaigns.
            ProfileManager.ActivateCampaign();
        }

        public static void Save()
        {
            ProfileManager.PersistWorking();
        }

        /// <summary>Returns the assigned formation index (0-7), or -1 if none is set.</summary>
        public static int GetAssignment(string troopId)
            => _assignments.TryGetValue(troopId, out int idx) ? idx : -1;

        public static void SetAssignment(string troopId, int formationIndex)
        {
            if (formationIndex < 0)
            {
                ClearAssignment(troopId);
                return;
            }

            _assignments[troopId] = formationIndex;
            if (_secondaryAssignments.TryGetValue(troopId, out int secondaryIndex) && secondaryIndex == formationIndex)
                _secondaryAssignments.Remove(troopId);
        }

        public static void ClearAssignment(string troopId)
        {
            _assignments.Remove(troopId);
            _secondaryAssignments.Remove(troopId);
        }

        /// <summary>Returns one or two explicit target slots, or an empty array when no override is set.</summary>
        public static int[] GetAssignments(string troopId)
        {
            bool hasPrimary = _assignments.TryGetValue(troopId, out int primaryIndex) && FormationPlanNormalizer.IsValidFormationIndex(primaryIndex);
            bool hasSecondary = _secondaryAssignments.TryGetValue(troopId, out int secondaryIndex) &&
                                FormationPlanNormalizer.IsValidFormationIndex(secondaryIndex) && (!hasPrimary || secondaryIndex != primaryIndex);

            if (hasPrimary && hasSecondary)
                return new[] { primaryIndex, secondaryIndex };
            if (hasPrimary)
                return new[] { primaryIndex };
            if (hasSecondary)
                return new[] { secondaryIndex };

            return Array.Empty<int>();
        }

        public static int GetSecondaryAssignment(string troopId)
            => _secondaryAssignments.TryGetValue(troopId, out int idx) ? idx : -1;

        public static void SetSecondaryAssignment(string troopId, int formationIndex)
        {
            if (!FormationPlanNormalizer.IsValidFormationIndex(formationIndex))
            {
                ClearSecondaryAssignment(troopId);
                return;
            }

            if (!_assignments.TryGetValue(troopId, out int primaryIndex) || !FormationPlanNormalizer.IsValidFormationIndex(primaryIndex))
            {
                // A secondary assignment has no meaning until a primary slot exists.
                SetAssignment(troopId, formationIndex);
                return;
            }

            if (primaryIndex == formationIndex)
            {
                ClearSecondaryAssignment(troopId);
                return;
            }

            _secondaryAssignments[troopId] = formationIndex;
        }

        public static void ClearSecondaryAssignment(string troopId)
        {
            _secondaryAssignments.Remove(troopId);
        }

        /// <summary>
        /// Returns the saved fallback formations for a role. Older saves carry a
        /// primary/secondary pair; newer saves may include any number of slots.
        /// </summary>
        public static int[] GetRoleAssignments(TroopRole role)
        {
            if (!_roleAssignments.TryGetValue(role.ToString(), out var assignment))
                return Array.Empty<int>();

            if (assignment.FormationIndices != null && assignment.FormationIndices.Count > 0)
                return assignment.FormationIndices
                    .Where(FormationPlanNormalizer.IsValidFormationIndex)
                    .Distinct()
                    .OrderBy(index => index)
                    .ToArray();

            bool hasPrimary = FormationPlanNormalizer.IsValidFormationIndex(assignment.PrimaryFormation);
            bool hasSecondary = FormationPlanNormalizer.IsValidFormationIndex(assignment.SecondaryFormation) &&
                                assignment.SecondaryFormation != assignment.PrimaryFormation;
            if (hasPrimary && hasSecondary) return new[] { assignment.PrimaryFormation, assignment.SecondaryFormation };
            if (hasPrimary) return new[] { assignment.PrimaryFormation };
            if (hasSecondary) return new[] { assignment.SecondaryFormation };
            return Array.Empty<int>();
        }

        public static bool HasAnyRoleAssignments => _roleAssignments.Keys.Any(key =>
            Enum.TryParse(key, out TroopRole role) && GetRoleAssignments(role).Length > 0);

        public static bool GetRoleSplitEnabled(TroopRole role)
        {
            if (!_roleAssignments.TryGetValue(role.ToString(), out var assignment))
                return false;

            if (assignment.SplitEnabled)
                return true;

            // Migrate older role plans that only persisted selected formations.
            return assignment.SplitSize > 0 || GetRoleAssignments(role).Length > 0;
        }

        public static void SetRoleSplitEnabled(TroopRole role, bool enabled)
        {
            GetOrCreateRoleAssignment(role).SplitEnabled = enabled;
        }

        public static bool CanRestoreRoleAssignments => !HasAnyRoleAssignments && _archivedRoleAssignments.Count > 0;

        /// <summary>Archives the saved role plan so it can be restored from the party screen.</summary>
        public static void ClearRoleAssignments()
        {
            if (_roleAssignments.Count == 0)
                return;

            _archivedRoleAssignments = CloneRoleAssignments(_roleAssignments);
            _roleAssignments.Clear();
        }

        public static bool RestoreRoleAssignments()
        {
            if (!CanRestoreRoleAssignments)
                return false;

            _roleAssignments = CloneRoleAssignments(_archivedRoleAssignments);
            _archivedRoleAssignments.Clear();
            return true;
        }

        public static void SetRoleAssignment(TroopRole role, int formationIndex)
        {
            if (!FormationPlanNormalizer.IsValidFormationIndex(formationIndex))
            {
                ClearRoleAssignment(role);
                return;
            }

            var assignment = GetOrCreateRoleAssignment(role);
            assignment.PrimaryFormation = formationIndex;
            if (assignment.SecondaryFormation == formationIndex) assignment.SecondaryFormation = -1;
            assignment.FormationIndices = null;
        }

        public static void SetSecondaryRoleAssignment(TroopRole role, int formationIndex)
        {
            var assignment = GetOrCreateRoleAssignment(role);
            if (!FormationPlanNormalizer.IsValidFormationIndex(formationIndex) || formationIndex == assignment.PrimaryFormation)
                assignment.SecondaryFormation = -1;
            else
                assignment.SecondaryFormation = formationIndex;
            assignment.FormationIndices = null;
        }

        /// <summary>Replaces a role's even-split formations with the supplied slots.</summary>
        public static void SetRoleAssignments(TroopRole role, IEnumerable<int> formationIndices)
        {
            int[] normalized = formationIndices
                .Where(FormationPlanNormalizer.IsValidFormationIndex)
                .Distinct()
                .OrderBy(index => index)
                .ToArray();

            if (normalized.Length == 0)
            {
                if (_roleAssignments.TryGetValue(role.ToString(), out var existing) &&
                    (existing.SplitEnabled || existing.SplitSize > 0))
                {
                    existing.PrimaryFormation = -1;
                    existing.SecondaryFormation = -1;
                    existing.FormationIndices = null;
                }
                else
                {
                    ClearRoleAssignment(role);
                }
                return;
            }

            var assignment = GetOrCreateRoleAssignment(role);
            assignment.FormationIndices = normalized.ToList();
            // Retain these fields as a readable fallback for older mod versions.
            assignment.PrimaryFormation = normalized[0];
            assignment.SecondaryFormation = normalized.Length > 1 ? normalized[1] : -1;
        }

        public static void ClearRoleAssignment(TroopRole role)
        {
            _roleAssignments.Remove(role.ToString());
        }

        public static void ClearSecondaryRoleAssignment(TroopRole role)
        {
            if (_roleAssignments.TryGetValue(role.ToString(), out var assignment) && assignment.SecondaryFormation >= 0)
            {
                assignment.SecondaryFormation = -1;
            }
        }

        private static RoleAssignment GetOrCreateRoleAssignment(TroopRole role)
        {
            string key = role.ToString();
            if (!_roleAssignments.TryGetValue(key, out var assignment))
            {
                assignment = new RoleAssignment();
                _roleAssignments[key] = assignment;
            }
            return assignment;
        }

        private static Dictionary<string, RoleAssignment> CloneRoleAssignments(Dictionary<string, RoleAssignment> source)
            => source.ToDictionary(
                pair => pair.Key,
                pair => new RoleAssignment
                {
                    PrimaryFormation = pair.Value.PrimaryFormation,
                    SecondaryFormation = pair.Value.SecondaryFormation,
                    FormationIndices = pair.Value.FormationIndices?.ToList(),
                    SplitSize = pair.Value.SplitSize,
                    SplitEnabled = pair.Value.SplitEnabled
                });

        public static bool TryGetDeploymentPlan(string troopId, out TroopDeploymentPlan? plan)
        {
            if (_deploymentPlans.TryGetValue(troopId, out var storedPlan))
            {
                FormationPlanNormalizer.Normalize(storedPlan);

                if (storedPlan.IsValid())
                {
                    plan = storedPlan;
                    return true;
                }
            }

            plan = null;
            return false;
        }

        /// <summary>Atomically replaces the saved custom plan with an editor draft.</summary>
        public static void SaveCustomPlan(string troopId, IReadOnlyDictionary<int, int> targets, IReadOnlyDictionary<int, int> weights)
        {
            var plan = TroopDeploymentPlan.CreateCustom();
            foreach (var pair in targets.Where(pair => FormationPlanNormalizer.IsValidFormationIndex(pair.Key) && pair.Value > 0))
                plan.FormationTargets[pair.Key] = pair.Value;
            foreach (var pair in weights.Where(pair => FormationPlanNormalizer.IsValidFormationIndex(pair.Key) && pair.Value > 0))
                plan.FormationWeights[pair.Key] = Math.Min(100, pair.Value);

            if (plan.IsValid())
                _deploymentPlans[troopId] = plan;
            else
                _deploymentPlans.Remove(troopId);

            _archivedDeploymentPlans.Remove(troopId);
            _pausedDeploymentPlans.Remove(troopId);
        }

        public static void ClearDeploymentPlan(string troopId)
        {
            if (_deploymentPlans.TryGetValue(troopId, out var plan))
            {
                _archivedDeploymentPlans[troopId] = plan;
                _deploymentPlans.Remove(troopId);
            }
        }

        public static bool CanRestoreDeploymentPlan(string troopId)
            => TryGetArchivedDeploymentPlan(troopId, out var plan) && plan.IsValid();

        /// <summary>Returns a detached copy for the editor to stage before saving.</summary>
        public static bool TryGetArchivedDeploymentPlanCopy(string troopId, out TroopDeploymentPlan? planCopy)
        {
            planCopy = null;
            if (!TryGetArchivedDeploymentPlan(troopId, out var plan))
                return false;

            FormationPlanNormalizer.Normalize(plan);
            if (!plan.IsValid())
                return false;

            planCopy = FormationPlanNormalizer.Clone(plan);
            return true;
        }

        public static bool RestoreDeploymentPlan(string troopId)
        {
            if (_deploymentPlans.ContainsKey(troopId) || !TryGetArchivedDeploymentPlan(troopId, out var plan))
                return false;

            FormationPlanNormalizer.Normalize(plan);
            if (!plan.IsValid())
            {
                _archivedDeploymentPlans.Remove(troopId);
                _pausedDeploymentPlans.Remove(troopId);
                return false;
            }

            _deploymentPlans[troopId] = plan;
            _archivedDeploymentPlans.Remove(troopId);
            _pausedDeploymentPlans.Remove(troopId);
            return true;
        }

        private static bool TryGetArchivedDeploymentPlan(string troopId, out TroopDeploymentPlan plan)
        {
            if (_archivedDeploymentPlans.TryGetValue(troopId, out plan!))
                return true;

            return _pausedDeploymentPlans.TryGetValue(troopId, out plan!);
        }

        /// <summary>
        /// Moves active advanced plans into a separate persisted pause archive when
        /// the feature is disabled. Enabling the feature only makes the editor
        /// available again; each paused plan must be restored explicitly.
        /// This is intentionally separate from the per-troop Clear/Restore archive.
        /// </summary>
        public static void SetAdvancedPlansEnabled(bool enabled)
        {
            if (!enabled)
            {
                foreach (var pair in _deploymentPlans.ToList())
                {
                    _pausedDeploymentPlans[pair.Key] = pair.Value;
                    _deploymentPlans.Remove(pair.Key);
                }
            }

        }

        public static bool HasAnyAssignments => _assignments.Count > 0 || _secondaryAssignments.Count > 0 || _deploymentPlans.Count > 0;

    }
}
