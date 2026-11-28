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
}
