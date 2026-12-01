// Layout of the "stacked days" home screen: one card per day, each stacked a little lower
// than the one before, like Android's recent-apps screen. Tapping a card opens it to full screen
// and slides the cards after it away.

export const STACK_TOP = 96; // below the header
export const STACK_STEP = 104; // how much of each earlier card shows
export const CARD_HEIGHT = 460;
export const COLLAPSED_STEP = 30; // earlier cards bunch up behind an opened one

export type CardLayout = {
  top: number;
  inset: number; // left/right margin
  height: number;
  scale: number;
  opacity: number;
  radius: number;
  zIndex: number;
};

/**
 * Where card `index` of `count` sits. `open` is the index of the opened card, or -1.
 * `screenHeight` is the height an opened card fills.
 */
export function cardLayout(index: number, count: number, open: number, screenHeight: number): CardLayout {
  if (open === -1) {
    const depth = count - 1 - index;
    return {
      top: STACK_TOP + index * STACK_STEP,
      inset: 12,
      height: CARD_HEIGHT,
      scale: Math.max(0.85, 1 - depth * 0.025),
      opacity: 1,
      radius: 20,
      zIndex: index + 1,
    };
  }
  if (index === open) {
    return { top: 0, inset: 0, height: screenHeight, scale: 1, opacity: 1, radius: 0, zIndex: 50 };
  }
  const before = index < open;
  return {
    top: before ? STACK_TOP + index * COLLAPSED_STEP : screenHeight + 60,
    inset: 12,
    height: CARD_HEIGHT,
    scale: 0.9,
    opacity: before ? 0.4 : 0,
    radius: 20,
    zIndex: index + 1,
  };
}

export type Day = { id: string; title: string; subtitle: string; tones: string[] };

/** Sample days shown until backup brings real photos. */
export function sampleDays(tones: string[]): Day[] {
  const days = [
    ['Sun, 2 Nov', 'Home · sample'],
    ['Sat, 8 Nov', 'Lalbagh · sample'],
    ['Fri, 14 Nov', 'Mysuru · sample'],
    ['Sat, 22 Nov', 'Home · sample'],
    ['Sat, 28 Nov', 'Bengaluru · sample'],
    ['Today', 'Backup arrives in a later release'],
  ];
  return days.map(([title, subtitle], k) => ({
    id: `sample-${k}`,
    title,
    subtitle,
    tones: Array.from({ length: 15 }, (_, i) => tones[(i * 7 + k * 3) % tones.length]),
  }));
}
