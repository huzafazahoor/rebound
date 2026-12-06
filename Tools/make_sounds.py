"""Synthesises every sound effect in Rebound (no third-party audio). Run: python Tools/make_sounds.py"""
import math, os, random, struct, wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "TankArena", "Audio")
rng = random.Random(7)


def save(name, samples, peak=0.85):
    top = max(1e-9, max(abs(s) for s in samples))
    data = b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s / top * peak)) * 32767)) for s in samples)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data)
    print(f"{name}.wav  {len(samples) / RATE:.2f} s")


def lowpass(samples, cutoff):
    a = 1.0 - math.exp(-2.0 * math.pi * cutoff / RATE)
    out, y = [], 0.0
    for s in samples:
        y += a * (s - y)
        out.append(y)
    return out


def sweep_lowpass(samples, cutoff_at):
    """Low-pass whose cutoff follows cutoff_at(t): noise that darkens as it decays."""
    out, y = [], 0.0
    for i, s in enumerate(samples):
        a = 1.0 - math.exp(-2.0 * math.pi * cutoff_at(i / RATE) / RATE)
        y += a * (s - y)
        out.append(y)
    return out


def env(t, attack, decay):
    return min(1.0, t / attack) * math.exp(-t / decay) if attack > 0 else math.exp(-t / decay)


def noise(n):
    return [rng.uniform(-1, 1) for _ in range(n)]


def fire():
    """Tank cannon: a pitched-down thump plus a short bright crack."""
    n = int(RATE * 0.38)
    crack = sweep_lowpass(noise(n), lambda t: 5000 * math.exp(-t * 18) + 500)
    out, phase = [], 0.0
    for i in range(n):
        t = i / RATE
        phase += 2 * math.pi * (160 * math.exp(-t * 14) + 48) / RATE
        out.append(math.sin(phase) * env(t, 0.002, 0.08) * 0.9 + crack[i] * env(t, 0.001, 0.05) * 1.4)
    return [math.tanh(1.8 * s) for s in out]


def bounce():
    """Shell ricochet off steel: a short metallic ping that drops in pitch."""
    n = int(RATE * 0.22)
    partials = [(1.0, 1.0), (2.76, 0.5), (5.4, 0.25)]
    out = []
    for i in range(n):
        t = i / RATE
        f = 1500 * (1 - 0.25 * t / 0.22)
        s = sum(a * math.sin(2 * math.pi * f * r * t) for r, a in partials)
        out.append(s * env(t, 0.001, 0.045) + rng.uniform(-1, 1) * env(t, 0.0005, 0.004) * 0.6)
    return out


def hit():
    """Shell hits a tank: a dull clank."""
    n = int(RATE * 0.3)
    out, phase = [], 0.0
    for i in range(n):
        t = i / RATE
        phase += 2 * math.pi * (260 * math.exp(-t * 8) + 90) / RATE
        s = math.sin(phase) + 0.45 * math.sin(2.3 * phase) + 0.25 * math.sin(4.1 * phase)
        out.append(s * env(t, 0.001, 0.07) + rng.uniform(-1, 1) * env(t, 0.0005, 0.015))
    return lowpass(out, 3500)


def explode():
    """Tank destroyed: a deep boom with a long rumbling tail."""
    n = int(RATE * 1.3)
    body = sweep_lowpass(noise(n), lambda t: 2500 * math.exp(-t * 5) + 120)
    out, phase = [], 0.0
    for i in range(n):
        t = i / RATE
        phase += 2 * math.pi * (75 * math.exp(-t * 3) + 32) / RATE
        out.append(body[i] * env(t, 0.004, 0.35) * 2.2 + math.sin(phase) * env(t, 0.003, 0.25))
    return [math.tanh(1.5 * s) for s in out]


def crate():
    """Wooden crate breaking: a few splintering cracks."""
    n = int(RATE * 0.45)
    raw = noise(n)
    band = [a - b for a, b in zip(lowpass(raw, 2600), lowpass(raw, 500))]
    hits = [0.0, 0.035, 0.07, 0.12]
    out = []
    for i in range(n):
        t = i / RATE
        e = sum(env(t - h, 0.001, 0.03) * (0.8 ** k) for k, h in enumerate(hits) if t >= h)
        thud = math.sin(2 * math.pi * 140 * t) * env(t, 0.002, 0.05)
        out.append(band[i] * e * 2.5 + thud * 0.6)
    return out


def clash():
    """Two shells collide in the air: a quick pop."""
    n = int(RATE * 0.2)
    pop = sweep_lowpass(noise(n), lambda t: 4000 * math.exp(-t * 25) + 300)
    return [pop[i] * env(i / RATE, 0.001, 0.035) * 1.6 + math.sin(2 * math.pi * 900 * i / RATE) * env(i / RATE, 0.001, 0.02) * 0.4
            for i in range(n)]


def fizzle():
    """A shell runs out of bounces: a soft puff."""
    n = int(RATE * 0.25)
    soft = lowpass(noise(n), 1200)
    return [soft[i] * env(i / RATE, 0.01, 0.06) for i in range(n)]


def tone(freqs, length, decay, attack=0.004):
    n = int(RATE * length)
    out = []
    for i in range(n):
        t = i / RATE
        s = sum(math.sin(2 * math.pi * f * t) + 0.25 * math.sin(2 * math.pi * 3 * f * t) for f in freqs)
        out.append(s * env(t, attack, decay) * min(1.0, (length - t) / 0.01))
    return out


def sequence(notes, step, hold):
    out = []
    for k, f in enumerate(notes):
        last = k == len(notes) - 1
        length = hold if last else step
        part = tone(f if isinstance(f, list) else [f], length, length * 0.6)
        if last:
            part = [s * (1 + 0.15 * math.sin(2 * math.pi * 6 * i / RATE)) for i, s in enumerate(part)]
        out += part
    return out


def click():
    n = int(RATE * 0.05)
    return [math.sin(2 * math.pi * 1800 * i / RATE) * env(i / RATE, 0.001, 0.008) for i in range(n)]


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    save("fire", fire())
    save("bounce", bounce(), 0.6)
    save("hit", hit())
    save("explode", explode(), 0.9)
    save("crate", crate(), 0.75)
    save("clash", clash(), 0.7)
    save("fizzle", fizzle(), 0.5)
    save("go", tone([660, 990], 0.45, 0.2))
    save("round", sequence([659, 880], 0.14, 0.35), 0.7)
    save("match", sequence([523, 659, 784, [1047, 1319]], 0.13, 0.8), 0.8)
    save("take", sequence([440, 660], 0.07, 0.12), 0.5)
    save("click", click(), 0.45)
