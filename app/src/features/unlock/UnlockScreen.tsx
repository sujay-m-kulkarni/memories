import React, { useCallback, useEffect, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { AppMark } from '../../components/AppMark';
import { APP_NAME } from '../../brand';
import { isSetUp, messageFor, setUp, unlock, type UnlockResult } from '../../security/phoneLock';
import { useSession } from '../../store/session';
import { colors } from '../../theme';

const POINTS = [
  'Opens only on this phone, with your screen lock',
  'Originals kept untouched, never compressed',
  'Deleted photos can be restored for 30 days',
];

export function UnlockScreen() {
  const setUnlocked = useSession(s => s.setUnlocked);
  const [ready, setReady] = useState<boolean | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');

  useEffect(() => {
    isSetUp().then(setReady).catch(() => setReady(false));
  }, []);

  const finish = useCallback(
    (r: UnlockResult) => {
      if (r === 'unlocked') {
        setUnlocked(true);
      } else {
        setMessage(messageFor(r));
      }
    },
    [setUnlocked],
  );

  const onPress = useCallback(async () => {
    setBusy(true);
    setMessage('');
    try {
      if (ready) {
        finish(await unlock());
      } else {
        // First run: create the Keystore entry, then prove the lock works straight away.
        const made = await setUp(`set-up ${new Date().toISOString()}`);
        if (made !== 'unlocked') {
          finish(made);
          return;
        }
        setReady(true);
        finish(await unlock());
      }
    } finally {
      setBusy(false);
    }
  }, [ready, finish]);

  return (
    <SafeAreaView style={styles.root}>
      <View style={styles.top}>
        <AppMark size={72} />
        <Text style={styles.title}>{APP_NAME}</Text>
        <Text style={styles.lead}>Your private photo library, stored in your own Azure account.</Text>
        <View style={styles.points}>
          {POINTS.map(p => (
            <View key={p} style={styles.point}>
              <View style={styles.dot} />
              <Text style={styles.pointText}>{p}</Text>
            </View>
          ))}
        </View>
      </View>

      <View style={styles.bottom}>
        {ready === false && (
          <View style={styles.note}>
            <Text style={styles.noteText}>
              First time on this phone: Memories will use your screen lock to keep the app private.
              Pairing with your Azure library comes in a later release.
            </Text>
          </View>
        )}
        <Pressable
          accessibilityRole="button"
          disabled={busy || ready === null}
          onPress={onPress}
          style={({ pressed }) => [styles.button, pressed && styles.pressed]}>
          {busy ? (
            <ActivityIndicator color={colors.onPrimary} />
          ) : (
            <Text style={styles.buttonText}>{ready ? 'Unlock with phone lock' : 'Set up with phone lock'}</Text>
          )}
        </Pressable>
        <Text style={message ? styles.error : styles.hint}>
          {message || 'Fingerprint, face, PIN or pattern'}
        </Text>
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.bg, paddingHorizontal: 28, paddingBottom: 28 },
  top: { paddingTop: 72 },
  title: { color: colors.ink, fontSize: 30, fontWeight: '700', marginTop: 24, marginBottom: 8 },
  lead: { color: colors.soft, fontSize: 16, lineHeight: 24 },
  points: { marginTop: 32, gap: 16 },
  point: { flexDirection: 'row', alignItems: 'center', gap: 14 },
  dot: { width: 10, height: 10, borderRadius: 5, backgroundColor: colors.ok },
  pointText: { color: colors.ink, fontSize: 15, flex: 1 },
  bottom: { marginTop: 'auto', gap: 14 },
  note: { backgroundColor: colors.surface, borderColor: colors.border, borderWidth: 1, borderRadius: 14, padding: 14 },
  noteText: { color: colors.soft, fontSize: 14, lineHeight: 20 },
  button: {
    height: 52,
    borderRadius: 26,
    backgroundColor: colors.primary,
    alignItems: 'center',
    justifyContent: 'center',
  },
  pressed: { opacity: 0.85 },
  buttonText: { color: colors.onPrimary, fontSize: 16, fontWeight: '600' },
  hint: { color: colors.muted, fontSize: 13, textAlign: 'center' },
  error: { color: colors.danger, fontSize: 13, textAlign: 'center' },
});
