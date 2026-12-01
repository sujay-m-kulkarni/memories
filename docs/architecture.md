# Memories — architecture

_Revision 1 — 1 Dec 2026. Owner: Sujay Kulkarni._

Memories is a private photo library for a small, approved group of people (family). Photos and videos back up from
each person's Android phone into **Azure storage that Sujay owns**, and are browsed and organised from the app.
This document describes the parts, how they talk to each other, how data is kept private per person, and why each
choice was made.

## 1. Goals and constraints

| Goal / constraint | What it means for the design |
|---|---|
| Photos stay in Sujay's own Azure subscription, not Google Drive or Google Photos | Azure Blob Storage holds every file; no third-party photo service |
| More than one person, each private from the others | Each user gets their own storage container; every request is tied to one user |
| Easy sign-in, no new password | Google sign-in once per phone; the phone's own screen lock every day after |
| Only people Sujay approves | Gmail allow-list kept by the admin |
| About ₹500 a month for 1 TB | Cold storage tier for originals; everything else inside Azure free allowances |
| One person maintaining it | Everything is code in one repo; every merge builds, tests and deploys by itself |
| Android only | React Native app, sideloaded from GitHub Releases |

## 2. Big picture

```mermaid
flowchart LR
  subgraph Phone["Android phone (React Native app)"]
    UI[Screens]
    KS[(Android Keystore<br/>device key, behind phone lock)]
    Q[Backup queue]
  end

  G[Google sign-in]

  subgraph Azure["Azure — rg-memories-prod-cin-001 (Central India)"]
    API[API<br/>ca-memories-api-prod-cin-001<br/>.NET 10 in Container Apps]
    SQL[(Azure SQL free offer<br/>sqldb-memories-prod)]
    subgraph ST["Storage account stmemoriesprodcin…"]
      C1[(u-‹Sujay›)]
      C2[(u-‹Amma›)]
      C3[(u-‹…›)]
    end
    LOG[Log Analytics]
  end

  GH[GitHub<br/>repo, Actions, Releases, Packages]

  UI -- "1 · sign in once" --> G
  UI -- "2 · pair: Google token + device public key" --> API
  UI -- "3 · signed requests" --> API
  API -- "users, phones, photo details" --> SQL
  API -- "short-lived link for one file" --> UI
  Q -- "4 · upload/download straight to storage" --> C1
  API -. "managed identity" .-> ST
  API -. logs .-> LOG
  GH -- "deploy on merge (OIDC)" --> Azure
  GH -- "APK" --> Phone
```

**The API never carries photo bytes.** It decides who may do what and hands the phone a link that works for one
file, in one container, for 15 minutes. The phone then talks to storage directly. This keeps the API tiny (0.25 CPU,
scales to zero) and the cost near zero, however many photos there are.

## 3. Components

| Component | Technology | Responsibility |
|---|---|---|
| Mobile app (`app/`) | React Native 0.88, TypeScript, Android Keystore | Screens, phone-lock unlock, device key, backup queue, local cache, signed requests |
| API (`backend/`) | .NET 10 minimal API, EF Core | Users, allow-list, pairing, request verification, issuing storage links, photo records |
| Photo storage | Azure Blob Storage (StorageV2, LRS) | One private **container per user**; originals (Cold tier) and previews (Hot) |
| Database | Azure SQL Database, serverless free offer | Users, allowed emails, paired phones, setup codes, photo details |
| Hosting | Azure Container Apps (Consumption) | Runs the API **container image**; HTTPS ingress; scale 0–1 |
| Identity | Google Identity (OAuth web + Android clients), Microsoft Entra managed identity | People sign in with Google; the API signs in to Azure with its own identity |
| Observability | Log Analytics | API logs, capped at 0.1 GB/day |
| Delivery | GitHub Actions, GitHub Releases, GitHub Packages | Tests, APK releases, API image, Azure deploys |
| Infrastructure as code | Bicep (`infra/main.bicep`) | Every Azure resource, its settings and permissions |

## 4. Why containers? (two different kinds)

"Container" appears twice in this design and means two unrelated things.

### 4.1 A storage container for every user

In Azure Blob Storage, a **container** is a folder-like boundary inside a storage account. Every file (blob) lives
in exactly one container, and access can be granted per container. Memories gives **each user their own private
container**, named `u-<user id>` (for example `u-3f2c9a…`).

**Why one container per user instead of one shared container with a folder per user:**

1. **Privacy enforced by Azure, not only by our code.** A storage link (SAS) names its container. A link issued for
   Amma's container cannot read or write anything in Sujay's, even if the API had a bug in how it built the file
   path. With one shared container, a wrong path in one place could expose someone else's photos.
2. **A smaller blast radius for mistakes.** Every API query is filtered by the caller's user id *and* every link is
   bound to the caller's container: two independent locks. The tests try each cross-user move (read, complete an
   upload, unpair another person's phone) and all of them fail.
3. **Clean removal.** Removing a person deletes their container, and everything in it goes with it, in one
   operation. Soft delete keeps it recoverable for 30 days in case of a mistake.
4. **Cost and usage per person.** Azure reports size and transactions per container, so it's easy to see who is
   using how much space.
5. **Room to grow per person.** Settings can later differ per user (for example a lifecycle rule, a legal hold, or
   moving one person to another storage account) without touching anyone else.
6. **Names the server controls.** The container name comes from the user id the API verified; inside it, file
   names are photo ids the API chose. Nothing the phone sends can steer a file into another container.

**What it costs:** nothing extra. Azure charges for data stored and operations, not for the number of containers
(an account can hold an effectively unlimited number of them).

**When it's created:** the first time an approved Gmail signs in on a phone (or when the admin adds a user by
hand). The container is created *before* the user record is saved, so a user never points at a missing container.

```
stmemoriesprodcin…                       (storage account)
├── u-3f2c9a…   ← Sujay
│   ├── originals/<photo id>             Cold tier
│   └── previews/<photo id>              Hot tier (coming with thumbnails)
├── u-81be04…   ← Amma
│   └── originals/…
└── …
```

### 4.2 The API runs in a (software) container

The API is packaged as a **container image** (`backend/Dockerfile`): the compiled .NET app plus the runtime, in one
sealed bundle. GitHub Actions builds it on every merge and stores it in GitHub Packages
(`ghcr.io/sujay-m-kulkarni/memories-api`). **Azure Container Apps** runs it.

**Why a container for the API:**

1. **Scale to zero.** Container Apps stops the API when nobody is using it and starts it on the next request. For a
   family app that is idle most of the day, that means the API costs ₹0 inside the monthly free grant. An App
   Service plan would bill every hour, used or not.
2. **Same bundle everywhere.** The image tested and built in GitHub is exactly what runs in Azure, so "works on my
   machine" problems don't happen.
3. **Easy, safe updates.** Each deploy is a new image tagged with its commit; going back is pointing at the previous
   tag.
4. **No server to look after.** No operating system to patch or VM to size; HTTPS certificates and scaling are
   handled by Container Apps.
5. **Portable.** The same image could run on any container host if Memories ever moves.

## 5. Key flows

### 5.1 First sign-in on a phone (pairing)

```mermaid
sequenceDiagram
  participant P as Phone
  participant K as Keystore
  participant G as Google
  participant A as API
  participant D as SQL
  participant S as Storage

  P->>K: create P-256 key pair (usable only after phone lock)
  P->>G: Sign in with Google
  G-->>P: ID token (for the Memories web client)
  P->>A: POST /pair/google {token, device name, public key}
  A->>A: verify token: Google signature, expiry, audience, verified email
  A->>D: is the email on the allow-list?
  alt first time for this person
    A->>S: create container u-<new user id>
    A->>D: save user (email, Google id, container)
  end
  A->>D: save device (public key)
  A-->>P: device id
```

A setup code (`POST /pair`) is the backup way to pair, for someone without Google.

### 5.2 Every request after that

The phone unlocks its key with the phone lock and signs each request: method, path, timestamp and a hash of the
body. The API looks up the device, checks the signature with the stored public key, rejects anything older than
5 minutes, and only then knows who the caller is. **The caller's identity comes only from the signature**, never
from anything in the request body.

### 5.3 Backing up a photo

```mermaid
sequenceDiagram
  participant P as Phone
  participant A as API
  participant S as Storage (caller's container)

  P->>A: POST /api/uploads {name, type, size, SHA-256, date taken} (signed)
  alt same SHA-256 already backed up for this user
    A-->>P: already backed up
  else new
    A-->>P: photo id + link: write one file, this container, 15 minutes
    P->>S: PUT originals/<photo id> (Cold tier)
    P->>A: POST /api/uploads/<id>/complete (signed)
  end
```

Viewing works the same way in reverse: the API returns a 15-minute read link for one file.

## 6. Security model

| Threat | Protection |
|---|---|
| Someone else opens the phone app | Phone screen lock on every open; app locks when sent to the background |
| A stranger signs up | Gmail allow-list; Google token must be for the Memories client and have a verified email |
| One user reaching another's photos | Per-user container + container-bound links + every query filtered by user; tested |
| Stolen or forged requests | P-256 signature over method, path, time and body; 5-minute window; revocable devices |
| Lost phone | Unpair it from another phone or as admin; its key stops working at once |
| Leaked storage key or SQL password | None exist: storage allows Entra sign-in only, SQL is Entra-only, the API uses a managed identity |
| Leaked deploy credentials | GitHub signs in to Azure with short-lived OIDC tokens, only from `main`, only into this resource group |
| Accidental deletion | 30-day soft delete for photos and containers; versioning; in-app recycle bin (planned) |
| Runaway bill | Budget email at 80% of ₹600; SQL pauses instead of billing; logs capped |

## 7. Data model (Azure SQL)

| Table | Key fields | Notes |
|---|---|---|
| Users | Id, DisplayName, **Container**, Email, GoogleSubject | Container is unique; email and Google id unique when set |
| AllowedEmails | Email (key), DisplayName | Only these can sign in with Google |
| Devices | Id, UserId, PublicKey, RevokedAt | One row per paired phone |
| SetupCodes | CodeHash, UserId, ExpiresAt, UsedAt | Only a hash is stored; single use; 24 hours |
| Photos | Id, UserId, FileName, ContentType, SizeBytes, **Sha256**, TakenAt, Uploaded | (UserId, Sha256) unique: exact duplicates skipped per user |

Photo files themselves are only in Blob Storage; SQL holds their details.

## 8. Azure resources

All in their own resource group, named with Microsoft's Cloud Adoption Framework convention
`<type>-<workload>-<environment>-<region>-<instance>` and tagged (workload, environment, owner, managedBy, repo).

| Resource | Name | Notes |
|---|---|---|
| Resource group | `rg-memories-prod-cin-001` | Memories only |
| Storage account | `stmemoriesprodcin` + 4 | LRS, TLS 1.2, no public blobs, no shared keys, soft delete 30 days, versioning |
| SQL server / database | `sql-memories-prod-cin-` + 4 / `sqldb-memories-prod` | Entra-only; the API identity is admin; free offer, auto-pause |
| Container Apps environment | `cae-memories-prod-cin-001` | Consumption |
| Container App | `ca-memories-api-prod-cin-001` | 0.25 vCPU, 0.5 GiB, scale 0–1, HTTPS only |
| Log Analytics | `log-memories-prod-cin-001` | 0.1 GB/day cap, 30 days |
| Budget | `budget-memories-prod-monthly` | ₹600; emails at 80% actual and 100% forecast |
| GitHub deploy identity | `sp-memories-github-prod` | OIDC from `main`; Owner on this resource group only |

## 9. Cost (1 TB library)

| Item | Per month |
|---|---|
| Originals, Cold tier | ~₹400 |
| Previews and thumbnails, Hot tier (~50 GB) | ~₹80 |
| Soft-deleted files and old versions | ~₹10–30 |
| SQL, API, logs, budget, image hosting | ₹0 (free offers and allowances) |
| Downloads to phones | ₹0 up to 100 GB a month |
| **Total** | **~₹500** |

## 10. Build and deployment

```mermaid
flowchart LR
  B[branch YYYY-MM-DD-name] --> PR[Pull request<br/>tests, lint, APK build,<br/>Bicep + image check]
  PR -- Sujay approves and merges --> M[main]
  M --> R[Signed APK<br/>GitHub Release]
  M --> D[API image → GitHub Packages<br/>Bicep deploy → Azure<br/>health check]
```

- App: version from the PR label, release notes from the PR's "What's new", APK signed with `memories.jks`.
- Backend: 31 tests on every change; deploy only from `main`; the first request after idle can take up to a minute
  while the API and database wake.

## 11. Decisions

| # | Decision | Why | Alternatives considered |
|---|---|---|---|
| 1 | Azure Blob Storage for photos | Owned by Sujay, cheap Cold tier, private | Google Drive (not wanted), self-hosted Immich on a VM (costs more, more upkeep) |
| 2 | One storage container per user | Privacy enforced by Azure, clean removal, per-person usage (see 4.1) | One shared container with folders |
| 3 | Phone uploads straight to storage with short-lived links | API stays tiny and free; fast uploads | Uploading through the API |
| 4 | API in a container on Container Apps | Scale to zero, no servers, same image everywhere (see 4.2) | App Service (always billing), Azure Functions only |
| 5 | Azure SQL free offer | Relational data (users, albums, tags), ₹0, pauses instead of billing | Cosmos DB free tier |
| 6 | Google sign-in once per phone + phone lock daily | Easy, no passwords; phone lock is fast and strong | Microsoft sign-in, a Memories password |
| 7 | Gmail allow-list | Storage is on Sujay's bill; only family | Open sign-up |
| 8 | Device key in Android Keystore signing each request | Can't be copied off the phone; needs the phone lock | Long-lived bearer tokens |
| 9 | Managed identity, no storage keys or SQL passwords | Nothing to leak or rotate | Connection strings with keys |
| 10 | Everything as code, deployed on merge | One person can maintain it; repeatable | Creating resources by hand in the portal |
| 11 | CAF names, dedicated resource group, tags | Clear ownership and cost, separate from other projects | Ad-hoc names |
| 12 | LRS plus an external drive at home | Half the cost of geo-redundant storage | GRS |

## 12. Not yet built

- App: Google sign-in screen, pairing, backup queue, timeline, albums, search, duplicates (see project-notes.md).
- Backend: thumbnails and EXIF (Azure Function on upload), albums and tags, recycle bin, EF migrations.
- Possible later: AI tagging (Azure AI Vision), "On this day", sharing links.
