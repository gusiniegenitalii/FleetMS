using System.Collections.ObjectModel;
using System.Globalization;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// A labelled value of the vehicle card.
public sealed record InfoLine(string Label, string Value);

// A finished request of the card with what the mechanic wrote on it.
public sealed record FinishedItem(string Header, string Description, string Diagnosis, string Work);

// The vehicle card: details, the state in words, open faults, the last finished requests and repeating faults.
public sealed class VehicleDetailsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private Vehicle _vehicle;
    private string _stateText = string.Empty;
    private bool _isBusy;

    public VehicleDetailsViewModel(Session session, AppState state, IFleetStore store, IClock clock, Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _vehicle = vehicle;
    }

    public Vehicle Vehicle => _vehicle;

    public string Title => Translator.T(Locale.Ru, MessageKey.Card_Title, ("fleetNumber", _vehicle.FleetNumber));

    public ObservableCollection<InfoLine> Info { get; } = new();

    // The state is a word with a shape in front of it, never a colour alone.
    public string StateText
    {
        get => _stateText;
        private set => SetProperty(ref _stateText, value);
    }

    public bool IsInactive => !_vehicle.IsActive;

    public string InactiveNote => IsInactive ? Translator.T(Locale.Ru, MessageKey.Card_InactiveNote) : string.Empty;

    public bool CanEdit => _session.Can(PermissionAction.ManageVehicles) || _session.Can(PermissionAction.UpdateVehicleUsage);

    public ObservableCollection<string> Faults { get; } = new();

    public ObservableCollection<FinishedItem> Finished { get; } = new();

    public ObservableCollection<string> Repeats { get; } = new();

    public string FaultsEmptyText { get; private set; } = string.Empty;

    public string FinishedEmptyText { get; private set; } = string.Empty;

    public string RepeatsEmptyText { get; private set; } = string.Empty;

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // Reads the card again, with the vehicle as it is stored now.
    public async Task<CommandResult> Load()
    {
        if (!_session.Can(PermissionAction.ViewVehicles) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        try
        {
            var card = await _store.GetVehicleCard(_vehicle.Id, _clock.Now);
            if (card is null)
            {
                return CommandResult.Ignored;
            }

            _vehicle = card.Vehicle;
            var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
            Info.Clear();
            Info.Add(new InfoLine(Text(MessageKey.Field_FleetNumber), _vehicle.FleetNumber));
            Info.Add(new InfoLine(Text(MessageKey.Field_Plate), _vehicle.PlateNumber));
            Info.Add(new InfoLine(Text(MessageKey.Field_Make), _vehicle.Make));
            Info.Add(new InfoLine(Text(MessageKey.Field_Model), _vehicle.Model));
            Info.Add(new InfoLine(Text(MessageKey.Field_Mileage), _vehicle.MileageKm?.ToString(CultureInfo.InvariantCulture) ?? Dash));
            Info.Add(new InfoLine(Text(MessageKey.Field_LastService), _vehicle.LastServiceOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? Dash));
            StateText = Glyph(card.State) + " " + Text(Enum.Parse<MessageKey>("State_" + card.State));

            Faults.Clear();
            foreach (var row in card.Open)
            {
                Faults.Add(Translator.T(
                    Locale.Ru,
                    MessageKey.Card_FaultLine,
                    ("id", row.Id),
                    ("category", row.CategoryName),
                    ("urgency", Text(Enum.Parse<MessageKey>("Urgency_" + row.Urgency))),
                    ("status", Text(Enum.Parse<MessageKey>("Status_" + row.Status)))));
            }

            Finished.Clear();
            foreach (var row in card.LastFinished)
            {
                var request = (await _store.GetRequest(row.RequestId))?.Request;
                Finished.Add(new FinishedItem(
                    Translator.T(Locale.Ru, MessageKey.Card_FinishedHeader, ("date", Format.FormatInstant(row.ClosedAt ?? row.CreatedAt, zone)), ("category", row.CategoryName)),
                    row.Description,
                    request?.DiagnosisText ?? string.Empty,
                    request?.WorkDoneText ?? string.Empty));
            }

            Repeats.Clear();
            foreach (var repeat in card.Repeating)
            {
                Repeats.Add(Translator.T(Locale.Ru, MessageKey.Card_RepeatLine, ("category", repeat.CategoryName), ("count", repeat.Count)));
            }

            FaultsEmptyText = Faults.Count == 0 ? Text(MessageKey.Card_NoFaults) : string.Empty;
            FinishedEmptyText = Finished.Count == 0 ? Text(MessageKey.Card_NoFinished) : string.Empty;
            RepeatsEmptyText = Repeats.Count == 0 ? Text(MessageKey.Card_NoRepeats) : string.Empty;
            OnPropertyChanged(string.Empty);
            return CommandResult.Success;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Dash => "\u2014";

    private static string Text(MessageKey key) => Translator.T(Locale.Ru, key);

    private static string Glyph(VehicleState state) => state switch
    {
        VehicleState.InRepair => "\u25B2",
        VehicleState.Attention => "\u25CF",
        _ => "\u2713",
    };
}
