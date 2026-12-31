# AI Innovation Hub

> Where Great Ideas Find Great Minds

A collaborative social platform for innovation and problem solving. Members publish
innovation ideas, get AI-assisted analysis on them, form teams to build them, discuss
them in communities, enter them into competitions, and connect with mentors and investors.

**CSE470 Software Engineering — BRAC University**

---

## Team

| Name |
|------|
| S M Moshfiq Ul Amin |

---

## Architecture

The project follows the **MVC pattern**, split across two applications:

| Layer | Location | Technology |
|-------|----------|-----------|
| **Model** | `backend/Models/`, `backend/Data/` | Entity Framework Core entities and DbContext |
| **View** | `frontend/src/pages/`, `frontend/src/components/` | React 18 components |
| **Controller** | `backend/Controllers/` | ASP.NET Core Web API controllers |

Business logic is deliberately kept out of the controllers and lives in `backend/Services/`,
so controllers only handle HTTP concerns. The React frontend has no database access — it can
only call the API, and the API decides what it is permitted to have.

### Stack

| Concern | Technology |
|---------|-----------|
| Backend | ASP.NET Core 10 Web API (C#) |
| Frontend | React 18 + Vite 6 + Tailwind CSS 3 |
| Database | PostgreSQL 16 |
| ORM | Entity Framework Core 10 + Npgsql |
| Authentication | Password (salted PBKDF2) + authenticator-app code, then a server-side session |
| Encryption | RSA-2048 and elliptic-curve ElGamal, written from scratch — see [SECURITY.md](SECURITY.md) |
| Security guide | All 12 CSE447 features with steps, code trace and proof — see [documentation.md](documentation.md) |
| Charts | Chart.js 4 |
| AI — text | Google Gemini (`gemini-3.6-flash`) |
| AI — embeddings | Google Gemini (`gemini-embedding-001`, 1536 dimensions) |
| AI — fallback | Groq (`openai/gpt-oss-120b`) |

---

## Getting started

### Prerequisites

| Requirement | Install |
|-------------|---------|
| .NET SDK 10 | `brew install dotnet` |
| Node.js 20+ | `brew install node` |
| PostgreSQL 16 | `brew install postgresql@16` |
| EF Core CLI | `dotnet tool install --global dotnet-ef` |

### 1. Start PostgreSQL and create the database

```bash
brew services start postgresql@16
createdb ideavault
```

### 2. Configure secrets

Create `backend/appsettings.Development.json`. **This file is gitignored and must never
be committed.**

```json
{
  "Gemini": {
    "ApiKey": "your-gemini-api-key"
  },
  "Groq": {
    "ApiKey": "your-groq-api-key",
    "Model": "openai/gpt-oss-120b"
  }
}
```

Free API keys:
- **Gemini** — https://aistudio.google.com/apikey
- **Groq** — https://console.groq.com/keys

> Model availability varies per Groq account. Check yours with:
> `curl -H "Authorization: Bearer $KEY" https://api.groq.com/openai/v1/models`

If `backend/appsettings.json` points at a different PostgreSQL username, update the
`ConnectionStrings:DefaultConnection` value to match your local setup.

### 3. Run the backend

```bash
cd backend
dotnet restore
dotnet run --launch-profile http
```

The database schema is created automatically on first run — EF Core applies all pending
migrations at startup. The API listens on **http://localhost:5099**.

The first run also creates the encryption keys and encrypts any existing rows.
**This cannot be undone**, so back up an older database before connecting to it.

> **Back up all of `backend/keys/`.** It is gitignored on purpose. Without `master.key`, nobody
> can decrypt the database. Teammates sharing one database need the same files.

### 4. Run the frontend

In a second terminal:

```bash
cd frontend
npm install
npm run dev
```

Open **http://localhost:5173**.

---

## Verifying the installation

```bash
./test-modules.sh
```

Runs the API assertions covering every module: validation rules, authorisation
boundaries, role escalation attempts, password hashing, encryption, tampering, sessions, and the AI
endpoints. It creates temporary accounts and removes them on exit.

Expected output: `Failed: 0`. AI checks show as warnings when no API key is configured.
The script invites `test@example.com`, so register that account once before the first run.

---

## Modules and features

Fourteen modules deliver twenty functional features.

| Module | Features |
|--------|----------|
| Authentication | Registration, login, nine-role access control |
| Landing | Public entry page |
| Dashboard | AI personalised recommendations · Analytics summary |
| Innovation Feed | Feed with sorting, filtering, search, upvotes, bookmarks, comments |
| Idea Management | Idea submission · AI idea analysis · AI similar-idea detection · AI SWOT analysis |
| Project Collaboration | Team formation · Project workspace · Task management · File sharing |
| Community | Community discussion and threaded comments |
| AI Intelligence | AI smart search · AI business model generator |
| Innovation Challenges | Create, enter, judge, leaderboard |
| Mentor & Investor | AI mentor recommendation · Investor connect |
| Analytics | Detailed platform and personal analytics |
| Notifications | Notification system across all activity types |
| Profile | Reputation and badge system |
| Administration | Admin management and AI content moderation |

---

## Roles

Six roles are self-selectable at registration. Three are granted only by an administrator —
the registration endpoint validates against a server-side allow-list, so a client cannot
assign itself a privileged role.

| Role | Granted by | Key capability |
|------|-----------|----------------|
| Innovator | Self | Submit ideas, run AI tools, start projects |
| Researcher | Self | As Innovator, with a research identity |
| Entrepreneur | Self | As Innovator, with a commercial identity |
| Mentor | Self | Appears in the mentor directory, accepts mentorship requests |
| Investor | Self | Appears in the investor directory, responds to funding interest |
| Organization | Self | Creates innovation challenges |
| Judge | Admin | Scores submissions in any challenge |
| Moderator | Admin | Reviews the content moderation queue |
| Admin | Admin | Full platform administration |

### Creating the first administrator

The API refuses to grant `Admin`, `Moderator` or `Judge` at registration, so the first
administrator is promoted from the command line:

```bash
cd backend
dotnet run -- make-admin you@example.com
```

If someone loses their phone, let them set up a new authenticator at their next login:

```bash
dotnet run -- reset-2fa you@example.com
```

Subsequent role grants happen through the administration panel.

---

## AI provider resilience

Every AI call depends on a single interface, `IAiProvider`. `ResilientAiProvider` tries
Gemini first and transparently falls back to Groq if Gemini is unavailable or rate limited.
If both fail, endpoints return `503` with a readable message and features that can degrade
fall back to static behaviour — nothing crashes.

### Semantic search without pgvector

The requirements suggest pgvector for semantic search, but Homebrew ships no pgvector build
for PostgreSQL 16. Embeddings are therefore stored (encrypted) on the `Ideas` table and cosine
similarity is computed in `SimilarityHelper.cs`. This is mathematically exact — pgvector's
contribution is an index that makes large-scale search faster, not more correct.

Two different similarity thresholds are used deliberately:

| Feature | Threshold | Why |
|---------|-----------|-----|
| Similar idea detection | 0.70 | Compares one full idea against another; these score high |
| Smart search | 0.55 | Compares a short query against a full idea; these score lower |

---

## Project structure

```
Ai_InnovationHub/
├── backend/                      ASP.NET Core Web API
│   ├── Controllers/              14 controllers — HTTP handling only
│   ├── Services/                 23 services — all business logic
│   ├── Models/Entities/          17 entities — one per database table
│   ├── Models/DTOs/              request and response shapes
│   ├── Data/AppDbContext.cs      27 tables, relationships, indexes
│   ├── Security/                 hand-written ciphers, key manager
│   ├── Migrations/               EF Core schema history
│   └── Program.cs                startup, DI, authentication, routing
├── frontend/                     React + Vite
│   └── src/
│       ├── pages/                17 module screens
│       ├── components/           10 shared UI components
│       ├── hooks/                shared data-loading logic
│       ├── services/             API clients
│       ├── context/              authentication state
│       └── constants/            role definitions
├── test-modules.sh               automated API assertions
└── database-demo.sql             14 annotated queries for inspecting the database
```

Every source file opens with a header naming its module, MVC layer and the feature it
implements, so any feature can be located with a single project-wide search.

---

## Inspecting the database

```bash
psql -d ideavault -f database-demo.sql
```

Or browse it visually:

```bash
brew install pgweb
pgweb --url "postgresql://$(whoami)@localhost:5432/ideavault?sslmode=disable"
```

> Table names are case-sensitive because Entity Framework created them with capitals.
> Quote them in SQL: `SELECT * FROM "Users";`

---

## Troubleshooting

| Symptom | Cause | Fix |
|---------|-------|-----|
| `Failed to bind to address ... already in use` | A previous server is still running | `pkill -f AiInnovationHub.Api; pkill -f "node.*vite"` |
| `Database migration failed` | PostgreSQL is not running | `brew services start postgresql@16` |
| AI features return `503` | Free-tier quota exhausted on both providers | Wait, or add a working key to `appsettings.Development.json` |
| Recommendations show `FALLBACK` | Neither AI provider responded | Expected degradation — check your keys |
| `master key ... is missing` | `backend/keys/master.key` was deleted or not copied | Restore the original file |
| Correct 2FA code rejected | Clock differs by over 30 seconds, or the code was already used | Enable automatic time on both devices; wait for the next code |
| `This data failed its integrity check` | A row was changed outside the application | Admin → Security → Check all data names the row; restore its old value |
| Login succeeds but you are signed out at once | The browser refused the Secure cookie | Use Chrome on `http://localhost:5173`, or HTTPS |

---

## License

Software Engineering project.
