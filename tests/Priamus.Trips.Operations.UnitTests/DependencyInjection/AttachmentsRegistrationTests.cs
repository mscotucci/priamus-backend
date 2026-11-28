using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.DependencyInjection;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.DependencyInjection;

/// <summary>The attachment options and store as <c>AddOperationsModule</c> registers them.</summary>
public sealed class AttachmentsRegistrationTests : IDisposable
{
    private readonly string _contentRoot =
        Path.Combine(Path.GetTempPath(), "priamus-registration-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_contentRoot))
        {
            Directory.Delete(_contentRoot, recursive: true);
        }
    }

    private ServiceProvider Build(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:Database"] = "Host=localhost;Database=unused";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_contentRoot);

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(environment);
        services.AddOperationsModule(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void TheDiskStore_WithoutADiskRoot_FailsOptionsValidation()
    {
        using var provider = Build(new() { ["Operations:Attachments:Store"] = "Disk" });

        var failure = Should.Throw<OptionsValidationException>(
            () => _ = provider.GetRequiredService<IOptions<AttachmentsOptions>>().Value);

        failure.Failures.ShouldContain(f => f.Contains("DiskRoot"));
    }

    [Fact]
    public async Task ARelativeDiskRoot_IsResolvedAgainstTheContentRoot()
    {
        using var provider = Build(new() { ["Operations:Attachments:DiskRoot"] = Path.Combine(".local", "attachments") });
        var store = provider.GetRequiredService<IAttachmentStore>();
        var tripId = TripId.New();
        var attachmentId = Guid.NewGuid();

        await store.PutAsync(
            AttachmentKey.For(tripId, attachmentId), new MemoryStream([1, 2, 3]), TestContext.Current.CancellationToken);

        var expected = Path.Combine(
            _contentRoot, ".local", "attachments", "trips", tripId.Value.ToString("N"), attachmentId.ToString("N"));
        File.ReadAllBytes(expected).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task AnAbsoluteDiskRoot_IsUsedAsItIs()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "priamus-registration-tests", Guid.NewGuid().ToString("N"));
        try
        {
            using var provider = Build(new() { ["Operations:Attachments:DiskRoot"] = absolute });
            var store = provider.GetRequiredService<IAttachmentStore>();
            var key = AttachmentKey.For(TripId.New(), Guid.NewGuid());

            await store.PutAsync(key, new MemoryStream([9]), TestContext.Current.CancellationToken);

            File.ReadAllBytes(Path.Combine(absolute, key)).ShouldBe([9]);
            Directory.Exists(_contentRoot).ShouldBeFalse();
        }
        finally
        {
            if (Directory.Exists(absolute))
            {
                Directory.Delete(absolute, recursive: true);
            }
        }
    }
}
