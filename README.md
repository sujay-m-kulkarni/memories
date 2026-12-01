# Memories — personal photo library on Azure (Android)

A private photo app: photos and videos back up from the phone to **your own Azure storage**, with a separate storage container for every user, and you
browse, organise and search them from the app. It opens with the **phone's own screen lock** (fingerprint, face, PIN or
pattern), with no separate password or Microsoft sign-in.

- **App:** React Native + TypeScript in [`app/`](app/) — see [app/README.md](app/README.md)
- **Backend:** .NET API in [`backend/`](backend/) — see [docs/guides/backend.md](docs/guides/backend.md)
- **Azure:** everything in [`infra/main.bicep`](infra/main.bicep), deployed on every merge — one-time setup in [docs/guides/azure-setup.md](docs/guides/azure-setup.md)
- **Docs:** [`docs/`](docs/) — start with [docs/project-notes.md](docs/project-notes.md)
- **Install:** download the latest APK from this repository's Releases page — see [docs/guides/build-pipeline.md](docs/guides/build-pipeline.md)

| Build step | Status |
|---|---|
| 1. App scaffold, phone-lock unlock, stacked-days home, build pipeline | In progress (0.1.0) |
| 2. Backend: a container per user, phone pairing, signed requests, upload links | In progress |
| 2b. Azure infrastructure as code and automatic deploys | In progress |
| 3. Backup from the phone (folders, Wi-Fi only, originals kept) | Planned |
| 4. Timeline, viewer and details | Planned |
| 5. Albums, multi-select, tags and favourites | Planned |
| 6. Search, duplicates, recycle bin, free up space | Planned |
| 7. Browse styles: card-stack sorting, stories, memories | Planned |

## How changes are made

- One branch per change, named with the day's date and a short name: `YYYY-MM-DD-short-name`.
- A pull request that Sujay approves and merges himself. Its description follows
  [.github/pull_request_template.md](.github/pull_request_template.md): the version it builds, "What's new" for the
  release notes, and 10–15 lines of details.
- Merge any open PR before a new one is opened.
- Every merge to `main` builds a signed APK and publishes it as a GitHub Release.
