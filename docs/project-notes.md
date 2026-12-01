# Memories (Android) — project notes

_Revision 1 — 1 Dec 2026._

## 1. Goal

A private photo library that Sujay builds and owns, usable by him and the people he adds, instead of Google Drive or Google Photos. Photos and videos live
in his own Azure account, can be browsed any time from the phone, and are easy to reorganise.

## 2. Decisions made

| Area | Decision |
|---|---|
| Name | **Memories** (repo `memories`) |
| Platform | **Android only** |
| App | **React Native** (bare CLI) + **TypeScript**, same setup as Anchor (the password manager) |
| Sign-in | **Sign in with Google (Gmail) once per phone** to pair it; only **Gmail addresses the owner approves** can join. A one-time setup code is the backup way |
| Unlock | **The phone's own screen lock** (fingerprint, face, PIN or pattern) through the Android Keystore, every time the app opens. No Memories password, no Microsoft sign-in |
| Backend | .NET API on Azure Container Apps, Azure Functions for thumbnails and EXIF, Azure SQL (free offer) for details, albums and tags |
| Photo storage | Azure Blob Storage: originals in the **Cold** tier, thumbnails and previews in **Hot**; single-region (LRS) plus a copy on an external drive at home |
| Delivery | Signed APK on GitHub Releases on every merge to `main`, installed on the phone; no Play Store |
| Logo | Option 1, **stacked cards** (three fanned photo cards) |
| Home screen | **Stacked days** (Android recent-apps style), with card-stack sorting and stories as other browse styles |
| Users | **More than one person can use it. Each user gets their own Blob Storage container** (`u-<user id>`), created when they first pair a phone; one user's links and API calls can never reach another user's container |
| Code | Everything (app, backend, infrastructure, docs) lives in this repository |

## 3. Features by phase

**Phase 1 (MVP)**
- Phone-lock unlock; pair the phone with the Azure library once
- Automatic backup from chosen folders (Camera, WhatsApp Images…), Wi-Fi only option, originals untouched
- Timeline grid by date taken, fast year scroller; full-screen viewer with details
- Albums (one photo in many albums), multi-select to add, remove, delete, download
- Duplicate detection on upload; recycle bin with 30-day restore; video upload and playback

**Phase 2 (organising)**
- Tags and favourites; search by date, album, tag, camera, file name
- Smart albums from rules; drag between albums; edit date or place
- Near-duplicate and burst clean-up; bulk import from Google Takeout keeping original dates

**Phase 3 (nice to have)**
- Free up space on the phone; offline favourites; "On this day"; photos on a map
- AI tagging and search (Azure AI Vision); expiring share links for family
- Storage and monthly cost dashboard

## 4. Architecture

```
Phone (React Native)                         Azure (personal subscription)
 ├─ Unlock: Android Keystore key  ──signs──▶ API (.NET, Container Apps, scales to zero)
 ├─ Backup queue (WorkManager)                ├─ hands out short-lived upload/download links (SAS)
 │     └─ uploads straight to ─────────────▶ Blob Storage: originals (Cold), thumbnails (Hot)
 └─ Local cache (thumbnails, details)         ├─ Functions: thumbnails, EXIF, duplicate hashes
                                              └─ Azure SQL (free offer): photos, albums, tags, devices
```

**One container per user.** Every user has a user record and a private container named `u-<user id>` (lower-case
GUID, so it meets Azure's naming rules). Originals and previews sit in that container under `originals/` and
`previews/`. The API works out the user from the signed request's device key, never from anything the app sends, and
the SAS links it hands out are scoped to that user's container only and expire in minutes. Deleting a user deletes
their container. Quotas and costs can be read per container.

**Pairing a phone.** A one-time setup code, tied to one user, is generated in Azure. The app creates a key pair in the Android Keystore,
usable only after the phone lock, and registers the public key with the API using the code. Every request is signed
with that key. A lost phone is removed by deleting its device record; a new phone pairs with a new code. One user can pair several phones; they all reach the same container.

**Safety nets.** Blob soft delete and versioning on; recycle bin in the app; lifecycle rule moves originals to Cold.

## 5. Expected cost (1 TB library)

About ₹480 a month (originals in Cold, ~50 GB of previews in Hot, single region). The API, database and functions
stay inside Azure's free monthly allowances for one person. A budget alert at ₹600 is part of the setup.

## 6. Open questions

- Face grouping needs Microsoft's approval for Azure Face; decide later.
- Exact folders to back up by default.
