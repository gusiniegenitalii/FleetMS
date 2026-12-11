using System.Globalization;
using Fleet.Core;

namespace Fleet.Presentation.ViewModels;

// The create and edit dialog. A mechanic sees the identity fields as read only and changes only the mileage and the date.
public sealed class VehicleEditViewModel : ViewModelBase
{
    private readonly VehiclesViewModel _vehicles;
    private readonly Session _session;
    private readonly IClock _clock;
    private readonly Vehicle? _existing;
    private string _fleetNumber;
    private string _plate;
    private string _make;
    private string _model;
    private string _mileage;
    private string _lastService;
    private string _fleetNumberError = string.Empty;
    private string _plateError = string.Empty;
    private string _makeError = string.Empty;
    private string _modelError = string.Empty;
    private string _mileageError = string.Empty;
    private string _dateError = string.Empty;

    public VehicleEditViewModel(VehiclesViewModel vehicles, Session session, IClock clock, Vehicle? existing)
    {
        _vehicles = vehicles;
        _session = session;
        _clock = clock;
        _existing = existing;
        _fleetNumber = existing?.FleetNumber ?? string.Empty;
        _plate = existing?.PlateNumber ?? string.Empty;
        _make = existing?.Make ?? string.Empty;
        _model = existing?.Model ?? string.Empty;
        _mileage = existing?.MileageKm?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _lastService = existing?.LastServiceOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public bool IsNew => _existing is null;

    public bool CanEditIdentity => _session.Can(PermissionAction.ManageVehicles);

    public string FleetNumber
    {
        get => _fleetNumber;
        set => SetProperty(ref _fleetNumber, value);
    }

    public string Plate
    {
        get => _plate;
        set => SetProperty(ref _plate, value);
    }

    public string Make
    {
        get => _make;
        set => SetProperty(ref _make, value);
    }

    public string Model
    {
        get => _model;
        set => SetProperty(ref _model, value);
    }

    public string Mileage
    {
        get => _mileage;
        set => SetProperty(ref _mileage, value);
    }

    public string LastService
    {
        get => _lastService;
        set => SetProperty(ref _lastService, value);
    }

    public string FleetNumberError
    {
        get => _fleetNumberError;
        private set => SetProperty(ref _fleetNumberError, value);
    }

    public string PlateError
    {
        get => _plateError;
        private set => SetProperty(ref _plateError, value);
    }

    public string MakeError
    {
        get => _makeError;
        private set => SetProperty(ref _makeError, value);
    }

    public string ModelError
    {
        get => _modelError;
        private set => SetProperty(ref _modelError, value);
    }

    public string MileageError
    {
        get => _mileageError;
        private set => SetProperty(ref _mileageError, value);
    }

    public string DateError
    {
        get => _dateError;
        private set => SetProperty(ref _dateError, value);
    }

    // Every invalid field is reported next to its input; the typed values stay in the dialog.
    public async Task<bool> Save()
    {
        FleetNumberError = PlateError = MakeError = ModelError = MileageError = DateError = string.Empty;
        var today = DateOnly.FromDateTime(_clock.Now.UtcDateTime);
        var invalid = false;
        if (CanEditIdentity)
        {
            invalid |= Report(Validation.Vehicle(FleetNumber, "A1", "m", "m", null, null, today).Error);
            invalid |= Report(Validation.Vehicle("1", Plate, "m", "m", null, null, today).Error);
            invalid |= Report(Validation.Vehicle("1", "A1", Make, "m", null, null, today).Error);
            invalid |= Report(Validation.Vehicle("1", "A1", "m", Model, null, null, today).Error);
        }

        invalid |= Report(Validation.Vehicle("1", "A1", "m", "m", Mileage, null, today).Error);
        invalid |= Report(Validation.Vehicle("1", "A1", "m", "m", null, LastService, today).Error);
        if (invalid)
        {
            return false;
        }

        CommandResult saved;
        if (IsNew)
        {
            saved = await _vehicles.Create(FleetNumber, Plate, Make, Model, Mileage, LastService);
        }
        else if (CanEditIdentity)
        {
            saved = await _vehicles.Update(_existing!.Id, FleetNumber, Plate, Make, Model, Mileage, LastService);
        }
        else
        {
            saved = await _vehicles.UpdateUsage(_existing!.Id, Mileage, LastService);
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
            case ErrorCode.PlateRequired or ErrorCode.PlateTooLong or ErrorCode.PlateTaken:
                PlateError = text;
                break;
            case ErrorCode.MakeRequired or ErrorCode.MakeTooLong:
                MakeError = text;
                break;
            case ErrorCode.ModelRequired or ErrorCode.ModelTooLong:
                ModelError = text;
                break;
            case ErrorCode.MileageInvalid:
                MileageError = text;
                break;
            case ErrorCode.DateInvalid:
                DateError = text;
                break;
            default:
                FleetNumberError = text;
                break;
        }

        return true;
    }
}
