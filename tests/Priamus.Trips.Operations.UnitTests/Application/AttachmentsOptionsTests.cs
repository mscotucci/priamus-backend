using System.ComponentModel.DataAnnotations;
using Priamus.Trips.Operations.Application.Abstractions;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Application;

public sealed class AttachmentsOptionsTests
{
    private static List<ValidationResult> Validate(AttachmentsOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void Defaults_AreTenMegabytes_TwentyFiles_ThirtyUploadsAMinute()
    {
        var options = new AttachmentsOptions { DiskRoot = "files" };

        options.MaxFileBytes.ShouldBe(10485760);
        options.MaxPerTrip.ShouldBe(20);
        options.UploadsPerMinute.ShouldBe(30);
        Validate(options).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(nameof(AttachmentsOptions.MaxFileBytes), 0)]
    [InlineData(nameof(AttachmentsOptions.MaxFileBytes), -1)]
    [InlineData(nameof(AttachmentsOptions.MaxPerTrip), 0)]
    [InlineData(nameof(AttachmentsOptions.UploadsPerMinute), 0)]
    public void ANonPositiveLimit_IsRefused(string property, int value)
    {
        var options = new AttachmentsOptions { DiskRoot = "files" };
        typeof(AttachmentsOptions).GetProperty(property)!.SetValue(options, value);

        Validate(options).SelectMany(r => r.MemberNames).ShouldContain(property);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void TheDiskStore_WithoutADiskRoot_IsRefused(string diskRoot)
    {
        var options = new AttachmentsOptions { Store = AttachmentStoreKind.Disk, DiskRoot = diskRoot };

        Validate(options).SelectMany(r => r.MemberNames).ShouldContain(nameof(AttachmentsOptions.DiskRoot));
    }

    private static AttachmentsOptions S3Options(Action<S3AttachmentStoreOptions>? change = null)
    {
        var options = new AttachmentsOptions
        {
            Store = AttachmentStoreKind.S3,
            S3 =
            {
                Endpoint = "https://project.storage.example.com/storage/v1/s3",
                Region = "eu-central-1",
                Bucket = "trip-attachments",
                AccessKey = "access",
                SecretKey = "secret",
            },
        };
        change?.Invoke(options.S3);
        return options;
    }

    [Fact]
    public void TheS3Store_WithEverySetting_IsAccepted_AndNeedsNoDiskRoot()
    {
        Validate(S3Options()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("project.storage.example.com")]
    [InlineData("ftp://project.storage.example.com")]
    [InlineData("https://project.storage.example.com/s3?x=1")]
    public void TheS3Store_WithAnEndpointThatIsNotAPlainHttpAddress_IsRefused(string endpoint)
    {
        Validate(S3Options(s3 => s3.Endpoint = endpoint))
            .SelectMany(r => r.MemberNames).ShouldContain(nameof(AttachmentsOptions.S3));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("Trip-Attachments")]
    [InlineData("trip/attachments")]
    [InlineData("trip attachments")]
    public void TheS3Store_WithABucketNameS3WouldRefuse_IsRefused(string bucket)
    {
        Validate(S3Options(s3 => s3.Bucket = bucket))
            .SelectMany(r => r.MemberNames).ShouldContain(nameof(AttachmentsOptions.S3));
    }

    [Fact]
    public void TheS3Store_WithoutRegionOrKeys_IsRefused()
    {
        Validate(S3Options(s3 => s3.Region = " ")).ShouldNotBeEmpty();
        Validate(S3Options(s3 => s3.AccessKey = string.Empty)).ShouldNotBeEmpty();
        Validate(S3Options(s3 => s3.SecretKey = string.Empty)).ShouldNotBeEmpty();
    }

    [Fact]
    public void TheDiskStore_IgnoresTheS3Settings()
    {
        Validate(new AttachmentsOptions { DiskRoot = "files" }).ShouldBeEmpty();
    }

    [Fact]
    public void TheOrphanGracePeriod_DefaultsToOneDay_AndRefusesLessThanAMinute()
    {
        var options = new AttachmentsOptions { DiskRoot = "files" };
        options.OrphanGracePeriod.ShouldBe(TimeSpan.FromDays(1));

        options.OrphanGracePeriod = TimeSpan.FromSeconds(30);

        Validate(options).SelectMany(r => r.MemberNames).ShouldContain(nameof(AttachmentsOptions.OrphanGracePeriod));
    }
}
