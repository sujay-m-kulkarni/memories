# Backend

The API in `backend/src/Memories.Api` (.NET 10, minimal API). Tests in `backend/tests/Memories.Api.Tests` run on every
push that touches `backend/` (`.github/workflows/backend.yml`).

## How users, phones and containers fit together

| Thing | What it is |
|---|---|
| **User** | A person using Memories. Added by the admin (`POST /admin/users`). |
| **Container** | Each user's own private Blob Storage container, `u-<user id>` (34 characters). Created with the user, deleted with the user. Originals go in `originals/<photo id>`. |
| **Setup code** | A one-time code like `K7MXQ-3HD9P`, valid 24 hours, that pairs one phone to one user. Only its hash is stored. |
| **Device** | A paired phone. Holds the phone's public key; the private key stays in the phone's Android Keystore, behind the phone lock. |

A user can pair several phones; all of them reach the same container. Nothing a phone sends can point it at another
user's container: the API works out the user from the verified signature, picks the file names itself, and every
link it hands out covers one file in that user's container for 15 minutes.

## Routes

| Route | Who | What |
|---|---|---|
| `GET /health` | anyone | Liveness check |
| `POST /admin/users` | admin key | Add a user: makes their container and a first setup code |
| `POST /admin/users/{id}/setup-codes` | admin key | Another setup code (a second phone, a new phone) |
| `DELETE /admin/users/{id}` | admin key | Remove a user and their container |
| `POST /pair` | setup code | Pair a phone: `{ setupCode, deviceName, publicKey }` → `{ deviceId }` |
| `GET /api/me` | signed | Who am I, how many photos |
| `POST /api/uploads` | signed | Announce a file (name, type, size, SHA-256, date taken) → a write-only link, or "already backed up" |
| `POST /api/uploads/{id}/complete` | signed | The file is in |
| `GET /api/photos/{id}/original` | signed | A read-only link to the original |
| `DELETE /api/devices/{id}` | signed | Unpair one of your phones (a lost one) |

**Admin key.** `X-Admin-Key` must match the `Admin:Key` setting (32+ characters, kept in Key Vault in Azure). With no
key set, admin routes are closed.

**Signed requests.** Every `/api` request carries `X-Device-Id`, `X-Timestamp` (Unix seconds, within 5 minutes of the
server) and `X-Signature`: an ECDSA P-256 / SHA-256 signature, DER-encoded and base64, of

```
METHOD
/path?query
timestamp
sha256-of-body-in-hex
```

## Running it on a laptop

Needs the .NET 10 SDK and [Azurite](https://learn.microsoft.com/azure/storage/common/storage-use-azurite) (the local
Blob Storage emulator). `appsettings.json` already points at Azurite and a local SQLite file.

```powershell
cd backend
dotnet test tests/Memories.Api.Tests
$env:Admin__Key = "<any 32+ character test key>"
dotnet run --project src/Memories.Api
```

## In Azure (next step)

- Azure Container Apps for the API, with a managed identity that has *Storage Blob Data Contributor* on the storage
  account: links are user-delegation SAS, so no storage key exists anywhere.
- Azure SQL free offer (`Database:Provider` = `SqlServer`).
- `Admin:Key` from Key Vault. Blob soft delete and versioning on; lifecycle rule to the Cold tier.
