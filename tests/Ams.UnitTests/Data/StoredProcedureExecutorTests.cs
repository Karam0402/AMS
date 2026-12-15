using Ams.Infrastructure.Data;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Ams.UnitTests.Data;

public class StoredProcedureExecutorTests
{
    [Theory]
    [InlineData("SELECT * FROM Security.UserAccount")]
    [InlineData("usp_NoSchema")]
    [InlineData("Core.usp_X; DROP TABLE Core.Tenant")]
    [InlineData("Core.usp_X--")]
    [InlineData("a.b.c")]
    [InlineData("[Core].[usp_X]")]
    public async Task Rejects_anything_that_is_not_a_schema_qualified_procedure_name(string name)
    {
        var executor = new StoredProcedureExecutor(
            Substitute.For<IDbSession>(),
            Substitute.For<ISqlConnectionFactory>(),
            Substitute.For<IRequestContext>(),
            Substitute.For<IExecutionLogSink>(),
            Options.Create(new DatabaseOptions()));

        await Assert.ThrowsAsync<ArgumentException>(() => executor.ExecuteAsync(new SpCommand(name), CancellationToken.None));
    }
}
