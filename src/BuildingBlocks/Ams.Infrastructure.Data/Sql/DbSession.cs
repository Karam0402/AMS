using System.Data.Common;
using Ams.SharedKernel.Context;
using Microsoft.Data.SqlClient;

namespace Ams.Infrastructure.Data.Sql;

/// <summary>
/// One tenant-scoped connection (and optional transaction) per request scope.
/// Opened lazily on first use, so requests that never touch the database cost nothing.
/// </summary>
public interface IDbSession : IAsyncDisposable
{
    Task<SqlConnection> GetConnectionAsync(CancellationToken cancellationToken);

    SqlTransaction? Transaction { get; }
}

/// <summary>Runs work inside one database transaction on the request's connection.</summary>
public interface IUnitOfWork
{
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);
}

public sealed class DbSession(ISqlConnectionFactory connectionFactory, IRequestContext requestContext) : IDbSession, IUnitOfWork
{
    private SqlConnection? _connection;
    private int? _boundTenantId;

    public SqlTransaction? Transaction { get; private set; }

    public async Task<SqlConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            if (_boundTenantId != requestContext.TenantId)
            {
                throw new InvalidOperationException("The tenant context changed after the database connection was opened.");
            }

            return _connection;
        }

        _connection = await connectionFactory.OpenTenantConnectionAsync(requestContext, cancellationToken).ConfigureAwait(false);
        _boundTenantId = requestContext.TenantId;
        return _connection;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (Transaction is not null)
        {
            // Already inside a transaction: join it.
            return await work(cancellationToken).ConfigureAwait(false);
        }

        var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
        Transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await work(cancellationToken).ConfigureAwait(false);
            await Transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch
        {
            await SafeRollbackAsync(Transaction).ConfigureAwait(false);
            throw;
        }
        finally
        {
            await Transaction.DisposeAsync().ConfigureAwait(false);
            Transaction = null;
        }
    }

    public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return ExecuteInTransactionAsync<bool>(
            async ct =>
            {
                await work(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Transaction is not null)
        {
            await Transaction.DisposeAsync().ConfigureAwait(false);
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task SafeRollbackAsync(DbTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // XACT_ABORT already rolled the transaction back on the server.
        }
        catch (SqlException)
        {
            // Connection broken; the server rolls back automatically.
        }
    }
}
