using Fleet.Data;
using Npgsql;

namespace Fleet.Tests.Helpers;

// A fresh PostgreSQL schema with a random name for every test; FLEET_TEST_DB is an administrator connection string.
public sealed class StoreFixture : IAsyncDisposable
{
    private readonly string _adminConnectionString;

    private StoreFixture(string adminConnectionString, string schema)
    {
        _adminConnectionString = adminConnectionString;
        Schema = schema;
        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString) { SearchPath = schema, ApplicationName = schema }.ConnectionString;
    }

    public string AdminConnectionString => _adminConnectionString;

    public string Schema { get; }

    public string ConnectionString { get; }

    public static async Task<StoreFixture> Create()
    {
        var admin = Environment.GetEnvironmentVariable("FLEET_TEST_DB");
        if (string.IsNullOrWhiteSpace(admin))
        {
            throw new InvalidOperationException("FLEET_TEST_DB is not set: the database tests need a PostgreSQL administrator connection string.");
        }

        var schema = "t" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(admin, $"CREATE SCHEMA \"{schema}\"");
        return new StoreFixture(admin, schema);
    }

    public Task<FleetStore> OpenStore() => FleetStore.Open(ConnectionString, Schema);

    public Task ExecuteAsync(string sql) => ExecuteAsync(ConnectionString, sql);

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync(_adminConnectionString, $"DROP SCHEMA IF EXISTS \"{Schema}\" CASCADE");
        using var connection = new NpgsqlConnection(ConnectionString);
        NpgsqlConnection.ClearPool(connection);
    }

#pragma warning disable CA2100 // The text comes from the test itself and a generated schema name.
    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
#pragma warning restore CA2100
}
