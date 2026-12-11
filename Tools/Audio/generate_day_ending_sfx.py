# 하루 시작(OpeningCinematic)·하루 끝(EndingCinematic)·엔딩(DebtPayoff)에 새로 필요한 효과음을 만든다.
# 실행: python Tools/Audio/generate_day_ending_sfx.py   소리를 만드는 부품은 generate_opening_sfx.py 와 같다.
import numpy as np
from scipy import signal

from generate_opening_sfx import SR, add, coin_hit, existing, lowpass, loudest, modes, noise, rng, room, silence, smooth, write


def times(seconds):
    return np.arange(int(SR * seconds)) / SR


def band(x, low, high, order=2):
    return signal.sosfilt(signal.butter(order, [low, high], "band", fs=SR, output="sos"), x)


def sweep(path, shape=np.sin):
    """시간마다 바뀌는 높낮이(Hz)를 따라가는 소리."""
    return shape(2 * np.pi * np.cumsum(path) / SR)


# ---- 하루 시작
def latch(force=1.):
    out = silence(.16)
    for at, f in ((0, 1.), (.05, .65)):
        add(out, modes([(880, .7, .012), (1650, .45, .008), (2600, .2, .006), (250, .8, .022)], .1), at, f)
        add(out, noise(.03, 900, 3500, .006), at, .35 * f)
    return out * force


def door_open():
    """0.45초부터 0.9초 동안 천천히 열린다. 오프닝 때와 달리 벽에 부딪히지 않는다."""
    out = silence(1.15)
    add(out, latch(), 0)
    t = times(.8)
    creak = sweep(250 + 110 * np.sin(np.pi * t / .8) + 12 * np.sin(2 * np.pi * 7 * t), signal.sawtooth) * (.55 + .45 * np.sign(np.sin(2 * np.pi * (24 * t + 14 * t * t))))
    add(out, band(creak, 450, 1900) * np.sin(np.pi * t / .8) ** 1.5, .12, .17)
    add(out, noise(.85, 160, 800) * np.sin(np.pi * times(.85) / .85) ** 2, .1, .20)
    return room(lowpass(out, 4600), .2, .12)


def door_close():
    """3.1초부터 저절로 닫히기 시작해 4.15초에 딸깍 잠긴다."""
    out = silence(1.5)
    t = times(1.)
    add(out, noise(1., 160, 750) * smooth(0, .9, t) * (1 - smooth(.95, 1., t)), .05, .22)
    add(out, modes([(105, .5, .05), (200, .6, .04), (380, .5, .025)], .3, .002), 1.03, .7)
    add(out, noise(.06, 300, 1800, .016), 1.03, 1.2)
    add(out, latch(.7), 1.05)
    return room(lowpass(out, 4600), .22, .12)


def step(hz, scuff, tone):
    out = silence(.3)
    add(out, modes([(hz, .42, .026), (hz * 2.1, .42, .020), (hz * 4.1, .34, .013)], .2, .002), 0)
    add(out, noise(.05, 450, tone, .014), .003, 1.3)
    add(out, noise(.09, 900, tone + 500, .025, .015), .07, scuff * 1.5)  # 발바닥이 마저 닿는 소리
    return lowpass(out, tone + 1200)


def birds():
    """아침 참새: 작은 지저귐이 드문드문. 문 앞 거리의 배경이라 작게 깐다."""
    out = silence(7.4)
    for at, base, count, force in ((.15, 3100, 3, .7), (1.05, 2600, 2, .45), (1.75, 3400, 4, .8), (2.95, 2850, 3, .5), (3.7, 3250, 2, .75), (4.6, 2700, 4, .55), (5.5, 3350, 3, .7), (6.4, 2950, 2, .4)):
        for k in range(count):
            t = times(rng.uniform(.06, .10))
            u = t / t[-1]
            f = base * (1 + .16 * np.sin(np.pi * u) * rng.choice([1, -1]) + .10 * (u - .5)) * rng.uniform(.95, 1.05)
            chirp = (sweep(f) + .18 * sweep(f * 2)) * np.sin(np.pi * u) ** 1.4
            add(out, chirp, at + k * rng.uniform(.10, .15), force * rng.uniform(.7, 1))
    out = room(lowpass(out, 6500), .6, .35, 4200)
    t = times(len(out) / SR)[:len(out)]
    return out * smooth(0, .4, t) * (1 - smooth(6.6, 7.6, t))


# ---- 하루 끝
def rising_wind():
    """0.35초부터: 게임에 있는 잔바람이 센바람으로 바뀌며 올라가고, 영수증이 붙는 순간(6.15초) 뚝 작아진다."""
    n = int(SR * 5.95)
    t = np.arange(n) / SR
    slow, fast = existing("wind_slow")[:n], existing("wind_fast")[:n]
    k = smooth(.6, 4.4, t)
    return (slow * 2.4 * (1 - k) + fast * k) * smooth(0, .8, t) * (1 - .85 * smooth(5.74, 5.82, t)) * (1 - smooth(5.8, 5.95, t))


def paper_fly():
    """3.5초부터 2.65초: 영수증이 점점 크게 펄럭이며 다가온다."""
    seconds = 2.65
    out = silence(seconds + .1)
    at = .05
    while at < seconds - .04:
        near = at / seconds
        flap = noise(.10, 350, 1500 + 2600 * near, .022, .004) + .5 * modes([(210 * rng.uniform(.9, 1.1), 1, .018)], .10, .003)
        add(out, flap, at, (.12 + .88 * near ** 1.6) * rng.uniform(.6, 1))
        at += rng.uniform(.075, .125) * (1.15 - .3 * near)
    t = times(len(out) / SR)[:len(out)]
    return lowpass(out * (1 - smooth(seconds - .03, seconds + .03, t)), 5500)


def paper_slap():
    """6.15초: 화면에 철썩."""
    out = silence(.75)
    add(out, noise(.12, 500, 4200, .020), 0, 2.4)
    add(out, modes([(150, .6, .04), (280, .6, .03), (560, .5, .018)], .3, .001), 0, .7)
    for at, force in ((.13, .28), (.21, .34), (.46, .18)):  # 양 끝이 들썩이다 펴진다.
        add(out, noise(.09, 500, 3200, .022, .006), at, force)
    out = np.tanh(out / np.abs(out).max() * 3)  # 순간 최대치를 눌러 깨지지 않게 한다.
    return room(lowpass(out, 5500), .2, .10)


# ---- 엔딩
def glint():
    """7.25초: 선글라스 번쩍."""
    out = silence(1.5)
    for f, a, at in ((2093, 1, 0), (3136, .6, .03), (4186, .35, .06)):
        add(out, modes([(f, 1, .38), (f * 1.004, .6, .36), (f * 2.01, .12, .12)], 1.4, .002), at, a)
    t = times(.22)
    add(out, sweep(900 + 2600 * (t / .22) ** 2) * np.sin(np.pi * t / .22) ** 2, 0, .22)
    return room(lowpass(out, 6500), .5, .16, 4000)


def gun_spin():
    """8.45초: 꺼내서 손가락에 두 바퀴 돌린다(0.35초 뒤부터 0.5초 동안)."""
    out = silence(1.0)
    add(out, noise(.16, 400, 1800) * np.sin(np.pi * times(.16) / .16) ** 2, .02, .7)
    for at, force in ((.38, .7), (.53, 1.), (.68, .85), (.80, .6)):
        t = times(.14)
        whoosh = band(rng.standard_normal(len(t)), 500, 1900) * np.sin(np.pi * t / .14) ** 2
        add(out, whoosh, at, force)
    return lowpass(out, 4200)


def gun_cock():
    """9.35초: 철컥."""
    out = silence(.45)
    for at, force, low in ((0, .75, 1.), (.095, 1., .82)):
        add(out, modes([(1320 * low, .8, .020), (2180 * low, .55, .014), (3350 * low, .25, .009), (410 * low, .9, .028), (190, .6, .03)], .2, .0006), at, force)
        add(out, noise(.04, 900, 4200, .008), at, .6 * force)
    add(out, noise(.07, 700, 2600, .03, .01), .03, .16)
    return room(lowpass(out, 5800), .18, .10)


def money():
    """10.15초부터 4.7초: 바퀴가 돌며 지폐를 쏟아낸다."""
    seconds = 4.7
    t = times(seconds + .35)
    spin = smooth(0, .18, t) * (1 - smooth(seconds - .05, seconds + .3, t))
    pitch = 62 + 66 * spin + 3 * np.sin(2 * np.pi * 2.3 * t)
    motor = band(sweep(pitch, signal.sawtooth) + .5 * sweep(pitch * 2.02, signal.sawtooth), 110, 900) * spin
    out = motor * .16
    at = .02
    while at < seconds:
        bill = noise(.055, 600, 3600, .011, .0015) + .45 * modes([(330 * rng.uniform(.85, 1.2), 1, .010)], .055, .001)
        add(out, bill, at, rng.uniform(.55, 1))
        at += rng.uniform(.030, .040) * (1.6 if at < .12 else 1)
    # 쏟아진 지폐가 흩날리는 소리.
    add(out, noise(seconds, 900, 3200) * smooth(.3, 1.5, times(seconds)) * (1 - smooth(seconds - .5, seconds, times(seconds))), 0, .12)
    return room(lowpass(out, 5200), .2, .10)


def gun_empty():
    """18.85초: 빈 방아쇠를 두 번 당긴다. 틱, 틱."""
    out = silence(.55)
    for at in (0, .35):
        add(out, modes([(1750, 1, .009), (2900, .4, .006), (520, .6, .012)], .08, .0006), at + .005)
        add(out, noise(.02, 1000, 4000, .004), at + .005, .4)
    return room(out, .12, .08)


def clock_fall():
    """16.03초: 떨어뜨린 자명종이 돈더미에 툭, 다시 톡."""
    out = silence(1.2)
    for at, force in ((0, 1.), (.40, .45)):
        add(out, modes([(160, 1, .04), (310, .5, .025)], .2, .0015), at, force)
        add(out, noise(.05, 400, 2200, .012), at, .5 * force)
        add(out, modes([(1480, 1, .22), (1660, .8, .20), (2990, .3, .10)], .7), at + .004, .30 * force)
    return room(lowpass(out, 5200), .25, .10)


def soul():
    """16.05초부터: 영혼이 빠져나와 머리 위로 떠오른다."""
    seconds = 2.4
    t = times(seconds)
    f = 330 * 2 ** (1.05 * smooth(0, 1.5, t)) * (1 + .022 * np.sin(2 * np.pi * 5.4 * t) * smooth(.3, 1., t))
    voice = sweep(f) + .30 * sweep(f * 2) + .10 * sweep(f * 3)
    second = sweep(f * 1.498 * (1 + .004 * np.sin(2 * np.pi * 3.1 * t))) * smooth(.7, 1.4, t)
    breath = band(rng.standard_normal(len(t)), 500, 1700) * np.sin(np.pi * np.clip(t / 1.4, 0, 1)) ** 2
    out = (voice + .4 * second) * np.sin(np.pi * np.clip(t / seconds, 0, 1)) ** .8 + breath * .22
    return room(lowpass(out, 3600), .8, .30, 2600)


def coin_flick():
    """19.75초: 마지막 동전을 튕긴다. 팅 하고 길게 떤다."""
    out = silence(1.0)
    ring = modes([(2780, 1, .34), (2792, .7, .32), (4390, .45, .20), (6100, .16, .10)], .95, .0006)
    t = times(.95)
    add(out, ring * (.62 + .38 * np.cos(2 * np.pi * 15 * t)), 0)  # 공중에서 도는 떨림
    add(out, noise(.015, 1200, 4500, .003), 0, .5)
    return room(lowpass(out, 7500), .35, .12, 4000)


def coin_head():
    """20.5초: 정수리에 딱."""
    out = silence(.4)
    add(out, modes([(640, 1, .022), (1130, .55, .014), (1900, .25, .008)], .15, .0006), 0, 1.2)
    add(out, coin_hit(.22, .35, .6), .001)
    return room(lowpass(out, 6000), .15, .08)


def coin_heap():
    """20.96초: 돈더미 위로 땡그랑."""
    out = silence(1.1)
    for at, force in ((0, 1.), (.16, .5), (.27, .3), (.35, .18)):
        add(out, coin_hit(force, .7, 1.25), at)
    add(out, noise(.06, 400, 2200, .015), 0, .25)
    return room(lowpass(out, 7500), .25, .10)


def stamp():
    """21.75초에 내려오기 시작해 0.13초 뒤 찍히는 완납 도장."""
    out = silence(.9)
    add(out, noise(.12, 500, 2000) * (times(.12) / .12) ** 2, 0, .25)
    at = .125
    drop = 70 + 70 * np.exp(-times(.35) / .025)
    add(out, sweep(drop) * np.exp(-times(.35) / .09) * np.clip(times(.35) / .0015, 0, 1), at, .55)
    add(out, modes([(230, .8, .05), (410, .9, .035), (760, .7, .02)], .25, .0008), at, .8)
    add(out, noise(.12, 400, 3000, .022), at, 2.2)
    out = np.tanh(out / np.abs(out).max() * 1.8)
    return room(lowpass(out, 5000), .3, .14, 2200)


def fall():
    """25.45초: 뒤로 넘어간 할아버지가 돈더미에 털썩. 지폐가 들썩인다."""
    out = silence(1.3)
    add(out, modes([(88, .5, .08), (170, .55, .06), (340, .5, .035)], .4, .004), .04, .8)
    add(out, noise(.25, 250, 1500, .05, .004), .04, 2.2)
    at = .10
    while at < .95:
        k = (at - .10) / .85
        add(out, noise(.06, 600, 3000, .014, .003), at, .34 * (1 - k) * rng.uniform(.5, 1))
        at += .035 + .07 * k
    return room(lowpass(out, 4600), .25, .12)


# 이름: (만드는 함수, 가장 큰 50ms 의 크기 dB)
SOUNDS = {
    "day_door_open": (door_open, -36.5),
    "day_door_close": (door_close, -36.0),
    "step_floor": (lambda: step(128, .12, 2200), -37.0),
    "step_street_1": (lambda: step(150, .34, 3000), -38.0),
    "step_street_2": (lambda: step(136, .28, 2700), -38.5),
    "day_morning_birds": (birds, -42.0),
    "day_rising_wind": (rising_wind, -35.5),
    "day_paper_fly": (paper_fly, -35.0),
    "day_paper_slap": (paper_slap, -30.0),
    "ending_glint": (glint, -34.5),
    "ending_gun_spin": (gun_spin, -37.0),
    "ending_gun_cock": (gun_cock, -33.5),
    "ending_money": (money, -39.5),
    "ending_gun_empty": (gun_empty, -37.0),
    "ending_clock_fall": (clock_fall, -35.5),
    "ending_soul": (soul, -36.5),
    "ending_coin_flick": (coin_flick, -34.5),
    "ending_coin_head": (coin_head, -33.5),
    "ending_coin_heap": (coin_heap, -34.0),
    "ending_stamp": (stamp, -28.0),
    "ending_fall": (fall, -32.0),
}


def main():
    for name, (make, level) in SOUNDS.items():
        x = signal.sosfilt(signal.butter(2, 60, "high", fs=SR, output="sos"), make())
        fade = int(SR * .012)
        x[-fade:] *= np.linspace(1, 0, fade)
        x *= 10 ** ((level - loudest(x)) / 20)
        write(name, x)
        spectrum, hz = np.abs(np.fft.rfft(x)) ** 2, np.fft.rfftfreq(len(x), 1 / SR)
        print(f"{name:20} {len(x) / SR:5.2f}s  peak {20 * np.log10(np.abs(x).max()):6.1f}  loudest {loudest(x):6.1f}  "
              f"centroid {(spectrum * hz).sum() / spectrum.sum():5.0f}Hz  above 300Hz {100 * spectrum[hz > 300].sum() / spectrum.sum():3.0f}%")


if __name__ == "__main__":
    main()
