# 오프닝(DebtPrologue)에 새로 필요한 효과음을 만든다. 실행: python Tools/Audio/generate_opening_sfx.py
# 타이밍은 DebtPrologue.cs 의 시각을 그대로 따르고, 크기와 음색은 기존 효과음(48kHz 모노, 둥근 소리)에 맞춘다.
import pathlib

import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 48000
OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets/_Game/Sound/SoundEffect"
rng = np.random.default_rng(7)


def silence(seconds):
    return np.zeros(int(SR * seconds))


def add(track, sound, at, gain=1.0):
    i = int(at * SR)
    n = min(len(sound), len(track) - i)
    if n > 0:
        track[i:i + n] += sound[:n] * gain


def modes(partials, seconds, attack=.0012):
    """(주파수, 크기, 감쇠 시간) 목록으로 두드린 물체의 울림을 만든다."""
    t = np.arange(int(SR * seconds)) / SR
    out = sum(a * np.exp(-t / d) * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) for f, a, d in partials)
    return out * np.clip(t / attack, 0, 1)


def noise(seconds, low, high, decay=None, attack=.001):
    n = int(SR * seconds)
    t = np.arange(n) / SR
    out = signal.sosfilt(signal.butter(2, [low, high], "band", fs=SR, output="sos"), rng.standard_normal(n + 2000))[2000:]
    if decay:
        out *= np.exp(-t / decay)
    return out * np.clip(t / attack, 0, 1)


def smooth(a, b, x):
    k = np.clip((x - a) / (b - a), 0, 1)
    return k * k * (3 - 2 * k)


def lowpass(x, hz, order=2):
    return signal.sosfilt(signal.butter(order, hz, "low", fs=SR, output="sos"), x)


def room(x, seconds=.22, wet=.12, tone=2600):
    """작은 방의 짧은 울림."""
    t = np.arange(int(SR * seconds)) / SR
    tail = lowpass(rng.standard_normal(len(t)) * np.exp(-t / (seconds * .28)), tone)
    tail /= np.sqrt((tail ** 2).sum())
    return np.concatenate([x, np.zeros(len(t))]) + wet * signal.fftconvolve(x, np.concatenate([tail, [0]]))[:len(x) + len(t)]


def alarm():
    """자명종: 8.65초에 튀어나와 11초 장면 전환까지. 망치가 종 두 개를 번갈아 친다."""
    end = 2.35
    out = silence(end + .05)
    bells = [1480., 1660.]
    beat, i = .03, 0
    while beat < end - .03:
        f = bells[i % 2] * (1 + rng.uniform(-.002, .002))
        hit = modes([(f, 1, .13), (f * 1.006, .6, .12), (f * 2.02, .42, .07), (f * 2.98, .16, .04), (f * .5, .22, .05)], .4)
        add(out, hit, beat, rng.uniform(.8, 1))
        add(out, noise(.02, 900, 3800, .004), beat, .28)
        beat += .041 + rng.uniform(-.002, .002)
        i += 1
    t = np.arange(len(out)) / SR
    # 8.95초와 10.2초에 얼굴로 들이밀 때 더 커진다.
    push = sum(np.exp(-np.maximum(0, t - q) * 3) * (t > q) for q in (.30, 1.55))
    out *= np.clip(t / .05, 0, 1) * (.78 + .3 * push + .12 * smooth(.75, 1.85, t)) * (1 - smooth(end - .03, end + .03, t))
    return room(lowpass(out, 5200), .16, .09)


def coin_hit(force, seconds=.5, ring=1.):
    f = 2350 * rng.uniform(.99, 1.01)
    body = modes([(f, 1, .15 * ring), (f * 1.004, .5, .14 * ring), (f * 1.58, .6, .10 * ring), (f * 2.31, .34, .06 * ring), (f * 3.1, .12, .03 * ring)], seconds, .0006)
    wood = modes([(310, .5, .018), (540, .3, .012)], .1)
    add(body, wood, 0, .8)
    return body * force


def piggy():
    """저금통을 뒤집어 터는 소리: 11.1초부터. 도자기 안에서 동전 하나가 이리저리 부딪힌다."""
    out = silence(1.55)
    for k in range(17):
        at = .10 + k * np.pi / 34 + rng.uniform(-.01, .01)  # 팔을 터는 속도와 같다.
        force = np.sin(np.pi * np.clip((at - .02) / 1.5, 0, 1)) ** .5 * rng.uniform(.45, 1)
        f = 1150 * rng.uniform(.96, 1.05)
        jar = modes([(f, 1, .030), (f * 1.83, .55, .022), (f * 2.7, .28, .014), (430, .45, .025)], .2)
        add(out, jar, at, force)
        add(out, coin_hit(.22, .15, .25), at + .002, force)
        add(out, noise(.05, 1400, 4200, .012), at, .10 * force)
    return room(lowpass(out, 6000), .12, .08)


def coin():
    """동전: 12.3초에 떨어져 0.25초 뒤 바닥에 닿고, 통통 튀며 구르다가 팽그르르 눕는다."""
    out = silence(1.75)
    for at, force in ((.25, 1.), (.459, .5), (.669, .28)):
        add(out, coin_hit(force, .6), at)
    t = np.arange(len(out)) / SR
    roll = noise(len(out) / SR, 1700, 4200) * smooth(.3, .42, t) * (1 - smooth(.78, .95, t)) * (.6 + .4 * np.sin(2 * np.pi * 17 * t))
    out += roll * .035
    # 돌다가 누울수록 부딪히는 간격이 짧아지고 작아진다.
    at = .86
    while at < 1.40:
        k = (at - .86) / .54
        add(out, coin_hit(.34 * (1 - .72 * k), .2, .35), at)
        at += .062 - .045 * k
    return room(lowpass(out, 7500), .2, .10)


def shine():
    """배달 가방이 빛난다: 14.15초부터 16.6초까지. 따뜻한 화음이 부풀고 그 위로 종소리가 올라간다."""
    seconds = 2.75
    n = int(SR * seconds)
    t = np.arange(n) / SR
    pad = np.zeros(n)
    for f, a in ((261.63, .9), (329.63, .7), (392., .8), (523.25, .75), (659.26, .4), (783.99, .22)):
        for cents in (-6, 0, 7):
            speed = f * 2 ** (cents / 1200)
            phase = 2 * np.pi * speed * t + .018 * speed / 5.2 * np.sin(2 * np.pi * 5.2 * t + cents) * smooth(.5, 1.2, t)
            # 사람 목소리의 '아' 에 가까운 배음.
            pad += a * sum(b * np.sin(h * phase + cents + h) for h, b in ((1, 1), (2, .42), (3, .26), (4, .08), (5, .04)))
    pad = lowpass(pad, 2300) * smooth(0, .55, t) * (1 - smooth(1.7, 2.4, t))
    out = pad * .10
    for i, f in enumerate((523.25, 659.26, 783.99, 1046.5, 1318.5, 1568., 2093.)):
        bell = modes([(f, 1, .55), (f * 2.0, .28, .28), (f * 3.01, .10, .12)], 1.6, .003)
        add(out, bell, .05 + i * .085, .42 * (1 - .05 * i))
    for k in range(11):
        f = 1046.5 * 2 ** (rng.choice([0, 4, 7, 12, 16]) / 12)
        add(out, modes([(f, 1, .16), (f * 2, .2, .08)], .5, .003), .75 + k * .135 + rng.uniform(-.03, .03), .10)
    out = room(out, .7, .22, 3600)
    t = np.arange(len(out)) / SR
    return (out * (1 - smooth(2.0, 2.65, t)))[:int(SR * 2.65)]


def door():
    """문: 19.2초에 손잡이가 풀리고 0.4초 동안 활짝 열린다."""
    out = silence(.85)
    for at, force in ((.0, .9), (.055, .6)):
        add(out, modes([(920, .7, .012), (1730, .45, .008), (2700, .2, .006), (260, .8, .022)], .12), at + .005, force)
        add(out, noise(.03, 900, 3500, .006), at + .005, .35 * force)
    n = int(SR * .36)
    t = np.arange(n) / SR
    pitch = 300 + 170 * np.sin(np.pi * t / .36) + 25 * np.sin(2 * np.pi * 9 * t)
    creak = signal.sawtooth(2 * np.pi * np.cumsum(pitch) / SR) * (.55 + .45 * np.sign(np.sin(2 * np.pi * np.cumsum(38 + 30 * t) / SR)))
    creak = signal.sosfilt(signal.butter(2, [500, 2300], "band", fs=SR, output="sos"), creak) * np.sin(np.pi * t / .36) ** 1.2
    add(out, creak, .07, .30)
    add(out, noise(.42, 180, 900) * np.sin(np.pi * np.arange(int(SR * .42)) / (SR * .42)) ** 2, .06, .30)
    # 벽에 닿는 둔한 소리.
    add(out, modes([(98, 1, .055), (172, .6, .04), (330, .25, .02)], .3, .003), .40, .62)
    add(out, noise(.05, 250, 1200, .012), .40, .40)
    return room(lowpass(out, 5000), .2, .12)


def run():
    """뛰어나가는 발소리: 19.34초부터, 모델의 발이 닿는 0.25초 간격. 멀어지며 작고 둥글어진다."""
    out = silence(1.3)
    for i in range(5):
        k = i / 4
        at = i * .252
        f = (112 if i % 2 else 124) * rng.uniform(.97, 1.03)
        step = modes([(f, 1, .035), (f * 1.9, .5, .022), (f * 4.1, .16, .012)], .25, .002)
        add(step, noise(.06, 500, 2600, .016), .004, .62)
        add(step, noise(.05, 900, 3000, .02), .055, .16)
        add(out, lowpass(step, 4200 - 2600 * k), at, (1 - .62 * k) * (1 if i % 2 else .9))
    return room(out, .18, .12)


def boom():
    """쾅: 4.95초, 할아버지가 펄쩍 뛰었다가 바닥을 찍는다. 작은 스피커에서도 들리게 중음의 타격을 넉넉히 넣는다."""
    out = silence(1.25)
    t = np.arange(int(SR * .6)) / SR
    drop = 58 + 120 * np.exp(-t / .035)
    thump = np.sin(2 * np.pi * np.cumsum(drop) / SR) * np.exp(-t / .16) * np.clip(t / .002, 0, 1)
    add(out, thump, 0, 1.1)
    add(out, modes([(185, 1, .10), (272, .8, .08), (411, .65, .06), (640, .45, .04), (980, .28, .025)], .5, .001), 0, .75)
    add(out, noise(.35, 250, 2600, .045), 0, 1.5)
    add(out, noise(.7, 120, 700, .18), .01, .5)
    # 튀어 올랐던 물건들이 0.45초쯤 뒤에 떨어지며 덜컹거린다.
    for at, f, force in ((.36, 520, .20), (.43, 760, .26), (.49, 430, .22), (.57, 880, .13), (.66, 600, .08)):
        add(out, modes([(f, 1, .022), (f * 1.7, .6, .015), (f * 2.6, .3, .010)], .15), at, force)
        add(out, noise(.04, 700, 3200, .010), at, force * .6)
    out = np.tanh(out * 1.1 / np.abs(out).max() * 1.8)
    return room(lowpass(out, 5200), .4, .22, 1800)


def far(name, hz):
    """벽 너머에서 들리는 기존 소리."""
    return lambda: lowpass(existing(name), hz)


def existing(name):
    rate, x = wavfile.read(OUT / f"{name}.wav")
    assert rate == SR and x.ndim == 1
    return x / 32768


# 기존 효과음을 오프닝에 맞게 바꾼 것: 이름: (만드는 함수, 배율). 원래 파일은 그대로 둔다.
VARIANTS = {
    "opening_yell_far": (far("shout", 900), 1.2),
    "opening_yell_far2": (far("angry_owner", 900), 1.3),
    "opening_pigeons": (lambda: existing("bird_flock"), 1.6),
    "opening_count_tick": (lambda: existing("timer_tick_normal"), 2.),
    "opening_bag_lift": (lambda: existing("throw"), 1.6),
    "opening_bag_on": (lambda: existing("land_soft"), 1.6),
}

# 이름: (만드는 함수, 가장 큰 50ms 의 크기 dB). 기존 효과음이 게임에서 들리는 크기(-33 안팎)에 맞춘 값이다.
SOUNDS = {
    "opening_alarm_clock_ring": (alarm, -34.0),
    "opening_piggy_bank_shake": (piggy, -37.0),
    "opening_coin_drop_roll": (coin, -34.5),
    "opening_bag_shine": (shine, -33.5),
    "opening_door_open": (door, -34.5),
    "opening_run_steps_leave": (run, -35.5),
    "opening_boom": (boom, -26.5),  # 난수를 이어 쓰므로 새 소리는 맨 뒤에 더한다. 앞의 소리가 바뀌지 않는다.
}


def loudest(x):
    n = int(SR * .05)
    return 10 * np.log10(np.convolve(x * x, np.ones(n) / n, "valid").max())


def write(name, x):
    dither = (rng.random(len(x)) - rng.random(len(x))) / 32768
    wavfile.write(OUT / f"{name}.wav", SR, np.round(np.clip(x + dither, -1, 1) * 32767).astype(np.int16))


def main():
    for name, (make, level) in SOUNDS.items():
        x = make()
        x = signal.sosfilt(signal.butter(2, 60, "high", fs=SR, output="sos"), x)
        fade = int(SR * .012)
        x[-fade:] *= np.linspace(1, 0, fade)
        x *= 10 ** ((level - loudest(x)) / 20)
        write(name, x)
        spectrum = np.abs(np.fft.rfft(x)) ** 2
        hz = np.fft.rfftfreq(len(x), 1 / SR)
        print(f"{name:26} {len(x) / SR:5.2f}s  peak {20 * np.log10(np.abs(x).max()):6.1f}dB  loudest {loudest(x):6.1f}dB  "
              f"centroid {(spectrum * hz).sum() / spectrum.sum():5.0f}Hz  >8k {100 * spectrum[hz > 8000].sum() / spectrum.sum():.2f}%")

    for name, (make, gain) in VARIANTS.items():
        write(name, make() * gain)


if __name__ == "__main__":
    main()
