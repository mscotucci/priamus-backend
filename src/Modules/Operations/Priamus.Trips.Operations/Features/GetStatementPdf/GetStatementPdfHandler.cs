using Priamus.Trips.Operations.Domain.Statements;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.Operations.Features.Statements;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.GetStatementPdf;

/// <summary>The PDF of a customer's statement and the name it downloads as.</summary>
/// <param name="Content">The bytes of the PDF.</param>
/// <param name="FileName">The file name, "Rendiconto <c>customer</c> <c>period</c>.pdf".</param>
internal sealed record StatementPdfFile(byte[] Content, string FileName);

/// <summary>
/// Handles <c>GET /api/operations/backoffice/statements/{customerId}/pdf</c>: the statement of one customer
/// for a period as an A4 landscape PDF.
/// </summary>
internal sealed class GetStatementPdfHandler
{
    private readonly StatementLinesHandler _lines;
    private readonly IClock _clock;

    public GetStatementPdfHandler(StatementLinesHandler lines, IClock clock)
    {
        _lines = lines;
        _clock = clock;
    }

    /// <summary>
    /// Builds the PDF of the ended trips of <paramref name="customerId"/> in the period of
    /// <paramref name="request"/>. A customer that is unknown or has no ended trip in the period is
    /// <see cref="StatementErrors.NotFound"/>.
    /// </summary>
    public async Task<Result<StatementPdfFile>> HandleAsync(
        Guid customerId,
        ListStatementsRequest request,
        CancellationToken cancellationToken)
    {
        var from = request.From!.Value;
        var to = request.To!.Value;
        var lines = await _lines.HandleAsync(from, to, customerId, cancellationToken);
        if (lines.Count == 0)
        {
            return StatementErrors.NotFound;
        }

        var document = StatementDocument.Of(lines, from, to, _clock.TodayInItaly());

        return new StatementPdfFile(
            StatementPdfRenderer.Render(document),
            StatementFileName.Pdf(document.Customer, from, to));
    }
}
