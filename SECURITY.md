# Security design (CSE447)

How the first six project requirements are implemented, and where to find the code.
All cryptography is in `backend/Security/`.

| # | Requirement | Implementation | Main files |
|---|-------------|----------------|------------|
| 1 | Login and registration | Password, then a second factor, then a JWT | `Controllers/AuthController.cs` |
| 2 | User information encrypted | RSA-2048 on name, e-mail, phone and all profile text | `RsaCipher.cs`, `AppDbContext.cs` |
| 3 | Passwords hashed and salted | PBKDF2-HMAC-SHA256, 100,000 rounds, 16-byte random salt | `Hashing.cs`, `Services/PasswordHasher.cs` |
| 4 | Two-step authentication | 6-digit authenticator-app codes (TOTP, RFC 6238) | `Totp.cs`, `Services/TwoFactorService.cs` |
| 5 | Key management | Generation, storage, distribution, rotation | `KeyManager.cs`, `Controllers/KeysController.cs` |
| 6 | Posts and profiles encrypted | ECC on ideas, posts, comments; RSA on profiles | `EccCipher.cs`, `FieldCipher.cs` |

## The two algorithms

**RSA-2048** encrypts user information. Text is split into 190-byte blocks. Each block gets
random OAEP padding and is raised to the public exponent. No symmetric cipher is used.

**Elliptic-curve ElGamal (P-256)** encrypts posts. Text is split into 30-byte chunks, each
placed on the curve as a point M. With a fresh random k per chunk:

    C1 = k·G        C2 = M + k·Q        (encrypt with public key Q)
    M  = C2 − d·C1                      (decrypt with private key d)

ECIES was not used because it encrypts the text itself with a symmetric cipher.

**Written by us:** RSA, OAEP, P-256 arithmetic, ElGamal, SHA-256, SHA-1, HMAC, PBKDF2, TOTP,
Miller-Rabin, modular power and inverse.
**From .NET:** `BigInteger` for large-number arithmetic, `RandomNumberGenerator` for random
bytes, and the JWT library, which signs login tokens (HMAC-SHA256) but encrypts nothing.

## Automatic encryption

`AppDbContext.ConfigureSecurity` lists every encrypted column. Entity Framework calls
`FieldCipher` on each save and load, so services work with normal text.

    Stored value:  enc$ECC$2$<base64>      algorithm $ key version $ ciphertext

Text copied out of posts (activity log, notifications, reports, project titles, AI results,
search vectors) is encrypted too. Otherwise those tables would leak what `Ideas` hides.

**Finding an account at login.** Encryption is random, so the same e-mail never encrypts the
same way twice and cannot be searched. `EmailIndex` holds a keyed HMAC of the address instead.

**Searching.** SQL cannot search ciphertext, so matching runs in the server after decryption.
Decrypted values are cached in memory. The first page after a restart is slower.

## Two-step login

1. `POST /api/auth/login` checks the password and returns a challenge token, **not** a JWT.
2. `POST /api/auth/2fa/verify` checks the code. This is the only place a JWT is issued.

A challenge lasts 5 minutes and works once. Five wrong codes lock the step for 15 minutes.
A code cannot be reused. Accounts created before this feature set up an authenticator at
their next login.

## Key management

- **Generation:** first run creates an RSA pair, an ECC pair and an HMAC key.
- **Storage:** private keys are RSA-encrypted in the `CryptoKeys` table. The master key that
  opens them is the file `backend/keys/master.key`, outside the database.
- **Distribution:** `GET /api/keys/public` returns public keys. Private keys never leave the server.
- **Rotation:** Admin → Keys → Rotate creates a new version and re-encrypts existing rows.
  The old version is kept, so older backups stay readable.

## Limits

- Communities, challenges, tasks, milestones, mentorship and investment messages, and uploaded
  files are not encrypted. User roles, counters and dates stay readable because SQL filters
  and sorts by them.
- HMAC integrity tags on stored rows (requirement 8) are not implemented yet. ElGamal alone
  does not reliably detect deliberate changes to ciphertext.
- The master key and the HMAC lookup key have no rotation command.
- AI features send idea and profile text to Gemini or Groq in readable form.
- PostgreSQL may keep old plaintext on disk after the first upgrade. Run `VACUUM FULL;` once,
  and delete old plaintext backups.
- These ciphers were written for a course. A production system should use a reviewed library.
