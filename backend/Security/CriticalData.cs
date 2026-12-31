// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 7
// PURPOSE: The list of all critical data, and how it is stored.
//   Encrypted : ciphertext in the database, readable only by the server
//   Sealed    : not encrypted because SQL must filter by it (roles,
//               owners, statuses) or because it is already a hash, but
//               covered by the row's integrity tag (IntegrityMac.cs)
//   Files     : uploaded bytes are encrypted on disk by FileVault
// Keys are the remaining critical data; KeyManager stores those wrapped.
//
// TO PROTECT ANOTHER COLUMN add its name here and create a migration.
// Existing rows are converted at the next startup.
// ============================================================
using System.Buffers.Binary;
using AiInnovationHub.Api.Models.Entities;

namespace AiInnovationHub.Api.Security;

public sealed record ProtectedEntity(Type Type, string Purpose, string[] Encrypted, string[] Sealed)
{
    public string Name => Type.Name;
    // The order is part of the integrity tag, so it must never vary.
    public string[] Columns { get; } = [.. Encrypted.Concat(Sealed).Order(StringComparer.Ordinal)];
}

public static class CriticalData
{
    public const string TagColumn = "IntegrityTag";

    public static readonly IReadOnlyList<ProtectedEntity> Catalogue =
    [
        // ---- USER INFORMATION: RSA ----
        Entity<User>(KeyPurpose.UserData,
            encrypted: [nameof(User.FullName), nameof(User.Email), nameof(User.Phone), nameof(User.Bio),
                        nameof(User.Headline), nameof(User.Location), nameof(User.Website), nameof(User.Skills),
                        nameof(User.Interests), nameof(User.Expertise), nameof(User.InvestmentFocus), nameof(User.TotpSecret)],
            @sealed:   [nameof(User.Role), nameof(User.EmailIndex), nameof(User.PasswordHash), nameof(User.PasswordSalt),
                        nameof(User.TwoFactorEnabled)]),

        // ---- POSTS: ECC ----
        Entity<Idea>(KeyPurpose.PostData,
            encrypted: [nameof(Idea.Title), nameof(Idea.Problem), nameof(Idea.Solution), nameof(Idea.Category), nameof(Idea.Tags),
                        nameof(Idea.Summary), nameof(Idea.AiAnalysis), nameof(Idea.SwotJson), nameof(Idea.BusinessModelJson),
                        nameof(Idea.EmbeddingJson)],
            @sealed:   [nameof(Idea.AuthorId), nameof(Idea.IsPublished)]),
        Entity<Comment>(KeyPurpose.PostData, [nameof(Comment.Content)], [nameof(Comment.AuthorId), nameof(Comment.IdeaId)]),
        Entity<CommunityPost>(KeyPurpose.PostData, [nameof(CommunityPost.Title), nameof(CommunityPost.Content)],
            [nameof(CommunityPost.AuthorId), nameof(CommunityPost.CommunityId), nameof(CommunityPost.IsFlagged)]),
        Entity<PostComment>(KeyPurpose.PostData, [nameof(PostComment.Content)],
            [nameof(PostComment.AuthorId), nameof(PostComment.PostId)]),
        Entity<Community>(KeyPurpose.PostData,
            [nameof(Community.Name), nameof(Community.Description), nameof(Community.Category)],
            [nameof(Community.NameIndex), nameof(Community.CreatedById)]),

        // ---- PROJECT WORKSPACES: ECC ----
        Entity<Project>(KeyPurpose.PostData, [nameof(Project.Title), nameof(Project.Description)], [nameof(Project.OwnerId)]),
        Entity<ProjectMember>(KeyPurpose.PostData, [],
            [nameof(ProjectMember.ProjectId), nameof(ProjectMember.UserId), nameof(ProjectMember.ProjectRole), nameof(ProjectMember.Status)]),
        Entity<ProjectTask>(KeyPurpose.PostData, [nameof(ProjectTask.Title), nameof(ProjectTask.Description)],
            [nameof(ProjectTask.ProjectId)]),
        Entity<Milestone>(KeyPurpose.PostData, [nameof(Milestone.Title)], [nameof(Milestone.ProjectId)]),
        Entity<ProjectFile>(KeyPurpose.PostData, [nameof(ProjectFile.FileName), nameof(ProjectFile.ContentType)],
            [nameof(ProjectFile.StoredName), nameof(ProjectFile.ProjectId), nameof(ProjectFile.UploadedById)]),

        // ---- CHALLENGES, MENTORSHIP AND INVESTMENT: ECC ----
        Entity<Challenge>(KeyPurpose.PostData,
            [nameof(Challenge.Title), nameof(Challenge.Description), nameof(Challenge.Category), nameof(Challenge.Prize)],
            [nameof(Challenge.CreatedById)]),
        Entity<ChallengeSubmission>(KeyPurpose.PostData, [nameof(ChallengeSubmission.Feedback)],
            [nameof(ChallengeSubmission.ChallengeId), nameof(ChallengeSubmission.IdeaId), nameof(ChallengeSubmission.UserId),
             nameof(ChallengeSubmission.Score), nameof(ChallengeSubmission.Status)]),
        Entity<MentorshipRequest>(KeyPurpose.PostData, [nameof(MentorshipRequest.Message)],
            [nameof(MentorshipRequest.MentorId), nameof(MentorshipRequest.RequesterId), nameof(MentorshipRequest.Status)]),
        Entity<InvestmentInterest>(KeyPurpose.PostData, [nameof(InvestmentInterest.Message), nameof(InvestmentInterest.Amount)],
            [nameof(InvestmentInterest.InvestorId), nameof(InvestmentInterest.ProjectId), nameof(InvestmentInterest.Status)]),

        // ---- PLACES THAT REPEAT POST TEXT: ECC ----
        // Left in plaintext, these would leak titles the tables above hide.
        Entity<ActivityLog>(KeyPurpose.PostData, [nameof(ActivityLog.Description)], [nameof(ActivityLog.UserId)]),
        Entity<Notification>(KeyPurpose.PostData, [nameof(Notification.Message)], [nameof(Notification.UserId)]),
        Entity<ContentReport>(KeyPurpose.PostData,
            [nameof(ContentReport.TargetPreview), nameof(ContentReport.Reason), nameof(ContentReport.AiReason)],
            [nameof(ContentReport.TargetId), nameof(ContentReport.Status)]),

        // ---- LOGIN STATE ----
        // Tokens are stored as hashes. Sealing the owner stops someone from
        // pointing their own session at another account.
        Entity<UserSession>(KeyPurpose.UserData, [nameof(UserSession.Device)],
            [nameof(UserSession.UserId), nameof(UserSession.TokenHash), nameof(UserSession.UserAgentHash), nameof(UserSession.ExpiresAt)]),
        Entity<LoginChallenge>(KeyPurpose.UserData, [], [nameof(LoginChallenge.UserId), nameof(LoginChallenge.TokenHash)]),
    ];

    public static ProtectedEntity? Find(Type type) => ByType.GetValueOrDefault(type);
    private static readonly Dictionary<Type, ProtectedEntity> ByType = Catalogue.ToDictionary(e => e.Type);

    private static ProtectedEntity Entity<T>(string purpose, string[] encrypted, string[] @sealed) =>
        new(typeof(T), purpose, encrypted, @sealed);
}

// ============================================================
// UPLOADED FILES
// Stored as:  "IVF1" | key version (4 bytes) | RSA ciphertext | HMAC tag
// The tag covers the file's stored name, so two files on disk cannot be
// swapped without being noticed.
// ============================================================
public class FileVault(KeyManager keys, IntegrityMac mac, IHostEnvironment env, ILogger<FileVault> log)
{
    // RSA handles 190 bytes at a time, so large files would be very slow
    // to open. A faster hybrid scheme would need a symmetric cipher.
    public const int MaxBytes = 2 * 1024 * 1024;

    private const int HeaderSize = 8;
    private static ReadOnlySpan<byte> Magic => "IVF1"u8;

    private readonly string _folder = Path.Combine(env.ContentRootPath, "uploads");

    // Names are generated by the server, but never trust one as a path.
    private string PathOf(string storedName) => Path.Combine(_folder, Path.GetFileName(storedName));

    public bool Exists(string storedName) => File.Exists(PathOf(storedName));
    public void Delete(string storedName) => File.Delete(PathOf(storedName));

    public async Task WriteAsync(string storedName, byte[] content, CancellationToken ct = default)
    {
        var key = keys.Current(KeyPurpose.FileData);
        var cipher = AlgorithmPolicy.Encrypt(content, key);

        var output = new byte[HeaderSize + cipher.Length + Sha256.HashSize];
        Magic.CopyTo(output);
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(4), key.Version);
        cipher.CopyTo(output, HeaderSize);
        mac.FileTag(storedName, output.AsSpan(0, HeaderSize + cipher.Length)).CopyTo(output, HeaderSize + cipher.Length);

        // Write beside the target, then rename: a crash cannot leave half a file.
        Directory.CreateDirectory(_folder);
        var temporary = PathOf(storedName) + ".tmp";
        await File.WriteAllBytesAsync(temporary, output, ct);
        File.Move(temporary, PathOf(storedName), overwrite: true);
    }

    public async Task<byte[]> ReadAsync(string storedName, CancellationToken ct = default)
    {
        var stored = await File.ReadAllBytesAsync(PathOf(storedName), ct);
        if (!IsAuthentic(storedName, stored))
            throw new IntegrityException($"File {storedName} was modified outside the application.");

        var key = keys.Get(KeyPurpose.FileData, Version(stored));
        return AlgorithmPolicy.Decrypt(stored[HeaderSize..^Sha256.HashSize], key);
    }

    // ---- KEEP STORED FILES UP TO DATE ----
    // Encrypts files uploaded before this feature existed (only when the
    // caller says plaintext is expected) and re-encrypts after a rotation.
    public async Task<int> BringUpToDateAsync(bool allowPlaintext, CancellationToken ct = default)
    {
        if (!Directory.Exists(_folder)) return 0;
        int current = keys.Current(KeyPurpose.FileData).Version, count = 0;

        foreach (var name in StoredNames())
        {
            var stored = await File.ReadAllBytesAsync(PathOf(name), ct);
            try
            {
                if (IsProtected(stored))
                {
                    if (IsAuthentic(name, stored) && Version(stored) == current) continue;
                    stored = await ReadAsync(name, ct);
                }
                else if (!allowPlaintext) throw new IntegrityException($"File {name} is not encrypted as expected.");

                await WriteAsync(name, stored, ct);
                count++;
            }
            catch (IntegrityException ex) { log.LogError("INTEGRITY: {Message}", ex.Message); }
        }
        return count;
    }

    // ---- CHECK EVERY FILE WITHOUT DECRYPTING IT ----
    public async Task<(int files, List<string> damaged)> ScanAsync(CancellationToken ct = default)
    {
        var names = StoredNames();
        var damaged = new List<string>();
        foreach (var name in names)
            if (!IsAuthentic(name, await File.ReadAllBytesAsync(PathOf(name), ct))) damaged.Add(name);
        return (names.Count, damaged);
    }

    private List<string> StoredNames() => !Directory.Exists(_folder) ? [] :
        [.. Directory.GetFiles(_folder).Select(p => Path.GetFileName(p)!)
            .Where(n => !n.StartsWith('.') && !n.EndsWith(".tmp", StringComparison.Ordinal))];   // skips .DS_Store

    private bool IsAuthentic(string storedName, byte[] stored) =>
        IsProtected(stored) && Hmac.AreEqual(mac.FileTag(storedName, stored.AsSpan(0, stored.Length - Sha256.HashSize)),
                                             stored.AsSpan(stored.Length - Sha256.HashSize));

    private static bool IsProtected(byte[] stored) =>
        stored.Length > HeaderSize + Sha256.HashSize && stored.AsSpan(0, 4).SequenceEqual(Magic);

    private static int Version(byte[] stored) => BinaryPrimitives.ReadInt32BigEndian(stored.AsSpan(4));
}
