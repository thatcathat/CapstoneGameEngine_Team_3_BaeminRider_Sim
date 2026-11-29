// The pocket watch held in the left hand (user idea, 2026-11-30): it replaces the sundial at the top of the screen.
// Time stays abstract, as the plan wants: no numbers. Behind a half-round window turns a printed paper disc, day on
// one half and night on the other (user requests 2026-11-30: like a paper sheet inside, turning counterclockwise;
// all day at opening, all night at closing). Over the working day the disc turns half a circle: the night comes in
// from the right while the day leaves on the left, the sun going down a little before closing and the moon at the
// top at closing. Below the window a date window shows the day. Down, only the top of the watch (the window) shows in the bottom-left corner, like the phone shows only
// its top; Tab lifts it in place and the phase name appears.

import type {CSSProperties, Ref} from 'react';
import {VStack} from '@astryxdesign/core/Stack';
import {Text} from '@astryxdesign/core/Text';

export function phaseName(t: number) {
  return t < 0.25 ? '아침' : t < 0.5 ? '점심' : t < 0.75 ? '오후' : t < 1 ? '저녁' : '영업 종료';
}

// Disc turn in degrees (CSS, clockwise positive). The day/night edge printed at the disc's top starts at the right
// horizon (+90: the window is all day) and is carried counterclockwise to the left horizon (-90: all night) at
// closing time. The phase marks on the window sit where that edge is when each phase begins.
export function discAngle(t: number) {
  return 90 - 180 * t;
}

// Each half's picture is drawn upright in the top half of its own 180 px layer, as it looks when it fills the window
// (user request 2026-11-30: the day picture lay on its side). The layer is then turned onto its half of the disc:
// day -90 degrees (shown upright at opening, when the disc is at +90), night +90 (upright at closing, disc at -90).
const CLOUDS = [[22, 52], [124, 40], [40, 74]];
const STARS = [[34, 60], [56, 38], [120, 36], [144, 58], [110, 68], [26, 82], [158, 82], [72, 62]];

export default function PocketWatch({dayT, dayNumber, isOpen, chainRef}: {
  dayT: number;
  dayNumber: number;
  isOpen: boolean;
  chainRef?: Ref<HTMLElement>;
}) {
  return (
    <>
      <VStack ref={chainRef} gap={0} className="watch3d-chain" />
      {/* About 20 px deep: the case's edge shows as the watch turns. */}
      {[-14, -10, -6, -2, 2].map(depth => (
        <VStack key={depth} gap={0} className="watch3d-plate" style={{'--depth': `${depth}px`} as CSSProperties} />
      ))}
      <VStack gap={0} className="watch3d-bow" />
      <VStack gap={0} className="watch3d-crown" />
      <VStack gap={0} className="watch3d-case">
        <VStack gap={0} className="watch3d-face">
          <VStack gap={0} className="watch3d-window">
            <VStack gap={0} className="watch3d-disc" style={{'--turn': `${discAngle(dayT)}deg`} as CSSProperties}>
              <VStack gap={0} className="watch3d-art" style={{'--art-turn': '-90deg'} as CSSProperties}>
                {CLOUDS.map(([x, y]) => (
                  <VStack key={`${x}-${y}`} gap={0} className="watch3d-cloud" style={{'--cx': `${x}px`, '--cy': `${y}px`} as CSSProperties} />
                ))}
                <VStack gap={0} className="watch3d-sun" />
              </VStack>
              <VStack gap={0} className="watch3d-art" style={{'--art-turn': '90deg'} as CSSProperties}>
                {STARS.map(([x, y]) => (
                  <VStack key={`${x}-${y}`} gap={0} className="watch3d-star" style={{'--sx': `${x}px`, '--sy': `${y}px`} as CSSProperties} />
                ))}
                <VStack gap={0} className="watch3d-moon" />
              </VStack>
            </VStack>
            {[0.25, 0.5, 0.75].map(mark => (
              <VStack key={mark} gap={0} className="watch3d-tick" style={{'--tick': `${discAngle(mark)}deg`} as CSSProperties} />
            ))}
            <VStack gap={0} className="watch3d-glass" />
          </VStack>
          <VStack gap={0} className="watch3d-date">
            <Text weight="bold" color="inherit" hasTabularNumbers>{`${dayNumber}일차`}</Text>
          </VStack>
          <VStack gap={0} className={isOpen ? 'watch3d-phase' : 'watch3d-phase is-hidden'}>
            <Text weight="bold" color="inherit">{phaseName(dayT)}</Text>
          </VStack>
        </VStack>
      </VStack>
    </>
  );
}
