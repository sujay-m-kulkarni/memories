import React, { useMemo, useState } from 'react';
import { LayoutAnimation, Pressable, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import type { NativeStackScreenProps } from '@react-navigation/native-stack';
import type { RootStackParamList } from '../../navigation/types';
import { colors, sampleTones } from '../../theme';
import { cardLayout, sampleDays } from './stack';

const HEADS = ['#26364D', '#2E3B2F', '#3A2F2A', '#2F2B3D', '#3A3424', '#26364D'];

// Spring used for every open/close: the card grows to full screen while the others slide away.
const SPRING = LayoutAnimation.create(420, LayoutAnimation.Types.easeInEaseOut, LayoutAnimation.Properties.scaleXY);

type Props = NativeStackScreenProps<RootStackParamList, 'Home'>;

/** Home: the "stacked days" browser. Shows sample days until backup brings real photos. */
export function HomeScreen({ navigation }: Props) {
  const { height } = useWindowDimensions();
  const insets = useSafeAreaInsets();
  const days = useMemo(() => sampleDays(sampleTones), []);
  const [open, setOpen] = useState(-1);

  const toggle = (k: number) => {
    LayoutAnimation.configureNext(SPRING);
    setOpen(cur => (cur === k ? -1 : k));
  };

  return (
    <View style={[styles.root, { paddingTop: insets.top }]}>
      <View style={styles.header}>
        <View>
          <Text style={styles.kicker}>Sample days</Text>
          <Text style={styles.title}>Your days</Text>
        </View>
        <Pressable accessibilityRole="button" onPress={() => navigation.navigate('About')} style={styles.about}>
          <Text style={styles.aboutText}>About</Text>
        </Pressable>
      </View>

      {days.map((d, k) => {
        const l = cardLayout(k, days.length, open, height);
        const isOpen = open === k;
        return (
          <View
            key={d.id}
            style={[
              styles.card,
              {
                top: l.top + (isOpen ? 0 : insets.top),
                left: l.inset,
                right: l.inset,
                height: l.height,
                opacity: l.opacity,
                borderRadius: l.radius,
                zIndex: l.zIndex,
                transform: [{ scale: l.scale }],
              },
            ]}>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={`${isOpen ? 'Close' : 'Open'} ${d.title}`}
              onPress={() => toggle(k)}
              style={[styles.cardHead, { backgroundColor: HEADS[k % HEADS.length] }, isOpen && { paddingTop: insets.top }]}>
              <View style={styles.cardHeadText}>
                <Text style={styles.cardTitle}>{d.title}</Text>
                <Text style={styles.cardSub}>{d.subtitle}</Text>
              </View>
              <Text style={styles.chevron}>{isOpen ? '⌄' : '⌃'}</Text>
            </Pressable>
            <View style={styles.grid}>
              {d.tones.map((t, i) => (
                <View key={i} style={[styles.tile, { backgroundColor: t }]} />
              ))}
            </View>
          </View>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.bg },
  header: { flexDirection: 'row', alignItems: 'flex-start', justifyContent: 'space-between', paddingHorizontal: 20, paddingTop: 16 },
  kicker: { color: colors.muted, fontSize: 13 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '700', marginTop: 4 },
  about: { height: 36, paddingHorizontal: 14, borderRadius: 18, borderWidth: 1, borderColor: '#3C4043', justifyContent: 'center' },
  aboutText: { color: colors.ink, fontSize: 13 },
  card: {
    position: 'absolute',
    backgroundColor: colors.card,
    overflow: 'hidden',
    elevation: 12,
  },
  cardHead: { minHeight: 64, flexDirection: 'row', alignItems: 'center', paddingHorizontal: 16, gap: 12 },
  cardHeadText: { flex: 1, gap: 2, paddingVertical: 12 },
  cardTitle: { color: colors.ink, fontSize: 16, fontWeight: '600' },
  cardSub: { color: colors.soft, fontSize: 13 },
  chevron: { color: colors.ink, fontSize: 20 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', padding: 3, gap: 3 },
  tile: { width: '32.5%', aspectRatio: 1, borderRadius: 6 },
});
