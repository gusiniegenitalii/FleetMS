using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// One status a request can be moved to, with its title.
public sealed record StatusTarget(RequestStatus Status, string Title);

// The card of one request: its details, the status log, the attachment link and the mechanic's form.
public sealed class RequestDetailsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly ILauncher _launcher;
    private RequestDetails? _details;
    private IReadOnlyList<StatusTarget> _targets = Array.Empty<StatusTarget>();
    private StatusTarget? _selectedTarget;
    private string _diagnosisText = string.Empty;
    private string _workDoneText = string.Empty;
    private string _partsNote = string.Empty;
    private string _rejectReason = string.Empty;
    private string? _attachmentLink;
    private string _errorText = string.Empty;
    private string _diagnosisError = string.Empty;
    private string _workDoneError = string.Empty;
    private string _partsNoteError = string.Empty;
    private string _rejectReasonError = string.Empty;
    private string _targetError = string.Empty;
    private long? _pendingLoad;
    private bool _isBusy;

    public RequestDetailsViewModel(Session session, AppState state, IFleetStore store, IClock clock, ILauncher launcher)
    {
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _launcher = launcher;
    }

    public ObservableCollection<string> History { get; } = new();

    public bool HasDetails => _details is not null;

    public string Title => _details is null ? string.Empty : Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", _details.Request.Id));

    public string VehicleText => _details is null
        ? string.Empty
        : _details.Vehicle.FleetNumber + " | " + _details.Vehicle.PlateNumber + " | " + _details.Vehicle.Make + " " + _details.Vehicle.Model;

    public string CategoryText => _details?.Category.Name ?? string.Empty;

    public string UrgencyText => _details is null ? string.Empty : Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Urgency_" + _details.Request.Urgency));

    public RequestStatus Status => _details?.Request.Status ?? RequestStatus.New;

    public string CreatedText => _details is null ? string.Empty : Format.FormatInstant(_details.Request.CreatedAt, Zone());

    public string AssigneeText => _details is null
        ? string.Empty
        : _details.AssignedDisplayName ?? Translator.T(Locale.Ru, MessageKey.RequestDetails_NoAssignee);

    public string Description => _details?.Request.Description ?? string.Empty;

    public string DiagnosisShown => _details?.Request.DiagnosisText ?? string.Empty;

    public string WorkDoneShown => _details?.Request.WorkDoneText ?? string.Empty;

    public string PartsNoteShown => _details?.Request.PartsNote ?? string.Empty;

    public string RejectReasonShown => _details?.Request.RejectReason ?? string.Empty;

    // The link is shown as a button only when SafeLink accepts it; anything else is shown as plain text.
    public bool CanOpenAttachment => _attachmentLink is not null;

    public string AttachmentText => _details?.Request.AttachmentUrl is { Length: > 0 } url && _attachmentLink is null ? url : string.Empty;

    // The form is for the mechanic, and only while the request can still move.
    public bool CanChange => _session.Can(PermissionAction.ChangeRequestStatus) && _targets.Count > 0;

    public IReadOnlyList<StatusTarget> Targets => _targets;

    public StatusTarget? SelectedTarget
    {
        get => _selectedTarget;
        set => SetProperty(ref _selectedTarget, value);
    }

    public string DiagnosisText
    {
        get => _diagnosisText;
        set => SetProperty(ref _diagnosisText, value);
    }

    public string WorkDoneText
    {
        get => _workDoneText;
        set => SetProperty(ref _workDoneText, value);
    }

    public string PartsNote
    {
        get => _partsNote;
        set => SetProperty(ref _partsNote, value);
    }

    public string RejectReason
    {
        get => _rejectReason;
        set => SetProperty(ref _rejectReason, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    // The error of one field, shown next to it and read with it.
    public string DiagnosisError
    {
        get => _diagnosisError;
        private set => SetProperty(ref _diagnosisError, value);
    }

    public string WorkDoneError
    {
        get => _workDoneError;
        private set => SetProperty(ref _workDoneError, value);
    }

    public string PartsNoteError
    {
        get => _partsNoteError;
        private set => SetProperty(ref _partsNoteError, value);
    }

    public string RejectReasonError
    {
        get => _rejectReasonError;
        private set => SetProperty(ref _rejectReasonError, value);
    }

    public string TargetError
    {
        get => _targetError;
        private set => SetProperty(ref _targetError, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // Reads the request again and shows it with a clean form. A request asked for while a command runs is
    // remembered and shown when that command ends.
    public Task<CommandResult> Load(long id)
    {
        if (_isBusy && _session.Can(PermissionAction.ViewRequests))
        {
            _pendingLoad = id;
            return Task.FromResult(CommandResult.Ignored);
        }

        return Run(PermissionAction.ViewRequests, async () =>
        {
            var details = await _store.GetRequest(id);
            if (details is null)
            {
                Apply(null, true);
                return CommandResult.Ignored;
            }

            Apply(details, true);
            return CommandResult.Success;
        });
    }

    // Moves the request to the chosen status. The current state is read first: another client may have moved it.
    // A refusal keeps what was typed and shows the request as it is now.
    public Task<CommandResult> ChangeStatus() => Run(PermissionAction.ChangeRequestStatus, async () =>
    {
        if (_details is null || SelectedTarget is null)
        {
            return CommandResult.Ignored;
        }

        var id = _details.Request.Id;
        var latest = await _store.GetRequest(id);
        if (latest is null)
        {
            Apply(null, true);
            return CommandResult.Ignored;
        }

        if (latest.Request.Status == SelectedTarget.Status)
        {
            Apply(latest, true);
            return CommandResult.Success;
        }

        var form = Validation.StatusForm(latest.Request.Status, SelectedTarget.Status, DiagnosisText, WorkDoneText, PartsNote, RejectReason);
        if (!form.IsOk)
        {
            Apply(latest, false);
            return Fail(form.Error!.Value);
        }

        var value = form.Value!;
        var changed = await _store.ChangeStatus(id, new StatusChangeInput(_session.User!.Id, value.To, value.DiagnosisText, value.WorkDoneText, value.PartsNote, value.RejectReason), _clock.Now);
        if (changed.Status == StoreStatus.Ok)
        {
            Apply(changed.Value, true);
            return CommandResult.Success;
        }

        Apply(await _store.GetRequest(id), false);
        return changed.Status == StoreStatus.Conflict ? Fail(changed.Code!.Value) : CommandResult.Ignored;
    });

    // Opens the attachment in the browser; a link that SafeLink refused is never opened.
    public CommandResult OpenAttachment()
    {
        if (!_session.Can(PermissionAction.ViewRequests) || _attachmentLink is null)
        {
            return CommandResult.Ignored;
        }

        _launcher.Open(_attachmentLink);
        return CommandResult.Success;
    }

    private StatusTarget? FirstTarget() => _targets.Count > 0 ? _targets[0] : null;

    private static string StatusTitle(RequestStatus status) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Status_" + status));

    private TimeZoneInfo Zone() => TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);

    // Shows the request. The form is cleared after a change and kept after a refusal.
    private void Apply(RequestDetails? details, bool resetForm)
    {
        var chosen = SelectedTarget?.Status;
        _details = details;
        _attachmentLink = details?.Request.AttachmentUrl is { } url && SafeLink.TryNormalize(url, out var link) ? link : null;
        _targets = details is null
            ? Array.Empty<StatusTarget>()
            : Enum.GetValues<RequestStatus>()
                .Where(status => StatusRules.IsAllowed(details.Request.Status, status))
                .Select(status => new StatusTarget(status, StatusTitle(status)))
                .ToList();
        _selectedTarget = _targets.FirstOrDefault(target => target.Status == chosen) ?? FirstTarget();
        if (resetForm)
        {
            _diagnosisText = string.Empty;
            _workDoneText = string.Empty;
            _partsNote = string.Empty;
            _rejectReason = string.Empty;
            _selectedTarget = FirstTarget();
        }

        History.Clear();
        if (details is not null)
        {
            var zone = Zone();
            foreach (var change in details.Changes)
            {
                var time = Format.FormatInstant(change.At, zone);
                History.Add(change.FromStatus is { } from
                    ? Translator.T(Locale.Ru, MessageKey.RequestDetails_HistoryLine, ("time", time), ("from", StatusTitle(from)), ("to", StatusTitle(change.ToStatus)))
                    : Translator.T(Locale.Ru, MessageKey.RequestDetails_HistoryFirst, ("time", time), ("to", StatusTitle(change.ToStatus))));
            }
        }

        OnPropertyChanged(string.Empty);
    }

    // The message goes to the notice and to the field it is about; a refused transition belongs to the status field.
    private CommandResult Fail(ErrorCode code)
    {
        var message = Message(code);
        ErrorText = message;
        switch (code)
        {
            case ErrorCode.DiagnosisRequired or ErrorCode.DiagnosisTooLong:
                DiagnosisError = message;
                break;
            case ErrorCode.WorkRequired or ErrorCode.WorkTooLong:
                WorkDoneError = message;
                break;
            case ErrorCode.PartsTooLong:
                PartsNoteError = message;
                break;
            case ErrorCode.RejectReasonRequired or ErrorCode.RejectReasonTooLong:
                RejectReasonError = message;
                break;
            default:
                TargetError = message;
                break;
        }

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
        DiagnosisError = string.Empty;
        WorkDoneError = string.Empty;
        PartsNoteError = string.Empty;
        RejectReasonError = string.Empty;
        TargetError = string.Empty;
        try
        {
            var result = await action();
            while (_pendingLoad is { } next)
            {
                _pendingLoad = null;
                Apply(await _store.GetRequest(next), true);
            }

            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
