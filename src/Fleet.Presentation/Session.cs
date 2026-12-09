using Fleet.Core;

namespace Fleet.Presentation;

// The signed-in user. Every command asks Can before it changes anything.
public sealed class Session
{
    public User? User { get; private set; }

    public bool IsSignedIn => User is not null;

    public void SignIn(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        User = user;
    }

    public void SignOut() => User = null;

    public bool Can(PermissionAction action) => User is not null && Permissions.Can(User.Role, action);
}
