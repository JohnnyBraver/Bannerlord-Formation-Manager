using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MCM.Abstractions;
using MCM.Abstractions.Base;

namespace FormationManager.Patches
{
    [HarmonyPatch(typeof(BaseSettingsExtensions), nameof(BaseSettingsExtensions.GetSettingPropertyGroups))]
    internal static class McmGroupOrderPatch
    {
        private static readonly FieldInfo? GroupOrder =
            AccessTools.Field(typeof(SettingsPropertyGroupDefinition), "<Order>k__BackingField");

        private static void Postfix(BaseSettings __0, ref List<SettingsPropertyGroupDefinition> __result)
        {
            if (__0 is not Settings) return;

            int index = __result.FindIndex(group => group.GroupNameRaw == "Mid-Battle Reassignment");
            if (index < 0 || __result[index].Order == 2) return;

            // MCM assigns -1 to parents created only from nested settings.
            // Keep the original group and its existing children and property definitions.
            GroupOrder?.SetValue(__result[index], 2);
            __result = __result.OrderBy(group => group.Order).ToList();
        }
    }
}
