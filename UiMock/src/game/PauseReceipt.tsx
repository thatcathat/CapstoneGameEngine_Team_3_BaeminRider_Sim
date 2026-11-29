// The pause screen as a receipt (user choice 2026-11-30): Esc dims the game, stops time and slides a receipt up from
// the bottom, a mid-day tally of today (deliveries so far, the one still running, today's pay, cash and debt) with
// "keep delivering", "settings" and "back to title". Settings is the same sheet turned over: mouse sensitivity,
// shake strength, screen mode, sound volume and a read-only list of the keys (the only place they are listed, as the
// key prompt under the screen is gone). Back to title asks once more, as the day is not saved. The paper runs on
// past the bottom of the screen, as if still coming out of a printer, and its top is torn (user request 2026-11-30;
// a rolled-up top was tried and dropped).

import type {CSSProperties} from 'react';
import {Button} from '@astryxdesign/core/Button';
import {SegmentedControl, SegmentedControlItem} from '@astryxdesign/core/SegmentedControl';
import {Slider} from '@astryxdesign/core/Slider';
import {HStack, VStack} from '@astryxdesign/core/Stack';
import {Heading, Text} from '@astryxdesign/core/Text';
import {Theme} from '@astryxdesign/core/theme';
import {defaultThemeSlug, themes} from '../astryx-themes';
import {won} from '../data';
import './receipt.css';

export type Delivery = {number: number; shop: string; customer: string; pay: number; isLate: boolean};
export type Settings = {sensitivity: number; shake: number; isFullscreen: boolean; volume: number};

const KEYS: [string, string][] = [
  ['WASD', '이동'], ['마우스', '시점'], ['Space', '점프'], ['F · 클릭', '주먹 · 전달'],
  ['Tab', '콜 · 주문'], ['M', '지도'], ['R', '안전한 곳으로'], ['Esc', '일시정지'],
];
const SHOWN = 5;
// The paper's torn top: teeth every 16 px across the 520 px sheet. Its bottom runs off the screen.
const TORN_TOP = (() => {
  const top: string[] = [];
  for (let x = 0; x <= 520; x += 16) top.push(`${x}px 8px`, `${Math.min(520, x + 8)}px 0px`);
  return {clipPath: `polygon(${[...top, '520px 8px', '520px 100%', '0px 100%'].join(', ')})`} as CSSProperties;
})();

function Rule() {
  return <VStack gap={0} className="receipt-rule" />;
}

function Line({left, right, isStrong}: {left: string; right: string; isStrong?: boolean}) {
  return (
    <HStack hAlign="between" vAlign="center" gap={2}>
      <Text type={isStrong ? 'body' : 'supporting'} weight={isStrong ? 'bold' : 'normal'} color="primary" maxLines={1}>{left}</Text>
      <Text type={isStrong ? 'body' : 'supporting'} weight={isStrong ? 'bold' : 'normal'} hasTabularNumbers>{right}</Text>
    </HStack>
  );
}

export default function PauseReceipt(props: {
  isOpen: boolean;
  page: 'receipt' | 'settings';
  dayNumber: number;
  phase: string;
  deliveries: Delivery[];
  running: string | null;
  cash: number;
  debt: number;
  settings: Settings;
  isConfirmingQuit: boolean;
  onSettings: (next: Settings) => void;
  onResume: () => void;
  onOpenSettings: () => void;
  onBack: () => void;
  onQuit: () => void;
  onCancelQuit: () => void;
}) {
  const {settings, deliveries} = props;
  const earned = deliveries.reduce((sum, d) => sum + d.pay, 0);
  const shown = deliveries.slice(-SHOWN);
  return (
    <VStack gap={0} className={props.isOpen ? 'receipt-slot' : 'receipt-slot is-away'}>
      {/* The paper stays light whatever the page's colour mode, like real paper. */}
      <Theme theme={themes[defaultThemeSlug]} mode="light">
        <VStack gap={0} className={props.page === 'settings' ? 'receipt-card is-turned' : 'receipt-card'}>
          <VStack gap={0} className="receipt-face" style={TORN_TOP}>
            <VStack gap={2} className="receipt-content">
              <VStack gap={0.5} hAlign="center">
                <Heading level={3}>라이더콜 중간 정산</Heading>
                <Text type="supporting" color="secondary">{`${props.dayNumber}일차 · ${props.phase} · 일시정지 중`}</Text>
              </VStack>
              <Rule />
              <Text type="supporting" color="secondary">오늘 배달</Text>
              {shown.length === 0 && <Text type="supporting" color="secondary">아직 없어요</Text>}
              {deliveries.length > SHOWN && <Text type="supporting" color="secondary">{`외 ${deliveries.length - SHOWN}건`}</Text>}
              {shown.map(d => (
                <Line key={d.number} left={`#${String(d.number).padStart(3, '0')} ${d.shop} → ${d.customer}님${d.isLate ? ' (지각)' : ''}`} right={won(d.pay)} />
              ))}
              {props.running && <Text type="supporting" color="secondary" maxLines={1}>{props.running}</Text>}
              <Rule />
              <Line left={`오늘 수입 ${deliveries.length}건`} right={won(earned)} isStrong />
              <Line left="보유 현금" right={won(props.cash)} />
              <Line left="남은 빚" right={won(props.debt)} />
              <Rule />
              <VStack gap={1.5}>
                <Button label="계속 배달하기  Esc" variant="primary" width="100%" onClick={props.onResume} />
                <Button label="설정" width="100%" onClick={props.onOpenSettings} />
                {props.isConfirmingQuit ? (
                  <HStack gap={1.5}>
                    <Button label="정말 나가기" variant="destructive" width="100%" onClick={props.onQuit} />
                    <Button label="취소" variant="ghost" width="100%" onClick={props.onCancelQuit} />
                  </HStack>
                ) : (
                  <Button label="타이틀로" variant="ghost" width="100%" onClick={props.onQuit} />
                )}
              </VStack>
              <VStack gap={0} hAlign="center">
                <Text type="supporting" color="secondary">타이틀로 가면 오늘 하루는 처음부터 다시 해요</Text>
              </VStack>
            </VStack>
          </VStack>

          <VStack gap={0} className="receipt-face is-back" style={TORN_TOP}>
            <VStack gap={2} className="receipt-content">
              <VStack gap={0} hAlign="center"><Heading level={3}>설정</Heading></VStack>
              <Rule />
              <Slider label="마우스 감도" value={settings.sensitivity} min={25} max={200} step={5} valueDisplay="text"
                formatValue={v => `${v}%`} onChange={(v: number) => props.onSettings({...settings, sensitivity: v})} />
              <Slider label="흔들림 세기" description="사고·착지 때 카메라와 폰·회중시계가 흔들리는 정도" value={settings.shake} min={0} max={100}
                step={10} valueDisplay="text" formatValue={v => (v === 0 ? '끔' : `${v}%`)} onChange={(v: number) => props.onSettings({...settings, shake: v})} />
              <VStack gap={1}>
                <Text type="label">화면 모드</Text>
                <SegmentedControl label="화면 모드" value={settings.isFullscreen ? 'full' : 'window'} size="sm"
                  onChange={value => props.onSettings({...settings, isFullscreen: value === 'full'})}>
                  <SegmentedControlItem value="full" label="전체 화면" />
                  <SegmentedControlItem value="window" label="창" />
                </SegmentedControl>
              </VStack>
              <Slider label="소리 크기" description="지금은 소리가 거의 없어요" value={settings.volume} min={0} max={100} step={10}
                valueDisplay="text" formatValue={v => `${v}%`} onChange={(v: number) => props.onSettings({...settings, volume: v})} />
              <Rule />
              <Text type="supporting" color="secondary">조작 키</Text>
              <VStack gap={1}>
                {[0, 2, 4, 6].map(i => (
                  <HStack key={i} gap={2}>
                    {KEYS.slice(i, i + 2).map(([key, what]) => (
                      <HStack key={key} gap={1.5} vAlign="center" className="receipt-key">
                        <Text type="supporting" weight="bold">{key}</Text>
                        <Text type="supporting" color="secondary">{what}</Text>
                      </HStack>
                    ))}
                  </HStack>
                ))}
              </VStack>
              <Rule />
              <Button label="돌아가기  Esc" width="100%" onClick={props.onBack} />
            </VStack>
          </VStack>
        </VStack>
      </Theme>
    </VStack>
  );
}
