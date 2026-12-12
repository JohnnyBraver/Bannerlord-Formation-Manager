using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using FormationManager.Data;
using TroopClassifier;

namespace FormationManager.Patches
{
    internal sealed class MissionTroopReassignmentBehavior : MissionBehavior
    {
        private const float ReassignmentIntervalSeconds = 3f;

        private float _elapsedSinceScan;
        private bool _playerWentDown;
        private readonly Dictionary<Agent, Agent> _mountsByRider = new();
        private readonly HashSet<Agent> _trackedMounts = new();
        private readonly HashSet<Agent> _agentsWithRangedAmmo = new();

        protected override void OnEndMission()
        {
            ProfileManager.EndBattle(Mission);
            OobProfileSession.Clear();
            base.OnEndMission();
        }

        public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

        internal bool CompletedRegularBattleDeployment { get; private set; }

        public override void OnAfterDeploymentFinished()
        {
            base.OnAfterDeploymentFinished();
            // Native field battles remove this handler immediately after this callback.
            CompletedRegularBattleDeployment = MissionGuards.HasRegularBattleDeploymentHandler(Mission);
            if (CompletedRegularBattleDeployment && MissionGuards.HasFullPlayerCommand(Mission))
                Logger.Log("[BattleEvent] Regular deployment finished. Formation Manager will check reinforcements and mid-battle events.");
        }

        public override void OnMissionTick(float dt)
        {
            if (_playerWentDown || !MissionGuards.IsCurrentBattleMission() || !MissionGuards.HasFullPlayerCommand(Mission))
                return;

            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled)
                return;

            _elapsedSinceScan += dt;
            if (_elapsedSinceScan < ReassignmentIntervalSeconds)
                return;

            _elapsedSinceScan = 0f;
            ScanPlayerTeam(settings);
        }

        internal void TrackSpawn(Agent agent)
        {
            RememberMount(agent);
            if (agent.Character != null && agent.Equipment != null && IsRangedClass(agent.Character.DefaultFormationClass) && !IsOutOfAmmo(agent))
                _agentsWithRangedAmmo.Add(agent);
        }

        public override void OnAgentDismount(Agent agent)
        {
            _mountsByRider.TryGetValue(agent, out var mount);
            _mountsByRider.Remove(agent);
            if (!MissionGuards.IsCurrentBattleMission() || Settings.Instance is not { ModEnabled: true } settings ||
                !IsManagedTroop(agent, settings))
                return;

            Logger.Log($"[BattleEvent] Dismount {Describe(agent)} mount={AgentId(mount)}. Out of ranged ammo={IsOutOfAmmo(agent)}. Player dismount order={HasPlayerDismountOrder(agent)}. Auto-reassignment={settings.MountChangeReassignmentEnabled && !_playerWentDown}.");
            ReassignAgent(agent, "dismount");
        }

        public override void OnAgentMount(Agent agent)
        {
            if (Settings.Instance is not { ModEnabled: true } settings || !IsManagedTroop(agent, settings))
                return;

            RememberMount(agent);
            if (!MissionGuards.IsCurrentBattleMission())
                return;

            Logger.Log($"[BattleEvent] Mount {Describe(agent)} mount={AgentId(agent.MountAgent)}. Auto-reassignment={settings.MountChangeReassignmentEnabled && !_playerWentDown}.");
            ReassignAgent(agent, "mount");
        }

        public override void OnEarlyAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow killingBlow)
        {
            _agentsWithRangedAmmo.Remove(affectedAgent);
            _mountsByRider.TryGetValue(affectedAgent, out var previousMount);
            _mountsByRider.Remove(affectedAgent);
            bool trackedMount = _trackedMounts.Remove(affectedAgent);
            if (agentState != AgentState.Killed && agentState != AgentState.Unconscious)
                return;

            if (!_playerWentDown && (affectedAgent.IsMainAgent || affectedAgent == Mission.InitialPlayerAgent))
            {
                // The native MainAgent reference may already be cleared during removal.
                _playerWentDown = true;
                if (MissionGuards.IsCurrentBattleMission() && Settings.Instance?.ModEnabled == true)
                    Logger.Log($"[BattleEvent] Player {agentState} agent={AgentId(affectedAgent)}. Mid-battle reassignment stopped for this battle.");
            }
            if (!MissionGuards.IsCurrentBattleMission() || Settings.Instance is not { ModEnabled: true } settings)
                return;

            var rider = affectedAgent.RiderAgent;
            bool managedMount = affectedAgent.IsMount && (trackedMount || IsManagedTroop(rider, settings));
            if (!managedMount && !IsManagedTroop(affectedAgent, settings))
                return;

            string cause = killingBlow.IsValid
                ? $"attacker={AgentId(affectorAgent)}, missile={killingBlow.IsMissile}, attack={killingBlow.AttackType}"
                : $"attacker={AgentId(affectorAgent)}";
            if (managedMount)
                Logger.Log($"[BattleEvent] Mount {agentState} mount={AgentId(affectedAgent)} rider={AgentId(rider)}. {cause}.");
            else
                Logger.Log($"[BattleEvent] Troop {agentState} {Describe(affectedAgent)} mounted={affectedAgent.HasMount} mount={AgentId(affectedAgent.MountAgent ?? previousMount)}. {cause}.");
        }

        private void RememberMount(Agent agent)
        {
            if (agent.MountAgent is not { } mount)
                return;

            _mountsByRider[agent] = mount;
            _trackedMounts.Add(mount);
        }

        private void ScanPlayerTeam(Settings settings)
        {
            var team = Mission.PlayerTeam;
            if (team == null)
                return;

            foreach (var agent in team.ActiveAgents)
            {
                if (!CanSafelyMoveAgent(agent, team) || !IsManagedTroop(agent, settings) ||
                    agent.Character == null || agent.Equipment == null || !IsRangedClass(agent.Character.DefaultFormationClass))
                    continue;

                if (!IsOutOfAmmo(agent))
                {
                    _agentsWithRangedAmmo.Add(agent);
                    continue;
                }

                if (IsFormationBannerBearer(agent))
                    continue;

                if (_agentsWithRangedAmmo.Remove(agent))
                    Logger.Log($"[BattleEvent] Out of ammo {Describe(agent)} mounted={agent.HasMount}. Backline routing={settings.OutOfAmmoReassignmentEnabled}.");

                if (settings.OutOfAmmoReassignmentEnabled)
                    ReassignAgent(agent, "out of ammo", ammoChecked: true);
            }
        }

        internal static string Describe(Agent agent)
            => $"{agent.Character?.StringId ?? "unknown"} agent={AgentId(agent)} formation={(agent.Formation is { } formation ? (formation.Index + 1).ToString() : "none")}";

        private static string AgentId(Agent? agent) => agent == null ? "none" : "#" + agent.Index;

        private void ReassignAgent(Agent agent, string reason, bool ammoChecked = false)
        {
            if (_playerWentDown)
                return;

            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled || !(ammoChecked ? settings.OutOfAmmoReassignmentEnabled : settings.MountChangeReassignmentEnabled))
                return;

            if (!IsManagedTroop(agent, settings) || (!ammoChecked && IsFormationBannerBearer(agent)))
                return;

            var character = agent.Character;
            if (character == null)
                return;

            int targetFormationIndex = GetTargetFormationIndex(agent, character, settings, ammoChecked);
            if (targetFormationIndex < 0)
                return;

            if (!ammoChecked)
                Logger.Log($"[BattleEvent] Reassignment check after {reason} for {Describe(agent)} selected formation {targetFormationIndex + 1}.");

            MoveToFormation(agent, targetFormationIndex, reason);
        }

        private static int GetTargetFormationIndex(Agent agent, BasicCharacterObject character, Settings settings, bool ammoChecked)
        {
            var nativeClass = character.DefaultFormationClass;

            // Keep riders with their formation while the player's Dismount order is active.
            if (HasPlayerDismountOrder(agent))
                return -1;

            if (settings.OutOfAmmoReassignmentEnabled && IsRangedClass(nativeClass) && (ammoChecked || IsOutOfAmmo(agent)))
            {
                return FormationAssignmentResolver.ToFormationIndex(agent.HasMount
                    ? settings.MountedBacklineFormation
                    : settings.BacklineFormation);
            }

            // The periodic scan exists solely for the out-of-ammo rule. It must not
            // pull troops back to their defaults and undo an OOB choice a few seconds
            // after the player begins the battle.
            if (ammoChecked)
                return -1;

            if (settings.UseTroopRoleDefaultsForMountChanges && agent.SpawnEquipment != null)
            {
                var role = TroopRoleClassifier.Classify(agent);
                int roleFormation = FormationAssignmentResolver.ToFormationIndex(TroopRoleCatalog.GetConfiguredFormation(role, settings));
                return agent.HasMount
                    ? FormationAssignmentResolver.ResolveFormationIndex(agent, character, settings, roleFormation)
                    : roleFormation;
            }

            if (!agent.HasMount)
            {
                if (IsMeleeCavalry(nativeClass))
                    return FormationAssignmentResolver.ToFormationIndex(settings.InfantryFormation);

                if (nativeClass == FormationClass.HorseArcher)
                    return FormationAssignmentResolver.ToFormationIndex(settings.ArcherFormation);
            }
            else if (nativeClass == FormationClass.HorseArcher || IsMeleeCavalry(nativeClass))
            {
                int remountFormation = nativeClass == FormationClass.HorseArcher
                    ? settings.HorseArcherRemountFormation
                    : settings.CavalryFormation;
                return FormationAssignmentResolver.ResolveFormationIndex(agent, character, settings,
                    FormationAssignmentResolver.ToFormationIndex(remountFormation));
            }

            return FormationAssignmentResolver.ResolveFormationIndex(agent, character, settings);
        }

        private static bool IsManagedTroop(Agent? agent, Settings settings)
            => TroopControlScope.ShouldManage(agent, settings);

        private static bool IsFormationBannerBearer(Agent agent)
            => agent.Formation is { } formation &&
               agent.Mission.GetMissionBehavior<BannerBearerLogic>()?.GetFormationBannerBearers(formation)?.Contains(agent) == true;

        private static bool CanSafelyMoveAgent(Agent agent, Team expectedTeam)
        {
            if (agent == null)
                return false;

            if (agent.Mission != Mission.Current)
                return false;

            if (!agent.IsActive() || agent.State != AgentState.Active)
                return false;

            if (!agent.IsHuman || agent.IsMount || agent.IsMainAgent)
                return false;

            if (agent.Team != expectedTeam || !expectedTeam.IsPlayerTeam)
                return false;

            if (agent.Detachment != null || agent.IsDetachedFromFormation)
                return false;

            return true;
        }

        private static bool HasPlayerDismountOrder(Agent agent)
        {
            var nativeClass = agent.Character?.DefaultFormationClass;
            return agent.Formation is { IsAIControlled: false } formation &&
                formation.RidingOrder.OrderEnum == RidingOrder.RidingOrderEnum.Dismount &&
                (nativeClass is FormationClass formationClass && (IsMeleeCavalry(formationClass) || formationClass == FormationClass.HorseArcher) ||
                 agent.HasMount || agent.SpawnEquipment?.Horse.Item != null);
        }

        private static bool IsOutOfAmmo(Agent agent)
        {
            var equipment = agent.Equipment;
            return equipment != null && !equipment.ContainsNonConsumableRangedWeaponWithAmmo();
        }

        private static bool IsRangedClass(FormationClass formationClass)
            => formationClass == FormationClass.Ranged || formationClass == FormationClass.HorseArcher;

        private static bool IsMeleeCavalry(FormationClass formationClass)
            => formationClass == FormationClass.Cavalry || formationClass == FormationClass.HeavyCavalry ||
               formationClass == FormationClass.LightCavalry;

        private static void MoveToFormation(Agent agent, int formationIndex, string reason)
        {
            var mission = Mission.Current;
            var team = agent.Team;
            var character = agent.Character;
            if (mission == null || team == null || character == null)
                return;

            if (!CanSafelyMoveAgent(agent, team))
                return;

            var targetFormation = team.GetFormation((FormationClass)formationIndex);
            if (targetFormation == null || targetFormation.Team != team || agent.Formation == targetFormation)
                return;

            try
            {
                string before = Describe(agent);
                agent.Formation = targetFormation;
                Logger.Log($"[MissionTroopReassignmentBehavior] Moved {before} to formation {formationIndex + 1} after {reason} (native class: {character.DefaultFormationClass}, has mount: {agent.HasMount}).");
            }
            catch (System.Exception ex)
            {
                Logger.Log($"[MissionTroopReassignmentBehavior] Skipped moving {Describe(agent)} to formation {formationIndex + 1} after {reason}; Bannerlord rejected the move. AgentState={agent.State}, IsActive={agent.IsActive()}, IsDetached={agent.IsDetachedFromFormation}, HasDetachment={agent.Detachment != null}. Error={ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
