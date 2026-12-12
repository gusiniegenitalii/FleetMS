using Fleet.Core;
using Fleet.Presentation.I18n;
using QRCoder;

namespace Fleet.Presentation.ViewModels;

// The QR dialog: the code holds the form address with the vehicle number put in, the caption names the vehicle.
public sealed class VehicleQrViewModel : ViewModelBase
{
    private const int MinimumSide = 400;

    private readonly Session _session;
    private readonly IFileSaver _saver;
    private readonly Vehicle _vehicle;
    private string _statusText = string.Empty;

    public VehicleQrViewModel(Session session, AppState state, IFileSaver saver, Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(vehicle);
        _session = session;
        _saver = saver;
        _vehicle = vehicle;
        Caption = $"{vehicle.FleetNumber} | {vehicle.PlateNumber} | {vehicle.Make} {vehicle.Model}";
        var link = FormLink.Build(state.Settings?.FormUrlTemplate, vehicle.FleetNumber);
        if (link.IsOk)
        {
            Url = link.Value!;
            Png = Render(Url);
        }
        else
        {
            ErrorText = Message(link.Error!.Value);
        }
    }

    public string Url { get; } = string.Empty;

    public byte[] Png { get; } = Array.Empty<byte>();

    public string Caption { get; }

    public string ErrorText { get; } = string.Empty;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    // Saving and printing are open to every signed-in role.
    public bool CanSave => _session.Can(PermissionAction.ViewVehicles) && Png.Length > 0;

    public string FileName => "qr-" + string.Concat(_vehicle.FleetNumber.Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c)) + ".png";

    // Null when the role may not save or there is no code; otherwise what the file dialog answered.
    public async Task<FileSaveResult?> SavePng()
    {
        StatusText = string.Empty;
        if (!CanSave)
        {
            return null;
        }

        var result = await _saver.Save(FileName, "PNG|*.png", Png);
        StatusText = result switch
        {
            FileSaveResult.Saved => Translator.T(Locale.Ru, MessageKey.Qr_Saved),
            FileSaveResult.Failed => Translator.T(Locale.Ru, MessageKey.Qr_SaveFailed),
            _ => string.Empty,
        };
        return result;
    }

    // The view prints only when this says so: the role check is made here, not by the button alone.
    public CommandResult Print() => CanSave ? CommandResult.Success : CommandResult.Ignored;

    // A PNG of the QR code for the text, at least 400 pixels on a side.
    private static byte[] Render(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var pixelsPerModule = Math.Max(10, (MinimumSide + data.ModuleMatrix.Count - 1) / data.ModuleMatrix.Count);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }
}
