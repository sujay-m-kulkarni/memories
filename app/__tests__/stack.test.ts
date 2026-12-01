import { CARD_HEIGHT, cardLayout, sampleDays, STACK_STEP, STACK_TOP } from '../src/features/home/stack';

const H = 844;

describe('stacked days layout', () => {
  test('closed: each card sits one step lower and on top of the one before', () => {
    const a = cardLayout(0, 6, -1, H);
    const b = cardLayout(1, 6, -1, H);
    expect(a.top).toBe(STACK_TOP);
    expect(b.top).toBe(STACK_TOP + STACK_STEP);
    expect(b.zIndex).toBeGreaterThan(a.zIndex);
    expect(a.height).toBe(CARD_HEIGHT);
  });

  test('closed: cards further back are a little smaller, the front one full size', () => {
    expect(cardLayout(5, 6, -1, H).scale).toBe(1);
    expect(cardLayout(0, 6, -1, H).scale).toBeLessThan(1);
    expect(cardLayout(0, 40, -1, H).scale).toBeGreaterThanOrEqual(0.85);
  });

  test('open: the tapped card fills the screen above everything', () => {
    const l = cardLayout(2, 6, 2, H);
    expect(l).toMatchObject({ top: 0, inset: 0, height: H, radius: 0, opacity: 1 });
    expect(l.zIndex).toBeGreaterThan(cardLayout(5, 6, 2, H).zIndex);
  });

  test('open: earlier cards bunch up and fade, later ones slide off the bottom', () => {
    const before = cardLayout(1, 6, 3, H);
    const after = cardLayout(4, 6, 3, H);
    expect(before.opacity).toBeGreaterThan(0);
    expect(before.top).toBeLessThan(cardLayout(1, 6, -1, H).top);
    expect(after.opacity).toBe(0);
    expect(after.top).toBeGreaterThan(H);
  });

  test('sample days have 15 tiles each from the given tones', () => {
    const days = sampleDays(['#111111', '#222222']);
    expect(days).toHaveLength(6);
    days.forEach(d => {
      expect(d.tones).toHaveLength(15);
      d.tones.forEach(t => expect(['#111111', '#222222']).toContain(t));
    });
  });
});
