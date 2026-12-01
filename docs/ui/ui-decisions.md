# UI decisions

The planned screens, browse styles and logo options are on the design canvas
"Photo App – Planned Screens" (Claude artifact, private to Sujay):
https://claude.ai/artifact/PPXQMrMLdyvsxPhLCKv5w9

## Look

Dark theme: background `#0E1013`, surfaces `#16191E`, text `#E8EAED`, accent blue `#8AB4F8`, font Inter
(system font in the app for now). Photos stay the brightest thing on screen.

## Screens (planned)

1. Unlock with phone lock (first time: pair the phone)
2. Backup setup: folders, Wi-Fi only, while charging, videos, keep originals
3. Photos timeline: grid by date, year scroller, backup status
4. Photo viewer with details (edit date or place, albums, tags)
5. Multi-select with "Add to album"
6. Albums: smart albums and your own
7. Search with filters and "browse by"
8. Library: backup progress, storage and cost, tools and settings
9. Duplicates review

## Browse styles

Chosen: **B · Stacked days** for home, **D · Card stack** for sorting a day, **E · Stories** for memories.
Also on the canvas: cover flow, shelves, hero with film strip.

## Logo

Option 1, **stacked cards**: three fanned photo cards in blues on navy `#1A2333`, the front card with a small
landscape and sun. Used for the launcher icon (`app/android/app/src/main/res`) and `src/components/AppMark.tsx`.
