using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Results;

namespace Ams.UnitTests.Data;

public class SqlErrorTranslatorTests
{
    [Theory]
    [InlineData(50001, ErrorType.Validation)]
    [InlineData(51010, ErrorType.NotFound)]
    [InlineData(52000, ErrorType.Conflict)]
    [InlineData(53001, ErrorType.Forbidden)]
    [InlineData(55000, ErrorType.Failure)]
    public void Business_error_ranges_map_to_categories(int number, ErrorType expected)
    {
        var error = SqlErrorTranslator.Translate(number, "SOME_CODE|Some message");

        Assert.NotNull(error);
        Assert.Equal(expected, error.Type);
        Assert.Equal("SOME_CODE", error.Code);
        Assert.Equal("Some message", error.Message);
    }

    [Fact]
    public void Message_without_code_gets_generic_code()
    {
        var error = SqlErrorTranslator.Translate(50010, "Plain message");

        Assert.Equal("BUSINESS_RULE", error!.Code);
        Assert.Equal("Plain message", error.Message);
    }

    [Theory]
    [InlineData(2627, "DUPLICATE_RECORD")]
    [InlineData(2601, "DUPLICATE_RECORD")]
    [InlineData(547, "RELATED_RECORD_CONFLICT")]
    [InlineData(33504, "TENANT_ACCESS_DENIED")]
    public void Known_sql_errors_are_translated(int number, string code) =>
        Assert.Equal(code, SqlErrorTranslator.Translate(number, "raw sql text")!.Code);

    [Theory]
    [InlineData(208)]   // invalid object
    [InlineData(1205)]  // deadlock
    [InlineData(-2)]    // timeout
    public void Technical_errors_are_not_exposed(int number) =>
        Assert.Null(SqlErrorTranslator.Translate(number, "Invalid object name 'dbo.Secret'"));
}
