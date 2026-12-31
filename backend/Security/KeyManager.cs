// ============================================================
// MODULE : Security (CSE447) — KEY MANAGEMENT MODULE
// PURPOSE: The only class that touches private keys.
//   Generation   : creates RSA, ECC and HMAC keys on first run (the
//                  algorithm of each comes from AlgorithmPolicy)
//   Storage      : private keys are RSA-encrypted under a master key;
//                  the master private key sits in a file OUTSIDE the
//                  database, so a stolen database cannot be decrypted
//   Distribution : hands the right key version to FieldCipher; only
//                  PUBLIC keys can leave the server (KeysController)
//   Rotation     : creates a new version; EncryptedDataMaintenance
//                  then re-encrypts the existing rows with it
// ============================================================
using System.Security.Cryptography;
using System.Text;
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace AiInnovationHub.Api.Security;

public static class KeyPurpose
{
    public const string UserData = "UserData";
    public const string PostData = "PostData";
    public const string FileData = "FileData";
    public const string EmailIndex = "EmailIndex";
    public const string Integrity = "Integrity";
    public const string Session = "Session";
    // AlgorithmPolicy decides which algorithm each purpose uses.
}

// A key version with its private half unlocked. Exists in memory only.
public sealed class ActiveKey
{
    public required string Purpose { get; init; }
    public required int Version { get; init; }
    public RsaPrivateKey? Rsa { get; init; }
    public EccPrivateKey? Ecc { get; init; }
    public byte[]? Hmac { get; init; }
}

public class KeyManagementException(string message, Exception? inner = null) : Exception(message, inner);

public class KeyManager
{
    private const string WrapLabel = "AiInnovationHub key wrap";

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<KeyManager> _log;
    private readonly string _masterKeyPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private RsaPrivateKey? _master;
    // Replaced as a whole, never edited, so readers need no lock.
    private volatile IReadOnlyList<ActiveKey> _keys = [];

    public KeyManager(IServiceScopeFactory scopes, IConfiguration config, IHostEnvironment env, ILogger<KeyManager> log)
    {
        _scopes = scopes;
        _log = log;
        _masterKeyPath = Path.Combine(env.ContentRootPath, config["KeyManagement:MasterKeyPath"] ?? "keys/master.key");
    }

    // ---- DISTRIBUTION (inside the server) ----
    public string MasterKeyPath => _masterKeyPath;

    public ActiveKey Current(string purpose) =>
        _keys.Where(k => k.Purpose == purpose).MaxBy(k => k.Version) ?? throw NotLoaded();

    public ActiveKey Get(string purpose, int version) =>
        _keys.FirstOrDefault(k => k.Purpose == purpose && k.Version == version)
        ?? throw (_keys.Count == 0 ? NotLoaded()
                                   : new KeyManagementException($"{purpose} key version {version} is not available."));

    private static KeyManagementException NotLoaded() =>
        new("Encryption keys are not loaded. Start PostgreSQL, then restart the API.");

    // ---- STARTUP: load every key, creating any that are missing ----
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rows = await db.CryptoKeys.AsNoTracking().OrderBy(k => k.Version).ToListAsync(ct);

            _master = LoadMasterKey(mustExist: rows.Count > 0);

            foreach (var purpose in AlgorithmPolicy.Rules.Select(r => r.Purpose))
            {
                if (rows.Any(r => r.Purpose == purpose)) continue;
                var row = Generate(purpose, version: 1);
                db.CryptoKeys.Add(row);
                rows.Add(row);
                _log.LogInformation("Generated {Algorithm} key for {Purpose}.", row.Algorithm, purpose);
            }
            await db.SaveChangesAsync(ct);
            _keys = rows.Select(Unwrap).ToList();
        }
        finally { _gate.Release(); }
    }

    // ---- ROTATION, step 1: make a new version the active one ----
    // The old version stays available for decryption, so nothing breaks
    // while rows are being re-encrypted.
    public async Task<int> CreateNextVersionAsync(string purpose, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var row = Generate(purpose, Current(purpose).Version + 1);
            await db.CryptoKeys.Where(k => k.Purpose == purpose && k.Status == "Active").LoadAsync(ct);
            foreach (var old in db.CryptoKeys.Local)
            {
                old.Status = "Retired";
                old.RetiredAt = DateTime.UtcNow;
            }
            db.CryptoKeys.Add(row);
            await db.SaveChangesAsync(ct);     // one transaction

            _keys = [.. _keys, Unwrap(row)];
            _log.LogInformation("{Purpose} key rotated to version {Version}.", purpose, row.Version);
            return row.Version;
        }
        finally { _gate.Release(); }
    }

    // ---- GENERATION ----
    private CryptoKey Generate(string purpose, int version)
    {
        var algorithm = AlgorithmPolicy.For(purpose);
        var (publicKey, privateKey) = algorithm switch
        {
            AlgorithmPolicy.Rsa  => FromRsa(RsaCipher.GenerateKey()),
            AlgorithmPolicy.Ecc  => FromEcc(EccCipher.GenerateKey()),
            AlgorithmPolicy.Hmac => ("", Convert.ToHexString(RandomNumberGenerator.GetBytes(32))),
            _ => throw new ArgumentException($"Cannot generate a key for '{algorithm}'."),
        };

        return new CryptoKey
        {
            Purpose = purpose, Algorithm = algorithm, Version = version, PublicKey = publicKey,
            WrappedPrivateKey = Convert.ToBase64String(
                RsaCipher.Encrypt(Encoding.ASCII.GetBytes(privateKey), _master!.Public, WrapLabel)),
        };
    }

    private static (string, string) FromRsa(RsaPrivateKey k) => (k.Public.Export(), k.Export());
    private static (string, string) FromEcc(EccPrivateKey k) => (k.Public.Export(), k.Export());

    // ---- UNLOCK A STORED KEY WITH THE MASTER KEY ----
    private ActiveKey Unwrap(CryptoKey row)
    {
        string text;
        try
        {
            text = Encoding.ASCII.GetString(
                RsaCipher.Decrypt(Convert.FromBase64String(row.WrappedPrivateKey), _master!, WrapLabel));
        }
        catch (Exception ex) when (ex is CryptographicException or AggregateException or FormatException)
        {
            throw new KeyManagementException(
                $"The master key at '{_masterKeyPath}' does not match this database. Restore the original file.", ex);
        }

        var key = new ActiveKey
        {
            Purpose = row.Purpose, Version = row.Version,
            Rsa  = row.Algorithm == AlgorithmPolicy.Rsa  ? RsaPrivateKey.Import(text) : null,
            Ecc  = row.Algorithm == AlgorithmPolicy.Ecc  ? EccPrivateKey.Import(text) : null,
            Hmac = row.Algorithm == AlgorithmPolicy.Hmac ? Convert.FromHexString(text) : null,
        };

        // The rest of the row is readable in the database, so check that
        // nobody replaced the public key or relabelled the algorithm.
        var publicKey = key.Rsa?.Public.Export() ?? key.Ecc?.Public.Export() ?? "";
        if (row.Algorithm != AlgorithmPolicy.For(row.Purpose) || row.PublicKey != publicKey)
            throw new KeyManagementException($"The stored {row.Purpose} key (version {row.Version}) has been modified.");
        return key;
    }

    // ---- MASTER KEY FILE ----
    private RsaPrivateKey LoadMasterKey(bool mustExist)
    {
        if (File.Exists(_masterKeyPath)) return RsaPrivateKey.Import(File.ReadAllText(_masterKeyPath));

        // Creating a new master key here would make the existing data
        // permanently unreadable, so stop instead.
        if (mustExist)
            throw new KeyManagementException(
                $"The database is encrypted but its master key '{_masterKeyPath}' is missing. Restore it from your backup.");

        var key = RsaCipher.GenerateKey();
        Directory.CreateDirectory(Path.GetDirectoryName(_masterKeyPath)!);

        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;   // owner only
        using (var writer = new StreamWriter(_masterKeyPath, options)) writer.Write(key.Export());

        _log.LogWarning("Created a new master key at {Path}. Back it up: without it the data cannot be decrypted.",
            _masterKeyPath);
        return key;
    }
}
