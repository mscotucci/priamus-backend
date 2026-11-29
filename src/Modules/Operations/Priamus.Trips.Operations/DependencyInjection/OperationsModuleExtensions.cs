using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Application.Services;
using Priamus.Trips.Operations.Features.AddAttachment;
using Priamus.Trips.Operations.Infrastructure.Storage;
using Priamus.Trips.Operations.Persistence.DependencyInjection;
using Priamus.Trips.Operations.Resources;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.DependencyInjection;

/// <summary>
/// Extension methods for registering Operations module services.
/// </summary>
public static class OperationsModuleExtensions
{
    /// <summary>
    /// Registers all Operations module services: DTO validation, Italian messages, persistence, the
    /// attachment store with its options and the upload rate limit, and the handlers (via Scrutor).
    /// Authentication, authorization policies, <c>IClock</c> and <c>ICurrentUser</c> are registered by the
    /// Identity module, <c>ITripRegistry</c> by the Registry module.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">Application configuration (provides the "Database" connection string).</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddOperationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Called per-module so that the validation source generator runs in THIS assembly and
        // discovers every [ValidatableType] declared here.
        services.AddValidation();

        // Italian messages: the localizer reads Resources/OperationsMessages.resx, keyed by Error.Code.
        services.AddLocalization();
        services.AddScoped<ErrorMessageArguments>();
        services.Configure<ProblemDetailsOptions>(options =>
            options.CustomizeProblemDetails += LocalizeProblemDetail);

        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'Database' is required for the Operations module.");
        }

        services.AddOperationsPersistence(connectionString);

        services
            .AddOptions<AttachmentsOptions>()
            .BindConfiguration("Operations:Attachments")
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IAttachmentStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AttachmentsOptions>>().Value;
            return options.Store switch
            {
                AttachmentStoreKind.Disk => new DiskAttachmentStore(
                    Path.GetFullPath(options.DiskRoot, provider.GetRequiredService<IHostEnvironment>().ContentRootPath)),
                AttachmentStoreKind.S3 => new S3AttachmentStore(options.S3, provider.GetRequiredService<IClock>()),
                _ => throw new InvalidOperationException($"Unknown attachment store '{options.Store}'."),
            };
        });

        // Files left without a row by a request cancelled before its commit are deleted by a daily sweep.
        services.AddScoped<OrphanAttachmentSweep>();
        services.AddHostedService<OrphanAttachmentSweepService>();

        // Uploads are limited per signed-in user; the limit is read from the options when the limiter is built.
        services.AddRateLimiter(options => options.RejectionStatusCode = StatusCodes.Status429TooManyRequests);
        services
            .AddOptions<RateLimiterOptions>()
            .Configure<IOptions<AttachmentsOptions>>((limiter, attachments) =>
                limiter.AddPolicy(
                    AttachmentRateLimit.PolicyName,
                    context => RateLimitPartition.GetFixedWindowLimiter(
                        context.User.FindFirst("sub")?.Value ?? string.Empty,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = attachments.Value.UploadsPerMinute,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        })));

        services.Scan(scan => scan
            .FromAssemblyOf<OperationsModuleMarker>()
            .AddClasses(c => c.Where(t => t.Name.EndsWith("Handler")), publicOnly: false)
            .AsSelf()
            .WithScopedLifetime());

        return services;
    }

    /// <summary>
    /// Replaces the English <c>detail</c> of a problem with the Italian text keyed by its
    /// <c>errorCode</c>, formatted with the values a handler stored in <see cref="ErrorMessageArguments"/>.
    /// A code with no entry keeps the error description, so errors of other modules answer unchanged.
    /// </summary>
    private static void LocalizeProblemDetail(ProblemDetailsContext context)
    {
        if (!context.ProblemDetails.Extensions.TryGetValue("errorCode", out var code) || code is not string errorCode)
        {
            return;
        }

        var services = context.HttpContext.RequestServices;
        var localizer = services.GetRequiredService<IStringLocalizer<OperationsMessages>>();
        var message = localizer[errorCode];
        if (message.ResourceNotFound)
        {
            return;
        }

        var arguments = services.GetRequiredService<ErrorMessageArguments>().Values;
        context.ProblemDetails.Detail = arguments.Count == 0
            ? message.Value
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, message.Value, [.. arguments]);
    }
}

/// <summary>Marker class for assembly scanning.</summary>
internal sealed class OperationsModuleMarker;
