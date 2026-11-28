using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using StoreX.Api.Shared;

namespace StoreX.Api.Infrastructure.Persistence.Auditing;

public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly ConditionalWeakTable<DbContext, PendingAuditBatch> _pendingBatches = new();

    public AuditSaveChangesInterceptor(
        IClock clock,
        ICurrentUser currentUser)
    {
        _clock = clock;
        _currentUser = currentUser;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        PrepareAuditEntries(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await PrepareAuditEntriesAsync(eventData.Context, cancellationToken);

        return await base.SavingChangesAsync(
            eventData,
            result,
            cancellationToken);
    }

    public override int SavedChanges(
        SaveChangesCompletedEventData eventData,
        int result)
    {
        PersistAuditEntries(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await PersistAuditEntriesAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        RollbackPendingBatch(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override async Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await RollbackPendingBatchAsync(eventData.Context, cancellationToken);
        await base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void PrepareAuditEntries(DbContext? context)
    {
        if (context is null || IsPersistingAuditLogs(context))
            return;

        context.ChangeTracker.DetectChanges();

        var entries = GetAuditableEntries(context);
        if (entries.Count == 0)
            return;

        var batch = new PendingAuditBatch();
        _pendingBatches.Add(context, batch);

        try
        {
            if (context.Database.IsRelational())
            {
                batch.Transaction = context.Database.CurrentTransaction;
                if (batch.Transaction is null)
                {
                    batch.Transaction = context.Database.BeginTransaction();
                    batch.OwnsTransaction = true;
                }
            }

            CaptureAuditEntries(context, entries, batch);
        }
        catch
        {
            RollbackPendingBatch(context);
            throw;
        }
    }

    private async Task PrepareAuditEntriesAsync(
        DbContext? context,
        CancellationToken cancellationToken)
    {
        if (context is null || IsPersistingAuditLogs(context))
            return;

        context.ChangeTracker.DetectChanges();

        var entries = GetAuditableEntries(context);
        if (entries.Count == 0)
            return;

        var batch = new PendingAuditBatch();
        _pendingBatches.Add(context, batch);

        try
        {
            if (context.Database.IsRelational())
            {
                batch.Transaction = context.Database.CurrentTransaction;
                if (batch.Transaction is null)
                {
                    batch.Transaction = await context.Database.BeginTransactionAsync(
                        cancellationToken);
                    batch.OwnsTransaction = true;
                }
            }

            CaptureAuditEntries(context, entries, batch);
        }
        catch
        {
            await RollbackPendingBatchAsync(context, cancellationToken);
            throw;
        }
    }

    private static List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry>
        GetAuditableEntries(DbContext context) =>
        context.ChangeTracker
            .Entries()
            .Where(entry =>
                entry.Entity is not AuditLog &&
                (entry.State is EntityState.Added
                    or EntityState.Modified
                    or EntityState.Deleted))
            .ToList();

    private void CaptureAuditEntries(
        DbContext context,
        IReadOnlyCollection<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry> entries,
        PendingAuditBatch batch)
    {
        var utcNow = _clock.UtcNow;
        var userId = _currentUser.UserId;
        var branchId = _currentUser.BranchId;

        foreach (var entry in entries)
        {
            var originalState = entry.State;
            var isSoftDelete =
                originalState == EntityState.Deleted &&
                entry.Entity is ISoftDeletable;

            if (isSoftDelete)
            {
                entry.State = EntityState.Modified;

                foreach (var property in entry.Properties)
                    property.IsModified = false;

                var softDeletable = (ISoftDeletable)entry.Entity;

                softDeletable.IsDeleted = true;
                softDeletable.DeletedAtUtc = utcNow;
                softDeletable.DeletedBy = userId?.ToString();

                entry.Property(nameof(ISoftDeletable.IsDeleted)).IsModified = true;
                entry.Property(nameof(ISoftDeletable.DeletedAtUtc)).IsModified = true;
                entry.Property(nameof(ISoftDeletable.DeletedBy)).IsModified = true;
            }

            if (entry.Entity is AuditableEntity auditable)
            {
                if (originalState == EntityState.Added)
                {
                    auditable.CreatedAtUtc = utcNow;
                    auditable.CreatedBy = userId?.ToString();
                    auditable.UpdatedAtUtc = null;
                    auditable.UpdatedBy = null;
                }
                else if (originalState == EntityState.Modified || isSoftDelete)
                {
                    entry.Property(nameof(AuditableEntity.CreatedAtUtc)).IsModified = false;
                    entry.Property(nameof(AuditableEntity.CreatedBy)).IsModified = false;

                    auditable.UpdatedAtUtc = utcNow;
                    auditable.UpdatedBy = userId?.ToString();

                    entry.Property(nameof(AuditableEntity.UpdatedAtUtc)).IsModified = true;
                    entry.Property(nameof(AuditableEntity.UpdatedBy)).IsModified = true;
                }
            }

            var action = originalState switch
            {
                EntityState.Added => "Added",
                EntityState.Modified => "Modified",
                EntityState.Deleted => "Deleted",
                _ => null
            };

            if (action is null)
                continue;

            var oldValues = new Dictionary<string, object?>();
            var newValues = new Dictionary<string, object?>();

            foreach (var property in entry.Properties)
            {
                var propertyName = property.Metadata.Name;

                if (IsSensitiveProperty(propertyName, entry.Metadata.ClrType) ||
                    property.Metadata.IsPrimaryKey())
                {
                    continue;
                }

                if (originalState == EntityState.Added)
                {
                    newValues[propertyName] = property.CurrentValue;
                }
                else if (entry.State == EntityState.Modified)
                {
                    if (!property.IsModified)
                        continue;

                    oldValues[propertyName] = property.OriginalValue;
                    newValues[propertyName] = property.CurrentValue;
                }
                else if (originalState == EntityState.Deleted)
                {
                    oldValues[propertyName] = property.OriginalValue;
                }
            }

            var primaryKey = entry.Metadata.FindPrimaryKey()
                ?? throw new InvalidOperationException(
                    $"Entity '{entry.Metadata.ClrType.Name}' has no primary key and cannot be audited.");

            batch.Entries.Add(new PendingAuditEntry(
                entry,
                primaryKey.Properties.Select(property => property.Name).ToArray(),
                entry.Metadata.ClrType.Name,
                action,
                oldValues.Count == 0 ? null : JsonSerializer.Serialize(oldValues),
                newValues.Count == 0 ? null : JsonSerializer.Serialize(newValues),
                utcNow,
                userId,
                branchId));
        }
    }

    private void PersistAuditEntries(DbContext? context)
    {
        if (context is null ||
            !_pendingBatches.TryGetValue(context, out var batch) ||
            batch.IsPersistingAuditLogs)
        {
            return;
        }

        batch.IsPersistingAuditLogs = true;

        try
        {
            AddAuditLogs(context, batch);
            if (batch.Entries.Count > 0)
                context.SaveChanges();

            if (batch.OwnsTransaction)
                batch.Transaction?.Commit();
            RemovePendingBatch(context, batch);
        }
        catch
        {
            RollbackPendingBatch(context);
            throw;
        }
    }

    private async Task PersistAuditEntriesAsync(
        DbContext? context,
        CancellationToken cancellationToken)
    {
        if (context is null ||
            !_pendingBatches.TryGetValue(context, out var batch) ||
            batch.IsPersistingAuditLogs)
        {
            return;
        }

        batch.IsPersistingAuditLogs = true;

        try
        {
            AddAuditLogs(context, batch);
            if (batch.Entries.Count > 0)
                await context.SaveChangesAsync(cancellationToken);

            if (batch.OwnsTransaction && batch.Transaction is not null)
                await batch.Transaction.CommitAsync(cancellationToken);

            await RemovePendingBatchAsync(context, batch);
        }
        catch
        {
            await RollbackPendingBatchAsync(context, cancellationToken);
            throw;
        }
    }

    private static void AddAuditLogs(DbContext context, PendingAuditBatch batch)
    {
        var auditLogs = batch.Entries.Select(pending =>
        {
            var keyValues = pending.KeyPropertyNames.ToDictionary(
                name => name,
                name =>
                {
                    var property = pending.Entry.Property(name);
                    if (property.IsTemporary)
                    {
                        throw new InvalidOperationException(
                            $"The generated key '{name}' for entity '{pending.EntityName}' " +
                            "was still temporary after the database save completed.");
                    }

                    return property.CurrentValue;
                });

            Guid? entityId = null;
            string? entityKey = null;

            if (keyValues.Count == 1 &&
                keyValues.Values.Single() is Guid singleGuid)
            {
                entityId = singleGuid;
            }
            else
            {
                entityKey = JsonSerializer.Serialize(keyValues);
            }

            return new AuditLog
            {
                EntityName = pending.EntityName,
                EntityId = entityId,
                EntityKey = entityKey,
                Action = pending.Action,
                OldValues = pending.OldValues,
                NewValues = pending.NewValues,
                ChangedAtUtc = pending.ChangedAtUtc,
                UserId = pending.UserId,
                BranchId = pending.BranchId
            };
        }).ToArray();

        context.Set<AuditLog>().AddRange(auditLogs);
    }

    private bool IsPersistingAuditLogs(DbContext context) =>
        _pendingBatches.TryGetValue(context, out var batch) &&
        batch.IsPersistingAuditLogs;

    private void RollbackPendingBatch(DbContext? context)
    {
        if (context is null ||
            !_pendingBatches.TryGetValue(context, out var batch))
        {
            return;
        }

        try
        {
            if (batch.OwnsTransaction || batch.IsPersistingAuditLogs)
                batch.Transaction?.Rollback();
        }
        finally
        {
            RemovePendingBatch(context, batch);
        }
    }

    private async Task RollbackPendingBatchAsync(
        DbContext? context,
        CancellationToken cancellationToken)
    {
        if (context is null ||
            !_pendingBatches.TryGetValue(context, out var batch))
        {
            return;
        }

        try
        {
            if (batch.Transaction is not null &&
                (batch.OwnsTransaction || batch.IsPersistingAuditLogs))
            {
                await batch.Transaction.RollbackAsync(cancellationToken);
            }
        }
        finally
        {
            await RemovePendingBatchAsync(context, batch);
        }
    }

    private void RemovePendingBatch(DbContext context, PendingAuditBatch batch)
    {
        _pendingBatches.Remove(context);
        if (batch.OwnsTransaction)
            batch.Transaction?.Dispose();
    }

    private async Task RemovePendingBatchAsync(
        DbContext context,
        PendingAuditBatch batch)
    {
        _pendingBatches.Remove(context);
        if (batch.OwnsTransaction && batch.Transaction is not null)
            await batch.Transaction.DisposeAsync();
    }

    private static bool IsSensitiveProperty(
        string propertyName,
        Type entityType)
    {
        if (entityType == typeof(IdentityUserToken<Guid>) &&
            propertyName == nameof(IdentityUserToken<Guid>.Value))
        {
            return true;
        }

        string[] sensitiveTerms =
        [
            "Password",
            "Token",
            "Secret",
            "ApiKey",
            "SecurityStamp",
            "Otp",
            "Pin"
        ];

        return sensitiveTerms.Any(term =>
            propertyName.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class PendingAuditBatch
    {
        public List<PendingAuditEntry> Entries { get; } = [];
        public IDbContextTransaction? Transaction { get; set; }
        public bool OwnsTransaction { get; set; }
        public bool IsPersistingAuditLogs { get; set; }
    }

    private sealed record PendingAuditEntry(
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry,
        string[] KeyPropertyNames,
        string EntityName,
        string Action,
        string? OldValues,
        string? NewValues,
        DateTime ChangedAtUtc,
        Guid? UserId,
        Guid? BranchId);
}
