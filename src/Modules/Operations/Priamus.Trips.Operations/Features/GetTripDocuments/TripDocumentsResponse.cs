using Priamus.Trips.Operations.Domain.Attachments;

namespace Priamus.Trips.Operations.Features.GetTripDocuments;

/// <summary>A trip of the driver and its three documents with the files attached.</summary>
/// <param name="Trip">The trip.</param>
/// <param name="Documents">DDT, bolla and formulario rifiuti: the required ones first, then the others, each
/// group in this order.</param>
public sealed record TripDocumentsResponse(TripDto Trip, IReadOnlyList<TripDocumentDto> Documents);

/// <summary>One document of a trip.</summary>
/// <param name="Document">Which document.</param>
/// <param name="Required">Whether the contract requires it.</param>
/// <param name="Attachments">Its files in the order they were added.</param>
public sealed record TripDocumentDto(
    TripDocument Document, bool Required, IReadOnlyList<TripAttachmentDto> Attachments);
