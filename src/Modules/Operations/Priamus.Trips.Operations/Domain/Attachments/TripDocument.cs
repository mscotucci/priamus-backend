namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>
/// The document an attachment is a photo or a PDF of. The names equal the ones the Registry gives to the
/// documents a contract requires; the daily summary is not one of them.
/// </summary>
public enum TripDocument
{
    /// <summary>DDT: delivery note.</summary>
    DeliveryNote,

    /// <summary>Bolla: delivery slip.</summary>
    DeliverySlip,

    /// <summary>Formulario rifiuti: waste form.</summary>
    WasteForm,
}
