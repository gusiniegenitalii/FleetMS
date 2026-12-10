using Fleet.Core;
using Npgsql;

namespace Fleet.UiTests.Harness;

// A database of its own for one test, created and dropped through the administrator connection FLEET_TEST_DB.
public sealed class TestDatabase : IDisposable
{
    private readonly NpgsqlConnectionStringBuilder _admin;

    private TestDatabase(NpgsqlConnectionStringBuilder admin, string name)
    {
        _admin = admin;
        Name = name;
    }

    public string Name { get; }

    public const string Password = "unused";

    public static TestDatabase Create()
    {
        var text = Environment.GetEnvironmentVariable("FLEET_TEST_DB");
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("FLEET_TEST_DB is not set: the UI tests need a PostgreSQL administrator connection string.");
        }

        var admin = new NpgsqlConnectionStringBuilder(text);
        var name = "fleet_e2e_" + Guid.NewGuid().ToString("N");
        Execute(admin, $"CREATE DATABASE \"{name}\"");
        return new TestDatabase(admin, name);
    }

    public AppSettings Settings() => new(
        new DatabaseSettings(_admin.Host!, _admin.Port, Name, _admin.Username!, "ignored"),
        new SheetSettings("sheet-id", "tab", "key.json", "Asia/Novokuznetsk", SheetHeaders.Defaults),
        "https://forms.example/x?fleet={fleetNumber}",
        0,
        4,
        "Asia/Novokuznetsk");

    public string ConnectionString() => new NpgsqlConnectionStringBuilder(_admin.ConnectionString) { Database = Name, Pooling = false }.ConnectionString;

    public void Dispose()
    {
        NpgsqlConnection.ClearAllPools();
        Execute(_admin, $"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)");
    }

#pragma warning disable CA2100 // The text comes from the test itself and a generated database name.
    private static void Execute(NpgsqlConnectionStringBuilder admin, string sql)
    {
        using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Pooling = false }.ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
#pragma warning restore CA2100
}
