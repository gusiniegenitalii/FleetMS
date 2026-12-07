using Fleet.Core;

namespace Fleet.Tests.Helpers;

public static class Builders
{
    public static AppSettings ValidSettings() => new(
        new DatabaseSettings("db.local", 5432, "fleet", "fleet_user", "QUJD"),
        new SheetSettings("sheet-id", "tab", "key.json", "Asia/Novokuznetsk", SheetHeaders.Defaults),
        "https://forms.example/x?fleet={fleetNumber}",
        5,
        4,
        "Asia/Novokuznetsk");
}
