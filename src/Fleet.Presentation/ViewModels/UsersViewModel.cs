using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;

namespace Fleet.Presentation.ViewModels;

// User management for administrators. Each command checks the permission itself, takes the target state
// and is ignored while the previous command is still running.
public sealed class UsersViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly IAuditLog _audit;
    private bool _isBusy;
    private string _errorText = string.Empty;

    public UsersViewModel(Session session, IFleetStore store, IClock clock, IAuditLog audit)
    {
        _session = session;
        _store = store;
        _clock = clock;
        _audit = audit;
    }

    public ObservableCollection<User> Users { get; } = new();

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    public Task<CommandResult> Refresh() => Run(async () =>
    {
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> Create(string? login, string? displayName, Role? role, string? password) => Run(async () =>
    {
        var user = Validation.NewUser(login, displayName, role);
        if (!user.IsOk)
        {
            return Fail(user.Error!.Value);
        }

        var secret = Validation.Password(password);
        if (!secret.IsOk)
        {
            return Fail(secret.Error!.Value);
        }

        var created = await _store.CreateUser(user.Value!, Passwords.Hash(secret.Value!), _clock.Now);
        if (created.Status != StoreStatus.Ok)
        {
            return Fail(created.Code!.Value);
        }

        _audit.Record("user.created", _session.User!.Id);
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> Edit(long id, string? displayName, Role? role) => Run(async () =>
    {
        var check = Validation.NewUser("valid-login", displayName, role);
        if (!check.IsOk)
        {
            return Fail(check.Error!.Value);
        }

        var updated = await _store.UpdateUser(id, check.Value!.DisplayName, check.Value.Role);
        if (updated.Status == StoreStatus.Conflict)
        {
            return Fail(updated.Code!.Value);
        }

        if (updated.Status == StoreStatus.NotFound)
        {
            await Load();
            return CommandResult.Ignored;
        }

        _audit.Record("user.updated", _session.User!.Id);
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> SetActive(long id, bool active) => Run(async () =>
    {
        var result = await _store.SetUserActive(id, active);
        if (result.Status == StoreStatus.Conflict)
        {
            return Fail(result.Code!.Value);
        }

        if (result.Status == StoreStatus.NotFound)
        {
            await Load();
            return CommandResult.Ignored;
        }

        _audit.Record("user.active", _session.User!.Id);
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> SetPassword(long id, string? password) => Run(async () =>
    {
        var secret = Validation.Password(password);
        if (!secret.IsOk)
        {
            return Fail(secret.Error!.Value);
        }

        var result = await _store.SetPasswordHash(id, Passwords.Hash(secret.Value!));
        if (result.Status == StoreStatus.NotFound)
        {
            await Load();
            return CommandResult.Ignored;
        }

        _audit.Record("user.password", _session.User!.Id);
        return CommandResult.Success;
    });

    private async Task Load()
    {
        var users = await _store.ListUsers();
        Users.Clear();
        foreach (var user in users)
        {
            Users.Add(user);
        }
    }

    private CommandResult Fail(ErrorCode code)
    {
        ErrorText = Message(code);
        return CommandResult.Failed(code);
    }

    private async Task<CommandResult> Run(Func<Task<CommandResult>> action)
    {
        if (!_session.Can(PermissionAction.ManageUsers) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        try
        {
            return await action();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
