import React from 'react';
import Svg, { G, Path, Rect } from 'react-native-svg';

const BG = '#1A2333';

/** The Memories logo: three fanned photo cards (same drawing as the launcher icon). */
export function AppMark({ size = 72 }: { size?: number }) {
  return (
    <Svg width={size} height={size} viewBox="0 0 108 108" accessibilityLabel="Memories logo">
      <Rect width={108} height={108} rx={26} fill={BG} />
      <G transform="translate(54 54) scale(1.25) translate(-54 -54)">
        <G rotation={-14} origin="50, 56">
          <Rect x={30} y={32} width={40} height={48} rx={7} fill="#3B5170" />
        </G>
        <G rotation={-4} origin="54, 54">
          <Rect x={34} y={30} width={40} height={48} rx={7} fill="#5F82B0" />
        </G>
        <G rotation={8} origin="58, 52">
          <Rect x={38} y={28} width={40} height={48} rx={7} fill="#8AB4F8" />
          <Path d="M44,66 L52,57 L58,63 L63,58 L72,66 Z" fill={BG} />
          <Path d="M64,40 A4,4 0 1,1 63.99,40 Z" fill={BG} />
        </G>
      </G>
    </Svg>
  );
}
