using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

public sealed record RoleOption(Role Role, string Title);

// The create and edit dialog. Each invalid field gets its own message; the typed values stay.
public sealed class UserEditViewModel : ViewModelBase
{
    private readonly UsersViewModel _users;
    private readonly User? _existing;
    private string _login;
    private string _displayName;
    private Role? _role;
    private string _loginError = string.Empty;
    private string _displayNameError = string.Empty;
    private string _roleError = string.Empty;
    private string _passwordError = string.Empty;

    public UserEditViewModel(UsersViewModel users, User? existing)
    {
        _users = users;
        _existing = existing;
        _login = existing?.Login ?? string.Empty;
        _displayName = existing?.DisplayName ?? string.Empty;
        _role = existing?.Role;
    }

    public bool IsNew => _existing is null;

    // A new user needs a password; an existing one may keep the old.
    public string PasswordLabel => Translator.T(Locale.Ru, IsNew ? MessageKey.Field_Password : MessageKey.UserEdit_NewPassword);

    // The roles the dialog offers; a value outside this list cannot be chosen.
    public IReadOnlyList<Role> Roles { get; } = Enum.GetValues<Role>();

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

    public IReadOnlyList<RoleOption> RoleOptions { get; } = Enum.GetValues<Role>()
        .Select(r => new RoleOption(r, Translator.T(Locale.Ru, r == Core.Role.Admin ? MessageKey.Role_Admin : MessageKey.Role_Mechanic)))
        .ToList();

    public Role? Role
    {
        get => _role;
        set
        {
            if (SetProperty(ref _role, value))
            {
                OnPropertyChanged(nameof(SelectedRole));
            }
        }
    }

    // What the role combo box binds to: the role with its display title.
    public RoleOption? SelectedRole
    {
        get => RoleOptions.FirstOrDefault(o => o.Role == _role);
        set => Role = value?.Role;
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

    public string RoleError
    {
        get => _roleError;
        private set => SetProperty(ref _roleError, value);
    }

    public string PasswordError
    {
        get => _passwordError;
        private set => SetProperty(ref _passwordError, value);
    }

    // For a new user the password is required; for an existing one a non-empty password also replaces the old one.
    public async Task<bool> Save(string? password)
    {
        LoginError = DisplayNameError = RoleError = PasswordError = string.Empty;
        var passwordNeeded = IsNew || !string.IsNullOrEmpty(password);
        var invalid = false;
        if (IsNew)
        {
            var login = Validation.NewUser(Login, "name", Role ?? Core.Role.Mechanic);
            invalid |= Report(login.Error);
        }

        var name = Validation.NewUser("valid-login", DisplayName, Core.Role.Mechanic);
        invalid |= Report(name.Error);
        var role = Validation.NewUser("valid-login", "name", Role);
        invalid |= Report(role.Error);
        if (passwordNeeded)
        {
            invalid |= Report(Validation.Password(password).Error);
        }

        if (invalid)
        {
            return false;
        }

        var saved = IsNew
            ? await _users.Create(Login, DisplayName, Role, password)
            : await _users.Edit(_existing!.Id, DisplayName, Role);
        if (saved.Ok && !IsNew && passwordNeeded)
        {
            saved = await _users.SetPassword(_existing!.Id, password);
        }

        if (saved.Error is { } code)
        {
            Report(code);
        }

        return saved.Ok;
    }

    private bool Report(ErrorCode? code)
    {
        if (code is not { } value)
        {
            return false;
        }

        var text = Message(value);
        switch (value)
        {
            case ErrorCode.DisplayNameRequired or ErrorCode.DisplayNameTooLong:
                DisplayNameError = text;
                break;
            case ErrorCode.RoleInvalid or ErrorCode.LastAdmin:
                RoleError = text;
                break;
            case ErrorCode.PasswordRequired or ErrorCode.PasswordTooShort or ErrorCode.PasswordTooLong:
                PasswordError = text;
                break;
            default:
                LoginError = text;
                break;
        }

        return true;
    }
}
