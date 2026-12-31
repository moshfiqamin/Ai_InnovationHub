# Security design (CSE447)

How the twelve project requirements are implemented, and where to find the code.
All cryptography is in `backend/Security/`.

| # | Requirement | Implementation | Main files |
|---|-------------|----------------|------------|
| 1 | Login and registration | Password, then a second factor, then a server-side session | `Controllers/AuthController.cs` |
| 2 | User information encrypted | RSA-2048 on name, e-mail, phone and all profile text | `RsaCipher.cs`, `AppDbContext.cs` |
| 3 | Passwords hashed and salted | PBKDF2-HMAC-SHA256, 100,000 rounds, 16-byte random salt | `Hashing.cs`, `Services/PasswordHasher.cs` |
| 4 | Two-step authentication | 6-digit authenticator-app codes (TOTP, RFC 6238) | `Totp.cs`, `Services/TwoFactorService.cs` |
| 5 | Key management | Generation, storage, distribution, rotation | `KeyManager.cs`, `Controllers/KeysController.cs` |
| 6 | Posts and profiles encrypted | ECC on ideas, posts, comments; RSA on profiles | `EccCipher.cs`, `FieldCipher.cs` |
| 7 | All critical data encrypted | One catalogue lists every protected column; uploads are encrypted on disk | `CriticalData.cs` |
| 8 | MAC integrity check | HMAC-SHA256 on every field, row and file, verified before use | `IntegrityMac.cs` |
| 9 | Asymmetric encryption only | The server scans its own compiled code and refuses to start if it uses a symmetric cipher or a built-in crypto library | `AsymmetricOnlyPolicy.cs` |
| 10 | At least two asymmetric algorithms | RSA for user information and files, ECC for posts and messages | `AlgorithmPolicy.cs` |
| 11 | Role-based access control | One role-to-permission table, denied by default | `AccessControl.cs` |
| 12 | Secure sessions | Random token in an HttpOnly cookie, bound to the browser, revocable, with CSRF protection | `SessionManager.cs` |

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
**From .NET:** `BigInteger` for large-number arithmetic and `RandomNumberGenerator` for random
bytes. Nothing else.

## Automatic encryption

`CriticalData.Catalogue` lists every encrypted column. Entity Framework calls
`FieldCipher` on each save and load, so services work with normal text.

    Stored value:  enc$ECC$2$<base64>$<base64>      algorithm $ key version $ ciphertext $ HMAC tag

Text copied out of posts (activity log, notifications, reports, project titles, AI results,
search vectors) is encrypted too. Otherwise those tables would leak what `Ideas` hides.

**Finding an account at login.** Encryption is random, so the same e-mail never encrypts the
same way twice and cannot be searched. `EmailIndex` holds a keyed HMAC of the address instead.
Community names use the same method to stay unique.

**Existing data.** At startup, rows saved by an older version are encrypted and tagged once.

**Uploads** are limited to 2 MB, because pure RSA is slow.

## Integrity (HMAC)

- **Field tag:** covers the table, column, algorithm, key version and ciphertext. It is checked
  before decryption, so an edited or moved value is never decrypted.
- **Row tag:** covers the row id and all its protected columns, including unencrypted ones such as
  `Role`, `Status` and owner ids. Copying a value from another row, or making yourself an
  administrator with SQL, breaks it.
- **File tag:** covers the whole encrypted file.

A failed check returns HTTP 409, uses none of the data and writes an `INTEGRITY:` line to the log.
Admin → Security → **Check all data** verifies everything at once.

## Roles

| Role | Extra permissions |
|------|-------------------|
| Admin | Users, sessions, keys, integrity check, statistics, moderation, challenges |
| Moderator | Moderate reported content |
| Organization | Create challenges |
| Judge | Judge challenges |
| All others | Own content only |

The role is read from the database on every request and is covered by the row tag. Changing a
role ends that user's sessions.

## Sessions

| Threat | Protection |
|--------|------------|
| Script steals the token | HttpOnly cookie, nothing in browser storage |
| Token read on the network | Secure cookie, never in a URL |
| Database stolen | Only an HMAC of the token is stored |
| Session fixation | New random 256-bit token after each login |
| Cookie copied to another browser | Bound to the User-Agent; a mismatch ends the session |
| Cross-site request | SameSite=Strict plus an `X-CSRF-Token` header |
| Forgotten session | Ends after 20 idle minutes, and after 8 hours in any case |
| Lost device | End sessions from your profile, or Admin → Users → Sign out |

**Searching.** SQL cannot search ciphertext, so matching runs in the server after decryption.
Decrypted values are cached in memory. The first page after a restart is slower.

## Two-step login

1. `POST /api/auth/login` checks the password and returns a challenge token, **not** a session.
2. `POST /api/auth/2fa/verify` checks the code. This is the only place a session starts.

A challenge lasts 5 minutes and works once. Five wrong codes lock the step for 15 minutes.
A code cannot be reused. Accounts created before this feature set up an authenticator at
their next login.

## Key management

- **Generation:** first run creates two RSA pairs (user data, files), an ECC pair and three HMAC
  keys (lookup, integrity, sessions).
- **Storage:** private keys are RSA-encrypted in the `CryptoKeys` table. The master key that
  opens them is the file `backend/keys/master.key`, outside the database.
- **Distribution:** `GET /api/keys/public` returns public keys. Private keys never leave the server.
- **Rotation:** Admin → Keys → Rotate creates a new version and re-encrypts existing rows.
  The old version is kept, so older backups stay readable.

## Limits

- Counters, dates and ids are readable because SQL filters and sorts by them. Counters and dates
  are not covered by the integrity tag.
- An integrity tag detects changes. It does not detect a deleted row, or a row replaced by an
  older valid copy of itself.
- If one row on a page was modified, the whole page is refused until the row is repaired.
- User-Agent binding stops simple cookie theft. An attacker who copies the User-Agent too is
  stopped only by HttpOnly, Secure, SameSite and expiry.
- The `Secure` cookie works on `http://localhost` in Chrome. Safari may refuse it. Any other
  address needs HTTPS.
- The master key and the HMAC keys have no rotation command.
- AI features send idea and profile text to Gemini or Groq in readable form.
- PostgreSQL may keep old plaintext on disk after the first upgrade. Run `VACUUM FULL;` once,
  and delete old plaintext backups.
- These ciphers were written for a course. A production system should use a reviewed library.
