// Unlocking with the phone's own screen lock: fingerprint, face, PIN or pattern.
//
// A small secret is kept in the Android Keystore behind the phone lock
// (BIOMETRY_ANY_OR_DEVICE_PASSCODE). Reading it back makes Android show its own unlock prompt,
// so the app opens only after the phone owner proves who they are. There is no Memories
// password and no Microsoft sign-in.
//
// Today the secret only marks the phone as set up. Pairing with the Azure backend (a later
// release) will store this phone's device key here instead, behind the same lock.
import * as Keychain from 'react-native-keychain';

export const SERVICE = 'memories.phone-lock';

export type UnlockResult = 'unlocked' | 'cancelled' | 'not-set-up' | 'no-screen-lock' | 'failed';

const prompt = {
  title: 'Unlock Memories',
  subtitle: 'Use your fingerprint, face, PIN or pattern',
  cancel: 'Cancel',
};

/** True once this phone has been set up (the Keystore entry exists). */
export async function isSetUp(): Promise<boolean> {
  return Keychain.hasGenericPassword({ service: SERVICE });
}

/** Creates the Keystore entry behind the phone lock. Needs a screen lock on the phone. */
export async function setUp(marker: string): Promise<UnlockResult> {
  try {
    const ok = await Keychain.setGenericPassword('memories', marker, {
      service: SERVICE,
      accessControl: Keychain.ACCESS_CONTROL.BIOMETRY_ANY_OR_DEVICE_PASSCODE,
      accessible: Keychain.ACCESSIBLE.WHEN_UNLOCKED_THIS_DEVICE_ONLY,
    });
    return ok ? 'unlocked' : 'failed';
  } catch (e) {
    return classifyError(e);
  }
}

/** Shows Android's unlock prompt; resolves to what happened. */
export async function unlock(): Promise<UnlockResult> {
  try {
    const got = await Keychain.getGenericPassword({ service: SERVICE, authenticationPrompt: prompt });
    return got ? 'unlocked' : 'not-set-up';
  } catch (e) {
    return classifyError(e);
  }
}

/** Turns a Keystore error into something the unlock screen can explain. */
export function classifyError(e: unknown): UnlockResult {
  const text = String((e as { message?: string })?.message ?? e).toLowerCase();
  if (/cancel|user canceled|negative button/.test(text)) {
    return 'cancelled';
  }
  if (/no (secure )?lock|not secure|no biometric|enrol|enroll|passcode not set|device credential/.test(text)) {
    return 'no-screen-lock';
  }
  return 'failed';
}

/** The line shown under the unlock button after an attempt. */
export function messageFor(result: UnlockResult): string {
  switch (result) {
    case 'unlocked':
      return '';
    case 'cancelled':
      return 'Unlock was cancelled. Tap the button to try again.';
    case 'not-set-up':
      return 'This phone is not set up yet.';
    case 'no-screen-lock':
      return 'Set a screen lock (PIN, pattern or fingerprint) in Android settings first.';
    default:
      return 'Could not unlock. Try again.';
  }
}
