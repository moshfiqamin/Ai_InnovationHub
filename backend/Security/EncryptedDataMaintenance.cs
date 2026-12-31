// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: Brings stored rows up to date with the current keys.
//   * After a key ROTATION it re-encrypts rows using the new version.
//   * At STARTUP it encrypts rows saved before encryption existed, and
//     finishes a rotation that was interrupted.
// SAFETY : each row is replaced only if it still holds the value that
//          was read, so an edit made at the same moment is never lost.
// ============================================================
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.Entities;
using AiInnovationHub.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AiInnovationHub.Api.Security;

public class EncryptedDataMaintenance(AppDbContext db, FieldCipher cipher, ILogger<EncryptedDataMaintenance> log)
{
    private sealed record StoredValue(Guid Id, string Value);

    public async Task<int> BringUpToDateAsync(CancellationToken ct = default)
    {
        int total = 0;
        // The column list comes from the EF model, so a newly encrypted
        // property is covered here without any extra work.
        foreach (var entity in db.Model.GetEntityTypes())
        foreach (var property in entity.GetProperties())
            if (property.GetValueConverter() is EncryptedConverter converter)
                total += await UpdateColumnAsync(entity, property, converter.Purpose, ct);

        if (total > 0) log.LogInformation("Encrypted {Count} stored values with the current keys.", total);
        await FillEmailIndexAsync(ct);
        return total;
    }

    private async Task<int> UpdateColumnAsync(IEntityType entity, IProperty property, string purpose, CancellationToken ct)
    {
        // Names come from our own model, never from user input.
        var table = $"\"{entity.GetTableName()}\"";
        var column = $"\"{property.GetColumnName()}\"";
        var select = $"""
            SELECT "Id", {column} AS "Value" FROM {table}
            WHERE {column} <> '' AND NOT starts_with({column}, @p0) LIMIT 100
            """;
        var update = $"UPDATE {table} SET {column} = @p0 WHERE \"Id\" = @p1 AND {column} = @p2";

        int count = 0;
        while (true)
        {
            var rows = await db.Database.SqlQueryRaw<StoredValue>(select, cipher.CurrentPrefix(purpose)).ToListAsync(ct);
            if (rows.Count == 0) return count;

            foreach (var row in rows)
            {
                var text = row.Value.StartsWith("enc$", StringComparison.Ordinal)
                    ? cipher.Decrypt(purpose, row.Value)
                    : row.Value;

                // Old embeddings were 20 KB of JSON; store them compactly.
                if (property.Name == nameof(Idea.EmbeddingJson))
                    text = SimilarityHelper.Serialize(SimilarityHelper.Deserialize(text));

                count += await db.Database.ExecuteSqlRawAsync(update, [cipher.Encrypt(purpose, text), row.Id, row.Value], ct);
            }
        }
    }

    // Accounts created before encryption existed have no lookup value yet.
    private async Task FillEmailIndexAsync(CancellationToken ct)
    {
        var users = await db.Users.Where(u => u.EmailIndex == null).ToListAsync(ct);
        foreach (var user in users) user.EmailIndex = cipher.EmailIndex(user.Email);
        if (users.Count > 0) await db.SaveChangesAsync(ct);
    }
}
