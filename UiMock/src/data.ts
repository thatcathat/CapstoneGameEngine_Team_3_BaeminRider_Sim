// Mock data for the call screens, worked out with the game's own rules so the numbers match what the game shows.
// Economy: Assets/_Game/Settings/EconomySettings.asset (distance reward, late ratio, time limit).
// Distances and spots: Docs/MapLayout/Myeongji/route_table_expanded.json and anchors_expanded.json (the wide map).

export const zoneNames: Record<string, string> = {
  A: 'A 정문 앞',
  B: 'B 북쪽 상가',
  C: 'C 남쪽 주택',
  D: 'D 동쪽 골목',
};

// Distance reward: 1,500 won + 8 won per metre, rounded to 100 won.
export function reward(distance: number): number {
  return Math.floor((1500 + 8 * distance) / 100 + 0.5) * 100;
}

// A late delivery pays 60%, rounded to 100 won.
export function lateReward(onTime: number): number {
  return Math.round((onTime * 0.6) / 100) * 100;
}

// Time limit: distance at 7 m/s, times 1.5, plus 25 s, rounded up to 5 s.
export function timeLimit(distance: number): number {
  return Math.ceil(((distance / 7) * 1.5 + 25) / 5) * 5;
}

// The game still labels each call with the old distance tier.
export function tierLabel(distance: number): string {
  return distance <= 350 ? '가까움' : distance <= 470 ? '중간' : '멀리';
}

// World x/z on the ground plane.
export type Spot = {x: number; z: number};

export type Offer = {
  number: number;
  restaurant: string;
  pickupZone: string;
  customer: string;
  destinationZone: string;
  food: string;
  distance: number;
  pickup: Spot;
  destination: Spot;
};

// Day 2 (zones C and A open), the rider at home in zone C. Each call starts at a different C shop, nearest
// first: the first goes to the other open zone (A), the second back into C. Doors are the farthest allowed.
export const offers: Offer[] = [
  {
    number: 14, restaurant: '가게 3', pickupZone: 'C', customer: '서준', destinationZone: 'A', food: '김밥',
    distance: 272, pickup: {x: -63.4, z: -106.4}, destination: {x: 12, z: 73.5},
  },
  {
    number: 15, restaurant: '모래내곱창', pickupZone: 'C', customer: '민지', destinationZone: 'C', food: '곱창',
    distance: 179, pickup: {x: -42, z: -65}, destination: {x: 30, z: -121},
  },
];

export const rider: Spot = {x: -72.4, z: -107.3};

// The map picture covers x -90..200 and z -150..85 (Docs/MapLayout/Myeongji/zones.json bounds).
export function mapPercent(spot: Spot): {left: string; top: string} {
  return {left: `${((spot.x + 90) / 290) * 100}%`, top: `${((85 - spot.z) / 235) * 100}%`};
}

export const day = {
  number: 2,
  remaining: '3분 40초',
  cash: 6400,
  debt: 95000,
  completed: 2,
  openZones: ['C', 'A'],
  closedZones: ['B', 'D'],
};

export const won = (value: number) => `${value.toLocaleString('ko-KR')}원`;
export const orderNumber = (offer: Offer) => `#${String(offer.number).padStart(3, '0')}`;
