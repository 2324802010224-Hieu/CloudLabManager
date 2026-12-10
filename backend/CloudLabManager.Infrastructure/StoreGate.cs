using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudLabManager.Infrastructure;

public static class StoreGate
{
    // All writers for a class use the same PostgreSQL transaction lock, including different hosts.
    public static async Task<IDbContextTransaction?> Acquire(CloudDb db, string classId, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
            return null;
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({classId}, 0))", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public static async Task Save(CloudDb db, IDbContextTransaction? transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        if (transaction is not null)
            await transaction.CommitAsync(ct);
    }
}
