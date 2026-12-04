using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Host;

/// <summary>
/// The host answers the browser's cross-origin checks only for the origins listed in <c>Cors:AllowedOrigins</c>,
/// and not at all when none is listed.
/// </summary>
public sealed class CorsTests : OperationsIntegrationTestBase
{
    private const string Frontend = "https://frontend.example";
    private const string LoginUrl = "/api/identity/auth/login";

    public CorsTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private WebApplicationFactory<Program> CreateFactory(params string[] origins) =>
        ApiFactory.Create(ConnectionString).WithWebHostBuilder(builder =>
        {
            for (var i = 0; i < origins.Length; i++)
            {
                builder.UseSetting($"Cors:AllowedOrigins:{i}", origins[i]);
            }
        });

    private static HttpRequestMessage Preflight(string origin) =>
        new(HttpMethod.Options, LoginUrl)
        {
            Headers =
            {
                { "Origin", origin },
                { "Access-Control-Request-Method", "POST" },
                { "Access-Control-Request-Headers", "authorization,content-type" },
            },
        };

    private static string? AllowedOrigin(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;

    [Fact]
    public async Task Preflight_FromAListedOrigin_IsAllowedWithItsHeaders()
    {
        // Arrange
        await using var factory = CreateFactory(Frontend);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.SendAsync(Preflight(Frontend), TestContext.Current.CancellationToken);

        // Assert
        response.IsSuccessStatusCode.ShouldBeTrue();
        AllowedOrigin(response).ShouldBe(Frontend);
        response.Headers.GetValues("Access-Control-Allow-Headers").Single().ShouldBe("authorization,content-type");
        response.Headers.Contains("Access-Control-Allow-Credentials").ShouldBeFalse();
    }

    [Fact]
    public async Task Preflight_FromAnOriginNotListed_GetsNoPermission()
    {
        // Arrange
        await using var factory = CreateFactory(Frontend);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.SendAsync(
            Preflight("https://elsewhere.example"), TestContext.Current.CancellationToken);

        // Assert
        AllowedOrigin(response).ShouldBeNull();
    }

    [Fact]
    public async Task ARequest_FromAListedOrigin_IsAnsweredWithThePermission()
    {
        // Arrange
        await using var factory = CreateFactory(Frontend);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/identity/me") { Headers = { { "Origin", Frontend } } };

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert: the answer is a 401, and the browser may read it.
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Unauthorized);
        AllowedOrigin(response).ShouldBe(Frontend);
    }

    [Fact]
    public async Task ARequest_FromAListedOrigin_ExposesContentDispositionSoTheFileNameCanBeRead()
    {
        // Arrange
        await using var factory = CreateFactory(Frontend);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/identity/me") { Headers = { { "Origin", Frontend } } };

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.Headers.GetValues("Access-Control-Expose-Headers").Single().ShouldBe("Content-Disposition");
    }

    [Fact]
    public async Task WithNoOriginListed_NoPermissionIsEverSent()
    {
        // Arrange
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.SendAsync(Preflight(Frontend), TestContext.Current.CancellationToken);

        // Assert
        AllowedOrigin(response).ShouldBeNull();
    }
}
