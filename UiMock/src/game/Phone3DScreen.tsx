// The hand-held 3D phone on the 16:9 game screen. Closed, only its top (status bar and navigation strip: an arrow
// to the shop or the customer, where from and to, the time limit) shows at the bottom right; Tab raises it whole.
// Springs make it lag behind camera turns, dip on a jump, thump on landing and shake on a crash. Notifications are
// flat cards riding on the phone, so they tilt and bounce with it; raised, they sit beside its left edge. The phone
// is the whole HUD: no objective or wallet cards (user decision, 2026-11-29). At the top: the compass bar in the
// middle (CompassBar.tsx) and the hanging sundial at the left (HangingSundial.tsx), which replaced the arrow bubble
// by the rider and the pocket watch (user decision 2026-12-04); the day number is in the phone's status bar.
// Esc pauses: the game dims and a mid-day receipt slides up, with settings on its back (PauseReceipt.tsx).
// Simulated input: drag or Left/Right turns the camera, W walks, Space jumps, C crashes, F picks up, G delivers,
// T moves the day on, K runs the moving-truck event, P drops the phone (preview), Esc pauses.

import {useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties} from 'react';
import {AlertTriangle, BedDouble, Bell, Bike, CircleCheck, Clock, HandCoins, House, Navigation, PackageCheck, Store, Truck} from 'lucide-react';
import {Button} from '@astryxdesign/core/Button';
import {Card} from '@astryxdesign/core/Card';
import {Icon} from '@astryxdesign/core/Icon';
import {HStack, StackItem, VStack} from '@astryxdesign/core/Stack';
import {Text} from '@astryxdesign/core/Text';
import {Token} from '@astryxdesign/core/Token';
import {day, lateReward, offers, reward, rider, timeLimit, won, zoneNames, type Spot} from '../data';
import {Body, clamp, type Pose} from './motion';
import CompassBar, {type CompassMarker} from './CompassBar';
import HangingSundial from './HangingSundial';
import PauseReceipt, {type Delivery, type Settings} from './PauseReceipt';
import {phaseName} from './PocketWatch';
import RiderPhone from './RiderPhone';
import './stage.css';
import './phone3d.css';

type Phase = 'ringing' | 'toShop' | 'toDoor';
type Tone = 'call' | 'ok' | 'warn' | 'money';
type Note = {id: number; tone: Tone; title: string; body: string};

// Stage pixels and degrees. Closed, the phone follows the user's sketch: rolled about 13 degrees clockwise so its
// top edge runs down to the right, its right side and top edge turned toward the viewer, only the top bar on screen.
const OPEN_Y = 50, CLOSED_Y = 1080 - 200;
const OPEN_POSE: Pose = {x: 0, y: OPEN_Y, rx: 4, ry: -10, rz: 3, s: 1};
const CLOSED_POSE: Pose = {x: 0, y: CLOSED_Y, rx: -6, ry: -14, rz: 13, s: 1};
// The captured game camera looks along +x (east); yaw 0 is +z (north), positive turns right.
const START_YAW = 90;
const TURN_SPEED = 110, WALK_SPEED = 7, JUMP_SECONDS = 0.65, CRASH_SECONDS = 0.6;
const PIXELS_PER_DEGREE = 22, PICTURE_WIDTH = 1920 * (1220 / 1080);
const NOTE_SECONDS = 3.5;
// Compass marker colours: the ground ring's, a shade deeper (shop amber, customer teal), and the truck's red orange.
const TO_SHOP = '#f0a014', TO_CUSTOMER = '#14b4a0', TRUCK = '#e2573b';
// The moving truck in the mock: it drives east at this speed until its bed falls off (K again).
const TRUCK_SPEED = 5;
// One working day in the mock, seconds; past 1 is the evening after closing, then the next day starts.
const DAY_SECONDS = 150, OVERTIME = 0.12;
// Paused, the phone drops out of view, as in the game.
const PAUSE_DROP = 460;
// Today so far in the mock, before any delivery made on screen.
const EARLIER: Delivery[] = [
  {number: 12, shop: '가게 1', customer: '민지', pay: 2700, isLate: false},
  {number: 13, shop: '가게 2', customer: '도윤', pay: 1600, isLate: true},
];
const DEFAULT_SETTINGS: Settings = {sensitivity: 100, shake: 100, isFullscreen: true, volume: 100};

const toneIcon = {call: Bell, ok: PackageCheck, warn: AlertTriangle, money: HandCoins};
const toneCard = {call: 'teal', ok: 'green', warn: 'orange', money: 'yellow'} as const;

function bearing(from: Spot, to: Spot) {
  return (Math.atan2(to.x - from.x, to.z - from.z) * 180) / Math.PI;
}

function clock(seconds: number) {
  const whole = Math.ceil(Math.abs(seconds));
  return `${Math.floor(whole / 60)}:${String(whole % 60).padStart(2, '0')}`;
}

function NoteCard({note}: {note: Note}) {
  return (
    <Card padding={3} elevation="high">
      <HStack gap={3} vAlign="center">
        <Card variant={toneCard[note.tone]} padding={2}>
          <Icon icon={toneIcon[note.tone]} size="lg" />
        </Card>
        <VStack gap={0.5}>
          <Text type="supporting" color="secondary">라이더콜 · 지금</Text>
          <Text weight="bold">{note.title}</Text>
          <Text type="supporting" color="secondary">{note.body}</Text>
        </VStack>
      </HStack>
    </Card>
  );
}

export default function Phone3DScreen() {
  const fitRef = useRef<HTMLElement>(null);
  const worldRef = useRef<HTMLElement>(null);
  const phoneRef = useRef<HTMLElement>(null);
  const noteRef = useRef<HTMLElement>(null);
  const [workday, setWorkday] = useState({t: 0, number: day.number});
  const [scale, setScale] = useState(0.5);
  const [phase, setPhase] = useState<Phase>('ringing');
  const [isOpen, setIsOpen] = useState(false);
  const [accepted, setAccepted] = useState<number | null>(null);
  const [pickedAt, setPickedAt] = useState<number | null>(null);
  const [now, setNow] = useState(() => performance.now());
  const [nav, setNav] = useState({yaw: START_YAW, x: rider.x, z: rider.z});
  const [note, setNote] = useState<Note | null>(null);
  const [isNoteShown, setIsNoteShown] = useState(false);
  const [isPaused, setIsPaused] = useState(false);
  const [pausePage, setPausePage] = useState<'receipt' | 'settings'>('receipt');
  const [isConfirmingQuit, setIsConfirmingQuit] = useState(false);
  const [settings, setSettings] = useState<Settings>(DEFAULT_SETTINGS);
  const [deliveries, setDeliveries] = useState<Delivery[]>(EARLIER);
  // The moving-truck event: off, the truck driving, or the bed fallen off (its owner waits there).
  const [truckStage, setTruckStage] = useState<'off' | 'truck' | 'owner'>('off');
  const [isPhoneDropped, setIsPhoneDropped] = useState(false);

  // Everything the frame loop reads or writes, outside React so a frame never re-renders the page.
  const sim = useRef({
    yaw: START_YAW, yawVelocity: 0, dragDegrees: 0, x: rider.x, z: rider.z, walkTime: 0,
    jumpTime: -1, crashTime: -1, isOpen: false, isNoteShown: false, noteTone: 'call' as Tone, keys: new Set<string>(),
    dayT: 0, dayNumber: day.number, isPaused: false, sensitivity: 1, shake: 1,
    truckStage: 'off' as 'off' | 'truck' | 'owner', truck: {x: 0, z: 0},
  });
  const phone = useRef(new Body(CLOSED_POSE, 120, 13));
  // y is the card's drop toward the phone: 0 floating in place, 70 sunk into the phone's top edge.
  const card = useRef(new Body({x: 0, y: 70, rx: 0, ry: 0, rz: 0, s: 0}, 90, 10));
  const noteTimer = useRef<number>(0);
  const warned = useRef(false);

  useLayoutEffect(() => {
    const fit = fitRef.current;
    if (!fit) return;
    const observer = new ResizeObserver(entries => setScale(entries[0].contentRect.width / 1920));
    observer.observe(fit);
    return () => observer.disconnect();
  }, []);

  const notify = useCallback((tone: Tone, title: string, body: string, stays = false) => {
    window.clearTimeout(noteTimer.current);
    setNote({id: performance.now(), tone, title, body});
    setIsNoteShown(true);
    sim.current.isNoteShown = true;
    sim.current.noteTone = tone;
    // Pops up out of the phone's top edge and overshoots a little.
    card.current.springs.s.value = 0.55;
    card.current.kick('y', -700);
    if (!stays) noteTimer.current = window.setTimeout(() => { setIsNoteShown(false); sim.current.isNoteShown = false; }, NOTE_SECONDS * 1000);
  }, []);

  const ring = useCallback(() => {
    setPhase('ringing');
    setAccepted(null);
    setPickedAt(null);
    warned.current = false;
    notify('call', `새 콜 ${offers.length}건이 도착했어요`, 'Tab 을 눌러 콜 확인', true);
  }, [notify]);

  useEffect(() => { ring(); }, [ring]);

  // Other notices stay up beside the raised phone; the new-call one goes, since the calls are on screen now.
  const open = useCallback(() => {
    setIsOpen(true);
    sim.current.isOpen = true;
    if (sim.current.noteTone !== 'call') return;
    setIsNoteShown(false);
    sim.current.isNoteShown = false;
  }, []);

  const close = useCallback(() => {
    setIsOpen(false);
    sim.current.isOpen = false;
    if (accepted === null) { if (phase === 'ringing') notify('call', `새 콜 ${offers.length}건이 도착했어요`, 'Tab 을 눌러 콜 확인', true); return; }
    if (phase === 'ringing') {
      setPhase('toShop');
      notify('ok', '배차 완료', `${offers[accepted].restaurant}으로 가서 음식을 받으세요`);
    }
  }, [accepted, phase, notify]);

  const pickUp = useCallback(() => {
    if (phase !== 'toShop' || accepted === null) return;
    const offer = offers[accepted];
    setPhase('toDoor');
    setPickedAt(performance.now());
    notify('ok', '음식을 받았어요', `${timeLimit(offer.distance)}초 안에 ${offer.customer}님에게 전달`);
  }, [phase, accepted, notify]);

  const deliver = useCallback(() => {
    if (phase !== 'toDoor' || accepted === null || pickedAt === null) return;
    const offer = offers[accepted];
    const isLate = (performance.now() - pickedAt) / 1000 > timeLimit(offer.distance);
    const pay = isLate ? lateReward(reward(offer.distance)) : reward(offer.distance);
    notify('money', `배달 완료 +${won(pay)}`, isLate ? '지각이라 60%만 받았어요' : '정시 배달!');
    setDeliveries(list => [...list, {number: offer.number, shop: offer.restaurant, customer: offer.customer, pay, isLate}]);
    setPhase('ringing');
    setAccepted(null);
    setPickedAt(null);
    window.setTimeout(ring, 4000);
  }, [phase, accepted, pickedAt, notify, ring]);

  const jump = useCallback(() => {
    const s = sim.current;
    if (s.jumpTime >= 0) return;
    s.jumpTime = 0;
    phone.current.kick('y', 260 * s.shake);
    phone.current.kick('rx', 40 * s.shake);
  }, []);

  // Esc: everything stops, the receipt slides up; Esc again goes back a page, then back to the game.
  const pause = useCallback(() => {
    setIsPaused(true);
    sim.current.isPaused = true;
    setPausePage('receipt');
    setIsConfirmingQuit(false);
  }, []);

  const resume = useCallback(() => {
    setIsPaused(false);
    sim.current.isPaused = false;
    setIsConfirmingQuit(false);
  }, []);

  const changeSettings = useCallback((next: Settings) => {
    setSettings(next);
    sim.current.sensitivity = next.sensitivity / 100;
    sim.current.shake = next.shake / 100;
  }, []);

  // Back to title asks once more; in the mock it starts the day over.
  const quit = useCallback(() => {
    if (!isConfirmingQuit) { setIsConfirmingQuit(true); return; }
    resume();
    sim.current.dayT = 0;
    setDeliveries(EARLIER);
    ring();
  }, [isConfirmingQuit, resume, ring]);

  const passTime = useCallback(() => { sim.current.dayT = Math.min(1 + OVERTIME - 0.01, sim.current.dayT + 0.125); }, []);

  // K: the truck turns up 60 m off to the north-east and drives east; K again drops its bed where it is; K once more
  // ends the event.
  const runTruck = useCallback(() => {
    const s = sim.current;
    const next = s.truckStage === 'off' ? 'truck' : s.truckStage === 'truck' ? 'owner' : 'off';
    if (next === 'truck') s.truck = {x: s.x + 40, z: s.z + 45};
    s.truckStage = next;
    setTruckStage(next);
  }, []);

  const dropPhone = useCallback(() => setIsPhoneDropped(value => !value), []);

  const crash = useCallback(() => {
    const s = sim.current;
    s.crashTime = 0;
    const side = Math.random() < 0.5 ? -1 : 1;
    const p = phone.current, k = s.shake;
    p.kick('x', side * 900 * k);
    p.kick('y', 650 * k);
    p.kick('rz', side * 260 * k);
    p.kick('rx', 160 * k);
    p.kick('ry', -side * 140 * k);
    if (phase === 'toDoor') notify('warn', '사고!', '음식은 무사해요. 일어나서 계속 가세요');
  }, [phase, notify]);

  // Keys mirror the game: Tab raises and lowers the phone, Esc lowers it; 1 and 2 pick a call.
  useEffect(() => {
    const down = (event: KeyboardEvent) => {
      const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
      if ([' ', 'ArrowLeft', 'ArrowRight', 'Tab'].includes(key)) event.preventDefault();
      if (event.repeat) { sim.current.keys.add(key); return; }
      if (isPaused) {
        if (key === 'Escape') { if (pausePage === 'settings') setPausePage('receipt'); else resume(); }
        return;
      }
      sim.current.keys.add(key);
      if (key === ' ') jump();
      else if (key === 'c') crash();
      else if (key === 'f') pickUp();
      else if (key === 'g') deliver();
      else if (key === 't') passTime();
      else if (key === 'k') runTruck();
      else if (key === 'p') dropPhone();
      else if (key === 'Tab') { if (isOpen) close(); else open(); }
      else if (key === 'Escape') { if (isOpen) close(); else pause(); }
      else if ((key === '1' || key === '2') && isOpen && phase === 'ringing' && accepted === null) setAccepted(key === '1' ? 0 : 1);
    };
    const up = (event: KeyboardEvent) => {
      sim.current.keys.delete(event.key.length === 1 ? event.key.toLowerCase() : event.key);
    };
    window.addEventListener('keydown', down);
    window.addEventListener('keyup', up);
    return () => { window.removeEventListener('keydown', down); window.removeEventListener('keyup', up); };
  }, [isOpen, phase, accepted, open, close, jump, crash, pickUp, deliver, passTime, runTruck, dropPhone, isPaused, pausePage, pause, resume]);

  // The frame loop: camera, walking, jump and crash feed the springs, which write the transforms.
  useEffect(() => {
    let frame = 0, last = performance.now(), navClock = 0, tickClock = 0;
    const loop = (time: number) => {
      const dt = Math.min(0.05, (time - last) / 1000);
      last = time;
      const s = sim.current;
      const turn = (s.keys.has('ArrowRight') || s.keys.has('e') ? 1 : 0) - (s.keys.has('ArrowLeft') || s.keys.has('q') ? 1 : 0);
      // Paused, nothing moves: no camera, no walking, no time of day.
      const turned = s.isPaused ? 0 : (turn * TURN_SPEED * dt + s.dragDegrees) * s.sensitivity;
      s.dragDegrees = 0;
      s.yaw += turned;
      s.yawVelocity += (turned / Math.max(dt, 0.001) - s.yawVelocity) * (1 - Math.exp(-dt * 10));

      const walking = s.keys.has('w') && !s.isOpen && !s.isPaused;
      if (walking) {
        const r = (s.yaw * Math.PI) / 180;
        s.x += Math.sin(r) * WALK_SPEED * dt;
        s.z += Math.cos(r) * WALK_SPEED * dt;
        s.walkTime += dt;
      }

      let lift = 0;
      if (s.jumpTime >= 0) {
        s.jumpTime += dt;
        const p = s.jumpTime / JUMP_SECONDS;
        if (p >= 1) {
          s.jumpTime = -1;
          phone.current.kick('y', 900);
          phone.current.kick('rx', -90);
          phone.current.kick('rz', (Math.random() - 0.5) * 60);
        } else lift = Math.sin(Math.PI * p);
      }
      let shake = 0;
      if (s.crashTime >= 0) {
        s.crashTime += dt;
        if (s.crashTime > CRASH_SECONDS) s.crashTime = -1;
        else shake = 1 - s.crashTime / CRASH_SECONDS;
      }

      // Turning right swings the phone left and away, like a hand that follows a beat late.
      const base = s.isOpen ? OPEN_POSE : CLOSED_POSE;
      const sway = clamp(s.yawVelocity, -240, 240);
      const step = walking ? Math.sin(s.walkTime * Math.PI * 4) : 0;
      const target: Pose = {
        x: base.x - sway * 0.55,
        y: base.y + lift * 38 + step * 7 + (s.isPaused ? PAUSE_DROP : 0),
        rx: base.rx + lift * 6,
        ry: base.ry - sway * 0.07,
        rz: base.rz + sway * 0.025 + (walking ? Math.sin(s.walkTime * Math.PI * 2) * 1.4 : 0),
        s: 1,
      };
      phone.current.step(target, dt);
      const pose = phone.current.pose;
      const jitter = () => (Math.random() - 0.5) * 2 * shake * s.shake;
      if (phoneRef.current) {
        phoneRef.current.style.transform = `translate3d(${pose.x + jitter() * 14}px, ${pose.y + jitter() * 10}px, 0) `
          + `rotateX(${pose.rx}deg) rotateY(${pose.ry}deg) rotateZ(${pose.rz + jitter() * 2}deg)`;
      }

      if (!s.isPaused) s.dayT += dt / DAY_SECONDS;
      if (!s.isPaused && s.truckStage === 'truck') s.truck.x += TRUCK_SPEED * dt;
      if (s.dayT > 1 + OVERTIME) { s.dayT = 0; s.dayNumber += 1; }

      // The card follows the phone's tilt a little late, so it reads as a separate sheet on top of it.
      const cardTarget: Pose = {
        x: 0, y: s.isNoteShown ? 0 : 70, rx: pose.rx - base.rx, ry: pose.ry - base.ry, rz: pose.rz - base.rz,
        s: s.isNoteShown ? 1 : 0.6,
      };
      card.current.step(cardTarget, dt);
      const c = card.current.pose;
      if (noteRef.current) {
        noteRef.current.style.transform = `translate3d(0, ${c.y}px, 24px) rotateX(${c.rx - (pose.rx - base.rx) - 3}deg) `
          + `rotateY(${c.ry - (pose.ry - base.ry)}deg) rotateZ(${c.rz - (pose.rz - base.rz)}deg) scale(${c.s})`;
        noteRef.current.style.opacity = String(clamp((c.s - 0.6) / 0.4, 0, 1));
      }

      if (worldRef.current) {
        const pan = ((((s.yaw - START_YAW) * PIXELS_PER_DEGREE) % PICTURE_WIDTH) + PICTURE_WIDTH) % PICTURE_WIDTH;
        worldRef.current.style.transform = `translate3d(${-pan + jitter() * 18}px, ${lift * 40 + step * 4 + jitter() * 12}px, 0) `
          + `rotate(${jitter() * 1.2}deg)`;
      }

      navClock += dt;
      if (navClock > 0.1) { navClock = 0; setNav({yaw: s.yaw, x: s.x, z: s.z}); }
      tickClock += dt;
      if (tickClock > 0.25) { tickClock = 0; setNow(performance.now()); setWorkday({t: s.dayT, number: s.dayNumber}); }
      frame = requestAnimationFrame(loop);
    };
    frame = requestAnimationFrame(loop);
    return () => cancelAnimationFrame(frame);
  }, []);

  const offer = accepted === null ? null : offers[accepted];
  const target = phase === 'toShop' && offer ? offer.pickup : phase === 'toDoor' && offer ? offer.destination : null;
  const here = {x: nav.x, z: nav.z};
  const distance = target ? Math.hypot(target.x - here.x, target.z - here.z) : 0;
  const arrow = target ? bearing(here, target) - nav.yaw : 0;
  const limit = offer ? timeLimit(offer.distance) : 0;
  const remaining = pickedAt === null ? limit : limit - (now - pickedAt) / 1000;

  // The compass: the target in its stage colour with the distance under it, the truck (then its owner by the bed)
  // with its name. Both are the phone's information: with the phone dropped only the ticks stay.
  const truckSpot = sim.current.truck;
  const truckDistance = Math.round(Math.hypot(truckSpot.x - here.x, truckSpot.z - here.z));
  const markers: CompassMarker[] = isPhoneDropped ? [] : [
    ...(target ? [{
      key: 'target', spot: () => target, color: phase === 'toShop' ? TO_SHOP : TO_CUSTOMER,
      icon: phase === 'toShop' ? Store : House, label: `${Math.round(distance)}m`,
    }] : []),
    ...(truckStage !== 'off' ? [{
      key: 'truck', spot: () => sim.current.truck, color: TRUCK, icon: truckStage === 'truck' ? Truck : BedDouble,
      label: `${truckStage === 'truck' ? '트럭' : '집주인'} ${truckDistance}m`,
    }] : []),
  ];

  useEffect(() => {
    if (phase === 'toDoor' && remaining <= 10 && remaining > 0 && !warned.current) {
      warned.current = true;
      notify('warn', '지각 임박', `${Math.ceil(remaining)}초 남았어요`);
    }
  }, [phase, remaining, notify]);

  const timer = phase === 'toDoor'
    ? <Token label={remaining > 0 ? clock(remaining) : `지각 +${clock(remaining)}`} size="md" color={remaining <= 0 ? 'red' : remaining <= 20 ? 'orange' : 'green'} icon={<Icon icon={Clock} size="sm" />} />
    : phase === 'toShop'
      ? <Token label="받으면 시작" size="md" color="gray" icon={<Icon icon={Clock} size="sm" />} />
      : null;

  // The strip that stays visible when the phone is down.
  const strip = (
    <HStack gap={3} vAlign="center" paddingInline={4} paddingBlock={3}>
      <Card variant={target ? 'teal' : 'muted'} padding={2}>
        {target
          ? <Icon icon={Navigation} size="lg" className="nav-arrow" style={{'--arrow-angle': `${arrow}deg`} as CSSProperties} />
          : <Icon icon={Bell} size="lg" />}
      </Card>
      <StackItem size="fill">
        <VStack gap={0.5}>
          <Text weight="bold" maxLines={1}>
            {offer ? `${offer.restaurant} → ${offer.customer}님` : `새 콜 ${offers.length}건 도착`}
          </Text>
          <Text type="supporting" color="secondary" maxLines={1} hasTabularNumbers>
            {phase === 'toShop' ? `가게까지 ${Math.round(distance)}m · 음식 받기`
              : phase === 'toDoor' && offer ? `${zoneNames[offer.destinationZone]} · ${Math.round(distance)}m`
              : 'Tab 을 눌러 콜 확인'}
          </Text>
        </VStack>
      </StackItem>
      {timer}
    </HStack>
  );


  return (
    <VStack gap={3}>
      <HStack gap={2} hAlign="between" vAlign="center" wrap="wrap">
        <Text type="supporting" color="secondary">
          화면을 끌거나 ←/→ 카메라 · W 걷기 · Space 점프 · C 사고 · Tab 폰 들기 · 1/2 콜 고르기 · F 음식 받기 · G 배달 완료 · T 시간 흐르기 · K 이삿짐 트럭 · P 폰 떨어뜨림
        </Text>
        <HStack gap={2} wrap="wrap">
          <Button label="점프" size="sm" onClick={jump} />
          <Button label="사고" size="sm" onClick={crash} />
          <Button label={isOpen ? '내리기 (Tab)' : '들기 (Tab)'} size="sm" onClick={isOpen ? close : open} />
          <Button label="시간 흐르기 (T)" size="sm" onClick={passTime} />
          <Button label={truckStage === 'off' ? '이삿짐 트럭 (K)' : truckStage === 'truck' ? '침대 떨어뜨리기 (K)' : '트럭 끝내기 (K)'} size="sm" onClick={runTruck} />
          <Button label={isPhoneDropped ? '폰 줍기 (P)' : '폰 떨어뜨림 (P)'} size="sm" onClick={dropPhone} />
          <Button label="일시정지 (Esc)" size="sm" onClick={isPaused ? resume : pause} />
          <Button label="음식 받기" size="sm" onClick={pickUp} isDisabled={phase !== 'toShop'} />
          <Button label="배달 완료" size="sm" onClick={deliver} isDisabled={phase !== 'toDoor'} />
        </HStack>
      </HStack>

      <VStack ref={fitRef} className="stage-fit stage-input" gap={0}
        onPointerDown={event => { if (!isPaused) (event.target as HTMLElement).setPointerCapture?.(event.pointerId); }}
        onPointerMove={event => { if (!isPaused && event.buttons & 1) sim.current.dragDegrees += event.movementX * 0.25 / scale * 0.5; }}>
        <VStack gap={0} className="stage" style={{'--stage-scale': scale, background: '#6b7480'} as CSSProperties}>
          <VStack ref={worldRef} gap={0} className="world" />

          <HangingSundial dayT={workday.t} />
          <CompassBar source={sim.current} markers={markers} isHidden={isPaused} />

          <VStack gap={0} className="rig">
            <VStack ref={phoneRef} gap={0} className="phone3d">
              {/* About 36 px deep, so the right side and the top edge show as in the sketch. */}
              {[-26, -22, -18, -14, -10, -6, -2, 2, 6].map(depth => (
                <VStack key={depth} gap={0} className="phone3d-plate" style={{'--depth': `${depth}px`} as CSSProperties} />
              ))}
              <VStack gap={0} className="phone3d-front">
                <RiderPhone
                  accepted={accepted}
                  onAccept={index => { if (accepted === null) setAccepted(index); }}
                  onClose={close}
                  top={strip}
                  dayNumber={workday.number}
                />
              </VStack>
              <VStack ref={noteRef} gap={0} className={isOpen ? 'note3d is-beside' : 'note3d'}>
                {note && <NoteCard note={note} />}
              </VStack>
            </VStack>
          </VStack>

          <VStack gap={0} className={isPaused ? 'pause-dim is-on' : 'pause-dim'} />
          <PauseReceipt
            isOpen={isPaused}
            page={pausePage}
            dayNumber={workday.number}
            phase={phaseName(workday.t)}
            deliveries={deliveries}
            running={offer ? `진행 중 #${String(offer.number).padStart(3, '0')} ${offer.restaurant} → ${offer.customer}님 · ${phase === 'toDoor' ? `${remaining > 0 ? clock(remaining) : '지각'} 멈춤` : '받기 전'}` : null}
            cash={day.cash + deliveries.slice(EARLIER.length).reduce((sum, d) => sum + d.pay, 0)}
            debt={day.debt}
            settings={settings}
            isConfirmingQuit={isConfirmingQuit}
            onSettings={changeSettings}
            onResume={resume}
            onOpenSettings={() => setPausePage('settings')}
            onBack={() => setPausePage('receipt')}
            onQuit={quit}
            onCancelQuit={() => setIsConfirmingQuit(false)}
          />
        </VStack>
      </VStack>
      <Text type="supporting" color="secondary">
        {isNoteShown ? '알림이 폰 위에 떠 있어요. ' : ''}위 가운데 컴퍼스 바는 카메라가 보는 방향 기준으로 목적지(가게 주황 · 손님 청록)와 이삿짐 트럭을 보여 줘요. 폰을 떨어뜨리면 눈금만 남아요.
      </Text>
      <HStack gap={2} vAlign="center">
        <Icon icon={Bike} size="sm" />
        <Text type="supporting" color="secondary">{`현재 위치 (${nav.x.toFixed(0)}, ${nav.z.toFixed(0)}) · 카메라 ${((nav.yaw % 360) + 360) % 360 | 0}°`}</Text>
        {phase === 'toDoor' && <Icon icon={CircleCheck} size="sm" color="success" />}
      </HStack>
    </VStack>
  );
}
