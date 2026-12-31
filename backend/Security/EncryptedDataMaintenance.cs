// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: Brings stored rows up to date with the current keys and the
//          list in CriticalData.cs.
//   * After a key ROTATION it re-encrypts rows using the new version.
//   * At STARTUP it encrypts columns that have just been added to the
//     list, gives every row an integrity tag, and finishes a rotation
//     that was interrupted. It also checks every existing tag.
// TAMPERING: once a column is protected, plaintext found in it or a
//   missing tag is reported and left alone. Encrypting it would turn a
//   forged value into a trusted one.
// SAFETY : a row is replaced only if its tag is still the one that was
//          read, so an edit made at the same moment is never lost.
// ============================================================
using System.Text.Json;
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.Entities;
using AiInnovationHub.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace AiInnovationHub.Api.Security;

public class EncryptedDataMaintenance(AppDbContext db, FieldCipher cipher, IntegrityMac mac, FileVault files,
                                      KeyManager keys, ILogger<EncryptedDataMaintenance> log)
{
    // ---- STARTUP ----
    public async Task PrepareAsync(CancellationToken ct = default)
    {
        var record = await ProtectionRecord.LoadAsync(db, mac, keys, ct);
        await UpdateAsync(record, ct);
        await FillLookupsAsync(ct);
        record.Complete();
    }

    // ---- AFTER A ROTATION ----
    public async Task<int> BringUpToDateAsync(CancellationToken ct = default) =>
        await UpdateAsync(await ProtectionRecord.LoadAsync(db, mac, keys, ct), ct);

    private async Task<int> UpdateAsync(ProtectionRecord record, CancellationToken ct)
    {
        int total = 0, damaged = 0;
        foreach (var entity in CriticalData.Catalogue)
            await foreach (var row in db.Integrity.PagesAsync(entity, ct))
            {
                try { total += await UpdateRowAsync(entity, record.Before(entity), row, ct); }
                catch (IntegrityException ex) { damaged++; log.LogError("INTEGRITY: {Message}", ex.Message); }
            }

        total += await files.BringUpToDateAsync(allowPlaintext: record.Before(CriticalData.Find(typeof(ProjectFile))!) is null, ct);

        if (total > 0) log.LogInformation("Encrypted {Count} stored values with the current keys.", total);
        if (damaged > 0) log.LogError("INTEGRITY: {Count} rows were modified outside the application. See Admin > Security.", damaged);
        return total;
    }

    // `before` describes how this table was protected last time; null = not at all.
    private async Task<int> UpdateRowAsync(ProtectedEntity entity, ProtectedColumns? before, StoredRow row, CancellationToken ct)
    {
        while (true)
        {
            // ---- 1. TRUST THE ROW ONLY IF ITS TAG IS RIGHT ----
            bool upToDate = db.Integrity.IsValid(entity, entity.Columns, row);
            if (!upToDate && before is not null && !MatchesEarlierColumns(entity, before, row))
                throw new IntegrityException($"{entity.Name} {row.Id} was modified outside the application.");

            // ---- 2. ENCRYPT WHAT IS NOT CURRENT ----
            var values = row.Values.ToArray();
            int changed = 0;
            foreach (var column in entity.Encrypted)
            {
                int i = Array.IndexOf(entity.Columns, column);
                if (string.IsNullOrEmpty(values[i]) || cipher.IsCurrent(entity.Purpose, values[i]!)) continue;

                bool wasProtected = upToDate || before?.Encrypted.Contains(column) == true;
                values[i] = Reencrypt(entity, column, values[i]!, wasProtected);
                changed++;
            }
            if (upToDate && changed == 0) return 0;

            // ---- 3. REPLACE THE ROW AND ITS TAG TOGETHER ----
            if (await ReplaceAsync(entity, row, row with { Values = values }, ct)) return changed;

            // Someone saved this row in the meantime: read it again.
            var fresh = await db.Integrity.LoadAsync(entity, [row.Id], ct);
            if (fresh.Count == 0) return 0;      // it was deleted
            row = fresh[0];
        }
    }

    private bool MatchesEarlierColumns(ProtectedEntity entity, ProtectedColumns before, StoredRow row)
    {
        var values = before.All.Select(c => row.Values[Array.IndexOf(entity.Columns, c)]).ToArray();
        return db.Integrity.IsValid(entity, before.All, row with { Values = values });
    }

    private string Reencrypt(ProtectedEntity entity, string column, string stored, bool wasProtected)
    {
        var context = FieldCipher.Context(entity.Name, column);
        string text;
        if (wasProtected || stored.Split('$') is ["enc", _, _, _, _]) text = cipher.Decrypt(entity.Purpose, context, stored);
        else if (stored.StartsWith("enc$", StringComparison.Ordinal)) text = cipher.DecryptUntagged(entity.Purpose, stored);
        else text = column == nameof(Idea.EmbeddingJson)
            ? SimilarityHelper.Serialize(SimilarityHelper.Deserialize(stored))   // was 20 KB of JSON
            : stored;
        return cipher.Encrypt(entity.Purpose, context, text);
    }

    private async Task<bool> ReplaceAsync(ProtectedEntity entity, StoredRow old, StoredRow updated, CancellationToken ct)
    {
        var parameters = new List<(string, object)>
        {
            ("id", old.Id), ("tag", db.Integrity.Compute(entity, entity.Columns, updated)), ("oldTag", old.Tag ?? ""),
        };
        var set = $"\"{CriticalData.TagColumn}\" = @tag";
        for (int i = 0; i < entity.Columns.Length; i++)
        {
            if (old.Values[i] == updated.Values[i]) continue;
            set += $", \"{entity.Columns[i]}\" = @v{i}";
            parameters.Add(($"v{i}", updated.Values[i]!));
        }
        return await db.Integrity.ExecuteAsync(
            $"UPDATE {db.Integrity.Table(entity)} SET {set} WHERE \"Id\" = @id AND COALESCE(\"{CriticalData.TagColumn}\", '') = @oldTag",
            [.. parameters], ct) == 1;
    }

    // Rows created before encryption existed have no lookup value yet.
    private async Task FillLookupsAsync(CancellationToken ct)
    {
        var users = await db.Users.Where(u => u.EmailIndex == null).ToListAsync(ct);
        foreach (var user in users) user.EmailIndex = cipher.EmailIndex(user.Email);

        var communities = await db.Communities.Where(c => c.NameIndex == null).ToListAsync(ct);
        foreach (var community in communities) community.NameIndex = cipher.CommunityNameIndex(community.Name);

        try { if (users.Count + communities.Count > 0) await db.SaveChangesAsync(ct); }
        catch (IntegrityException ex) { log.LogError("INTEGRITY: {Message}", ex.Message); }
    }
}

// ============================================================
// WHICH COLUMNS WERE ALREADY PROTECTED?
// Kept in a file next to the master key, NOT in the database. Otherwise
// someone editing the database could claim "nothing was protected yet"
// and have forged plaintext accepted at the next startup.
// ============================================================
public sealed record ProtectedColumns(string[] All, string[] Encrypted);

public class ProtectionRecord
{
    private sealed record Contents(string KeyCheck, Dictionary<string, ProtectedColumns> Tables);

    private readonly string _path;
    private readonly string _keyCheck;
    private readonly Dictionary<string, ProtectedColumns> _tables;

    private ProtectionRecord(string path, string keyCheck, Dictionary<string, ProtectedColumns> tables)
    {
        _path = path; _keyCheck = keyCheck; _tables = tables;
    }

    public ProtectedColumns? Before(ProtectedEntity entity) => _tables.GetValueOrDefault(entity.Name);

    private static Dictionary<string, ProtectedColumns> Today() =>
        CriticalData.Catalogue.ToDictionary(e => e.Name, e => new ProtectedColumns(e.Columns, e.Encrypted));

    public static async Task<ProtectionRecord> LoadAsync(AppDbContext db, IntegrityMac mac, KeyManager keys, CancellationToken ct)
    {
        var database = db.Database.GetDbConnection().Database;
        var path = Path.ChangeExtension(keys.MasterKeyPath, $".{database}.integrity.key");
        var check = mac.KeyCheck();

        if (File.Exists(path))
        {
            var contents = JsonSerializer.Deserialize<Contents>(await File.ReadAllTextAsync(path, ct))!;
            if (contents.KeyCheck == check) return new(path, check, contents.Tables);

            // The integrity key is not the one this database was sealed with.
            if (await db.Users.AnyAsync(ct))
                throw new KeyManagementException(
                    $"The integrity key of database '{database}' was replaced, so its data cannot be trusted. "
                    + $"If you restored or recreated this database yourself, delete '{path}' and start again.");
        }

        // No record: a database from before integrity tags, or a teammate's
        // copy that came without this file. Tags tell the two apart.
        bool alreadySealed = await db.Users.AnyAsync(u => EF.Property<string?>(u, CriticalData.TagColumn) != null, ct);
        var record = new ProtectionRecord(path, check, alreadySealed ? Today() : []);
        record.Save();
        return record;
    }

    public void Complete()
    {
        foreach (var (name, columns) in Today()) _tables[name] = columns;
        Save();
    }

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(new Contents(_keyCheck, _tables)));
}
