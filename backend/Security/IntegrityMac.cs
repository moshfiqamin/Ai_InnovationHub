// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 8
// PURPOSE: Detects any change made to stored data behind the
//          application's back, using our own HMAC-SHA256 (Hashing.cs).
//
// TWO LAYERS
//   1. FIELD TAG  every encrypted value carries a MAC over its column,
//      algorithm, key version and ciphertext. It is checked BEFORE
//      decryption, on every read. Catches edited ciphertext and a value
//      moved to a different column.
//   2. ROW TAG    the IntegrityTag column is a MAC over the table, the
//      row's id and all its protected columns. Catches a value copied
//      from another row and edits to columns that are not encrypted,
//      such as promoting an account by writing Role = 'Admin'.
//
// WHEN ROW TAGS ARE CHECKED
//   * before anything is saved, so tampered data is never built upon
//   * before a response is sent, for every row the request loaded
//   * at startup and on demand, for the whole database
//
// The MAC key is stored wrapped by the master key, which is outside the
// database. Someone who can edit the database cannot create a valid tag.
// NOT DETECTED: a deleted row, or a whole row put back to an older state.
// ============================================================
using System.Buffers.Binary;
using System.Data;
using System.Data.Common;
using System.Text;
using AiInnovationHub.Api.Data;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace AiInnovationHub.Api.Security;

// The message is for the server log. Clients get a generic one.
public class IntegrityException(string message) : Exception(message)
{
    public const string ClientMessage =
        "This data failed its integrity check and was not used. It was changed outside the application.";
}

// ============================================================
// COMPUTING TAGS
// ============================================================
public class IntegrityMac(KeyManager keys)
{
    public string FieldTag(string context, string algorithm, string version, string ciphertext) =>
        Tag("field", context, algorithm, version, ciphertext);

    public string RowTag(string entity, Guid id, IEnumerable<string> columns, IEnumerable<string?> values) =>
        Tag(["row", entity, id.ToString(), .. columns, .. values]);

    public byte[] FileTag(string storedName, ReadOnlySpan<byte> content) =>
        Mac([.. Encode("file", storedName), .. content]);

    // Identifies the key itself, to notice if it has been replaced.
    public string KeyCheck() => Tag("key-check");

    private string Tag(params string?[] parts) => Convert.ToBase64String(Mac(Encode(parts)));

    private byte[] Mac(byte[] message) => Hmac.Sha256Mac(keys.Current(KeyPurpose.Integrity).Hmac!, message);

    // Each part is preceded by its length (-1 for null). Without this,
    // ("ab","c") and ("a","bc") would produce the same tag.
    private static byte[] Encode(params string?[] parts)
    {
        using var buffer = new MemoryStream();
        Span<byte> length = stackalloc byte[4];
        foreach (var part in parts)
        {
            var bytes = part is null ? [] : Encoding.UTF8.GetBytes(part);
            BinaryPrimitives.WriteInt32BigEndian(length, part is null ? -1 : bytes.Length);
            buffer.Write(length);
            buffer.Write(bytes);
        }
        return buffer.ToArray();
    }

    public static bool Matches(string expected, string? actual) =>
        actual is not null && Hmac.AreEqual(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}

// One row exactly as stored: ciphertext, not plaintext.
public sealed record StoredRow(Guid Id, string?[] Values, string? Tag);
public sealed record IntegrityProblem(string Entity, Guid Id, string Detail);

// ============================================================
// ROW TAGS IN THE DATABASE (one instance per AppDbContext)
// ============================================================
public class RowIntegrity(AppDbContext db, IntegrityMac mac)
{
    private readonly Dictionary<Type, HashSet<Guid>> _reads = [];

    // ---- REMEMBER WHAT THIS REQUEST LOADED ----
    public void NoteRead(Type type, Guid id)
    {
        if (CriticalData.Find(type) is null) return;
        if (!_reads.TryGetValue(type, out var ids)) _reads[type] = ids = [];
        ids.Add(id);
    }

    public async Task VerifyReadsAsync(CancellationToken ct = default)
    {
        if (_reads.Count == 0) return;
        var pending = _reads.ToDictionary(r => r.Key, r => r.Value.ToArray());
        _reads.Clear();

        foreach (var (type, ids) in pending)
        {
            var entity = CriticalData.Find(type)!;
            foreach (var row in await LoadAsync(entity, ids, ct))
                if (!IsValid(entity, entity.Columns, row))
                    throw new IntegrityException($"{entity.Name} {row.Id} was modified outside the application.");
        }
    }

    // ---- WRITE TAGS after rows were saved, inside the same transaction ----
    public async Task SealAsync(Type type, Guid[] ids, CancellationToken ct = default)
    {
        var entity = CriticalData.Find(type)!;
        var rows = await LoadAsync(entity, ids, ct);
        await ExecuteAsync(
            $"""
             UPDATE {Table(entity)} t SET "{CriticalData.TagColumn}" = v.tag
             FROM unnest(@ids, @tags) AS v(id, tag) WHERE t."Id" = v.id
             """,
            [("ids", rows.Select(r => r.Id).ToArray()),
             ("tags", rows.Select(r => Compute(entity, entity.Columns, r)).ToArray())], ct);
    }

    public string Compute(ProtectedEntity entity, string[] columns, StoredRow row) =>
        mac.RowTag(entity.Name, row.Id, columns, row.Values);

    public bool IsValid(ProtectedEntity entity, string[] columns, StoredRow row) =>
        IntegrityMac.Matches(Compute(entity, columns, row), row.Tag);

    // ---- CHECK THE WHOLE DATABASE (Admin > Security) ----
    public async Task<(int rows, List<IntegrityProblem> problems)> ScanAsync(FieldCipher cipher, CancellationToken ct = default)
    {
        int count = 0;
        var problems = new List<IntegrityProblem>();
        foreach (var entity in CriticalData.Catalogue)
            await foreach (var row in PagesAsync(entity, ct))
            {
                count++;
                // Name the damaged columns when the ciphertext itself shows it.
                var damaged = entity.Encrypted.Where(c =>
                    !cipher.IsAuthentic(entity.Name, c, row.Values[Array.IndexOf(entity.Columns, c)])).ToList();
                if (damaged.Count > 0)
                    problems.Add(new(entity.Name, row.Id, "Altered: " + string.Join(", ", damaged)));
                else if (!IsValid(entity, entity.Columns, row))
                    problems.Add(new(entity.Name, row.Id,
                        "The row does not match its tag: a value was copied from another row, or an unencrypted column was edited"));
            }
        return (count, problems);
    }

    // ---- RAW ACCESS ----
    // Values are read as text, straight from the table, because the tag
    // covers what is stored. Names come from our catalogue, never from users.
    public async IAsyncEnumerable<StoredRow> PagesAsync(ProtectedEntity entity,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var last = Guid.Empty;
        while (true)
        {
            var page = await QueryAsync(entity, "\"Id\" > @last ORDER BY \"Id\" LIMIT 200", [("last", last)], ct);
            foreach (var row in page) yield return row;
            if (page.Count < 200) yield break;
            last = page[^1].Id;
        }
    }

    public Task<List<StoredRow>> LoadAsync(ProtectedEntity entity, Guid[] ids, CancellationToken ct = default) =>
        QueryAsync(entity, "\"Id\" = ANY(@ids)", [("ids", ids)], ct);

    private async Task<List<StoredRow>> QueryAsync(ProtectedEntity entity, string condition,
        (string, object)[] parameters, CancellationToken ct)
    {
        var columns = string.Join(", ", entity.Columns.Append(CriticalData.TagColumn).Select(c => $"\"{c}\"::text"));
        var rows = new List<StoredRow>();
        await WithCommandAsync($"SELECT \"Id\", {columns} FROM {Table(entity)} WHERE {condition}", parameters, async command =>
        {
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var values = new string?[entity.Columns.Length + 1];
                for (int i = 0; i < values.Length; i++) values[i] = reader.IsDBNull(i + 1) ? null : reader.GetString(i + 1);
                rows.Add(new StoredRow(reader.GetGuid(0), values[..^1], values[^1]));
            }
            return 0;
        }, ct);
        return rows;
    }

    public Task<int> ExecuteAsync(string sql, (string, object)[] parameters, CancellationToken ct) =>
        WithCommandAsync(sql, parameters, command => command.ExecuteNonQueryAsync(ct), ct);

    public string Table(ProtectedEntity entity) => $"\"{db.Model.FindEntityType(entity.Type)!.GetTableName()}\"";

    private async Task<int> WithCommandAsync(string sql, (string name, object value)[] parameters,
        Func<DbCommand, Task<int>> run, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = sql;
            foreach (var (name, value) in parameters) command.Parameters.Add(new NpgsqlParameter(name, value));
            return await run(command);
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}

// ============================================================
// HOOKS: these make the checks automatic
// ============================================================

// Entity Framework calls this for every entity it loads.
public sealed class ReadRecorder : IMaterializationInterceptor
{
    public static readonly ReadRecorder Instance = new();

    public object InitializedInstance(MaterializationInterceptionData data, object instance)
    {
        if (data.Context is AppDbContext db && CriticalData.Find(data.EntityType.ClrType) is not null)
            db.Integrity.NoteRead(data.EntityType.ClrType, data.GetPropertyValue<Guid>("Id"));
        return instance;
    }
}

// Runs around every controller action, before the response is written.
public sealed class IntegrityFilter(AppDbContext db) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is null) await db.Integrity.VerifyReadsAsync(context.HttpContext.RequestAborted);
    }
}
