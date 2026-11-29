using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Infrastructure.Storage;
using Priamus.Trips.SharedKernel.Time;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Infrastructure;

/// <summary>
/// A MinIO server in a container, with one empty bucket: the S3-compatible service the attachment store is
/// tried against. The image runs as root because its own user cannot write the data folder.
/// </summary>
public sealed class MinioFixture : IAsyncLifetime
{
    private const int Port = 9000;

    private readonly IContainer _container = new ContainerBuilder("cgr.dev/chainguard/minio:latest")
        .WithEnvironment("MINIO_ROOT_USER", "test-access-key")
        .WithEnvironment("MINIO_ROOT_PASSWORD", "test-secret-key")
        .WithCreateParameterModifier(parameters => parameters.User = "0")
        .WithCommand("server", "/data")
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(request => request.ForPort(Port).ForPath("/minio/health/live")))
        .Build();

    /// <summary>The settings of a store on the fixture's bucket.</summary>
    public S3AttachmentStoreOptions Options { get; private set; } = null!;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Options = new S3AttachmentStoreOptions
        {
            Endpoint = $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}",
            Region = "us-east-1",
            Bucket = "attachments",
            AccessKey = "test-access-key",
            SecretKey = "test-secret-key",
        };

        // A PUT of the bucket's own address creates it.
        using var store = new S3AttachmentStore(Options, new SystemClock());
        using var created = await store.SendAsync(HttpMethod.Put, string.Empty, content: null, CancellationToken.None);
        created.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
