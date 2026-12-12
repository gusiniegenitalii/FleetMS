using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// The vehicle list and its commands. Administrators change everything, mechanics only the mileage and the service date.
public sealed class VehiclesViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly IDialogs _dialogs;
    private string _query = string.Empty;
    private bool _showInactive;
    private string _emptyText = string.Empty;
    private string _errorText = string.Empty;
    private bool _isBusy;
    private bool _reloadRequested;

    public VehiclesViewModel(Session session, IFleetStore store, IClock clock, IDialogs dialogs)
    {
        _session = session;
        _store = store;
        _clock = clock;
        _dialogs = dialogs;
    }

    public ObservableCollection<Vehicle> Items { get; } = new();

    public bool CanManage => _session.Can(PermissionAction.ManageVehicles);

    public bool CanEditUsage => _session.Can(PermissionAction.UpdateVehicleUsage);

    public string Query
    {
        get => _query;
        set => SetProperty(ref _query, value);
    }

    public bool ShowInactive
    {
        get => _showInactive;
        set => SetProperty(ref _showInactive, value);
    }

    // Empty when the list has rows; otherwise says whether there are no vehicles at all or only no match.
    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // Reloads the list with the current search text and the inactive flag.
    // A request that comes while another command runs is remembered and served when that command ends.
    public Task<CommandResult> Refresh()
    {
        if (_isBusy && _session.Can(PermissionAction.ViewVehicles))
        {
            _reloadRequested = true;
            return Task.FromResult(CommandResult.Ignored);
        }

        return Run(PermissionAction.ViewVehicles, async () =>
        {
            await Load();
            return CommandResult.Success;
        });
    }

    public Task<CommandResult> Create(string? fleetNumber, string? plate, string? make, string? model, string? mileage, string? lastServiceOn) =>
        Run(PermissionAction.ManageVehicles, async () =>
        {
            var input = Validation.Vehicle(fleetNumber, plate, make, model, mileage, lastServiceOn, Today());
            if (!input.IsOk)
            {
                return Fail(input.Error!.Value);
            }

            var created = await _store.CreateVehicle(input.Value!, _clock.Now);
            if (created.Status != StoreStatus.Ok)
            {
                return Fail(created.Code!.Value);
            }

            await Load();
            return CommandResult.Success;
        });

    public Task<CommandResult> Update(long id, string? fleetNumber, string? plate, string? make, string? model, string? mileage, string? lastServiceOn) =>
        Run(PermissionAction.ManageVehicles, async () =>
        {
            var input = Validation.Vehicle(fleetNumber, plate, make, model, mileage, lastServiceOn, Today());
            if (!input.IsOk)
            {
                return Fail(input.Error!.Value);
            }

            var updated = await _store.UpdateVehicle(id, input.Value!);
            return await Finish(updated.Status, updated.Code);
        });

    // The mechanic's command: only the mileage and the service date are sent, the other fields stay as stored.
    public Task<CommandResult> UpdateUsage(long id, string? mileage, string? lastServiceOn) =>
        Run(PermissionAction.UpdateVehicleUsage, async () =>
        {
            var current = await _store.GetVehicle(id);
            if (current is null)
            {
                await Load();
                return CommandResult.Ignored;
            }

            var input = Validation.Vehicle(current.FleetNumber, current.PlateNumber, current.Make, current.Model, mileage, lastServiceOn, Today());
            if (!input.IsOk)
            {
                return Fail(input.Error!.Value);
            }

            var updated = await _store.UpdateVehicleUsage(id, input.Value!.MileageKm, input.Value.LastServiceOn);
            return await Finish(updated.Status, updated.Code);
        });

    // Switching to the target state asks for confirmation first; a refusal changes nothing.
    public Task<CommandResult> SetActive(Vehicle vehicle, bool active) => Run(PermissionAction.ManageVehicles, async () =>
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        var message = Translator.T(
            Locale.Ru,
            active ? MessageKey.Vehicles_ConfirmActivate : MessageKey.Vehicles_ConfirmDeactivate,
            ("fleetNumber", vehicle.FleetNumber));
        var confirmed = await _dialogs.Confirm(
            Translator.T(Locale.Ru, MessageKey.Vehicles_Title),
            message,
            Translator.T(Locale.Ru, active ? MessageKey.Users_Activate : MessageKey.Users_Deactivate));
        if (!confirmed)
        {
            return CommandResult.Ignored;
        }

        var result = await _store.SetVehicleActive(vehicle.Id, active);
        return await Finish(result.Status, result.Code);
    });

    private DateOnly Today() => DateOnly.FromDateTime(_clock.Now.UtcDateTime);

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
        var all = await _store.ListVehicles(ShowInactive);
        var query = Text.PrepareQuery(Query);
        var shown = query is null ? all : all.Where(v => Matches(v, query)).ToList();
        Items.Clear();
        foreach (var vehicle in shown)
        {
            Items.Add(vehicle);
        }

        EmptyText = all.Count == 0
            ? Translator.T(Locale.Ru, MessageKey.Vehicles_EmptyList)
            : shown.Count == 0 ? Translator.T(Locale.Ru, MessageKey.Vehicles_EmptySearch) : string.Empty;
    }

    private static bool Matches(Vehicle vehicle, string query) =>
        Text.Fold(vehicle.FleetNumber).Contains(query, StringComparison.Ordinal)
        || Text.Fold(vehicle.PlateNumber).Contains(query, StringComparison.Ordinal)
        || Text.NormalizePlate(vehicle.PlateNumber).Contains(Text.NormalizePlate(query), StringComparison.Ordinal)
        || Text.Fold(vehicle.Make).Contains(query, StringComparison.Ordinal)
        || Text.Fold(vehicle.Model).Contains(query, StringComparison.Ordinal);

    private CommandResult Fail(ErrorCode code)
    {
        ErrorText = Message(code);
        return CommandResult.Failed(code);
    }

    private async Task<CommandResult> Run(PermissionAction needed, Func<Task<CommandResult>> action)
    {
        if (!_session.Can(needed) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        try
        {
            var result = await action();
            while (_reloadRequested)
            {
                _reloadRequested = false;
                await Load();
            }

            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
