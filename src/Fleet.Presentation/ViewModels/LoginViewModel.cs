using CommunityToolkit.Mvvm.Input;
using Fleet.Core;
using Fleet.Data;

namespace Fleet.Presentation.ViewModels;

public sealed class LoginViewModel : ViewModelBase
{
    private readonly IFleetStore _store;
    private readonly Session _session;
    private readonly LoginThrottle _throttle;
    private readonly IClock _clock;
    private readonly INavigator _navigator;
    private readonly IAuditLog _audit;
    private string _login = string.Empty;
    private string _errorText = string.Empty;

    public LoginViewModel(IFleetStore store, Session session, LoginThrottle throttle, IClock clock, INavigator navigator, IAuditLog audit)
    {
        _store = store;
        _session = session;
        _throttle = throttle;
        _clock = clock;
        _navigator = navigator;
        _audit = audit;
        SignInCommand = new AsyncRelayCommand<string>(password => SignIn(password ?? string.Empty));
    }

    // Raised when the window must empty the password box; the login text stays as typed.
    public event EventHandler? PasswordCleared;

    public IAsyncRelayCommand<string> SignInCommand { get; }

    public string Login
    {
        get => _login;
        set => SetProperty(ref _login, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    // A wrong login, a wrong password and an inactive user give the same answer, and a password is always hashed once.
    public async Task<bool> SignIn(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var input = Validation.Login(Login, password);
        if (!input.IsOk)
        {
            return Reject(input.Error!.Value, userId: null, record: false);
        }

        var key = Text.Fold(input.Value!.Login);
        var now = _clock.Now;
        if (_throttle.IsBlocked(key, now))
        {
            return Reject(ErrorCode.LoginThrottled, userId: null, record: true);
        }

        var credentials = await _store.FindCredentials(key);
        var verified = Passwords.Verify(credentials?.PasswordHash ?? Passwords.DummyHash, password);
        if (credentials is null || !verified || !credentials.User.IsActive)
        {
            _throttle.RecordFailure(key, now);
            return Reject(ErrorCode.LoginFailed, credentials?.User.Id, record: true);
        }

        _throttle.RecordSuccess(key);
        _session.SignIn(credentials.User);
        ErrorText = string.Empty;
        _audit.Record("login.ok", credentials.User.Id);
        _navigator.Show(WindowKind.Main);
        _navigator.CloseAllExcept(WindowKind.Main);
        return true;
    }

    // The settings window may be opened from the login window; it decides who may edit.
    public void OpenSettings() => _navigator.Show(WindowKind.Settings);

    private bool Reject(ErrorCode code, long? userId, bool record)
    {
        ErrorText = Message(code);
        if (record)
        {
            _audit.Record("login.failed", userId);
        }

        PasswordCleared?.Invoke(this, EventArgs.Empty);
        return false;
    }
}
