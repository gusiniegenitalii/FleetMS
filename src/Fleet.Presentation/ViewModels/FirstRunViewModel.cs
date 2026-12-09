using Fleet.Core;
using Fleet.Data;

namespace Fleet.Presentation.ViewModels;

// Creates the first administrator when the users table is empty.
public sealed class FirstRunViewModel : ViewModelBase
{
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly INavigator _navigator;
    private readonly IAuditLog _audit;
    private string _login = string.Empty;
    private string _displayName = string.Empty;
    private string _loginError = string.Empty;
    private string _displayNameError = string.Empty;
    private string _passwordError = string.Empty;

    public FirstRunViewModel(IFleetStore store, IClock clock, INavigator navigator, IAuditLog audit)
    {
        _store = store;
        _clock = clock;
        _navigator = navigator;
        _audit = audit;
    }

    public event EventHandler? PasswordCleared;

    public string Login
    {
        get => _login;
        set => SetProperty(ref _login, value);
    }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string LoginError
    {
        get => _loginError;
        private set => SetProperty(ref _loginError, value);
    }

    public string DisplayNameError
    {
        get => _displayNameError;
        private set => SetProperty(ref _displayNameError, value);
    }

    public string PasswordError
    {
        get => _passwordError;
        private set => SetProperty(ref _passwordError, value);
    }

    // Every invalid field is reported at once, each next to its own input.
    public async Task<bool> Create(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        LoginError = DisplayNameError = PasswordError = string.Empty;
        // Each field is checked on its own (the other one gets a valid stand-in) so all errors show at once.
        var loginCheck = Validation.NewUser(Login, "name", Role.Admin);
        var nameCheck = Validation.NewUser("valid-login", DisplayName, Role.Admin);
        var user = Validation.NewUser(Login, DisplayName, Role.Admin);
        var secret = Validation.Password(password);
        if (!loginCheck.IsOk)
        {
            Assign(loginCheck.Error!.Value);
        }

        if (!nameCheck.IsOk)
        {
            Assign(nameCheck.Error!.Value);
        }

        if (!secret.IsOk)
        {
            Assign(secret.Error!.Value);
        }

        if (!user.IsOk || !secret.IsOk)
        {
            PasswordCleared?.Invoke(this, EventArgs.Empty);
            return false;
        }

        if (await _store.CountUsers() > 0)
        {
            _navigator.Show(WindowKind.Login);
            _navigator.CloseAllExcept(WindowKind.Login);
            return false;
        }

        var created = await _store.CreateUser(user.Value!, Passwords.Hash(secret.Value!), _clock.Now);
        if (created.Status != StoreStatus.Ok)
        {
            Assign(created.Code!.Value);
            PasswordCleared?.Invoke(this, EventArgs.Empty);
            return false;
        }

        _audit.Record("user.created", created.Value!.Id);
        _navigator.Show(WindowKind.Login);
        _navigator.CloseAllExcept(WindowKind.Login);
        return true;
    }

    private void Assign(ErrorCode code)
    {
        var text = Message(code);
        switch (code)
        {
            case ErrorCode.DisplayNameRequired or ErrorCode.DisplayNameTooLong:
                DisplayNameError = text;
                break;
            case ErrorCode.PasswordRequired or ErrorCode.PasswordTooShort or ErrorCode.PasswordTooLong:
                PasswordError = text;
                break;
            default:
                LoginError = text;
                break;
        }
    }
}
