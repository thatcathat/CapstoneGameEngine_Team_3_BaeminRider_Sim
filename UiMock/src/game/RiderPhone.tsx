// The rider's phone app: a rider-app layout (status bar, map with the call pins, call cards with one big accept
// button, tab bar) in a delivery-app look (white, bold black type, round cards, mint actions).

import type {CSSProperties, ReactNode} from 'react';
import {BatteryFull, Bike, CircleCheck, House, MapPin, Signal, Store, UserRound, Wallet, Wifi} from 'lucide-react';
import {Button} from '@astryxdesign/core/Button';
import {Card} from '@astryxdesign/core/Card';
import {Divider} from '@astryxdesign/core/Divider';
import {Icon} from '@astryxdesign/core/Icon';
import {List, ListItem} from '@astryxdesign/core/List';
import {HStack, StackItem, VStack} from '@astryxdesign/core/Stack';
import {Heading, Text} from '@astryxdesign/core/Text';
import {Token} from '@astryxdesign/core/Token';
import {day, lateReward, mapPercent, offers, orderNumber, reward, rider, tierLabel, timeLimit, won, zoneNames, type Offer, type Spot} from '../data';

function pinStyle(spot: Spot): CSSProperties {
  const {left, top} = mapPercent(spot);
  return {'--pin-left': left, '--pin-top': top} as CSSProperties;
}

function StatusBar({dayNumber}: {dayNumber: number}) {
  return (
    <HStack hAlign="between" vAlign="center" paddingInline={6} paddingBlockStart={4} paddingBlockEnd={1}>
      {/* No clock: the time of day is the sundial's job (user decision 2026-11-30). The day number moved here from
          the pocket watch when the watch was dropped (user decision 2026-12-04). */}
      <Text type="label" weight="bold" hasTabularNumbers>{`${dayNumber}일차 · 빚 ${won(day.debt)}`}</Text>
      <HStack gap={1} vAlign="center">
        <Icon icon={Signal} size="sm" />
        <Icon icon={Wifi} size="sm" />
        <Icon icon={BatteryFull} size="sm" />
      </HStack>
    </HStack>
  );
}

function AppBar() {
  return (
    <HStack hAlign="between" vAlign="center" paddingInline={5} paddingBlock={2}>
      <HStack gap={2} vAlign="center">
        <Heading level={2} weight="bold">라이더콜</Heading>
        <Token label="운행 중" size="sm" color="green" />
      </HStack>
      <VStack gap={0} hAlign="end">
        <Text type="supporting" color="secondary">오늘 수입</Text>
        <Text weight="bold" hasTabularNumbers>{won(day.cash)}</Text>
      </VStack>
    </HStack>
  );
}

function MapPane({accepted}: {accepted: number | null}) {
  return (
    <VStack gap={0} paddingInline={4}>
      <Card padding={0} elevation="low">
        <VStack gap={0} className="map-pane">
          <img src="/map.png" alt="넓은 맵 지도" />
          {offers.map((offer, index) => {
            const isMuted = accepted !== null && accepted !== index;
            return [
              <HStack key={`p${index}`} className={`pin${isMuted ? ' is-muted' : ''}`} style={pinStyle(offer.pickup)}>
                <Token label={`${index + 1} 가게`} size="sm" color="yellow" icon={<Icon icon={Store} size="sm" />} />
              </HStack>,
              <HStack key={`d${index}`} className={`pin${isMuted ? ' is-muted' : ''}`} style={pinStyle(offer.destination)}>
                <Token label={`${index + 1} 손님`} size="sm" color="teal" icon={<Icon icon={MapPin} size="sm" />} />
              </HStack>,
            ];
          })}
          <HStack className="pin" style={pinStyle(rider)}>
            <Token label="나" size="sm" color="blue" icon={<Icon icon={Bike} size="sm" />} />
          </HStack>
        </VStack>
      </Card>
    </VStack>
  );
}

function OfferCard({offer, slot, onAccept}: {offer: Offer; slot: number; onAccept: () => void}) {
  const pay = reward(offer.distance);
  return (
    <Card padding={4} elevation="low">
      <VStack gap={3}>
        <HStack hAlign="between" vAlign="center">
          <HStack gap={2} vAlign="center">
            <Token label={String(slot)} size="sm" color="gray" />
            <Text type="large" weight="bold" hasTabularNumbers>{won(pay)}</Text>
          </HStack>
          <Text type="supporting" color="secondary" hasTabularNumbers>
            {`${offer.distance}m · ${timeLimit(offer.distance)}초 · ${tierLabel(offer.distance)}`}
          </Text>
        </HStack>
        <List density="compact" edge="flush">
          <ListItem
            startContent={<Icon icon={Store} color="yellow" />}
            label={offer.restaurant}
            description={`${zoneNames[offer.pickupZone]} · ${offer.food}`}
          />
          <ListItem
            startContent={<Icon icon={MapPin} color="teal" />}
            label={`${offer.customer}님`}
            description={zoneNames[offer.destinationZone]}
          />
        </List>
        <HStack gap={2} vAlign="center">
          <StackItem size="fill">
            <Button label={`${slot}  수락`} variant="primary" size="lg" width="100%" onClick={onAccept} />
          </StackItem>
          <Text type="supporting" color="secondary" hasTabularNumbers>{`지각 ${won(lateReward(pay))}`}</Text>
        </HStack>
      </VStack>
    </Card>
  );
}

function Accepted({offer, onClose}: {offer: Offer; onClose: () => void}) {
  return (
    <VStack gap={4} padding={4}>
      <HStack gap={2} vAlign="center">
        <Icon icon={CircleCheck} color="success" size="lg" />
        <Heading level={2} weight="bold">배차 완료</Heading>
      </HStack>
      <Card padding={4} elevation="low">
        <VStack gap={3}>
          <HStack hAlign="between" vAlign="center">
            <Text type="label" color="secondary">{`주문 ${orderNumber(offer)} · ${offer.food}`}</Text>
            <Text type="large" weight="bold" hasTabularNumbers>{won(reward(offer.distance))}</Text>
          </HStack>
          <Divider />
          <List density="compact" edge="flush" listStyle="decimal">
            <ListItem label={`${offer.restaurant}에서 음식 받기`} description="가게에 가면 자동으로 받아요" />
            <ListItem label={`${offer.customer}님에게 전달`} description={`${zoneNames[offer.destinationZone]} · 주먹으로 쳐서 전달`} />
          </List>
          <Text type="supporting" color="secondary">{`제한 시간 ${timeLimit(offer.distance)}초 · 음식을 받는 순간 시작`}</Text>
        </VStack>
      </Card>
      <Button label="확인  Esc" variant="primary" size="lg" width="100%" onClick={onClose} />
    </VStack>
  );
}

function TabBar() {
  const tabs = [
    {icon: House, label: '홈'},
    {icon: Bike, label: '콜', isActive: true},
    {icon: Wallet, label: '수입'},
    {icon: UserRound, label: 'MY'},
  ];
  return (
    <VStack gap={0}>
      <Divider />
      <HStack hAlign="around" paddingBlockStart={2} paddingBlockEnd={5}>
        {tabs.map(tab => (
          <VStack key={tab.label} gap={0.5} hAlign="center">
            <Icon icon={tab.icon} color={tab.isActive ? 'primary' : 'disabled'} />
            <Text type="supporting" size="2xs" weight={tab.isActive ? 'bold' : 'normal'} color={tab.isActive ? 'primary' : 'disabled'}>
              {tab.label}
            </Text>
          </VStack>
        ))}
      </HStack>
    </VStack>
  );
}

export default function RiderPhone({accepted, onAccept, onClose, top, dayNumber = day.number}: {
  accepted: number | null;
  onAccept: (index: number) => void;
  onClose: () => void;
  // Shown right under the status bar: the 3D phone's navigation strip, visible even when the phone is down.
  top?: ReactNode;
  dayNumber?: number;
}) {
  return (
    <VStack gap={0} className="phone-screen">
      <StatusBar dayNumber={dayNumber} />
      {top}
      <AppBar />
      <MapPane accepted={accepted} />
      <VStack gap={3} className="phone-scroll" padding={4}>
        {accepted === null ? (
          <>
            <HStack hAlign="between" vAlign="center">
              <Heading level={3} weight="bold">{`새 콜 ${offers.length}건`}</Heading>
              <Text type="supporting" color="secondary">콜을 보는 동안 시간이 멈춰요</Text>
            </HStack>
            {offers.map((offer, index) => (
              <OfferCard key={offer.number} offer={offer} slot={index + 1} onAccept={() => onAccept(index)} />
            ))}
          </>
        ) : (
          <Accepted offer={offers[accepted]} onClose={onClose} />
        )}
      </VStack>
      <TabBar />
    </VStack>
  );
}
