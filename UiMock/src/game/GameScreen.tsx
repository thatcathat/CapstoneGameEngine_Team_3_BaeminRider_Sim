// The 16:9 game screen: the game picture with the HUD where the game puts it (objective card top left, sundial
// and timer top centre, wallet top right, key prompt bottom centre). A new call slides in as a small notice on the
// right; key 1 raises the phone in the right hand (the wallet moves into the phone), 1 or 2 accepts, Esc puts it
// away.

import {useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties} from 'react';
import {Bell, Bike, Clock} from 'lucide-react';
import {Button} from '@astryxdesign/core/Button';
import {Card} from '@astryxdesign/core/Card';
import {Icon} from '@astryxdesign/core/Icon';
import {HStack, VStack} from '@astryxdesign/core/Stack';
import {Heading, Text} from '@astryxdesign/core/Text';
import {Token} from '@astryxdesign/core/Token';
import {day, offers, won} from '../data';
import RiderPhone from './RiderPhone';
import './stage.css';

type Phase = 'waiting' | 'ringing' | 'open' | 'delivering';

function Key({label}: {label: string}) {
  return <Token label={label} size="sm" color="gray" />;
}

export default function GameScreen() {
  const fitRef = useRef<HTMLElement>(null);
  const [scale, setScale] = useState(0.5);
  const [phase, setPhase] = useState<Phase>('ringing');
  const [accepted, setAccepted] = useState<number | null>(null);

  useLayoutEffect(() => {
    const fit = fitRef.current;
    if (!fit) return;
    const observer = new ResizeObserver(entries => setScale(entries[0].contentRect.width / 1920));
    observer.observe(fit);
    return () => observer.disconnect();
  }, []);

  const accept = useCallback((index: number) => {
    if (accepted !== null || index >= offers.length) return;
    setAccepted(index);
  }, [accepted]);

  const close = useCallback(() => {
    setPhase(accepted === null ? 'ringing' : 'delivering');
  }, [accepted]);

  const reset = () => {
    setAccepted(null);
    setPhase('ringing');
  };

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') { if (phase === 'open') close(); return; }
      if (event.key !== '1' && event.key !== '2') return;
      if (phase === 'ringing') { if (event.key === '1') setPhase('open'); return; }
      if (phase === 'open') accept(event.key === '1' ? 0 : 1);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [phase, accept, close]);

  const isOpen = phase === 'open';
  const order = accepted === null ? null : offers[accepted];
  const objective = phase === 'delivering' && order ? `01  ${order.restaurant}에서 음식 받기` : '1  콜 확인';
  // Key hints as [keys, what they do], like the game's prompt bar.
  const prompt: [string[], string][] = isOpen
    ? (accepted === null ? [[['1', '2'], '수락'], [['Esc'], '닫기']] : [[['Esc'], '확인']])
    : phase === 'ringing'
      ? [[['1'], '콜 확인'], [['M'], '지도'], [['Esc'], '일시정지']]
      : [[['F'], '주먹'], [['Space'], '점프'], [['M'], '지도']];

  return (
    <VStack gap={3}>
      <HStack gap={2} hAlign="between" vAlign="center" wrap="wrap">
        <Text type="supporting" color="secondary">
          게임 화면을 눌러 두고 키보드로 조작해요: 1 폰 열기·1번 콜 수락, 2 2번 콜 수락, Esc 폰 닫기
        </Text>
        <HStack gap={2}>
          <Button label="폰 열기" size="sm" onClick={() => setPhase('open')} isDisabled={isOpen} />
          <Button label="폰 닫기" size="sm" onClick={close} isDisabled={!isOpen} />
          <Button label="새 콜 다시 받기" size="sm" variant="ghost" onClick={reset} />
        </HStack>
      </HStack>

      <VStack ref={fitRef} className="stage-fit" gap={0}>
        <VStack gap={0} className="stage" style={{'--stage-scale': scale} as CSSProperties}>
          <VStack gap={0} className="stage-layer hud-objective">
            <VStack gap={0} className="hud-zoom">
            <Card padding={5} elevation="med">
              <VStack gap={1}>
                <Text type="supporting" color="secondary">{phase === 'delivering' && order ? `진행 중 주문 #0${order.number}` : '지도 · 1 콜 확인'}</Text>
                <Heading level={2} weight="bold">{objective}</Heading>
              </VStack>
            </Card>
            </VStack>
          </VStack>

          <VStack gap={0} className="stage-layer hud-clock">
            <VStack gap={0} className="hud-zoom">
            <Card padding={2} elevation="med">
              <HStack gap={2} vAlign="center" paddingInline={2}>
                <Icon icon={Clock} size="sm" />
                <Text weight="bold" hasTabularNumbers>
                  {isOpen ? '시간 정지' : phase === 'delivering' && order ? '음식을 받으면 시작' : `영업 종료까지 ${day.remaining}`}
                </Text>
              </HStack>
            </Card>
            </VStack>
          </VStack>

          <VStack gap={0} className={`stage-layer hud-wallet${isOpen ? ' is-faded' : ''}`}>
            <VStack gap={0} className="hud-zoom">
            <Card padding={4} elevation="med">
              <HStack hAlign="between" vAlign="center">
                <Text type="supporting" color="secondary">{`${day.number}일차`}</Text>
                <VStack gap={0} hAlign="end">
                  <Text type="large" weight="bold" hasTabularNumbers>{`보유 ${won(day.cash)}`}</Text>
                  <Text type="supporting" color="secondary" hasTabularNumbers>{`빚 ${won(day.debt)}`}</Text>
                </VStack>
              </HStack>
            </Card>
            </VStack>
          </VStack>

          <VStack gap={0} className={`stage-layer notice${phase === 'ringing' ? '' : ' is-away'}`}>
            <VStack gap={0} className="hud-zoom">
            <Card padding={4} elevation="high">
              <HStack gap={3} vAlign="center">
                <Card variant="teal" padding={2}>
                  <Icon icon={Bike} size="lg" />
                </Card>
                <VStack gap={0.5}>
                  <HStack gap={1} vAlign="center">
                    <Icon icon={Bell} size="sm" />
                    <Text type="supporting" color="secondary">라이더콜 · 지금</Text>
                  </HStack>
                  <Text weight="bold">{`새 콜 ${offers.length}건이 도착했어요`}</Text>
                  <HStack gap={1} vAlign="center">
                    <Key label="1" />
                    <Text type="supporting" color="secondary">를 눌러 확인</Text>
                  </HStack>
                </VStack>
              </HStack>
            </Card>
            </VStack>
          </VStack>

          <VStack gap={0} className="stage-layer hud-prompt">
            <VStack gap={0} className="hud-zoom">
            <Card padding={2} elevation="med">
              <HStack gap={2} vAlign="center" paddingInline={2}>
                {prompt.map(([keys, action]) => (
                  <HStack key={action} gap={1} vAlign="center" paddingInlineEnd={2}>
                    {keys.map(key => <Key key={key} label={key} />)}
                    <Text type="label">{action}</Text>
                  </HStack>
                ))}
              </HStack>
            </Card>
            </VStack>
          </VStack>

          <VStack gap={0} className={`stage-layer phone${isOpen ? '' : ' is-down'}`}>
            <RiderPhone accepted={accepted} onAccept={accept} onClose={close} />
          </VStack>
        </VStack>
      </VStack>
    </VStack>
  );
}
