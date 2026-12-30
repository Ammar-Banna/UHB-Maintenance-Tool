using System.DirectoryServices.AccountManagement;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Adds the local administrator account "Admin", or repairs one that cannot be used.</summary>
public sealed class AdminUserAction : IBuiltInAction
{
    public const string AccountName = "Admin";

    // Well-known SIDs, because group names are translated on Arabic Windows.
    private const string Administrators = "S-1-5-32-544";
    private static readonly string[] Groups =
    [
        Administrators,
        "S-1-5-32-545", // Users
        "S-1-5-32-555", // Remote Desktop Users
        "S-1-5-32-580", // Remote Management Users
    ];

    public bool IsDone()
    {
        using var machine = new PrincipalContext(ContextType.Machine);
        using var user = Find(machine);
        using var administrators = GroupPrincipal.FindByIdentity(machine, IdentityType.Sid, Administrators);
        return user is { Enabled: true } && administrators.Members.Contains(user);
    }

    public Msg? Blocker() => null;

    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) => Task.Run(() =>
    {
        if (string.IsNullOrEmpty(inputs.AdminPassword)) return new ActionResult(false, new("admin.noPassword"));

        using var machine = new PrincipalContext(ContextType.Machine);
        using var existing = Find(machine);
        using var user = existing ?? new UserPrincipal(machine) { SamAccountName = AccountName, DisplayName = AccountName, Description = "Local User" };
        user.SetPassword(inputs.AdminPassword);
        user.Enabled = true;
        user.PasswordNeverExpires = true;
        user.UserCannotChangePassword = true;
        user.Save();
        try
        {
            foreach (var sid in Groups) Join(machine, user, sid);
        }
        catch when (existing is null)
        {
            user.Delete(); // do not leave half an account behind
            throw;
        }
        return new ActionResult(true, new("admin.done"));
    }, cancel);

    private static UserPrincipal? Find(PrincipalContext machine) =>
        UserPrincipal.FindByIdentity(machine, IdentityType.SamAccountName, AccountName);

    private static void Join(PrincipalContext machine, UserPrincipal user, string sid)
    {
        using var group = GroupPrincipal.FindByIdentity(machine, IdentityType.Sid, sid);
        if (group is null || group.Members.Contains(user)) return;
        group.Members.Add(user);
        group.Save();
    }
}
