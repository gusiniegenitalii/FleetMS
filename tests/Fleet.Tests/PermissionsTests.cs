using Fleet.Core;

namespace Fleet.Tests;

public class PermissionsTests
{
    [Theory]
    [InlineData(PermissionAction.ViewRequests, true, true)]
    [InlineData(PermissionAction.ChangeRequestStatus, true, false)]
    [InlineData(PermissionAction.ViewVehicles, true, true)]
    [InlineData(PermissionAction.UpdateVehicleUsage, true, true)]
    [InlineData(PermissionAction.ManageVehicles, false, true)]
    [InlineData(PermissionAction.ManageCategories, false, true)]
    [InlineData(PermissionAction.ViewReports, true, true)]
    [InlineData(PermissionAction.RunImport, true, true)]
    [InlineData(PermissionAction.ViewNotifications, true, true)]
    [InlineData(PermissionAction.ManageUsers, false, true)]
    [InlineData(PermissionAction.ManageSettings, false, true)]
    public void Matrix_matches_the_contract(PermissionAction action, bool mechanic, bool admin)
    {
        Assert.Equal(mechanic, Permissions.Can(Role.Mechanic, action));
        Assert.Equal(admin, Permissions.Can(Role.Admin, action));
    }

    [Fact]
    public void Every_action_has_a_row_in_the_matrix_test() =>
        Assert.Equal(11, Enum.GetValues<PermissionAction>().Length);

    [Fact]
    public void Unknown_role_and_action_are_denied()
    {
        Assert.False(Permissions.Can((Role)9, PermissionAction.ViewRequests));
        Assert.False(Permissions.Can(Role.Admin, (PermissionAction)99));
    }
}
