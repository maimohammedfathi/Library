using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Library.IntegrationTests;

/// <summary>
/// Runs the real API in memory against a private in-memory SQLite database,
/// with a controllable clock so tests can "travel" in time to make loans overdue.
/// </summary>
public sealed class LibraryApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=library-tests-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection _keepAlive;

    public LibraryApiFactory()
    {
        // An in-memory SQLite database lives only while at least one connection is open.
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 10, 9, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Library", _connectionString);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _keepAlive.Dispose();
    }
}

/// <summary>Small HTTP helpers that keep the tests readable.</summary>
public static class HttpClientExtensions
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task<JsonNode> PostOkAsync(this HttpClient client, string url, object? body = null)
    {
        using var response = await client.PostAsJsonAsync(url, body ?? new { }, Json);
        return await ReadOkAsync(response);
    }

    public static async Task<JsonNode> PutOkAsync(this HttpClient client, string url, object body)
    {
        using var response = await client.PutAsJsonAsync(url, body, Json);
        return await ReadOkAsync(response);
    }

    public static async Task<JsonNode> GetOkAsync(this HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        return await ReadOkAsync(response);
    }

    /// <summary>Asserts that the call is rejected with the given problem code and returns the HTTP status.</summary>
    public static async Task<int> PostRejectedAsync(this HttpClient client, string url, object? body, string expectedCode)
    {
        using var response = await client.PostAsJsonAsync(url, body ?? new { }, Json);
        var problem = await response.Content.ReadFromJsonAsync<JsonNode>(Json);
        Assert.False(response.IsSuccessStatusCode, $"Expected {url} to fail but it returned {(int)response.StatusCode}");
        Assert.Equal(expectedCode, problem?["code"]?.GetValue<string>());
        return (int)response.StatusCode;
    }

    public static Guid Id(this JsonNode node, string property = "id") => node[property]!.GetValue<Guid>();

    private static async Task<JsonNode> ReadOkAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {content}");
        return JsonNode.Parse(content)!;
    }
}
