# IdeaVault documentation: the 12 security features

CSE447 Lab Project. This guide follows the order of the requirements. For each feature it gives what to say, the steps to show it, the code it runs and a command that proves it. The design decisions are explained in [SECURITY.md](SECURITY.md).

## Checklist

All 12 requirements are implemented.

| | Requirement | Main code |
|---|---|---|
| ✅ | [1. Login and registration](#1-login-and-registration) | [AuthController.cs](backend/Controllers/AuthController.cs) |
| ✅ | [2. User information encrypted](#2-user-information-encrypted) | [RsaCipher.cs](backend/Security/RsaCipher.cs), [FieldCipher.cs](backend/Security/FieldCipher.cs) |
| ✅ | [3. Passwords hashed and salted](#3-passwords-hashed-and-salted) | [PasswordHasher.cs](backend/Services/PasswordHasher.cs), [Hashing.cs](backend/Security/Hashing.cs) |
| ✅ | [4. Two-step authentication](#4-two-step-authentication) | [TwoFactorService.cs](backend/Services/TwoFactorService.cs), [Totp.cs](backend/Security/Totp.cs) |
| ✅ | [5. Key management module](#5-key-management-module) | [KeyManager.cs](backend/Security/KeyManager.cs) |
| ✅ | [6. Posts and profiles encrypted](#6-posts-and-profiles-encrypted) | [EccCipher.cs](backend/Security/EccCipher.cs), [FieldCipher.cs](backend/Security/FieldCipher.cs) |
| ✅ | [7. All critical data encrypted](#7-all-critical-data-encrypted) | [CriticalData.cs](backend/Security/CriticalData.cs) |
| ✅ | [8. Integrity checks with HMAC](#8-integrity-checks-with-hmac) | [IntegrityMac.cs](backend/Security/IntegrityMac.cs) |
| ✅ | [9. Asymmetric encryption only](#9-asymmetric-encryption-only) | [AsymmetricOnlyPolicy.cs](backend/Security/AsymmetricOnlyPolicy.cs) |
| ✅ | [10. Two asymmetric algorithms](#10-two-asymmetric-algorithms) | [AlgorithmPolicy.cs](backend/Security/AlgorithmPolicy.cs) |
| ✅ | [11. Role-based access control](#11-role-based-access-control) | [AccessControl.cs](backend/Security/AccessControl.cs) |
| ✅ | [12. Secure session management](#12-secure-session-management) | [SessionManager.cs](backend/Security/SessionManager.cs) |

**What was tested**

- The automatic test script finished on 31 December 2026 with 205 checks passed and none failed. Its five warnings are about missing AI keys, which are outside the 12 requirements.
- The features were also checked by hand in Chrome: two-step login, encrypted posts and files, key rotation, tamper detection, roles and remote sign-out.
- Not tested: a real phone, Safari, and live AI answers.

## Navigation workflow

```mermaid
flowchart TD
  H["Home page"] -->|Get Started| R["Register"] -->|password set| Q["Scan QR and enter code"] -->|code correct| D["Dashboard"]
  H -->|Login| L["Login"] -->|password ok| C["Enter code"] -->|code correct| D
  D --> FE["Feed: submit and edit an idea<br/>features 2, 6"]
  D --> PR["Projects: upload a file<br/>feature 7"]
  D --> CO["Community: write a post<br/>features 7, 8"]
  D --> ME["Your profile: edit, signed-in browsers<br/>features 6, 12"]
  D -->|administrators only| AD["Admin: Users, Keys, Security<br/>features 5, 8 to 11"]
```

## What happens when a post is saved

```mermaid
flowchart LR
  A["IdeaNew.jsx"] --> B["api.js<br/>CSRF token"] --> S["SessionManager<br/>who is it?"] --> P["AccessControl<br/>allowed?"] --> K["IdeasController"] --> V["IdeaService"] --> X["AppDbContext"] --> F["FieldCipher"] --> G["AlgorithmPolicy"]
  G -->|users, files| RS["RSA"]
  G -->|posts, messages| EC["ECC ElGamal"]
  RS --> M["IntegrityMac<br/>HMAC tags"]
  EC --> M --> DB[("PostgreSQL<br/>ciphertext and tags")]
  KM["KeyManager"] -.->|keys| G
  MK["Master key file<br/>outside the database"] -.->|unlocks| KM
```

Reading works the other way round: the tag is checked first, then the value is decrypted.

## Before you present

Commands start in the project folder.

1. Start the backend.

   ```bash
   cd backend && dotnet run --launch-profile http
   ```

   Now listening on: http://localhost:5099

2. In a second terminal, start the website.

   ```bash
   cd frontend && npm run dev
   ```

   Then open http://localhost:5173 in Chrome

3. Register two accounts, a member and an administrator, each with your own authenticator app.
   Use a separate Chrome profile for each, so both stay signed in

4. Make one of them an administrator, then sign in again.

   ```bash
   cd backend && dotnet run --no-build --launch-profile http -- make-admin YOUR_EMAIL
   ```

   YOUR_EMAIL is now an Admin and must sign in again.

5. As the member, publish one idea, create one community and upload one small file.
   The database queries then have something to show

6. Keep a third terminal open in the project folder for the database commands.
   Commands use the database ideavault_review

## 1. Login and registration

> The system must include Login and Registration modules for secure user authentication and account management.

A visitor can create an account or sign in. The password is only the first step: the server answers with a temporary challenge, not with access. Both failure cases give the same message, so nobody can find out which e-mails are registered.

**Show it in the browser**

1. Open http://localhost:5173 and click Get Started.
2. Fill in name, e-mail, phone and password, choose a role, then click Create Account.
3. Point out that the QR page appears, not the dashboard.
4. Log out later, open Login and enter a wrong password. The message is "Invalid email or password."

**Prove it**

Register the same e-mail twice.

Expect: "An account with this email already exists."

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`handleSubmit`](frontend/src/pages/Register.jsx#L70) | Checks the form in the browser, then calls register() from the shared auth context. |
| 2 | [`register`](frontend/src/context/AuthContext.jsx#L41) | Sends the form to POST /api/auth/register and returns the two-step challenge. |
| 3 | [`AuthController.Register`](backend/Controllers/AuthController.cs#L54) | Validates the input, rejects a duplicate e-mail, limits the role, hashes the password and creates the user. |
| 4 | [`FieldCipher.EmailIndex`](backend/Security/FieldCipher.cs#L101) | Makes a keyed fingerprint of the e-mail. The e-mail itself is encrypted, so this is how the server finds an account. |
| 5 | [`AuthController.Login`](backend/Controllers/AuthController.cs#L122) | Finds the account by fingerprint, checks the password and starts step two. One message covers both kinds of failure. |
| 6 | [`TwoFactorService.StartAsync`](backend/Services/TwoFactorService.cs#L38) | Saves a five-minute challenge and returns its token. Feature 4 continues from here. |

Supporting functions:

- [`login`](frontend/src/context/AuthContext.jsx#L50): Browser side of step one: posts e-mail and password.
- [`ProtectedRoute`](frontend/src/components/ProtectedRoute.jsx#L11): Sends a visitor without a session to the login page.
- [`AuthController.ToDto`](backend/Controllers/AuthController.cs#L202): Copies only safe fields, so the password hash never leaves the server.

**How we built it.** The original project already had sign-up and sign-in pages. We kept the pages and routes, and changed what happens behind them: the login endpoint no longer grants access.

**How it fits the existing project.** Every page of the existing hub (Feed, Projects, Community and the rest) sits behind ProtectedRoute, so all of them depend on this feature.

**Questions you may get**

- *Why is the message the same for a wrong e-mail and a wrong password?* Otherwise an attacker could test which e-mail addresses have accounts.
- *Can someone register as Admin?* No. The server accepts only the self-service roles. Anything else becomes Innovator.

## 2. User information encrypted

> During registration, all user information (e.g., username, email, contact info) must be encrypted before storage and decrypted upon retrieval.

Name, e-mail, phone and all profile text are encrypted with our own RSA-2048 before they reach the database. The owner still sees normal text, because the server decrypts on retrieval.

**Show it in the browser**

1. Click your name in the top bar to open your profile. Name and e-mail are readable.
2. Run the query below in a terminal. The same fields start with enc$RSA$.

**Prove it**

Show the stored columns.

```bash
psql -d ideavault_review -c 'select left("FullName",36) as name, left("Email",36) as email, left("Phone",36) as phone from "Users"'
```

Expect: Every filled value starts with enc$RSA$

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`AppDbContext.ConfigureSecurity`](backend/Data/AppDbContext.cs#L371) | Attaches an encrypting converter to every protected column, once, when the server starts. |
| 2 | [`EncryptedConverter`](backend/Security/FieldCipher.cs#L118) | Entity Framework calls this on each save (encrypt) and each load (decrypt). Services cannot forget to encrypt. |
| 3 | [`FieldCipher.Encrypt`](backend/Security/FieldCipher.cs#L43) | Picks the newest key, encrypts, adds an integrity tag and builds the stored text. |
| 4 | [`RsaCipher.Encrypt`](backend/Security/RsaCipher.cs#L84) | Cuts the text into 190-byte blocks and computes c = m^e mod n for each. |
| 5 | [`RsaCipher.PadOaep`](backend/Security/RsaCipher.cs#L126) | Adds random padding, so the same name encrypts differently every time. |
| 6 | [`NumberTheory.ModPow`](backend/Security/NumberTheory.cs#L19) | Raises a large number to a power, modulo n, by square-and-multiply. It is the core step of RSA. |
| 7 | [`FieldCipher.Decrypt`](backend/Security/FieldCipher.cs#L58) | On retrieval: checks the integrity tag first, then decrypts. |
| 8 | [`RsaCipher.Decrypt`](backend/Security/RsaCipher.cs#L99) | Computes m = c^d mod n for each block and removes the padding. |

Supporting functions:

- [`RsaCipher.GenerateKey`](backend/Security/RsaCipher.cs#L68): Makes two 1024-bit primes and derives n, e and d.
- [`RsaCipher.PrivateOperation`](backend/Security/RsaCipher.cs#L116): Decrypts modulo p and q separately and combines the results (Chinese Remainder Theorem). Same answer, less work.
- [`RsaCipher.UnpadOaep`](backend/Security/RsaCipher.cs#L143): Reverses the padding and rejects a wrong key or altered data.
- [`NumberTheory.RandomPrime`](backend/Security/NumberTheory.cs#L77): Draws random odd numbers until one is prime.
- [`NumberTheory.IsProbablePrime`](backend/Security/NumberTheory.cs#L96): Miller-Rabin primality test with 40 rounds.
- [`NumberTheory.ModInverse`](backend/Security/NumberTheory.cs#L49): Extended Euclid. Finds d, the inverse of e.

**How we built it.** RSA is written from scratch. The only .NET pieces are BigInteger, for arithmetic on large numbers, and the random number generator.

**How it fits the existing project.** The existing ProfileService and AuthController did not need encryption calls. They work with plain text, and the converter sits between them and PostgreSQL.

**Questions you may get**

- *Why does the same e-mail give different ciphertext each time?* OAEP adds 32 random bytes to every block. Equal values cannot be spotted in a stolen database.
- *How do you find a user if the e-mail is encrypted?* By an HMAC fingerprint of the address (EmailIndex). It can be matched but not reversed.

## 3. Passwords hashed and salted

> Passwords must be hashed and salted before storage.

We never store a password, not even encrypted. We store the result of a slow one-way function together with a random salt. Two people with the same password get completely different values.

**Show it in the browser**

1. Register two accounts with the same password.
2. Run the query below. Hash and salt are different on each row.

**Prove it**

Show hash and salt.

```bash
psql -d ideavault_review -c 'select left("PasswordHash",24) as hash, "PasswordSalt" as salt from "Users"'
```

Expect: Different values on every row

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`PasswordHasher.HashPassword`](backend/Services/PasswordHasher.cs#L24) | Creates a random 16-byte salt and derives the hash from password and salt. |
| 2 | [`Pbkdf2.Derive`](backend/Security/Hashing.cs#L189) | Repeats HMAC 100,000 times, so each password guess is expensive. |
| 3 | [`Hmac.Pads`](backend/Security/Hashing.cs#L160) | Prepares the inner and outer key pads that HMAC needs. |
| 4 | [`Sha256.Compress`](backend/Security/Hashing.cs#L61) | The SHA-256 mixing function: 64 rounds on one 64-byte block. |
| 5 | [`PasswordHasher.VerifyPassword`](backend/Services/PasswordHasher.cs#L35) | At login: repeats the calculation with the stored salt and compares. |
| 6 | [`Hmac.AreEqual`](backend/Security/Hashing.cs#L176) | Compares in constant time, so timing does not reveal how much matched. |

Supporting functions:

- [`Sha256.Hash`](backend/Security/Hashing.cs#L37): Hashes any message: pad, then compress block by block.
- [`MerkleDamgard.Pad`](backend/Security/Hashing.cs#L130): The padding rule shared by SHA-1 and SHA-256.

**How we built it.** SHA-256, HMAC and PBKDF2 are all written from scratch in Hashing.cs and follow the published standards.

**How it fits the existing project.** PasswordHasher existed in the original project with the built-in PBKDF2. We replaced the inside with our own code. The output format is the same, so older accounts still work.

**Questions you may get**

- *Why a salt?* Without it, equal passwords have equal hashes, and attackers can use precomputed tables.
- *Why not encrypt passwords with RSA?* Encryption can be reversed with the key. A hash cannot be reversed at all.

## 4. Two-step authentication

> A verification function must enforce two-step authentication, validating both primary credentials and a second factor before granting access.

After the password, the user enters a six-digit code from an authenticator app. The phone and the server share a secret and both calculate the code from the current time. Access starts only when both steps succeed.

**Show it in the browser**

1. On the QR page after registration, type 000000. The code is rejected.
2. Scan the QR code with Google Authenticator and enter the real code. The dashboard opens.
3. Log out and sign in again. Only the code is asked for; the QR code is never shown again.

**Prove it**

Enter five wrong codes in a row.

Expect: The next try says to wait 15 minutes

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`TwoFactorService.StartAsync`](backend/Services/TwoFactorService.cs#L38) | Creates the secret for a new account and a challenge that lives five minutes. |
| 2 | [`Totp.SetupUri`](backend/Security/Totp.cs#L23) | Builds the link inside the QR code. The QR picture is drawn in the browser. |
| 3 | [`handleSubmit`](frontend/src/components/TwoFactorStep.jsx#L30) | Sends the challenge token and the six digits. |
| 4 | [`AuthController.VerifyCode`](backend/Controllers/AuthController.cs#L145) | The only place in the application that starts a session. |
| 5 | [`TwoFactorService.VerifyAsync`](backend/Services/TwoFactorService.cs#L62) | The verification function: counts the attempt, checks the code, blocks reuse, then uses up the challenge. |
| 6 | [`Totp.Verify`](backend/Security/Totp.cs#L31) | Accepts the current 30-second step and one step either side, for clocks that are slightly off. |
| 7 | [`Totp.CodeFor`](backend/Security/Totp.cs#L41) | Calculates HMAC-SHA1 of the time step and shortens it to six digits. |

Supporting functions:

- [`Totp.NewSecret`](backend/Security/Totp.cs#L20): A random 160-bit secret in base32.
- [`Sha1.Hash`](backend/Security/Hashing.cs#L92): SHA-1 from scratch. Used only here, because authenticator apps require it.

**How we built it.** We implemented the public TOTP standard (RFC 6238), so any normal authenticator app works. The shared secret is stored RSA-encrypted.

**How it fits the existing project.** This step was inserted between the existing login page and the dashboard. TwoFactorStep.jsx is shared by the Login and Register pages.

**Questions you may get**

- *Is SHA-1 safe here?* Yes, for this use. TOTP relies on HMAC, which is not affected by the known SHA-1 collision attacks, and each code lives for seconds.
- *Can a code be used twice?* No. The server remembers the last time step it accepted and wants a newer one.

## 5. Key management module

> A Key Management Module must handle key generation, distribution, storage, and rotation.

One class handles the whole life of a key. It generates keys, stores them encrypted under a master key, hands the right version to the ciphers, and can rotate a key without losing old data.

**Show it in the browser**

1. Sign in as administrator and open Admin, then the Keys tab.
2. Show the RSA, ECC and HMAC keys with their versions.
3. Click Rotate on "Posts and comments" and confirm. A new version is ACTIVE and the old one RETIRED.
4. Open the Feed. Older posts still open.

**Prove it**

Show that private keys are stored encrypted.

```bash
psql -d ideavault_review -c 'select "Purpose","Algorithm","Version","Status",left("WrappedPrivateKey",24) as wrapped from "CryptoKeys" order by 1,3'
```

Expect: One row per version, with an unreadable wrapped key

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`KeyManager.InitializeAsync`](backend/Security/KeyManager.cs#L80) | At startup: loads every key and creates any that are missing. |
| 2 | [`KeyManager.LoadMasterKey`](backend/Security/KeyManager.cs#L188) | Storage: reads the master key file, which is outside the database and readable by its owner only. |
| 3 | [`KeyManager.Generate`](backend/Security/KeyManager.cs#L134) | Generation: makes an RSA, ECC or HMAC key and encrypts its private half with the master key. |
| 4 | [`KeyManager.Unwrap`](backend/Security/KeyManager.cs#L157) | Unlocks a stored key in memory and checks that nobody changed the row. |
| 5 | [`KeyManager.Current`](backend/Security/KeyManager.cs#L68) | Distribution inside the server: the newest version, for new data. |
| 6 | [`KeysController.PublicKeys`](backend/Controllers/KeysController.cs#L24) | Distribution outside the server: public keys only. |
| 7 | [`KeysController.Rotate`](backend/Controllers/KeysController.cs#L39) | Rotation: creates the next version, then re-encrypts. |
| 8 | [`KeyManager.CreateNextVersionAsync`](backend/Security/KeyManager.cs#L108) | Marks the old key Retired and adds the new Active one in one transaction. |
| 9 | [`EncryptedDataMaintenance.UpdateRowAsync`](backend/Security/EncryptedDataMaintenance.cs#L57) | Decrypts a row with the old key and encrypts it with the new one, only if its integrity tag is right. |

Supporting functions:

- [`KeyManager.Get`](backend/Security/KeyManager.cs#L71): Returns an older version, so older data stays readable.
- [`rotate`](frontend/src/components/KeyManagement.jsx#L32): The Rotate button.

**How we built it.** Each stored value contains its key version, for example enc$ECC$2$… That number tells the server which key to use.

**How it fits the existing project.** The Keys tab was added to the existing Admin page. The rest of the hub never touches a key.

**Questions you may get**

- *What happens if the database is stolen?* The thief gets wrapped keys. The master key that opens them is in a separate file.
- *Why keep retired keys?* So backups made before the rotation stay readable. New data never uses them.

## 6. Posts and profiles encrypted

> Users must be able to create, view, and edit posts and view or update profiles, with all data automatically encrypted before storage and decrypted on retrieval.

Posts use a second algorithm, elliptic-curve ElGamal. The text itself is placed on the curve as points. Creating, viewing and editing look normal to the user, and the database only ever sees ciphertext.

**Show it in the browser**

1. Open Feed, click Submit an idea, fill it in and publish.
2. Click Edit, change the title and save. The new title shows.
3. Click your name, then Edit profile, change the bio and save. Reload the page; it is still there.
4. Run the query below. The post starts with enc$ECC$.

**Prove it**

Show a stored post.

```bash
psql -d ideavault_review -c 'select left("Title",44) as title, left("Problem",44) as problem from "Ideas"'
```

Expect: Both columns start with enc$ECC$

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`submit`](frontend/src/pages/IdeaNew.jsx#L76) | Sends the form to POST /api/ideas. |
| 2 | [`IdeasController.Create`](backend/Controllers/IdeasController.cs#L51) | Receives the request and takes the author id from the session, never from the form. |
| 3 | [`IdeaService.CreateAsync`](backend/Services/IdeaService.cs#L48) | Existing project code. It sets normal text and calls SaveChanges. |
| 4 | [`AppDbContext.SaveChangesAsync`](backend/Data/AppDbContext.cs#L37) | Encrypts through the converter, then writes the integrity tag in the same transaction. |
| 5 | [`EccCipher.Encrypt`](backend/Security/EccCipher.cs#L159) | For every 30 bytes: C1 = k·G and C2 = M + k·Q, with a fresh random k. |
| 6 | [`EccCipher.Encode`](backend/Security/EccCipher.cs#L211) | Turns 30 bytes of text into a point M on the curve. |
| 7 | [`P256.Multiply`](backend/Security/EccCipher.cs#L83) | Multiplies a point by a number, by double-and-add. |
| 8 | [`EccCipher.Decrypt`](backend/Security/EccCipher.cs#L187) | On viewing: M = C2 − d·C1, then back to text. |
| 9 | [`IdeaService.UpdateAsync`](backend/Services/IdeaService.cs#L90) | Editing: only the author may change a post. Saving encrypts it again. |
| 10 | [`ProfileService.UpdateAsync`](backend/Services/ProfileService.cs#L80) | Profile editing. These columns use RSA, like the rest of the user information. |

Supporting functions:

- [`P256.TrySqrt`](backend/Security/EccCipher.cs#L72): Finds y for a given x, if the point exists.
- [`P256.IsOnCurve`](backend/Security/EccCipher.cs#L68): Rejects points that are not on the curve.
- [`EccCipher.Decode`](backend/Security/EccCipher.cs#L224): Reads the 30 bytes back out of a point.
- [`ProfileService.GetAsync`](backend/Services/ProfileService.cs#L30): Shows a profile. The e-mail is included only for its owner.

**How we built it.** ECIES, the usual elliptic-curve scheme, encrypts text with AES. That is symmetric and not allowed, so we used ElGamal directly on the curve.

**How it fits the existing project.** IdeaService, CommunityService and ProfileService are the original services. Encryption is added underneath them, so their logic stayed the same.

**Questions you may get**

- *Why must k be new every time?* If k repeats, two ciphertexts can be subtracted and reveal the difference between the messages.
- *How does search work on encrypted posts?* The server decrypts first and searches in memory. SQL only sees ciphertext.

## 7. All critical data encrypted

> All critical data (user information, posts, keys, etc.) must be stored in encrypted form to prevent plaintext access even if the database is compromised.

Features 2 and 6 covered users and posts. Here we closed every remaining gap: communities, tasks, messages, notifications, investment amounts and uploaded files. One catalogue in the code lists everything that is protected.

**Show it in the browser**

1. Open Admin, then the Security tab, and scroll to Protected data. It lists every table and column.
2. Open Projects, create a project, open it, then Files. Upload a small text file.
3. Download it. The content is the original.
4. Run the command below. The file on disk is unreadable.

**Prove it**

Look at an uploaded file on disk.

```bash
head -c 64 backend/uploads/* | xxd | head
```

Expect: It starts with IVF1, followed by unreadable bytes

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`CriticalData.Catalogue`](backend/Security/CriticalData.cs#L30) | The single list of protected data: which columns are encrypted, which are sealed by the MAC, and with which key. |
| 2 | [`AppDbContext.ConfigureSecurity`](backend/Data/AppDbContext.cs#L371) | Reads the catalogue and connects encryption to each listed column. |
| 3 | [`EncryptedDataMaintenance.PrepareAsync`](backend/Security/EncryptedDataMaintenance.cs#L27) | At startup: encrypts rows that were saved before the column was on the list. |
| 4 | [`ProjectsController.UploadFile`](backend/Controllers/ProjectsController.cs#L162) | Existing upload endpoint. It now hands the bytes to FileVault. |
| 5 | [`FileVault.WriteAsync`](backend/Security/CriticalData.cs#L123) | Encrypts the file with RSA, adds an HMAC tag and writes it to disk. |
| 6 | [`FileVault.ReadAsync`](backend/Security/CriticalData.cs#L141) | On download: checks the tag, then decrypts in memory. |

Supporting functions:

- [`CriticalData.Find`](backend/Security/CriticalData.cs#L93): Looks up whether a table is protected.
- [`FileVault.BringUpToDateAsync`](backend/Security/CriticalData.cs#L154): Encrypts older files and re-encrypts after a key rotation.
- [`EncryptedDecimalConverter`](backend/Security/FieldCipher.cs#L122): Encrypts numbers, such as an investment amount.

**How we built it.** To protect another column, a developer adds its name to the catalogue and creates a migration. Existing rows are converted at the next start.

**How it fits the existing project.** It covers 18 tables of the existing hub plus the two login tables, from Challenges to Mentorship. Dates, counters and ids stay readable because the database sorts and filters by them.

**Questions you may get**

- *Why is the upload limit 2 MB?* Pure RSA is slow. Real systems encrypt files with AES, which this project does not allow.
- *Is anything left in plain text?* Ids, dates, counters, statuses and roles, because SQL filters by them. Roles, statuses and owner ids are protected against changes by feature 8.

## 8. Integrity checks with HMAC

> Message Authentication Codes (MAC) such as CBC-MAC or HMAC must verify data integrity and detect unauthorized modifications.

Encryption hides data, but it does not stop someone from changing it. Every value, every row and every file therefore carries an HMAC tag. If anyone edits the database directly, the application notices and refuses to use the data.

**Show it in the browser**

1. Open Admin, then Security, and click Check all data. The result is "No changes found."
2. Run the tamper command below. It changes data behind the application's back.
3. Click Check all data again. The changed row is named.
4. Open Community. The page refuses to show the data.
5. Run the same command again. It reverses the change, and everything works.

**Prove it**

Change data behind the application's back. Run it a second time to undo it.

```bash
psql -d ideavault_review -c 'update "Communities" set "IntegrityTag" = reverse("IntegrityTag")'
```

Expect: The scan names the row, and Community says the data failed its integrity check

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`IntegrityMac.FieldTag`](backend/Security/IntegrityMac.cs#L51) | Tag over column name, algorithm, key version and ciphertext. |
| 2 | [`IntegrityMac.RowTag`](backend/Security/IntegrityMac.cs#L54) | Tag over the row id and all protected columns, including Role and owner ids. |
| 3 | [`Hmac.Compute`](backend/Security/Hashing.cs#L153) | Our HMAC: H((key ⊕ opad) ‖ H((key ⊕ ipad) ‖ message)). |
| 4 | [`RowIntegrity.SealAsync`](backend/Security/IntegrityMac.cs#L122) | After a save: writes the new tag in the same transaction. |
| 5 | [`FieldCipher.Decrypt`](backend/Security/FieldCipher.cs#L58) | Checks the field tag before decrypting anything. |
| 6 | [`ReadRecorder`](backend/Security/IntegrityMac.cs#L226) | Remembers every row a request loads. |
| 7 | [`IntegrityFilter`](backend/Security/IntegrityMac.cs#L239) | Before the response is sent: verifies the row tags of all those rows. |
| 8 | [`RowIntegrity.VerifyReadsAsync`](backend/Security/IntegrityMac.cs#L106) | Recalculates each tag and throws IntegrityException on a mismatch. The user gets HTTP 409. |

Supporting functions:

- [`RowIntegrity.ScanAsync`](backend/Security/IntegrityMac.cs#L142): Checks the whole database for the Check all data button.
- [`IntegrityMac.Encode`](backend/Security/IntegrityMac.cs#L69): Puts a length before each part, so ("ab","c") and ("a","bc") give different tags.
- [`SecurityController.Scan`](backend/Controllers/SecurityController.cs#L31): The endpoint behind the button.
- [`IntegrityMac.FileTag`](backend/Security/IntegrityMac.cs#L57): Tag over a whole uploaded file and its name.

**How we built it.** We use encrypt-then-MAC: the tag covers the ciphertext and is checked first. The MAC key is stored wrapped by the master key, so an attacker with the database cannot make a valid tag.

**How it fits the existing project.** The checks hook into Entity Framework and the request pipeline. All existing pages are covered without changing them.

**Questions you may get**

- *What if an attacker sets Role to Admin with SQL?* Role is part of the row tag. The tag no longer matches, so the account's requests are refused.
- *What is not detected?* A deleted row, or a row replaced by an older valid copy of itself.

## 9. Asymmetric encryption only

> The system must exclusively use asymmetric encryption algorithms (e.g., RSA and ECC); symmetric encryption is not allowed.

We did not only avoid AES, we made the server enforce it. At every start it reads its own compiled code. If it finds AES or any built-in cryptography class, it refuses to start.

**Show it in the browser**

1. Show the backend terminal: the server is running, so the check passed.
2. Open AsymmetricOnlyPolicy.cs and show the forbidden list.
3. Open Admin, then Security. Under Algorithms, only RSA and ECC encrypt. HMAC only authenticates.

**Prove it**

Show which cryptography classes the project imports.

```bash
grep -rn 'System.Security.Cryptography' backend --include='*.cs' | grep -v '/obj/' | head -20
```

Expect: The files import the namespace only for RandomNumberGenerator and CryptographicException

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`Program.cs startup rules`](backend/Program.cs#L118) | Runs the checks before the server accepts any request. |
| 2 | [`AsymmetricOnlyPolicy.VerifyAssignments`](backend/Security/AsymmetricOnlyPolicy.cs#L37) | Check one: every encryption key must be RSA or ECC. |
| 3 | [`AsymmetricOnlyPolicy.VerifyCode`](backend/Security/AsymmetricOnlyPolicy.cs#L45) | Check two: stops the server if forbidden types are found. |
| 4 | [`AsymmetricOnlyPolicy.FindForbiddenTypes`](backend/Security/AsymmetricOnlyPolicy.cs#L53) | Opens the compiled program and lists every class it refers to. |
| 5 | [`AsymmetricOnlyPolicy.IsForbidden`](backend/Security/AsymmetricOnlyPolicy.cs#L67) | Allows only the random number generator and one exception type. |

Supporting functions:

- [`ForbiddenNamespaces`](backend/Security/AsymmetricOnlyPolicy.cs#L28): The forbidden list: .NET cryptography, JWT libraries, BouncyCastle and others.

**How we built it.** The original project signed logins with a JWT library, which uses symmetric key classes. This check found it, and feature 12 replaced it.

**How it fits the existing project.** It guards the whole backend. If a future change to any existing module adds AES, the server will not start.

**Questions you may get**

- *Is HMAC not symmetric?* It uses one shared key, but it does not encrypt. It is a MAC, which feature 8 requires.
- *Does it check HTTPS inside the web server?* No. It checks our own code, not the internals of the framework.

## 10. Two asymmetric algorithms

> The system must implement at least two different asymmetric encryption algorithms. A single algorithm cannot be used for all encryption operations.

RSA protects people: user information and uploaded files. Elliptic curves protect content: posts, comments, projects and messages. One table in the code decides this, and the server checks that both are really in use.

**Show it in the browser**

1. Open Admin, then Security, and show the Algorithms list.
2. Open the Keys tab: User information is RSA, Posts and comments is ECC.
3. Compare the two stored formats with the query below.

**Prove it**

Compare a user and a post.

```bash
psql -d ideavault_review -c 'select left(u."FullName",30) as person, left(i."Title",30) as post from "Ideas" i join "Users" u on u."Id" = i."AuthorId" limit 3'
```

Expect: enc$RSA$ on the left, enc$ECC$ on the right

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`AlgorithmPolicy.Rules`](backend/Security/AlgorithmPolicy.cs#L24) | The table: purpose, algorithm and what it protects. |
| 2 | [`AlgorithmPolicy.For`](backend/Security/AlgorithmPolicy.cs#L34) | Answers which algorithm a purpose uses. |
| 3 | [`AlgorithmPolicy.Encrypt`](backend/Security/AlgorithmPolicy.cs#L42) | Sends the data to RsaCipher or EccCipher. |
| 4 | [`AlgorithmPolicy.Decrypt`](backend/Security/AlgorithmPolicy.cs#L49) | The same choice for decryption. |
| 5 | [`AlgorithmPolicy.RequireTwoAlgorithms`](backend/Security/AlgorithmPolicy.cs#L58) | Stops the server if someone changes the table to a single algorithm. |

Supporting functions:

- [`RsaCipher.Encrypt`](backend/Security/RsaCipher.cs#L84): Algorithm one. Its strength comes from factoring.
- [`EccCipher.Encrypt`](backend/Security/EccCipher.cs#L159): Algorithm two. Its strength comes from elliptic-curve logarithms.

**How we built it.** The choice is made in one place. KeyManager asks it which key to create, and FieldCipher and FileVault encrypt through it.

**How it fits the existing project.** Existing modules never mention an algorithm. Moving a kind of data from ECC to RSA is a change to this table plus a re-encryption, not to the modules.

**Questions you may get**

- *Why use both?* They rest on different mathematical problems. Breaking one does not expose what the other protects.
- *Which one is stronger?* P-256 is rated at about 128 bits of security and RSA-2048 at about 112 bits.

## 11. Role-based access control

> Role-Based Access Control (RBAC) must define separate privileges for administrators and regular users to restrict sensitive operations.

Regular users manage only their own content. Administrators can also manage users, keys, sessions and integrity checks. One table lists what each role may do, and everything that is not listed is denied.

**Show it in the browser**

1. Sign in as a regular member. There is no Admin link in the top bar.
2. Type http://localhost:5173/admin. The page says "Administrators only".
3. Sign in as administrator. Open Admin, then Security, and show "What each role may do".
4. Open Users. Show the role menu and the Sign out button.

**Prove it**

Call an admin address without signing in.

```bash
curl -s -w ' %{http_code}\n' http://localhost:5099/api/admin/users
```

Expect: {"message":"Please sign in."} 401

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`AccessControl.Granted`](backend/Security/AccessControl.cs#L37) | The table of roles and their extra permissions. |
| 2 | [`RequirePermissionAttribute`](backend/Security/AccessControl.cs#L67) | The label placed on a sensitive endpoint. |
| 3 | [`AdminController.SetRole`](backend/Controllers/AdminController.cs#L61) | Example of a protected endpoint. Changing a role also ends that user's sessions. |
| 4 | [`AccessControl.AddAccessControl`](backend/Security/AccessControl.cs#L55) | Turns each permission into a rule the server enforces, and requires a session for everything else. |
| 5 | [`AccessControl.Can`](backend/Security/AccessControl.cs#L46) | The final yes or no. An unknown role gets no. |

Supporting functions:

- [`Permission`](backend/Security/AccessControl.cs#L20): All permissions by name.
- [`Admin`](frontend/src/pages/Admin.jsx#L30): Hides the page from other roles. This is convenience; the server makes the decision.
- [`AccessControl.AllRoles`](backend/Security/AccessControl.cs#L35): Every role an administrator can assign.

**How we built it.** The role is read from the database on every request and is covered by the integrity tag of feature 8. It cannot be forged in the browser or in the database.

**How it fits the existing project.** The hub already had nine roles checked in different places. We moved those checks into one table. Moderator, Judge and Organization keep one extra permission each.

**Questions you may get**

- *Is hiding the Admin button enough?* No. The server checks the permission on every request. A member who calls the address directly gets 403.
- *What does deny by default mean?* If a developer forgets to label an endpoint, it still needs a signed-in session. It is not open to the public.

## 12. Secure session management

> Secure session management must protect authentication tokens and prevent session hijacking.

After both login steps the server creates a random session token. It lives in a cookie that JavaScript cannot read. The server stores only its fingerprint, ties it to the browser, and can end it at any moment.

**Show it in the browser**

1. In Chrome open View, Developer, Developer Tools, then Application, Cookies, localhost. Show HttpOnly, Secure and SameSite=Strict.
2. Sign in from a second Chrome profile.
3. Open your profile and scroll to "Where you are signed in". Both browsers are listed.
4. Click Sign out next to the other one. It stops working at once.
5. Click Logout.

**Prove it**

Show what the database stores about a session.

```bash
psql -d ideavault_review -c 'select left("TokenHash",20) as token_hash, left("Device",24) as device, "LastSeenAt" from "UserSessions"'
```

Expect: Only a hash and an encrypted device name, never the token

**Trace the code**, in the order it runs

| Step | Function | What it does |
|---|---|---|
| 1 | [`SessionManager.StartAsync`](backend/Security/SessionManager.cs#L50) | Creates a new 256-bit token after login, stores its HMAC and sets the cookie. |
| 2 | [`SessionManager.CookieSettings`](backend/Security/SessionManager.cs#L146) | HttpOnly, Secure, SameSite=Strict. |
| 3 | [`SessionAuthenticationHandler`](backend/Security/SessionManager.cs#L173) | Runs on every request and turns the cookie into a user id and role. |
| 4 | [`SessionManager.AuthenticateAsync`](backend/Security/SessionManager.cs#L71) | Checks the token, the integrity tag, the time limits and the browser. |
| 5 | [`CsrfMiddleware.InvokeAsync`](backend/Security/SessionManager.cs#L213) | Blocks a change that another website tries to send in the user's name. |
| 6 | [`api request interceptor`](frontend/src/services/api.js#L24) | Our own pages add the CSRF token to each change. |
| 7 | [`SessionManager.EndAsync`](backend/Security/SessionManager.cs#L112) | Logout: deletes the session row, so a copied cookie is useless. |

Supporting functions:

- [`SessionManager.RevokeAsync`](backend/Security/SessionManager.cs#L121): Ends any chosen sessions, for a user or an administrator.
- [`SessionManager.ListAsync`](backend/Security/SessionManager.cs#L124): The list on the profile page.
- [`AuthController.EndSession`](backend/Controllers/AuthController.cs#L195): Ends one of your own sessions, never someone else's.
- [`end`](frontend/src/components/ActiveSessions.jsx#L22): The Sign out button on the profile page.

**How we built it.** A session ends after 20 minutes without activity and after 8 hours in any case. If the cookie shows up in a different browser, the session is ended.

**How it fits the existing project.** The original project kept a 7-day login token in browser storage, where any script could read it. This feature replaced it for the whole hub.

**Questions you may get**

- *How does this prevent session hijacking?* Scripts cannot read the cookie, it is sent only over secure connections, and a copy fails in another browser. The user can also end a session at once.
- *What if the attacker imitates the browser too?* The browser check alone would not stop that. The hidden cookie, the short lifetime and sign out are the main protection.

## Known limits

- Pure RSA and ECC are slower than AES. Uploads are therefore limited to 2 MB.
- A deleted row, or a whole row put back to an older valid state, is not detected by the MAC.
- Ids, dates, counters, roles and statuses are readable in the database, because SQL filters by them. Roles, statuses and owner ids are covered by the MAC.
- If the master key file is lost, the data cannot be decrypted. It must be backed up separately.
- The website runs on localhost over HTTP for the demo. A public deployment needs HTTPS.

## Files

| File | Purpose |
|---|---|
| [backend/Controllers/AdminController.cs](backend/Controllers/AdminController.cs) | Administrator endpoints, each with a permission. |
| [backend/Controllers/AuthController.cs](backend/Controllers/AuthController.cs) | Endpoints for register, login, code, logout and sessions. |
| [backend/Controllers/BaseApiController.cs](backend/Controllers/BaseApiController.cs) | Reads the user id from the session. |
| [backend/Controllers/IdeasController.cs](backend/Controllers/IdeasController.cs) | Endpoints for posts. |
| [backend/Controllers/KeysController.cs](backend/Controllers/KeysController.cs) | Endpoints for public keys and rotation. |
| [backend/Controllers/ProfileController.cs](backend/Controllers/ProfileController.cs) | Endpoints for profiles. |
| [backend/Controllers/ProjectsController.cs](backend/Controllers/ProjectsController.cs) | Endpoints for projects and file upload. |
| [backend/Controllers/SecurityController.cs](backend/Controllers/SecurityController.cs) | Endpoints behind the Security tab. |
| [backend/Data/AppDbContext.cs](backend/Data/AppDbContext.cs) | The gateway to PostgreSQL. Encrypts and tags on save. |
| [backend/Models/Entities/SecurityEntities.cs](backend/Models/Entities/SecurityEntities.cs) | Tables for keys, login challenges and sessions. |
| [backend/Program.cs](backend/Program.cs) | Starts the server: rules, keys, request pipeline. |
| [backend/Security/AccessControl.cs](backend/Security/AccessControl.cs) | Roles, permissions and the permission label for endpoints. |
| [backend/Security/AlgorithmPolicy.cs](backend/Security/AlgorithmPolicy.cs) | Decides between RSA and ECC for each kind of data. |
| [backend/Security/AsymmetricOnlyPolicy.cs](backend/Security/AsymmetricOnlyPolicy.cs) | Stops the server if symmetric or built-in cryptography is found. |
| [backend/Security/CriticalData.cs](backend/Security/CriticalData.cs) | The catalogue of protected data, and FileVault for uploaded files. |
| [backend/Security/EccCipher.cs](backend/Security/EccCipher.cs) | Elliptic-curve ElGamal on P-256: curve arithmetic, encryption, decryption. |
| [backend/Security/EncryptedDataMaintenance.cs](backend/Security/EncryptedDataMaintenance.cs) | Encrypts older rows at startup and re-encrypts after a rotation. |
| [backend/Security/FieldCipher.cs](backend/Security/FieldCipher.cs) | Encrypts and decrypts one database field; connects to Entity Framework. |
| [backend/Security/Hashing.cs](backend/Security/Hashing.cs) | SHA-256, SHA-1, HMAC and PBKDF2. |
| [backend/Security/IntegrityMac.cs](backend/Security/IntegrityMac.cs) | HMAC tags for fields, rows and files, and the checks that use them. |
| [backend/Security/KeyManager.cs](backend/Security/KeyManager.cs) | Creates, stores, hands out and rotates keys. |
| [backend/Security/NumberTheory.cs](backend/Security/NumberTheory.cs) | Modular power, modular inverse, random primes. |
| [backend/Security/RsaCipher.cs](backend/Security/RsaCipher.cs) | RSA-2048 with OAEP padding: key generation, encryption, decryption. |
| [backend/Security/SessionManager.cs](backend/Security/SessionManager.cs) | Session cookie, session checks, sign-out and CSRF protection. |
| [backend/Security/Totp.cs](backend/Security/Totp.cs) | Six-digit codes for two-step login. |
| [backend/Services/IdeaService.cs](backend/Services/IdeaService.cs) | Existing service for posts (ideas). |
| [backend/Services/PasswordHasher.cs](backend/Services/PasswordHasher.cs) | Hashes and verifies passwords. |
| [backend/Services/ProfileService.cs](backend/Services/ProfileService.cs) | Existing service for profiles. |
| [backend/Services/TwoFactorService.cs](backend/Services/TwoFactorService.cs) | Runs step two of the login. |
| [frontend/src/components/ActiveSessions.jsx](frontend/src/components/ActiveSessions.jsx) | The list of signed-in browsers. |
| [frontend/src/components/KeyManagement.jsx](frontend/src/components/KeyManagement.jsx) | The Keys tab. |
| [frontend/src/components/ProtectedRoute.jsx](frontend/src/components/ProtectedRoute.jsx) | Sends visitors to the login page. |
| [frontend/src/components/SecurityOverview.jsx](frontend/src/components/SecurityOverview.jsx) | The Security tab. |
| [frontend/src/components/TwoFactorStep.jsx](frontend/src/components/TwoFactorStep.jsx) | QR code and six-digit form. |
| [frontend/src/context/AuthContext.jsx](frontend/src/context/AuthContext.jsx) | Shared login state in the browser. |
| [frontend/src/pages/Admin.jsx](frontend/src/pages/Admin.jsx) | Admin page. |
| [frontend/src/pages/IdeaNew.jsx](frontend/src/pages/IdeaNew.jsx) | Page to write or edit a post. |
| [frontend/src/pages/Login.jsx](frontend/src/pages/Login.jsx) | Login page. |
| [frontend/src/pages/Profile.jsx](frontend/src/pages/Profile.jsx) | Profile page. |
| [frontend/src/pages/Register.jsx](frontend/src/pages/Register.jsx) | Registration page. |
| [frontend/src/services/api.js](frontend/src/services/api.js) | Sends every request and adds the CSRF token. |
