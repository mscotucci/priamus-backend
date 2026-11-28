using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Priamus.Trips.Operations.Domain.Attachments;

namespace Priamus.Trips.Operations.Persistence.Converters;

/// <summary>
/// Converts <see cref="TripAttachmentId"/> to/from a raw <see cref="Guid"/> for storage as a PostgreSQL
/// <c>uuid</c> column.
/// </summary>
public sealed class TripAttachmentIdConverter : ValueConverter<TripAttachmentId, Guid>
{
    /// <summary>Initializes a new instance of <see cref="TripAttachmentIdConverter"/>.</summary>
    public TripAttachmentIdConverter()
        : base(id => id.Value, value => new TripAttachmentId(value))
    {
    }
}
