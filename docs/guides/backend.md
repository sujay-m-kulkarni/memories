# Backend

The API in `backend/src/Memories.Api` (.NET 10, minimal API). Tests in `backend/tests/Memories.Api.Tests` run on every
push that touches `backend/` (`.github/workflows/backend.yml`).

## How users, phones and containers fit together

| Thing | What it is |
|---|---|
| **Allowed email** | A Gmail address the admin has approved (`POST /admin/allowed-emails`). Only these can sign in with Google. |
| **User** | A person using Memories. Made automatically the first time an approved Gmail signs in, or by the admin (`POST /admin/users`) for someone without Google. |
| **Container** | Each user's own private Blob Storage container, `u-<user id>` (34 characters). Created with the user, deleted with the user. Originals go in `originals/<photo id>`. |
| **Google sign-in** | The usual way to pair a phone: once per phone. The phone lock opens the app every day after that. |
| **Setup code** | The backup way to pair: a one-time code like `K7MXQ-3HD9P`, valid 24 hours, for one user. Only its hash is stored. |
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
| `GET /admin/allowed-emails` | admin key | The Gmail allow-list |
| `POST /admin/allowed-emails` | admin key | Approve a Gmail address: `{ email, displayName }` |
| `DELETE /admin/allowed-emails/{email}` | admin key | Stop new phones signing in with it (paired phones keep working until unpaired) |
| `POST /pair/google` | Google ID token | Pair a phone: `{ idToken, deviceName, publicKey }` → `{ deviceId }`. First sign-in of an approved address makes its user and container |
| `POST /pair` | setup code | Pair a phone: `{ setupCode, deviceName, publicKey }` → `{ deviceId }` |
| `GET /api/me` | signed | Who am I, how many photos |
| `POST /api/uploads` | signed | Announce a file (name, type, size, SHA-256, date taken) → a write-only link, or "already backed up" |
| `POST /api/uploads/{id}/complete` | signed | The file is in |
| `GET /api/photos/{id}/original` | signed | A read-only link to the original |
| `DELETE /api/devices/{id}` | signed | Unpair one of your phones (a lost one) |

**Admin key.** `X-Admin-Key` must match the `Admin:Key` setting (32+ characters, kept in Key Vault in Azure). With no
key set, admin routes are closed.

**Google sign-in.** The API checks the ID token's signature against Google's keys, its expiry and issuer, that the
email is verified, and that the token was issued for Memories: its audience must be listed in `Google:ClientIds`. The
app asks for the token with the **web** client id (Android Credential Manager's `serverClientId`). With no client id
configured, Google sign-in is off. An address already linked to one Google account can't be taken over by a new
account with the same address.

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

## In Azure

Described in `infra/main.bicep` and deployed on every merge by `.github/workflows/deploy-backend.yml`; the one-time
setup is in [azure-setup.md](azure-setup.md). The API runs on Container Apps with a managed identity that has
*Storage Blob Data Contributor* on the storage account (links are user-delegation SAS, so no storage key exists) and
is the Entra admin of its Azure SQL free-offer database (no SQL password). `Admin:Key` is a Container Apps secret
from the `MEM_ADMIN_KEY` GitHub secret. `Google:ClientIds` is in `appsettings.json`: the web client id
`551245203299-je1rdd4mvqcs16td3kaganpjvkhf5omf.apps.googleusercontent.com` (Google Cloud project "Memories"); the app
uses the same id as Credential Manager's `serverClientId`. A client id is not a secret.

Google Cloud also has an **Android** client id for package `com.memoriesapp` with the SHA-1 of each signing key
(test key now; add the release key's SHA-1 from `keytool -list -v -keystore memories.jks`).
