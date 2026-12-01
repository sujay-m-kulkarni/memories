import React from 'react';
import { ScrollView, StyleSheet, Text, View } from 'react-native';
import { AppMark } from '../../components/AppMark';
import { APP_NAME } from '../../brand';
import { CHANGELOG } from '../../generated/changelog';
import { colors } from '../../theme';

/** About & what's new: the version history from docs/CHANGELOG.md. */
export function AboutScreen() {
  const latest = CHANGELOG[0]?.version ?? '0.1.0';
  return (
    <ScrollView style={styles.root} contentContainerStyle={styles.content}>
      <View style={styles.head}>
        <AppMark size={56} />
        <View>
          <Text style={styles.name}>{APP_NAME}</Text>
          <Text style={styles.version}>Version {latest}</Text>
        </View>
      </View>
      {CHANGELOG.map(r => (
        <View key={r.version} style={styles.release}>
          <Text style={styles.releaseTitle}>{r.version}</Text>
          {r.points.map(p => (
            <Text key={p} style={styles.point}>
              • {p}
            </Text>
          ))}
        </View>
      ))}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.bg },
  content: { padding: 20, gap: 16 },
  head: { flexDirection: 'row', alignItems: 'center', gap: 16, marginBottom: 8 },
  name: { color: colors.ink, fontSize: 22, fontWeight: '700' },
  version: { color: colors.muted, fontSize: 14, marginTop: 2 },
  release: { backgroundColor: colors.surface, borderColor: colors.border, borderWidth: 1, borderRadius: 14, padding: 16, gap: 6 },
  releaseTitle: { color: colors.ink, fontSize: 16, fontWeight: '600' },
  point: { color: colors.soft, fontSize: 14, lineHeight: 20 },
});
