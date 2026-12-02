# UI decisions

_Concluded 2 Dec 2026._ Design canvas "Photo App – Planned Screens" (Claude artifact, private to Sujay):
https://claude.ai/artifact/PPXQMrMLdyvsxPhLCKv5w9 — the final screens are the **Material 3** rows and the
**Classic** and **Journal** boards; earlier rows are kept for history.

## 1. Design system: Material Design 3

- The app follows **Material Design 3**, built with **React Native Paper** (the React Native implementation of
  Material 3): navigation bar, top app bar, cards, chips, switches, segmented buttons, bottom sheets, snackbars,
  progress indicators, touch ripples.
- Font: **Roboto** for everything; **Roboto Serif** for headings in the Journal theme.
- Shapes: Material corner scale 4 / 8 / 12 / 16 / 28 px; cards 16, sheets 28 at the top.
- Touch targets at least 48 px; text contrast at least 4.5:1.
- Colour comes mostly from the photos; the app's own colours stay calm.

## 2. Two themes, chosen by the user

Library › **Appearance** › Theme: **Classic** or **Journal**. Dark mode: **System** (default), Light or Dark.
Each theme has a light and a dark version.

### Classic (option 1) — default

Clean, like Google Photos: a white page, the day's photos in soft white cards with a light shadow, a faint tint
behind each day's heading, blue for actions.

| Role | Light | Dark |
|---|---|---|
| Background | `#F9F9FF` | `#111318` |
| Card | `#FFFFFF` | `#282A2F` |
| Text | `#1A1B20` | `#E2E2E9` |
| Secondary text | `#44474F` | `#C4C6D0` |
| Outline | `#74777F` | `#8E9099` |
| Primary (buttons, links) | `#415F91` | `#ADC6FF` |
| Selected (nav indicator, chips) | `#D8E2FF` on `#001A41` text | `#3F4759` on `#DBE2F9` text |
| Navigation bar | `#EDEDF4` | `#1D2024` |

Home layout: top bar, Days / Months / Years / Favourites chips, one card per day (heading + photo grid).

### Journal (option 5)

Calm, like a photo journal: a large "On this day" memory at the top, then the days as a list with one cover photo
each; serif headings; teal for actions.

| Role | Light | Dark |
|---|---|---|
| Background | `#F4FBF9` | `#0E1513` |
| Card | `#FFFFFF` | `#1A2120` |
| Text | `#161D1C` | `#DDE4E1` |
| Secondary text | `#3F4947` | `#BEC9C6` |
| Outline | `#6F7977` | `#899390` |
| Primary | `#006A60` | `#82D5C8` |
| Selected | `#CCE8E3` on `#05201C` text | `#334B47` on `#CCE8E3` text |
| Navigation bar | `#E9EFED` | `#1A2120` |

## 3. Navigation

Three tabs in a Material navigation bar: **Library** (the timeline / days) · **Collections** (people, trips,
albums, tidy-up) · **Search**. Settings, backup and appearance live under Library's account button.

## 4. Screens (final versions on the canvas)

| # | Screen | Notes |
|---|---|---|
| 1 | Sign in with Google | Once per phone; "I have a setup code" as backup. Uses Google's official sign-in button |
| — | Unlock | Phone lock (fingerprint, face, PIN or pattern) every time the app opens |
| 2 | Backup folders | Which phone folders to back up |
| 3 | Home (Library) | Classic: day cards. Journal: memory + list of days |
| 4 | Photo viewer & details | Swipe between photos; bottom sheet with actions, date, place, albums, tags |
| 5 | Multi-select & add to album | Long-press then drag to select; album sheet |
| 6 | Albums | Smart albums and your own |
| 7 | Search | Filter chips, "browse by" |
| 8 | Library & settings | Backup status, storage and cost, tidy-up tools |
| 9 | Duplicates review | Keep best, rest to recycle bin |
| — | Collections | People, trips, albums, tidy up; sections can be reordered |
| — | Backup settings | Material switches, Wi-Fi only / any network, snackbar with Undo |
| — | Appearance | Theme (Classic / Journal) and dark mode (System / Light / Dark) |
| D | Card-stack sorting | Swipe to keep, remove or add to album |
| E | Stories by day | Full-screen memories with progress bars |

## 5. Motion

- Material **emphasized** easing `cubic-bezier(0.2, 0, 0, 1)`, about 500 ms, for things that change shape (a day card
  opening to full screen); **emphasized decelerate** for things arriving (sheets, photos), **accelerate** for things
  leaving.
- **Opaque scrims**: whenever one layer sits over another (an opened day, a sheet, the viewer), a dark backdrop
  (black 32–60%, with blur where supported) fades in behind it, so nothing shows through by accident.
- Photos in an opened day settle in one after another (about 30 ms apart).
- Built with React Native Reanimated and shared-element transitions.

## 6. Usability rules

- Backup status always visible on Home (progress ring).
- Undo instead of "Are you sure?" for deletes and settings (snackbar, a few seconds).
- Main actions within thumb reach; Close for an opened day at the top of its card.
- Long-press then drag to select many photos, with a light vibration per photo.

## 7. Logo

Option 1, **stacked cards**: three fanned photo cards in blues on navy `#1A2333`, the front card with a small
landscape and sun. Used for the launcher icon (`app/android/app/src/main/res`) and `src/components/AppMark.tsx`.
