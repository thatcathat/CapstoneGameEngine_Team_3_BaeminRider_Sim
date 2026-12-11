# 배달 완료 별(RiderPhone.Stars) 하나마다 울리는 종소리를 만든다. 완료음(솔 도)에 이어 미 솔 도로 올라간다.
# 실행: python Tools/Audio/generate_star_sfx.py   듣는 시안은 Tools/IncidentViewer/star-pop.html 과 같은 소리다.
import numpy as np

from generate_opening_sfx import SR, loudest, write

NOTES = {"star_1": 2637.02, "star_2": 3135.96, "star_3": 4186.01}
PARTIALS = ((1, 1, .55), (2.01, .34, .32), (3.02, .16, .18), (5.4, .07, .07))  # 배음, 크기, 사라지는 시간
GAIN = .07


def bell(hz):
    t = np.arange(int(SR * .57)) / SR
    out = np.zeros_like(t)
    for ratio, size, seconds in PARTIALS:
        if hz * ratio > SR * .45:
            continue
        peak = GAIN * size
        fall = peak * (1e-4 / peak) ** np.clip((t - .004) / (seconds - .004), 0, 1)
        out += np.where(t < .004, peak * t / .004, np.where(t < seconds, fall, 0)) * np.sin(2 * np.pi * hz * ratio * t)
    return out


if __name__ == "__main__":
    for name, hz in NOTES.items():
        x = bell(hz)
        write(name, x)
        print(f"{name}  {len(x) / SR:.2f}s  peak {20 * np.log10(np.abs(x).max()):.1f}  loudest {loudest(x):.1f}")
