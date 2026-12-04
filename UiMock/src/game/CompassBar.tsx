// The compass bar at the top middle of the game screen (user decision 2026-12-04, replacing the arrow bubble by the
// rider and the on-screen destination and truck pills). A dark strip whose ticks run sideways as the camera turns:
// 북·동·남·서 every 90 degrees (north as on the big map), a mid tick every 45 and a small one every 15. The small
// triangle in the middle is where the camera looks. Markers sit on the strip at their bearing, with a label hanging
// under it (the distance, or the truck's name and distance); one outside the strip's 180 degrees waits at its end
// with a chevron toward it. The frame loop moves the ticks and markers straight from the source, so React only
// re-renders when the markers or their labels change.

import {useEffect, useRef, type CSSProperties} from 'react';
import {ChevronLeft, ChevronRight, type LucideIcon} from 'lucide-react';
import {Icon} from '@astryxdesign/core/Icon';
import {HStack, VStack} from '@astryxdesign/core/Stack';
import {Text} from '@astryxdesign/core/Text';
import type {Spot} from '../data';
import './compass.css';

export type CompassMarker = {key: string; spot: () => Spot; color: string; icon: LucideIcon; label: string};
// The camera's yaw (0 is north, +z; positive turns right) and the rider's spot, read every frame.
export type CompassSource = {yaw: number; x: number; z: number};

// Stage pixels: the strip shows 180 degrees. A marker past it stops EDGE in from the end, leaving room for its
// chevron inside the bar.
const WIDTH = 720, SPAN = 180, PER_DEGREE = WIDTH / SPAN, EDGE = 44;
const LETTERS: Record<number, string> = {0: '북', 90: '동', 180: '남', 270: '서'};
// Ticks from -180 to 540 degrees, so any yaw has 90 degrees of ticks on each side without wrapping.
const DEGREES = Array.from({length: 720 / 15 + 1}, (_, i) => -180 + i * 15);

const wrap = (degrees: number) => ((((degrees + 180) % 360) + 360) % 360) - 180;

export default function CompassBar({source, markers, isHidden}: {
  source: CompassSource;
  markers: CompassMarker[];
  isHidden: boolean;
}) {
  const stripRef = useRef<HTMLElement>(null);
  const markerRefs = useRef<(HTMLElement | null)[]>([]);
  const markersRef = useRef(markers);
  markersRef.current = markers;

  useEffect(() => {
    let frame = 0;
    const loop = () => {
      const yaw = ((source.yaw % 360) + 360) % 360;
      if (stripRef.current) stripRef.current.style.transform = `translateX(${WIDTH / 2 - (yaw + 180) * PER_DEGREE}px)`;
      markersRef.current.forEach((marker, index) => {
        const element = markerRefs.current[index];
        if (!element) return;
        const spot = marker.spot();
        const bearing = (Math.atan2(spot.x - source.x, spot.z - source.z) * 180) / Math.PI;
        const x = WIDTH / 2 + wrap(bearing - yaw) * PER_DEGREE;
        const edge = x < EDGE ? 'left' : x > WIDTH - EDGE ? 'right' : '';
        element.style.transform = `translateX(${Math.min(WIDTH - EDGE, Math.max(EDGE, x))}px)`;
        if (element.dataset.edge !== edge) element.dataset.edge = edge;
      });
      frame = requestAnimationFrame(loop);
    };
    frame = requestAnimationFrame(loop);
    return () => cancelAnimationFrame(frame);
  }, [source]);

  return (
    <VStack gap={0} className={isHidden ? 'stage-layer compass is-hidden' : 'stage-layer compass'}>
      <VStack gap={0} className="compass-track">
        <VStack ref={stripRef} gap={0} className="compass-strip">
          {DEGREES.map(degrees => {
            const turn = ((degrees % 360) + 360) % 360;
            const at = {'--at': `${(degrees + 180) * PER_DEGREE}px`} as CSSProperties;
            return LETTERS[turn] ? (
              <VStack key={degrees} gap={0} className={turn === 0 ? 'compass-letter is-north' : 'compass-letter'} style={at}>
                <Text weight="bold">{LETTERS[turn]}</Text>
              </VStack>
            ) : (
              <VStack key={degrees} gap={0} className={turn % 45 === 0 ? 'compass-tick is-mid' : 'compass-tick'} style={at} />
            );
          })}
        </VStack>
      </VStack>
      <VStack gap={0} className="compass-center" />
      <VStack gap={0} className="compass-markers">
        {markers.map((marker, index) => (
          <VStack key={marker.key} ref={element => { markerRefs.current[index] = element; }} gap={0} className="compass-marker"
            style={{'--marker': marker.color} as CSSProperties}>
            <HStack gap={0} vAlign="center" className="compass-pin">
              <Icon icon={ChevronLeft} size="sm" className="compass-chevron is-left" />
              <VStack gap={0} hAlign="center" vAlign="center" className="compass-dot">
                <Icon icon={marker.icon} size="sm" />
              </VStack>
              <Icon icon={ChevronRight} size="sm" className="compass-chevron is-right" />
            </HStack>
            <VStack gap={0} className="compass-label">
              <Text type="supporting" weight="bold" hasTabularNumbers>{marker.label}</Text>
            </VStack>
          </VStack>
        ))}
      </VStack>
    </VStack>
  );
}
