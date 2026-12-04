using Priamus.Trips.Operations.Features.Statements;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Features.Statements;

public sealed class StatementFileNameTests
{
    [Theory]
    [InlineData(2026, 11, 1, 2026, 11, 30, "novembre 2026", "Viaggi novembre 2026.xlsx")]
    [InlineData(2026, 2, 1, 2026, 2, 28, "febbraio 2026", "Viaggi febbraio 2026.xlsx")]
    [InlineData(2028, 2, 1, 2028, 2, 29, "febbraio 2028", "Viaggi febbraio 2028.xlsx")]
    [InlineData(2026, 11, 1, 2026, 11, 15, "dal 01/11/2026 al 15/11/2026", "Viaggi dal 01-11-2026 al 15-11-2026.xlsx")]
    [InlineData(2026, 11, 2, 2026, 11, 30, "dal 02/11/2026 al 30/11/2026", "Viaggi dal 02-11-2026 al 30-11-2026.xlsx")]
    [InlineData(2026, 10, 1, 2026, 11, 30, "dal 01/10/2026 al 30/11/2026", "Viaggi dal 01-10-2026 al 30-11-2026.xlsx")]
    [InlineData(2026, 11, 5, 2026, 11, 5, "dal 05/11/2026 al 05/11/2026", "Viaggi dal 05-11-2026 al 05-11-2026.xlsx")]
    public void Excel_IsNamedAfterAMonthOrAFreeRange(
        int fromYear, int fromMonth, int fromDay, int toYear, int toMonth, int toDay, string name, string file)
    {
        var from = new DateOnly(fromYear, fromMonth, fromDay);
        var to = new DateOnly(toYear, toMonth, toDay);

        StatementPeriod.Name(from, to).ShouldBe(name);
        StatementFileName.Excel(from, to).ShouldBe(file);
    }

    [Fact]
    public void Clean_DropsTheCharactersAFileNameCannotHold()
    {
        StatementFileName.Clean("Rendiconto A\\B/C:D*E?F\"G<H>I|J\tK\nL.pdf").ShouldBe("Rendiconto ABCDEFGHIJKL.pdf");
    }

    [Theory]
    [InlineData("Comune di Penne", 2026, 11, 1, 2026, 11, 30, "Rendiconto Comune di Penne novembre 2026.pdf")]
    [InlineData("Comune di Penne", 2026, 11, 1, 2026, 11, 15, "Rendiconto Comune di Penne dal 01-11-2026 al 15-11-2026.pdf")]
    [InlineData("A/B: Rossi \"S.r.l.\"?", 2026, 11, 1, 2026, 11, 30, "Rendiconto AB Rossi S.r.l. novembre 2026.pdf")]
    public void Pdf_IsNamedAfterTheCustomerAndThePeriod_WithUnusableCharactersDropped(
        string customer, int fromYear, int fromMonth, int fromDay, int toYear, int toMonth, int toDay, string file)
    {
        StatementFileName.Pdf(customer, new DateOnly(fromYear, fromMonth, fromDay), new DateOnly(toYear, toMonth, toDay))
            .ShouldBe(file);
    }
}
