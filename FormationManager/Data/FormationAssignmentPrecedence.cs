namespace FormationManager.Data
{
    internal enum FormationAssignmentSource
    {
        None,
        Role,
        PerTroop,
        AdvancedPerTroop
    }

    /// <summary>Pure precedence rule shared by assignment resolution and tests.</summary>
    internal static class FormationAssignmentPrecedence
    {
        public static FormationAssignmentSource Select(bool hasAdvancedPerTroopPlan, bool hasPerTroopAssignment, bool hasRoleAssignment)
        {
            if (hasAdvancedPerTroopPlan)
                return FormationAssignmentSource.AdvancedPerTroop;
            if (hasPerTroopAssignment)
                return FormationAssignmentSource.PerTroop;
            if (hasRoleAssignment)
                return FormationAssignmentSource.Role;
            return FormationAssignmentSource.None;
        }
    }
}
