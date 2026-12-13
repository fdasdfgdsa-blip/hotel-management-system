using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace HotelManagement.IntegrationTests;

public sealed class HotelApiFactory : WebApplicationFactory<Program>
{
    private readonly string _schema = $"hotel_test_{Guid.NewGuid():N}";
    private readonly string _connectionString;

    public HotelApiFactory()
    {
        string baseConnectionString = Environment.GetEnvironmentVariable("HOTEL_TEST_CONNECTION_STRING")
            ?? throw new InvalidOperationException("Set HOTEL_TEST_CONNECTION_STRING to a PostgreSQL test database.");
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            SearchPath = _schema,
            Pooling = false
        };
        _connectionString = builder.ConnectionString;
        Execute($"CREATE SCHEMA {_schema}");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Hotel", _connectionString).UseSetting("Hotel:AdminPassword", "test-password");

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        AuthorizeAdmin(client);
    }

    public static async Task<Guid> RegisterAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/guests", new { name = "Тестовый гость" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<HotelManagement.Contracts.GuestDto>())!.Id;
    }

    public static void AuthorizeAdmin(HttpClient client)
    {
        string credentials = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("admin:test-password"));
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
    }

    public WebApplicationFactory<Program> Reopen() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Hotel", _connectionString).UseSetting("Hotel:AdminPassword", "test-password"));

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Execute($"DROP SCHEMA IF EXISTS {_schema} CASCADE");
        }
    }

    internal void Execute(string sql)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
}
