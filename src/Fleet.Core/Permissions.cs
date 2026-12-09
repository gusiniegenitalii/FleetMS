namespace Fleet.Core;

public enum PermissionAction
{
    ViewRequests,
    ChangeRequestStatus,
    ViewVehicles,
    UpdateVehicleUsage,
    ManageVehicles,
    ManageCategories,
    ViewReports,
    RunImport,
    ViewNotifications,
    ManageUsers,
    ManageSettings,
}

public static class Permissions
{
    // Matrix from tech.md, section 4. Unknown roles and actions are denied.
    public static bool Can(Role role, PermissionAction action) => role switch
    {
        Role.Mechanic => action is PermissionAction.ViewRequests
            or PermissionAction.ChangeRequestStatus
            or PermissionAction.ViewVehicles
            or PermissionAction.UpdateVehicleUsage
            or PermissionAction.ViewReports
            or PermissionAction.RunImport
            or PermissionAction.ViewNotifications,
        Role.Admin => action is PermissionAction.ViewRequests
            or PermissionAction.ViewVehicles
            or PermissionAction.UpdateVehicleUsage
            or PermissionAction.ManageVehicles
            or PermissionAction.ManageCategories
            or PermissionAction.ViewReports
            or PermissionAction.RunImport
            or PermissionAction.ViewNotifications
            or PermissionAction.ManageUsers
            or PermissionAction.ManageSettings,
        _ => false,
    };
}
