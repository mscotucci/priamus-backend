using System.Globalization;
using System.Reflection;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Resources;
using Priamus.Trips.SharedKernel.Results;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Resources;

public sealed class OperationsMessagesTests
{
    private static IEnumerable<Error> DeclaredErrors() =>
        typeof(AttachmentErrors).Assembly.GetTypes()
            .Where(t => t.IsAbstract && t.IsSealed && t.Name.EndsWith("Errors", StringComparison.Ordinal))
            .SelectMany(t => t
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(Error))
                .Select(f => (Error)f.GetValue(null)!)
                .Concat(t
                    .GetProperties(BindingFlags.Public | BindingFlags.Static)
                    .Where(p => p.PropertyType == typeof(Error))
                    .Select(p => (Error)p.GetValue(null)!)));

    [Fact]
    public void TheErrorClasses_DeclareAtLeastTheAttachmentErrors()
    {
        DeclaredErrors().Select(e => e.Code).ShouldContain(AttachmentErrors.InvalidDocument.Code);
    }

    [Fact]
    public void EveryDeclaredErrorCode_HasAnItalianTextInTheResources()
    {
        var missing = DeclaredErrors()
            .Select(e => e.Code)
            .Where(code => string.IsNullOrWhiteSpace(
                OperationsMessages.ResourceManager.GetString(code, CultureInfo.InvariantCulture)))
            .ToList();

        missing.ShouldBeEmpty();
    }
}
