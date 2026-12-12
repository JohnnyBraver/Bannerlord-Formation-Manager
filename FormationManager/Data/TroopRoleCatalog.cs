using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TroopClassifier;

namespace FormationManager.Data
{
    /// <summary>
    /// Consumer-side metadata for the classifier roles exposed by Formation
    /// Manager. The classifier owns detection; this catalog owns presentation
    /// and placement policy.
    /// </summary>
    internal static class TroopRoleCatalog
    {
        private static readonly TroopRole[] AllRoles =
        {
            TroopRole.LightInfantry,
            TroopRole.ShieldInfantry,
            TroopRole.ShockInfantry,
            TroopRole.SpearInfantry,
            TroopRole.PikeInfantry,
            TroopRole.Skirmisher,
            TroopRole.FootArcher,
            TroopRole.Crossbowman,
            TroopRole.Slinger,
            TroopRole.MeleeCavalry,
            TroopRole.Lancer,
            TroopRole.MountedSkirmisher,
            TroopRole.HorseArcher,
            TroopRole.MountedCrossbowman,
            TroopRole.MountedSlinger
        };

        public static IEnumerable<TroopRole> All => AllRoles;

        public static int GetConfiguredFormation(TroopRole role, Settings settings)
        {
            switch (role)
            {
                case TroopRole.LightInfantry: return settings.LightInfantryFormation;
                case TroopRole.ShieldInfantry: return settings.ShieldInfantryFormation;
                case TroopRole.ShockInfantry: return settings.ShockInfantryFormation;
                case TroopRole.PikeInfantry: return settings.PikeInfantryFormation;
                case TroopRole.Skirmisher: return settings.SkirmisherFormation;
                case TroopRole.SpearInfantry: return settings.SpearInfantryFormation;
                case TroopRole.FootArcher: return settings.FootArcherFormation;
                case TroopRole.Slinger: return settings.SlingerFormation;
                case TroopRole.Crossbowman: return settings.CrossbowmanFormation;
                case TroopRole.MountedCrossbowman: return settings.MountedCrossbowmanFormation;
                case TroopRole.MountedSlinger: return settings.MountedSlingerFormation;
                case TroopRole.MeleeCavalry: return settings.MeleeCavalryRoleFormation;
                case TroopRole.Lancer: return settings.LancerFormation;
                case TroopRole.HorseArcher: return settings.HorseArcherRoleFormation;
                case TroopRole.MountedSkirmisher: return settings.MountedSkirmisherFormation;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
        }

        public static DeploymentFormationClass GetDeploymentClass(TroopRole role)
        {
            switch (role)
            {
                case TroopRole.FootArcher:
                case TroopRole.Crossbowman:
                    return DeploymentFormationClass.Ranged;
                case TroopRole.HorseArcher:
                case TroopRole.MountedCrossbowman:
                case TroopRole.MountedSlinger:
                    return DeploymentFormationClass.HorseArcher;
                case TroopRole.MeleeCavalry:
                case TroopRole.Lancer:
                case TroopRole.MountedSkirmisher:
                    return DeploymentFormationClass.Cavalry;
                default:
                    return DeploymentFormationClass.Infantry;
            }
        }
    }
}
