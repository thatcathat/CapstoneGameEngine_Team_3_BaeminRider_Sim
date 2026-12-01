// The call screen (key 1 in the game) as a phone app: today's status and wallet, the map with the zones open
// today, then the two calls. Keys 1 and 2 accept like in the game; Esc undoes it so the mock can be replayed.

import {useCallback, useEffect, useState} from 'react';
import {Bike, Clock, Lock, MapPin, Store} from 'lucide-react';
import {Button} from '@astryxdesign/core/Button';
import {Card} from '@astryxdesign/core/Card';
import {Divider} from '@astryxdesign/core/Divider';
import {Icon} from '@astryxdesign/core/Icon';
import {Layout, LayoutContent, LayoutFooter, LayoutHeader} from '@astryxdesign/core/Layout';
import {List, ListItem} from '@astryxdesign/core/List';
import {HStack, StackItem, VStack} from '@astryxdesign/core/Stack';
import {Heading, Text} from '@astryxdesign/core/Text';
import {useToast} from '@astryxdesign/core/Toast';
import {Token} from '@astryxdesign/core/Token';
import {day, lateReward, offers, orderNumber, reward, tierLabel, timeLimit, won, zoneNames, type Offer} from '../data';



function Figure({label, value, isMain = false}: {label: string; value: string; isMain?: boolean}) {
  return (
    <VStack gap={0.5}>
      <Text type="supporting" color="secondary">
        {label}
      </Text>
      <Text type={isMain ? 'large' : 'body'} weight={isMain ? 'bold' : 'normal'} color={isMain ? 'primary' : 'secondary'} hasTabularNumbers>
        {value}
      </Text>
    </VStack>
  );
}

function CallCard({offer, slot, isAccepted, isBlocked, onAccept}: {
  offer: Offer;
  slot: number;
  isAccepted: boolean;
  isBlocked: boolean;
  onAccept: () => void;
}) {
  const [isOpen, setIsOpen] = useState(false);
  const pay = reward(offer.distance);
  return (
    <Card elevation={isAccepted ? 'med' : 'low'} variant={isAccepted ? 'green' : 'default'} padding={4}>
      <VStack gap={3}>
        <HStack hAlign="between" vAlign="center">
          <HStack gap={2} vAlign="center">
            <Token label={String(slot)} size="sm" color="gray" />
            <Text type="label" color="secondary">
              {`주문 ${orderNumber(offer)}`}
            </Text>
          </HStack>
          <Token label={`${offer.distance}m · ${tierLabel(offer.distance)}`} size="sm" color="blue" icon={<Icon icon={Bike} size="sm" />} />
        </HStack>
        <List density="compact" edge="flush">
          <ListItem
            startContent={<Icon icon={Store} color="accent" />}
            label={offer.restaurant}
            description={`수령 · ${zoneNames[offer.pickupZone]} · ${offer.food}`}
          />
          <ListItem
            startContent={<Icon icon={MapPin} color="error" />}
            label={offer.customer}
            description={`전달 · ${zoneNames[offer.destinationZone]}`}
          />
        </List>
        <HStack gap={5} vAlign="start">
          <Figure label="정시" value={won(pay)} isMain />
          <Figure label="지각" value={won(lateReward(pay))} />
          <Figure label="제한 시간" value={`${timeLimit(offer.distance)}초`} />
        </HStack>
        {isOpen && (
          <VStack gap={1}>
            <Divider />
            <Text type="supporting" color="secondary">{`큰길 기준 ${offer.distance}m · ${tierLabel(offer.distance)}`}</Text>
            <Text type="supporting" color="secondary">{`제한 시간 ${timeLimit(offer.distance)}초 · 음식을 받는 순간 시작`}</Text>
            <Text type="supporting" color="secondary">늦어도 배달할 수 있어요 · 지각하면 60%만 받아요</Text>
          </VStack>
        )}
        <HStack gap={2} vAlign="center">
          <StackItem size="fill">
            <Button
              label={isAccepted ? '수락됨' : `${slot}번 콜 수락`}
              variant="primary"
              width="100%"
              isDisabled={isAccepted || isBlocked}
              onClick={onAccept}
            />
          </StackItem>
          <Button label={isOpen ? '접기' : '자세히'} variant="ghost" onClick={() => setIsOpen(!isOpen)} />
        </HStack>
      </VStack>
    </Card>
  );
}

export default function CallScreen() {
  const showToast = useToast();
  const [accepted, setAccepted] = useState<number | null>(null);

  const accept = useCallback(
    (index: number) => {
      if (accepted !== null || index >= offers.length) return;
      setAccepted(index);
      const offer = offers[index];
      showToast({body: `주문 ${orderNumber(offer)} 수락 · ${offer.restaurant}에서 음식을 받으세요`});
    },
    [accepted, showToast],
  );

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === '1') accept(0);
      else if (event.key === '2') accept(1);
      else if (event.key === 'Escape') setAccepted(null);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [accept]);

  return (
    <Card width={390} height={844} maxWidth="100%" padding={0} elevation="high">
      <Layout
        header={
          <LayoutHeader hasDivider padding={4}>
            <HStack hAlign="between" vAlign="center">
              <VStack gap={0.5}>
                <Heading level={2}>{accepted === null ? `새 콜 ${offers.length}건` : '배달 시작'}</Heading>
                <Text type="supporting" color="secondary">{`${day.number}일차 · 영업 종료까지 ${day.remaining}`}</Text>
              </VStack>
              <Token label="시간 정지" size="sm" color="yellow" icon={<Icon icon={Clock} size="sm" />} />
            </HStack>
          </LayoutHeader>
        }
        content={
          <LayoutContent padding={4}>
            <VStack gap={4}>
              <Card variant="muted" padding={3}>
                <HStack hAlign="between">
                  <Figure label="현금" value={won(day.cash)} isMain />
                  <Figure label="남은 빚" value={won(day.debt)} />
                  <Figure label="오늘 완료" value={`${day.completed}건`} />
                </HStack>
              </Card>

              {offers.map((offer, index) => (
                <CallCard
                  key={offer.number}
                  offer={offer}
                  slot={index + 1}
                  isAccepted={accepted === index}
                  isBlocked={accepted !== null && accepted !== index}
                  onAccept={() => accept(index)}
                />
              ))}

              <Text type="label" color="secondary">오늘 열린 구역</Text>
              <Card padding={0} elevation="low">
                <VStack gap={0}>
                  <img src="/map.png" alt="명지대 넓은 맵 지도" width="100%" />
                  <HStack gap={2} padding={3} wrap="wrap">
                    {day.openZones.map(zone => (
                      <Token key={zone} label={zoneNames[zone]} size="sm" color="green" />
                    ))}
                    {day.closedZones.map(zone => (
                      <Token key={zone} label={`${zone} 잠김`} size="sm" color="gray" icon={<Icon icon={Lock} size="sm" />} />
                    ))}
                  </HStack>
                </VStack>
              </Card>
            </VStack>
          </LayoutContent>
        }
        footer={
          <LayoutFooter hasDivider padding={3}>
            <Text type="supporting" color="secondary" justify="center" display="block">
              1 · 2 키로 수락 · Esc 다시 고르기 (시안)
            </Text>
          </LayoutFooter>
        }
      />
    </Card>
  );
}
