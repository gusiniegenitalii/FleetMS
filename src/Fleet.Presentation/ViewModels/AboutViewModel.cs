using System.Globalization;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// The "About" window: the version of the application and the version of the database schema.
public sealed class AboutViewModel : ViewModelBase
{
    private readonly AppState _state;
    private string _schemaText = string.Empty;

    public AboutViewModel(AppState state)
    {
        _state = state;
        VersionText = Translator.T(Locale.Ru, MessageKey.About_Version, ("version", AppInfo.Version));
        _schemaText = SchemaLine(Translator.T(Locale.Ru, MessageKey.About_SchemaUnknown));
    }

    public string VersionText { get; }

    public string SchemaText
    {
        get => _schemaText;
        private set => SetProperty(ref _schemaText, value);
    }

    // Reads the schema version; a database that does not answer leaves the text "unavailable".
    public async Task Load()
    {
        var unknown = Translator.T(Locale.Ru, MessageKey.About_SchemaUnknown);
        if (_state.Store is not { } store)
        {
            SchemaText = SchemaLine(unknown);
            return;
        }

        try
        {
            SchemaText = SchemaLine((await store.SchemaVersion()).ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (ImportService.IsStoreFailure(e))
        {
            SchemaText = SchemaLine(unknown);
        }
    }

    private static string SchemaLine(string schema) => Translator.T(Locale.Ru, MessageKey.About_Schema, ("schema", schema));
}
