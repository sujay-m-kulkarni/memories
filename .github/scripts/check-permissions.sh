#!/usr/bin/env bash
# Fails if the APK asks for any Android permission Memories doesn't need.
# Libraries can add permissions through manifest merging; this catches them before a release ships.
# To allow a new permission on purpose, add it to ALLOWED with a comment saying why.
#   bash .github/scripts/check-permissions.sh path/to/app-release.apk
set -euo pipefail
apk="$1"

ALLOWED=(
  android.permission.INTERNET               # talk to your Azure backend
  android.permission.ACCESS_NETWORK_STATE   # Wi-Fi-only backup
  android.permission.USE_BIOMETRIC          # unlock with the phone lock
  android.permission.USE_FINGERPRINT        # same, on older Android (added by react-native-keychain)
  android.permission.READ_MEDIA_IMAGES      # back up photos (Android 13+)
  android.permission.READ_MEDIA_VIDEO       # back up videos (Android 13+)
  android.permission.READ_EXTERNAL_STORAGE  # back up photos and videos (Android 12 and older)
  com.memoriesapp.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION  # added by AndroidX, private to the app
)

aapt=$(ls -d "$ANDROID_HOME"/build-tools/*/ | sort -V | tail -1)aapt
perms=$("$aapt" dump permissions "$apk" | sed -n "s/^uses-permission: name='\([^']*\)'.*/\1/p")
echo "Permissions in the APK:"
echo "$perms"

extra=()
while read -r p; do
  [[ -z "$p" ]] && continue
  ok=false
  for a in "${ALLOWED[@]}"; do [[ "$p" == "$a" ]] && ok=true; done
  $ok || extra+=("$p")
done <<< "$perms"

if (( ${#extra[@]} )); then
  echo "::error::The APK asks for permissions Memories doesn't use: ${extra[*]}. Remove them in the manifest (tools:node=\"remove\") or add them to .github/scripts/check-permissions.sh with a reason."
  exit 1
fi
echo "Permissions OK."
