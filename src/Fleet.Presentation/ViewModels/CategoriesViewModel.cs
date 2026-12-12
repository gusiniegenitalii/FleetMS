using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;

namespace Fleet.Presentation.ViewModels;

// Fault categories for administrators: create, rename, switch on and off.
public sealed class CategoriesViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly IFleetStore _store;
    private bool _isBusy;
    private string _errorText = string.Empty;
    private string _nameError = string.Empty;

    public CategoriesViewModel(Session session, IFleetStore store)
    {
        _session = session;
        _store = store;
    }

    public ObservableCollection<Category> Items { get; } = new();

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

    // The text of a name error, shown next to the name field; other errors go to ErrorText.
    public string NameError
    {
        get => _nameError;
        private set => SetProperty(ref _nameError, value);
    }

    public Task<CommandResult> Refresh() => Run(async () =>
    {
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> Create(string? name) => Run(async () =>
    {
        var checkedName = Validation.CategoryName(name);
        if (!checkedName.IsOk)
        {
            return Fail(checkedName.Error!.Value);
        }

        var created = await _store.CreateCategory(checkedName.Value!);
        return created.Status == StoreStatus.Ok ? await Reload() : Fail(created.Code!.Value);
    });

    public Task<CommandResult> Rename(long id, string? name) => Run(async () =>
    {
        var checkedName = Validation.CategoryName(name);
        if (!checkedName.IsOk)
        {
            return Fail(checkedName.Error!.Value);
        }

        var renamed = await _store.RenameCategory(id, checkedName.Value!);
        return await Finish(renamed.Status, renamed.Code);
    });

    public Task<CommandResult> SetActive(long id, bool active) => Run(async () =>
    {
        var result = await _store.SetCategoryActive(id, active);
        return await Finish(result.Status, result.Code);
    });

    private async Task<CommandResult> Reload()
    {
        await Load();
        return CommandResult.Success;
    }

    private async Task<CommandResult> Finish(StoreStatus status, ErrorCode? code)
    {
        if (status == StoreStatus.Conflict)
        {
            return Fail(code!.Value);
        }

        await Load();
        return status == StoreStatus.NotFound ? CommandResult.Ignored : CommandResult.Success;
    }

    private async Task Load()
    {
        var categories = await _store.ListCategories(true);
        Items.Clear();
        foreach (var category in categories)
        {
            Items.Add(category);
        }
    }

    private CommandResult Fail(ErrorCode code)
    {
        if (code is ErrorCode.CategoryNameRequired or ErrorCode.CategoryNameTooLong or ErrorCode.CategoryTaken)
        {
            NameError = Message(code);
        }
        else
        {
            ErrorText = Message(code);
        }

        return CommandResult.Failed(code);
    }

    private async Task<CommandResult> Run(Func<Task<CommandResult>> action)
    {
        if (!_session.Can(PermissionAction.ManageCategories) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        NameError = string.Empty;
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
