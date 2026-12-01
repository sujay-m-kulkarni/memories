# Memories app (Android)

React Native 0.88 + TypeScript (bare CLI), the same setup as Anchor.

## Run it

```powershell
npm ci
npm test                    # logic tests (phone lock, stacked-days layout)
npm run test:scripts        # release version rules, release notes, changelog
npm start                   # Metro, in one window
npm run android:run         # debug build on a phone or emulator, in another
npm run android:apk         # test APK in apk\ (debug key, no Metro needed)
.\scripts\release-apk.ps1 -Keystore C:\Users\kulka\keys\memories.jks   # signed release APK in apk\
```

Everyday installs come from the pipeline's signed releases: [docs/guides/build-pipeline.md](../docs/guides/build-pipeline.md).
After editing `docs/CHANGELOG.md`, run `npm run changelog` so About shows it.

## Where things are

```
App.tsx                          unlock gate, then Home / About; locks again when the app goes to the background
src/security/phoneLock.ts        Keystore entry behind the phone lock (fingerprint, face, PIN or pattern)
src/features/unlock/             unlock / first-time set-up screen
src/features/home/stack.ts       stacked-days layout (tested in __tests__/stack.test.ts)
src/features/home/HomeScreen.tsx stacked-days browser with open/close animation (sample days for now)
src/features/about/              version and what's new, from docs/CHANGELOG.md
src/components/AppMark.tsx       the stacked-cards logo
src/theme.ts                     colours
scripts/                         APK builds, version numbers, release notes, changelog
android/                         native project (package com.memoriesapp)
```

## Known limits (0.1.0)

- Home shows sample days; real photos arrive with the backend and backup steps.
- The phone lock guards the app only; pairing with Azure comes with the backend.
