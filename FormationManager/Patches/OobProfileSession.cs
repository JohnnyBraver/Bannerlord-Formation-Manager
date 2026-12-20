using System;
using System.Collections.Generic;
using System.Linq;
using FormationManager.Data;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;
using TroopClassifier;

namespace FormationManager.Patches
{
    internal static class OobProfileSession
    {
        private static readonly Stack<DeploymentSnapshot> UndoHistory = new();
        private static Mission? _roleMission;
        private static readonly Dictionary<Agent, (BasicCharacterObject Character, bool Mounted, bool Spawned, TroopRole Role)> RoleCache = new();
        public static bool CanUndo => UndoHistory.Count > 0 && UndoHistory.Peek().Mission == Mission.Current;

        public static void Clear() { UndoHistory.Clear(); _roleMission = null; RoleCache.Clear(); }

        public static TroopRole RoleOf(Agent agent)
        {
            if (_roleMission != agent.Mission) { RoleCache.Clear(); _roleMission = agent.Mission; }
            bool spawned = Settings.Instance?.UseSpawnedEquipmentClassification == true;
            if (RoleCache.TryGetValue(agent, out var cached) && cached.Character == agent.Character && cached.Mounted == agent.HasMount && cached.Spawned == spawned) return cached.Role;
            TroopRole role = spawned ? TroopRoleClassifier.Classify(agent) : TroopRoleClassifier.Classify(agent.Character);
            RoleCache[agent] = (agent.Character, agent.HasMount, spawned, role);
            return role;
        }

        public static string GroupKey(Agent agent)
        {
            return agent.Character.StringId + "\u001f" + RoleOf(agent);
        }

        public static Dictionary<string, Dictionary<int, int>> Distribution()
        {
            var result = new Dictionary<string, Dictionary<int, int>>();
            var settings = Settings.Instance;
            var team = Mission.Current?.PlayerTeam;
            if (settings == null || team == null) return result;
            foreach (var agent in team.ActiveAgents.Where(a => TroopControlScope.ShouldManage(a, settings) && a.Formation != null))
            {
                string key = GroupKey(agent);
                if (!result.TryGetValue(key, out var counts)) result[key] = counts = new Dictionary<int, int>();
                int slot = agent.Formation.Index;
                counts[slot] = counts.TryGetValue(slot, out int count) ? count + 1 : 1;
            }
            return result;
        }

        public static void RecordBaseline() => ProfileManager.Battle?.SetBaseline(Distribution());
        public static bool HasManualChanges => ProfileManager.Battle?.HasDistributionChanges(Distribution()) == true;
        public static void CaptureManualChanges() => ProfileManager.Battle?.CaptureManualChanges(Distribution());

        public static int? ResolveReinforcementOverride(Agent reinforcement)
        {
            var context = ProfileManager.Battle;
            if (context == null || Settings.Instance == null) return null;
            string key = GroupKey(reinforcement);
            if (!context.ReinforcementProportions.ContainsKey(key)) return null;
            var counts = new Dictionary<int, int>();
            foreach (var agent in reinforcement.Team.ActiveAgents)
            {
                if (agent == reinforcement || agent.Formation == null || !TroopControlScope.ShouldManage(agent, Settings.Instance) || GroupKey(agent) != key) continue;
                int index = agent.Formation.Index;
                counts[index] = counts.TryGetValue(index, out int count) ? count + 1 : 1;
            }
            return context.ResolveOverride(key, counts);
        }

        public static void ApplyInitial(OrderOfBattleVM viewModel)
        {
            var before = new DeploymentSnapshot(viewModel);
            try
            {
                before.ApplyPlan(viewModel);
                RecordBaseline();
            }
            catch
            {
                before.Restore(viewModel);
                RecordBaseline();
                throw;
            }
        }

        public static void Apply(OrderOfBattleVM viewModel, ProfileConfiguration configuration, string name)
        {
            RequireDeploymentCommand();
            var before = new DeploymentSnapshot(viewModel);
            var context = new BattleProfileContext(configuration, name);
            try
            {
                ProfileManager.SetBattle(Mission.Current, context);
                before.ApplyPlan(viewModel);
                RecordBaseline();
                if (!CanUndo) UndoHistory.Clear();
                UndoHistory.Push(before);
            }
            catch
            {
                before.Restore(viewModel);
                throw;
            }
        }

        public static void Undo(OrderOfBattleVM viewModel)
        {
            RequireDeploymentCommand();
            if (!CanUndo) return;
            var previous = UndoHistory.Peek();
            previous.Restore(viewModel);
            UndoHistory.Pop();
        }

        private static void RequireDeploymentCommand()
        {
            if (Mission.Current?.Mode != MissionMode.Deployment || !MissionGuards.HasFullPlayerCommand(Mission.Current) || Settings.Instance?.ModEnabled != true)
                throw new InvalidOperationException("Formation profiles require native full OOB command during deployment.");
        }

        private sealed class DeploymentSnapshot
        {
            public Mission Mission { get; }
            private readonly BattleProfileContext _context;
            private readonly Dictionary<Agent, Formation> _members;
            private readonly Dictionary<int, DeploymentFormationClass> _cards = new();
            private readonly Dictionary<int, FormationOrders> _orders = new();
            private readonly Dictionary<int, (int Weight, bool Locked)[]> _weights = new();

            public DeploymentSnapshot(OrderOfBattleVM viewModel)
            {
                Mission = Mission.Current;
                _context = ProfileManager.EnsureBattle(Mission).Clone();
                _members = Mission.PlayerTeam.ActiveAgents.Where(a => a.IsHuman && a.Formation != null).ToDictionary(a => a, a => a.Formation);
                foreach (var item in viewModel.FormationsFirstHalf.Concat(viewModel.FormationsSecondHalf))
                {
                    if (item.Formation == null) continue;
                    int index = item.Formation.Index;
                    Enum.TryParse(item.FormationClassSelector.SelectedItem?.FormationClass.ToString(), out DeploymentFormationClass card);
                    _cards[index] = card;
                    _weights[index] = item.Classes.Select(c => (c.Weight, c.IsLocked)).ToArray();
                    _orders[index] = new FormationOrders(item.Formation);
                }
            }

            public void ApplyPlan(OrderOfBattleVM viewModel)
            {
                var layout = OrderOfBattleVMInitializePatch.ApplyCurrent(viewModel);
                RestoreOrders();
                if (layout != null)
                {
                    int locked = OobWeightDistributor.LockManagedSliders(viewModel, layout);
                    Logger.Log($"[OobProfileSession] Deployment complete. Locked {locked} managed formation sliders.");
                }
            }

            private void RestoreOrders()
            {
                foreach (var entry in _orders)
                {
                    var formation = Mission.PlayerTeam.GetFormation((FormationClass)entry.Key);
                    entry.Value.Restore(formation);
                }
            }

            public void Restore(OrderOfBattleVM viewModel)
            {
                ProfileManager.SetBattle(Mission, _context.Clone());
                // Restore the actual native selections, including Unset cards,
                // without the default-seeding patch substituting profile rules.
                OrderOfBattleDefaultSession.Complete();
                try
                {
                    foreach (var item in viewModel.FormationsFirstHalf.Concat(viewModel.FormationsSecondHalf))
                    {
                        if (item.Formation == null || !_cards.TryGetValue(item.Formation.Index, out var card)) continue;
                        item.RefreshFormation(item.Formation, card, card != DeploymentFormationClass.Unset);
                        var weights = _weights[item.Formation.Index];
                        for (int i = 0; i < item.Classes.Count && i < weights.Length; i++)
                        {
                            item.Classes[i].SetWeightAdjustmentLock(false);
                            item.Classes[i].IsLocked = false;
                            item.Classes[i].Weight = weights[i].Weight;
                        }
                    }
                    foreach (var pair in _members)
                        if (pair.Key.IsActive() && pair.Key.Mission == Mission && pair.Key.Formation != pair.Value) pair.Key.Formation = pair.Value;
                    foreach (var item in viewModel.FormationsFirstHalf.Concat(viewModel.FormationsSecondHalf)) item.OnSizeChanged();
                    RestoreOrders();
                    foreach (var item in viewModel.FormationsFirstHalf.Concat(viewModel.FormationsSecondHalf))
                    {
                        if (item.Formation == null || !_weights.TryGetValue(item.Formation.Index, out var weights)) continue;
                        for (int i = 0; i < item.Classes.Count && i < weights.Length; i++)
                        {
                            item.Classes[i].SetWeightAdjustmentLock(weights[i].Locked);
                            item.Classes[i].IsLocked = weights[i].Locked;
                        }
                    }
                }
                finally { OrderOfBattleDefaultSession.Complete(); }
            }
        }

        private sealed class FormationOrders
        {
            private readonly MovementOrder _movement;
            private readonly bool _hasPosition;
            private readonly FacingOrder _facing;
            private readonly ArrangementOrder _arrangement;
            private readonly FormOrder _form;
            private readonly RidingOrder _riding;
            private readonly FiringOrder _firing;

            public FormationOrders(Formation formation)
            {
                // MovementOrder is not a property in the native API. Copy the
                // readonly reference so later native redistribution cannot alter it.
                _movement = formation.GetReadonlyMovementOrderReference();
                _hasPosition = formation.OrderPositionIsValid;
                _facing = formation.FacingOrder;
                _arrangement = formation.ArrangementOrder;
                _form = formation.FormOrder;
                _riding = formation.RidingOrder;
                _firing = formation.FiringOrder;
            }

            public void Restore(Formation formation)
            {
                formation.SetArrangementOrder(_arrangement);
                formation.SetFormOrder(_form);
                if (_hasPosition) formation.SetMovementOrder(_movement);
                formation.SetFacingOrder(_facing);
                formation.SetRidingOrder(_riding);
                formation.SetFiringOrder(_firing);
            }
        }
    }

    [HarmonyPatch(typeof(OrderOfBattleVM), "OnFormationClassChanged")]
    internal static class OobNewFormationPatch
    {
        private sealed class ProtectedDeployment
        {
            public readonly Dictionary<Agent, Formation> Members = new();
            public readonly Dictionary<OrderOfBattleFormationClassVM, bool> Locks = new();
        }

        private static void Prefix(OrderOfBattleVM __instance, OrderOfBattleFormationClassVM formationClassItem,
            FormationClass newFormationClass, out ProtectedDeployment? __state)
        {
            __state = null;
            var settings = Settings.Instance;
            var mission = Mission.Current;
            var destinationItem = formationClassItem.BelongedFormationItem;
            var destination = destinationItem?.Formation;
            if (settings?.ModEnabled != true || !settings.LockManagedOobSliders ||
                mission?.Mode != MissionMode.Deployment || !MissionGuards.HasFullPlayerCommand(mission) ||
                OrderOfBattleDefaultSession.IsApplyingDefaults || destinationItem == null || destination == null ||
                newFormationClass == FormationClass.Unset ||
                destinationItem.Classes.Any(slider => !slider.IsUnset))
                return;

            var state = new ProtectedDeployment();
            var protectedFormations = new HashSet<Formation>();
            foreach (var item in __instance.FormationsFirstHalf.Concat(__instance.FormationsSecondHalf))
            {
                if (item.Formation == null || item.Formation == destination) continue;
                foreach (var slider in item.Classes.Where(slider => slider.Class == newFormationClass))
                {
                    state.Locks[slider] = slider.IsLocked;
                    if (slider.IsLocked) protectedFormations.Add(item.Formation);
                }
            }

            var physicalClass = RefreshFormationPatch.MapToDeploymentClass(newFormationClass);
            foreach (var agent in mission.PlayerTeam.ActiveAgents)
                if (agent.Formation != null && protectedFormations.Contains(agent.Formation) &&
                    TroopControlScope.ShouldManage(agent, settings) && RefreshFormationPatch.MapToDeploymentClass(agent) == physicalClass)
                    state.Members.Add(agent, agent.Formation);
            if (state.Members.Count > 0) __state = state;
        }

        private static void Postfix(OrderOfBattleVM __instance, OrderOfBattleFormationClassVM formationClassItem,
            FormationClass newFormationClass, ProtectedDeployment? __state)
        {
            if (__state == null) return;

            // Native class changes redistribute the physical pool. Put back the
            // exact troops from locked formations, even if their counts matched.
            foreach (var pair in __state.Members)
                if (pair.Key.IsActive() && pair.Key.Formation != pair.Value)
                    pair.Key.Formation = pair.Value;

            var sliders = __state.Locks.Keys.Append(formationClassItem).ToArray();
            var counts = sliders.Select(slider => slider.BelongedFormationItem.Formation
                .GetCountOfUnitsBelongingToPhysicalClass(newFormationClass, true)).ToArray();
            int total = counts.Sum();
            for (int i = 0; i < sliders.Length; i++)
            {
                var slider = sliders[i];
                slider.SetWeightAdjustmentLock(true);
                slider.Weight = total == 0 ? 0 : (int)Math.Round(counts[i] * 100.0 / total);
                bool locked = __state.Locks.TryGetValue(slider, out bool wasLocked) && wasLocked;
                slider.IsLocked = locked;
                slider.SetWeightAdjustmentLock(locked);
            }
            foreach (var item in __instance.FormationsFirstHalf.Concat(__instance.FormationsSecondHalf))
                item.OnSizeChanged();
        }
    }

    [HarmonyPatch(typeof(OrderOfBattleVM), "ExecuteAutoDeploy")]
    internal static class OobResetFormationPatch
    {
        private static void Postfix(OrderOfBattleVM __instance)
        {
            var mission = Mission.Current;
            if (!__instance.IsPlayerGeneral || mission?.Mode != MissionMode.Deployment || !MissionGuards.HasFullPlayerCommand(mission) ||
                Settings.Instance?.ModEnabled != true || ProfileManager.Battle?.Configuration.HasPlacementRules != true)
                return;

            try { OobProfileSession.ApplyInitial(__instance); }
            catch (Exception ex) { ProfileManager.ReportError(L.Text("{=fm_error_initial_profile}Could not apply the initial profile."), details: ex.Message); }
        }
    }

    [HarmonyPatch(typeof(OrderOfBattleVM), "ExecuteBeginMission")]
    internal static class OobProfileFinalizePatch
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (UI.ProfileDialogVM.Active?.IsOpen == true) return false;
            if (MissionGuards.HasFullPlayerCommand(Mission.Current)) OobProfileSession.CaptureManualChanges();
            return true;
        }
    }
}
