#!/usr/bin/env python3
"""
Procedural Diegetic Audio Generator for 'LAST BLOCK'
Synthesizes 27 16-bit PCM mono 22050 Hz WAV files into Assets/Resources/Audio/
Pure Python standard library: wave, struct, math, random, os.
"""

import os
import math
import random
import struct
import wave

SAMPLE_RATE = 22050
OUTPUT_DIR = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Audio"))

# ---------------------------------------------------------
# DSP Primitives & Math Utilities
# ---------------------------------------------------------

def clamp(v, min_v=-1.0, max_v=1.0):
    return max(min_v, min(max_v, v))

def tanh_sat(v):
    # Smooth soft clipping saturation
    return math.tanh(v)

def write_wav(filename, samples, sr=SAMPLE_RATE):
    """Write mono 16-bit PCM WAV with automatic peak-limiting and soft saturation."""
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    filepath = os.path.join(OUTPUT_DIR, filename)

    # Find peak
    peak = 0.0
    for s in samples:
        abs_s = abs(s)
        if abs_s > peak:
            peak = abs_s

    # Scale so that peak is normalized safely without digital harshness
    gain = 0.92 / peak if peak > 0.92 else 1.0

    raw_data = bytearray()
    for s in samples:
        val = tanh_sat(s * gain)
        sample_int = int(clamp(val * 32760.0, -32767.0, 32767.0))
        raw_data.extend(struct.pack('<h', sample_int))

    with wave.open(filepath, 'wb') as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(raw_data)

    print(f"[SFX] Generated: {filename} ({len(samples)} samples, {len(samples)/sr:.3f}s)")
    return filepath

def lowpass(samples, fc, sr=SAMPLE_RATE):
    """One-pole IIR lowpass filter."""
    dt = 1.0 / sr
    rc = 1.0 / (2.0 * math.pi * max(1.0, fc))
    alpha = dt / (rc + dt)
    out = [0.0] * len(samples)
    y = 0.0
    for i, x in enumerate(samples):
        y += alpha * (x - y)
        out[i] = y
    return out

def highpass(samples, fc, sr=SAMPLE_RATE):
    """One-pole IIR highpass filter."""
    dt = 1.0 / sr
    rc = 1.0 / (2.0 * math.pi * max(1.0, fc))
    alpha = rc / (rc + dt)
    out = [0.0] * len(samples)
    y = 0.0
    prev_x = 0.0
    for i, x in enumerate(samples):
        y = alpha * (y + x - prev_x)
        prev_x = x
        out[i] = y
    return out

def biquad_bpf(samples, fc, q=2.0, sr=SAMPLE_RATE):
    """RBJ resonant bandpass filter (constant skirt gain)."""
    fc = clamp(fc, 15.0, sr * 0.48)
    w0 = 2.0 * math.pi * fc / sr
    cos_w0 = math.cos(w0)
    sin_w0 = math.sin(w0)
    alpha = sin_w0 / (2.0 * max(0.05, q))

    b0 = alpha
    b1 = 0.0
    b2 = -alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    out = [0.0] * len(samples)
    x1 = x2 = y1 = y2 = 0.0
    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, x0
        y2, y1 = y1, y0
        out[i] = y0
    return out

def delay_echo(samples, delay_ms, feedback=0.35, damp=0.25, sr=SAMPLE_RATE):
    """Multi-stage damped delay echo."""
    d_samples = int(sr * delay_ms / 1000.0)
    if d_samples <= 0:
        return list(samples)
    out = list(samples)
    filt = 0.0
    for i in range(d_samples, len(out)):
        in_d = out[i - d_samples]
        filt += (1.0 - damp) * (in_d - filt)
        out[i] += filt * feedback
    return out

def make_seamless_loop(samples, fade_len):
    """Crossfades the trailing overlap into the beginning for seamless looping."""
    n = len(samples) - fade_len
    if n <= 0:
        return samples
    out = list(samples[:n])
    for i in range(fade_len):
        t = i / fade_len
        # fade in start, fade out overlap tail
        out[i] = samples[i] * t + samples[n + i] * (1.0 - t)
    return out

def noise(n, scale=1.0):
    return [random.uniform(-scale, scale) for _ in range(n)]

# ---------------------------------------------------------
# Sound Synthesizers
# ---------------------------------------------------------

def gen_wind_loop():
    """4.0s seamless desolate low-pass howling wind loop."""
    dur = 4.0
    fade_dur = 0.6
    total_dur = dur + fade_dur
    n = int(SAMPLE_RATE * total_dur)

    raw_noise = noise(n)
    rumble = lowpass(raw_noise, 200.0)
    howl_low = biquad_bpf(raw_noise, 360.0, q=4.0)
    howl_mid = biquad_bpf(raw_noise, 620.0, q=4.5)
    howl_high = biquad_bpf(raw_noise, 880.0, q=5.0)

    out = [0.0] * n
    for i in range(n):
        t = i / SAMPLE_RATE
        # Atmospheric gust LFOs
        lfo_gust = 0.65 + 0.35 * math.sin(2.0 * math.pi * 0.28 * t)
        lfo_howl1 = 0.5 + 0.5 * math.sin(2.0 * math.pi * 0.18 * t + 0.5)
        lfo_howl2 = 0.5 + 0.5 * math.sin(2.0 * math.pi * 0.35 * t + 2.0)
        lfo_sub = 0.7 + 0.3 * math.sin(2.0 * math.pi * 0.12 * t)

        s = (
            rumble[i] * 0.45 * lfo_sub
            + howl_low[i] * 0.35 * lfo_gust
            + howl_mid[i] * 0.25 * lfo_howl1
            + howl_high[i] * 0.12 * lfo_howl2
        )
        out[i] = s

    fade_len = int(SAMPLE_RATE * fade_dur)
    final = make_seamless_loop(out, fade_len)
    write_wav("wind_loop.wav", final)

def gen_rain_loop():
    """3.5s seamless pattering rain & drizzle loop."""
    dur = 3.5
    fade_dur = 0.5
    total_dur = dur + fade_dur
    n = int(SAMPLE_RATE * total_dur)

    raw_noise = noise(n)
    # Background rain hiss
    hiss = highpass(lowpass(raw_noise, 4500.0), 900.0)
    rumble = lowpass(raw_noise, 180.0)

    out = [0.0] * n
    for i in range(n):
        out[i] = hiss[i] * 0.35 + rumble[i] * 0.20

    # Scatter individual droplet micro-blips (~130 droplets/sec)
    total_drops = int(total_dur * 130)
    for _ in range(total_drops):
        drop_idx = random.randint(0, n - 200)
        drop_freq = random.uniform(2200.0, 4800.0)
        drop_amp = random.uniform(0.12, 0.32)
        drop_decay = random.uniform(400.0, 900.0)
        for di in range(120):
            if drop_idx + di >= n:
                break
            dt = di / SAMPLE_RATE
            env = math.exp(-drop_decay * dt)
            out[drop_idx + di] += math.sin(2.0 * math.pi * drop_freq * dt) * drop_amp * env

    fade_len = int(SAMPLE_RATE * fade_dur)
    final = make_seamless_loop(out, fade_len)
    write_wav("rain_loop.wav", final)

def gen_heartbeat_loop():
    """1.2s deep muffled double-thump lub-dub pulse loop."""
    dur = 1.2
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sub background hum
    bg = lowpass(noise(n), 75.0)
    for i in range(n):
        out[i] = bg[i] * 0.04

    def add_thump(start_time, f_start, f_end, duration, amp):
        start_idx = int(start_time * SAMPLE_RATE)
        num_s = int(duration * SAMPLE_RATE)
        for i in range(num_s):
            idx = start_idx + i
            if idx >= n:
                break
            prog = i / num_s
            f = f_start + prog * (f_end - f_start)
            # Attack and exponential decay
            if prog < 0.15:
                env = prog / 0.15
            else:
                env = math.exp(-6.0 * (prog - 0.15))
            phase = 2.0 * math.pi * f * (i / SAMPLE_RATE)
            s = math.sin(phase) * amp * env
            # Add subtle harmonic
            s += math.sin(phase * 1.5) * (amp * 0.3) * env
            out[idx] += s

    # Lub (first deeper thump)
    add_thump(start_time=0.08, f_start=85.0, f_end=42.0, duration=0.18, amp=0.85)
    # Dub (second tighter thump)
    add_thump(start_time=0.38, f_start=105.0, f_end=52.0, duration=0.14, amp=0.62)

    # Soft lowpass smoothing
    filtered = lowpass(out, 140.0)
    write_wav("heartbeat_loop.wav", filtered)

def gen_step_grass():
    """0.18s soft rustle thud."""
    dur = 0.18
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Low muffled foot thud
    for i in range(n):
        t = i / SAMPLE_RATE
        thud_env = math.exp(-45.0 * t)
        out[i] += math.sin(2.0 * math.pi * 75.0 * t) * 0.40 * thud_env

    # Grass blade rustle
    raw = noise(n)
    rustle = biquad_bpf(raw, 2200.0, q=1.5)
    for i in range(n):
        t = i / SAMPLE_RATE
        env = math.sin(clamp(t / dur * math.pi, 0.0, math.pi)) ** 1.8
        out[i] += rustle[i] * 0.45 * env

    # Few tiny blade snaps
    for snap_t in [0.02, 0.055, 0.09]:
        s_idx = int(snap_t * SAMPLE_RATE)
        for j in range(35):
            if s_idx + j < n:
                out[s_idx + j] += random.uniform(-0.35, 0.35) * math.exp(-0.2 * j)

    write_wav("step_grass.wav", out)

def gen_step_concrete():
    """0.15s crisp gritty boot tap."""
    dur = 0.15
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sharp initial boot heel impact click (3ms)
    raw = noise(n)
    heel_click = highpass(raw, 3200.0)
    for i in range(min(n, int(0.006 * SAMPLE_RATE))):
        out[i] += heel_click[i] * 0.85

    # Boot sole knock
    for i in range(n):
        t = i / SAMPLE_RATE
        env = math.exp(-55.0 * t)
        out[i] += math.sin(2.0 * math.pi * 230.0 * t) * 0.50 * env

    # Gritty dust & pebble friction
    grit = biquad_bpf(raw, 2800.0, q=2.0)
    for i in range(n):
        t = i / SAMPLE_RATE
        env = math.exp(-32.0 * t)
        out[i] += grit[i] * 0.35 * env

    write_wav("step_concrete.wav", out)

def gen_step_wood_creak():
    """0.35s eerie wooden floorboard groan/creak."""
    dur = 0.35
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Step thud
    for i in range(int(0.08 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 130.0 * t) * 0.45 * math.exp(-40.0 * t)

    # Wood groan (stick-slip FM)
    fm_phase = 0.0
    c_phase = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        c_freq = 220.0 - 50.0 * (t / dur)
        m_freq = 36.0 + 8.0 * math.sin(2.0 * math.pi * 5.0 * t)
        m_amp = 140.0

        fm_phase += 2.0 * math.pi * m_freq / SAMPLE_RATE
        inst_freq = c_freq + m_amp * math.sin(fm_phase)
        c_phase += 2.0 * math.pi * inst_freq / SAMPLE_RATE

        # Groan envelope: attack 30ms, sustain, decay
        if t < 0.03:
            env = t / 0.03
        elif t < 0.22:
            env = 1.0 - 0.2 * ((t - 0.03) / 0.19)
        else:
            env = 0.8 * math.exp(-15.0 * (t - 0.22))

        tone = math.sin(c_phase) + 0.35 * math.sin(c_phase * 2.0)
        # Add friction grit
        roughness = random.uniform(-0.25, 0.25) * (0.5 + 0.5 * math.sin(fm_phase))
        out[i] += (tone + roughness) * 0.50 * env

    filtered = biquad_bpf(out, 650.0, q=2.5)
    for i in range(n):
        out[i] = out[i] * 0.4 + filtered[i] * 0.6
    write_wav("step_wood_creak.wav", out)

def gen_step_glass():
    """0.30s sharp loud crunching shattered glass shards!"""
    dur = 0.30
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Heavy heel compression thud
    for i in range(int(0.05 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 110.0 * t) * 0.35 * math.exp(-50.0 * t)

    # 10 sharp shard crunch spikes
    raw = noise(n)
    glass_band1 = biquad_bpf(raw, 3100.0, q=6.0)
    glass_band2 = biquad_bpf(raw, 5200.0, q=8.0)
    glass_band3 = biquad_bpf(raw, 7600.0, q=10.0)

    for i in range(n):
        out[i] += (glass_band1[i] * 0.4 + glass_band2[i] * 0.35 + glass_band3[i] * 0.25) * math.exp(-14.0 * (i / SAMPLE_RATE))

    # Dense shard fractures
    for _ in range(12):
        s_idx = random.randint(int(0.01 * SAMPLE_RATE), int(0.18 * SAMPLE_RATE))
        freq = random.uniform(2800.0, 6800.0)
        amp = random.uniform(0.35, 0.75)
        for j in range(int(0.03 * SAMPLE_RATE)):
            if s_idx + j < n:
                dt = j / SAMPLE_RATE
                out[s_idx + j] += math.sin(2.0 * math.pi * freq * dt) * amp * math.exp(-120.0 * dt)
                out[s_idx + j] += random.uniform(-0.3, 0.3) * amp * math.exp(-90.0 * dt)

    write_wav("step_glass.wav", out)

def gen_door_open():
    """0.45s rusty hinge creak + latch click."""
    dur = 0.45
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Initial metal latch click (0.0 - 0.03s)
    click_n = int(0.025 * SAMPLE_RATE)
    for i in range(click_n):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 2600.0 * t) * 0.70 * math.exp(-220.0 * t)
        out[i] += random.uniform(-0.4, 0.4) * math.exp(-180.0 * t)

    # Rusty hinge groan (0.05s to 0.42s)
    hinge_start = int(0.05 * SAMPLE_RATE)
    c_phase = 0.0
    for i in range(hinge_start, n):
        t = (i - hinge_start) / SAMPLE_RATE
        # Sweeping friction frequency contour
        freq = 620.0 + 350.0 * math.sin(math.pi * (t / 0.37))
        # Stick-slip flutter modulation
        flutter = 1.0 + 0.35 * math.sin(2.0 * math.pi * 48.0 * t)
        c_phase += 2.0 * math.pi * freq / SAMPLE_RATE

        env = math.sin(clamp(t / 0.37 * math.pi, 0.0, math.pi))
        tone = math.sin(c_phase) + 0.4 * math.sin(c_phase * 2.0) + 0.2 * math.sin(c_phase * 3.0)
        grit = random.uniform(-0.3, 0.3)
        out[i] += (tone * flutter + grit) * 0.42 * env

    filtered = biquad_bpf(out, 850.0, q=3.0)
    for i in range(n):
        out[i] = out[i] * 0.45 + filtered[i] * 0.55
    write_wav("door_open.wav", out)

def gen_door_bash():
    """0.35s heavy wooden thud impact."""
    dur = 0.35
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sharp wood splinter impact crack (0-15ms)
    raw = noise(n)
    crack = highpass(raw, 1500.0)
    for i in range(int(0.02 * SAMPLE_RATE)):
        out[i] += crack[i] * 0.85

    # Heavy sub-bass boom
    for i in range(n):
        t = i / SAMPLE_RATE
        f = 72.0 - 25.0 * (t / dur)
        env = math.exp(-18.0 * t)
        out[i] += math.sin(2.0 * math.pi * f * t) * 0.90 * env

    # Hollow door panel resonance
    wood_res = biquad_bpf(raw, 185.0, q=4.0)
    for i in range(n):
        t = i / SAMPLE_RATE
        out[i] += wood_res[i] * 0.65 * math.exp(-15.0 * t)

    # Heavy saturation
    for i in range(n):
        out[i] = tanh_sat(out[i] * 1.5)
    write_wav("door_bash.wav", out)

def gen_window_break():
    """0.55s loud crashing glass shatter + falling shards."""
    dur = 0.55
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Initial explosive fracture (0-40ms)
    raw = noise(n)
    crack = highpass(raw, 1200.0)
    for i in range(int(0.045 * SAMPLE_RATE)):
        out[i] += crack[i] * 0.95

    # Low concussive frame strike
    for i in range(int(0.12 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 95.0 * t) * 0.70 * math.exp(-35.0 * t)

    # Resonant glass burst
    for f in [2400.0, 3600.0, 5200.0, 7100.0]:
        burst = biquad_bpf(raw, f, q=8.0)
        for i in range(n):
            out[i] += burst[i] * 0.40 * math.exp(-16.0 * (i / SAMPLE_RATE))

    # Shower of cascading falling shards (22 tinkle pings)
    for _ in range(22):
        s_idx = random.randint(int(0.06 * SAMPLE_RATE), int(0.50 * SAMPLE_RATE))
        freq = random.uniform(3200.0, 8200.0)
        amp = random.uniform(0.15, 0.45)
        decay = random.uniform(70.0, 160.0)
        for j in range(int(0.04 * SAMPLE_RATE)):
            if s_idx + j < n:
                dt = j / SAMPLE_RATE
                out[s_idx + j] += math.sin(2.0 * math.pi * freq * dt) * amp * math.exp(-decay * dt)

    write_wav("window_break.wav", out)

def gen_barricade_hammer():
    """0.40s metallic hammer strike on wood + nail ring."""
    dur = 0.40
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Steel on iron nail head ring (high resonant biquads)
    for i in range(n):
        t = i / SAMPLE_RATE
        ring1 = math.sin(2.0 * math.pi * 2850.0 * t) * math.exp(-28.0 * t)
        ring2 = math.sin(2.0 * math.pi * 4200.0 * t) * math.exp(-38.0 * t)
        ring3 = math.sin(2.0 * math.pi * 6300.0 * t) * math.exp(-55.0 * t)
        out[i] += (ring1 * 0.55 + ring2 * 0.35 + ring3 * 0.20)

    # Solid wood absorption thud
    for i in range(int(0.14 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 140.0 * t) * 0.75 * math.exp(-30.0 * t)

    # Nail penetration friction transient
    raw = noise(n)
    for i in range(int(0.03 * SAMPLE_RATE)):
        out[i] += raw[i] * 0.45 * math.exp(-80.0 * (i / SAMPLE_RATE))

    write_wav("barricade_hammer.wav", out)

def gen_melee_swing():
    """0.22s fast air whoosh."""
    dur = 0.22
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    raw = noise(n)
    # Sweeping bandpass filter across time
    for i in range(n):
        t = i / SAMPLE_RATE
        prog = t / dur
        # Envelope swells to peak at 0.35, then decays smoothly
        env = math.sin(clamp(prog * math.pi, 0.0, math.pi)) ** 2.2
        out[i] = raw[i] * env

    filtered1 = biquad_bpf(out, 680.0, q=2.0)
    filtered2 = biquad_bpf(out, 340.0, q=1.8)
    for i in range(n):
        prog = i / n
        out[i] = filtered1[i] * (1.0 - prog) + filtered2[i] * prog

    write_wav("melee_swing.wav", out)

def gen_melee_hit():
    """0.25s heavy blunt/flesh impact crunch."""
    dur = 0.25
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Concussive low flesh/body punch
    for i in range(int(0.12 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 85.0 * t) * 0.85 * math.exp(-25.0 * t)

    # Meaty crunch transient (saturated distorted noise)
    raw = noise(n)
    crunch = biquad_bpf(raw, 1100.0, q=1.8)
    for i in range(int(0.08 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        env = math.exp(-35.0 * t)
        out[i] += tanh_sat(crunch[i] * 2.2) * 0.65 * env

    # Bone snap impulse at t=0.012s
    snap_idx = int(0.012 * SAMPLE_RATE)
    for j in range(int(0.02 * SAMPLE_RATE)):
        if snap_idx + j < n:
            dt = j / SAMPLE_RATE
            out[snap_idx + j] += math.sin(2.0 * math.pi * 2300.0 * dt) * 0.60 * math.exp(-140.0 * dt)

    write_wav("melee_hit.wav", out)

def gen_pistol_shot():
    """0.45s sharp 9mm crack + urban echo tail."""
    dur = 0.45
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Supersonic whip-crack transient (0-5ms)
    raw = noise(n)
    for i in range(int(0.008 * SAMPLE_RATE)):
        out[i] += raw[i] * 1.4

    # Concussive muzzle punch
    for i in range(int(0.12 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        f = 175.0 - 90.0 * (t / 0.12)
        out[i] += math.sin(2.0 * math.pi * f * t) * 0.95 * math.exp(-30.0 * t)

    # Gun chamber resonance
    chamber = biquad_bpf(raw, 820.0, q=3.5)
    for i in range(n):
        out[i] += chamber[i] * 0.60 * math.exp(-18.0 * (i / SAMPLE_RATE))

    # Saturated shot blast
    for i in range(n):
        out[i] = tanh_sat(out[i] * 1.8)

    # Urban slapback echo reflections
    out = delay_echo(out, delay_ms=48.0, feedback=0.38, damp=0.28)
    out = delay_echo(out, delay_ms=115.0, feedback=0.25, damp=0.35)
    write_wav("pistol_shot.wav", out)

def gen_shotgun_shot():
    """0.65s thunderous 12-gauge boom + pump clack."""
    dur = 0.65
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Massive explosive concussion
    for i in range(int(0.35 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        f = 60.0 - 25.0 * (t / 0.35)
        out[i] += math.sin(2.0 * math.pi * f * t) * 1.1 * math.exp(-9.0 * t)

    # Distorted broadband blast
    raw = noise(n)
    blast = lowpass(raw, 1350.0)
    for i in range(int(0.38 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        out[i] += tanh_sat(blast[i] * 2.5) * 0.85 * math.exp(-11.0 * t)

    # Pump action clack (slide back at 0.46s, slide forward at 0.55s)
    def add_pump_click(start_t, f1, f2):
        idx = int(start_t * SAMPLE_RATE)
        for j in range(int(0.035 * SAMPLE_RATE)):
            if idx + j < n:
                dt = j / SAMPLE_RATE
                s = math.sin(2.0 * math.pi * f1 * dt) * 0.55 * math.exp(-90.0 * dt)
                s += math.sin(2.0 * math.pi * f2 * dt) * 0.35 * math.exp(-110.0 * dt)
                s += random.uniform(-0.25, 0.25) * math.exp(-80.0 * dt)
                out[idx + j] += s

    add_pump_click(0.46, 1750.0, 3200.0) # Slide back
    add_pump_click(0.55, 2100.0, 3800.0) # Slide forward battery lock

    out = delay_echo(out, delay_ms=65.0, feedback=0.30, damp=0.30)
    write_wav("shotgun_shot.wav", out)

def gen_rifle_shot():
    """0.50s punchy supersonic rifle crack + tail."""
    dur = 0.50
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Razor-sharp supersonic spike (1ms)
    raw = noise(n)
    for i in range(int(0.004 * SAMPLE_RATE)):
        out[i] += raw[i] * 1.6

    # High energy bore concussion
    for i in range(int(0.14 * SAMPLE_RATE)):
        t = i / SAMPLE_RATE
        f = 140.0 - 65.0 * (t / 0.14)
        out[i] += math.sin(2.0 * math.pi * f * t) * 0.95 * math.exp(-22.0 * t)

    # Sharp mid crack
    bark = biquad_bpf(raw, 1850.0, q=2.8)
    for i in range(n):
        out[i] += bark[i] * 0.70 * math.exp(-15.0 * (i / SAMPLE_RATE))

    for i in range(n):
        out[i] = tanh_sat(out[i] * 1.6)

    # Wide outdoor tail
    out = delay_echo(out, delay_ms=75.0, feedback=0.42, damp=0.30)
    out = delay_echo(out, delay_ms=160.0, feedback=0.28, damp=0.40)
    write_wav("rifle_shot.wav", out)

def gen_reload_click():
    """0.40s metallic magazine snap + slide rack."""
    dur = 0.40
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # 0.05s: Magazine insertion scrape
    scrape_idx = int(0.05 * SAMPLE_RATE)
    for j in range(int(0.04 * SAMPLE_RATE)):
        if scrape_idx + j < n:
            out[scrape_idx + j] += random.uniform(-0.35, 0.35) * math.exp(-35.0 * (j / SAMPLE_RATE))

    # 0.15s: Magazine seating lock click
    lock_idx = int(0.15 * SAMPLE_RATE)
    for j in range(int(0.03 * SAMPLE_RATE)):
        if lock_idx + j < n:
            dt = j / SAMPLE_RATE
            out[lock_idx + j] += math.sin(2.0 * math.pi * 2300.0 * dt) * 0.65 * math.exp(-120.0 * dt)
            out[lock_idx + j] += math.sin(2.0 * math.pi * 950.0 * dt) * 0.45 * math.exp(-80.0 * dt)

    # 0.28s: Steel slide chamber rack & snap forward
    slide_idx = int(0.28 * SAMPLE_RATE)
    for j in range(int(0.045 * SAMPLE_RATE)):
        if slide_idx + j < n:
            dt = j / SAMPLE_RATE
            out[slide_idx + j] += math.sin(2.0 * math.pi * 3150.0 * dt) * 0.75 * math.exp(-100.0 * dt)
            out[slide_idx + j] += math.sin(2.0 * math.pi * 1400.0 * dt) * 0.50 * math.exp(-75.0 * dt)
            out[slide_idx + j] += random.uniform(-0.3, 0.3) * math.exp(-90.0 * dt)

    write_wav("reload_click.wav", out)

def gen_dry_fire():
    """0.12s sharp metallic trigger click."""
    dur = 0.12
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sharp sear click
    for i in range(int(0.005 * SAMPLE_RATE)):
        out[i] += random.uniform(-0.85, 0.85)

    # Hollow chamber metallic ring
    for i in range(n):
        t = i / SAMPLE_RATE
        ring1 = math.sin(2.0 * math.pi * 3650.0 * t) * 0.60 * math.exp(-70.0 * t)
        ring2 = math.sin(2.0 * math.pi * 1550.0 * t) * 0.40 * math.exp(-55.0 * t)
        out[i] += ring1 + ring2

    write_wav("dry_fire.wav", out)

def gen_zombie_groan():
    """0.85s low guttural modulated rasp."""
    dur = 0.85
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Low guttural vocal cord pulse with flutter
    phase = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        f = 72.0 - 16.0 * (t / dur)
        # 30 Hz tremolo
        tremolo = 0.65 + 0.35 * math.sin(2.0 * math.pi * 28.0 * t)
        phase += 2.0 * math.pi * f / SAMPLE_RATE
        # Sawtooth / pulse wave
        wave_val = (phase % (2.0 * math.pi)) / math.pi - 1.0
        # Add vocal cord rasp
        rasp = random.uniform(-0.4, 0.4)
        env = math.sin(clamp(t / dur * math.pi, 0.0, math.pi)) ** 1.3
        out[i] = (wave_val + rasp) * tremolo * env

    # Formant filtering (dark necrotic throat vowel "uuu-ooorgh")
    f1 = biquad_bpf(out, 420.0, q=3.5)
    f2 = biquad_bpf(out, 780.0, q=4.0)
    for i in range(n):
        out[i] = f1[i] * 0.65 + f2[i] * 0.45

    write_wav("zombie_groan.wav", out)

def gen_zombie_alert():
    """0.60s raspy aggressive hiss/snarl."""
    dur = 0.60
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sharp rising aggressive pitch
    phase = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        prog = t / dur
        f = 120.0 + 110.0 * prog
        flutter = 0.5 + 0.5 * math.sin(2.0 * math.pi * 42.0 * t)
        phase += 2.0 * math.pi * f / SAMPLE_RATE
        # Rough square/saw wave
        wave_val = 1.0 if (phase % (2.0 * math.pi)) < math.pi else -1.0
        rasp = random.uniform(-0.8, 0.8)
        # Fast attack, aggressive sustain
        env = math.sin(clamp(prog * math.pi * 0.9, 0.0, math.pi)) ** 1.1
        out[i] = (wave_val * 0.4 + rasp * 0.6) * flutter * env

    # Snarl formant filters
    snarl_mid = biquad_bpf(out, 1150.0, q=2.5)
    snarl_high = highpass(out, 1800.0)
    for i in range(n):
        out[i] = snarl_mid[i] * 0.55 + snarl_high[i] * 0.45
    write_wav("zombie_alert.wav", out)

def gen_zombie_attack():
    """0.35s vicious snarl + claw swipe."""
    dur = 0.35
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Snarl snap (190 Hz to 85 Hz)
    phase = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        f = 190.0 - 105.0 * (t / dur)
        phase += 2.0 * math.pi * f / SAMPLE_RATE
        tone = math.sin(phase) + 0.5 * math.sin(phase * 2.0)
        env = math.exp(-12.0 * t)
        out[i] += tanh_sat(tone * 1.8) * 0.65 * env

    # Claw swipe air displacement (bandpass swept 1100 -> 350 Hz)
    raw = noise(n)
    for i in range(n):
        t = i / SAMPLE_RATE
        swipe_env = math.sin(clamp(t / dur * math.pi, 0.0, math.pi)) ** 2.0
        out[i] += raw[i] * 0.45 * swipe_env

    # Jaw snapping teeth transient at 0.14s
    snap_idx = int(0.14 * SAMPLE_RATE)
    for j in range(int(0.015 * SAMPLE_RATE)):
        if snap_idx + j < n:
            dt = j / SAMPLE_RATE
            out[snap_idx + j] += math.sin(2.0 * math.pi * 2600.0 * dt) * 0.70 * math.exp(-180.0 * dt)

    write_wav("zombie_attack.wav", out)

def gen_bandage_wrap():
    """0.50s cloth tear & tight wrap rustle."""
    dur = 0.50
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Initial cloth tear (0 - 0.08s)
    raw = noise(n)
    tear = highpass(raw, 1100.0)
    for i in range(int(0.08 * SAMPLE_RATE)):
        flutter = 0.5 + 0.5 * math.sin(2.0 * math.pi * 65.0 * (i / SAMPLE_RATE))
        out[i] += tear[i] * 0.65 * flutter * math.exp(-14.0 * (i / SAMPLE_RATE))

    # Two tightening friction pulls (gauze wrap)
    def add_wrap_pull(start_t, length):
        idx = int(start_t * SAMPLE_RATE)
        num_s = int(length * SAMPLE_RATE)
        pull_noise = biquad_bpf(raw, 1400.0, q=2.0)
        for j in range(num_s):
            if idx + j < n:
                prog = j / num_s
                env = math.sin(prog * math.pi) ** 1.5
                out[idx + j] += pull_noise[idx + j] * 0.45 * env

    add_wrap_pull(0.10, 0.17)
    add_wrap_pull(0.29, 0.18)

    write_wav("bandage_wrap.wav", out)

def gen_suture_stitch():
    """0.45s tense thread pull & surgical snip."""
    dur = 0.45
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Needle skin pop (0.04s)
    pop_idx = int(0.04 * SAMPLE_RATE)
    for j in range(int(0.02 * SAMPLE_RATE)):
        if pop_idx + j < n:
            dt = j / SAMPLE_RATE
            out[pop_idx + j] += math.sin(2.0 * math.pi * 360.0 * dt) * 0.50 * math.exp(-120.0 * dt)

    # Tense monofilament thread friction pull (0.10s to 0.30s)
    raw = noise(n)
    thread = biquad_bpf(raw, 2400.0, q=4.5)
    t_start = int(0.10 * SAMPLE_RATE)
    t_len = int(0.20 * SAMPLE_RATE)
    for j in range(t_len):
        if t_start + j < n:
            prog = j / t_len
            env = math.sin(prog * math.pi) ** 1.6
            out[t_start + j] += thread[t_start + j] * 0.38 * env

    # Sharp surgical scissor snip (0.34s)
    snip_idx = int(0.34 * SAMPLE_RATE)
    for j in range(int(0.025 * SAMPLE_RATE)):
        if snip_idx + j < n:
            dt = j / SAMPLE_RATE
            out[snip_idx + j] += math.sin(2.0 * math.pi * 3200.0 * dt) * 0.70 * math.exp(-140.0 * dt)
            out[snip_idx + j] += math.sin(2.0 * math.pi * 5100.0 * dt) * 0.40 * math.exp(-180.0 * dt)

    write_wav("suture_stitch.wav", out)

def gen_pill_use():
    """0.35s plastic bottle rattle + dry swallow."""
    dur = 0.35
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Plastic pill bottle rattle (3 hollow clicks)
    for click_t, freq in [(0.04, 1600.0), (0.10, 2200.0), (0.16, 1450.0)]:
        idx = int(click_t * SAMPLE_RATE)
        for j in range(int(0.02 * SAMPLE_RATE)):
            if idx + j < n:
                dt = j / SAMPLE_RATE
                out[idx + j] += math.sin(2.0 * math.pi * freq * dt) * 0.60 * math.exp(-110.0 * dt)

    # Throat swallow / gulp (0.23s - 0.32s)
    swallow_idx = int(0.23 * SAMPLE_RATE)
    for j in range(int(0.10 * SAMPLE_RATE)):
        if swallow_idx + j < n:
            prog = j / (0.10 * SAMPLE_RATE)
            f = 160.0 - 75.0 * prog
            env = math.sin(prog * math.pi)
            dt = j / SAMPLE_RATE
            out[swallow_idx + j] += math.sin(2.0 * math.pi * f * dt) * 0.48 * env

    write_wav("pill_use.wav", out)

def gen_eat_food():
    """0.45s tin can pop & chew."""
    dur = 0.45
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Can lid pry / vacuum release (0.04s)
    can_idx = int(0.04 * SAMPLE_RATE)
    for j in range(int(0.04 * SAMPLE_RATE)):
        if can_idx + j < n:
            dt = j / SAMPLE_RATE
            out[can_idx + j] += math.sin(2.0 * math.pi * 2400.0 * dt) * 0.65 * math.exp(-130.0 * dt)
            out[can_idx + j] += random.uniform(-0.35, 0.35) * math.exp(-60.0 * dt)

    # Two chewing bites
    raw = noise(n)
    chew1 = biquad_bpf(raw, 1300.0, q=2.0)
    for chew_t in [0.18, 0.31]:
        idx = int(chew_t * SAMPLE_RATE)
        for j in range(int(0.07 * SAMPLE_RATE)):
            if idx + j < n:
                dt = j / SAMPLE_RATE
                env = math.sin(dt / 0.07 * math.pi) ** 1.4
                out[idx + j] += chew1[idx + j] * 0.50 * env

    write_wav("eat_food.wav", out)

def gen_drink_water():
    """0.50s canteen slosh & gulp."""
    dur = 0.50
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Canteen water slosh (0.03s to 0.18s)
    raw = noise(n)
    slosh = biquad_bpf(raw, 850.0, q=3.0)
    slosh_len = int(0.16 * SAMPLE_RATE)
    for j in range(slosh_len):
        t = j / SAMPLE_RATE
        bubble = 0.6 + 0.4 * math.sin(2.0 * math.pi * 14.0 * t)
        env = math.sin(j / slosh_len * math.pi)
        out[j] += slosh[j] * 0.42 * bubble * env

    # Two deep swallows
    for gulp_t in [0.20, 0.36]:
        idx = int(gulp_t * SAMPLE_RATE)
        for j in range(int(0.10 * SAMPLE_RATE)):
            if idx + j < n:
                prog = j / (0.10 * SAMPLE_RATE)
                f = 145.0 - 65.0 * prog
                env = math.sin(prog * math.pi)
                dt = j / SAMPLE_RATE
                out[idx + j] += math.sin(2.0 * math.pi * f * dt) * 0.55 * env

    write_wav("drink_water.wav", out)

def gen_ui_click():
    """0.07s subtle industrial mechanical switch click."""
    dur = 0.07
    n = int(SAMPLE_RATE * dur)
    out = [0.0] * n

    # Sharp initial switch micro-snap
    for i in range(int(0.003 * SAMPLE_RATE)):
        out[i] += random.uniform(-0.85, 0.85)

    # Tactile body knock
    for i in range(n):
        t = i / SAMPLE_RATE
        out[i] += math.sin(2.0 * math.pi * 820.0 * t) * 0.65 * math.exp(-85.0 * t)
        out[i] += math.sin(2.0 * math.pi * 2400.0 * t) * 0.35 * math.exp(-120.0 * t)

    write_wav("ui_click.wav", out)

# ---------------------------------------------------------
# Main Generator Runner
# ---------------------------------------------------------

def main():
    print(f"=== Synthesizing Diegetic SFX into '{OUTPUT_DIR}' ===")
    random.seed(42) # Reproducible high quality procedural audio

    generators = [
        gen_wind_loop,
        gen_rain_loop,
        gen_heartbeat_loop,
        gen_step_grass,
        gen_step_concrete,
        gen_step_wood_creak,
        gen_step_glass,
        gen_door_open,
        gen_door_bash,
        gen_window_break,
        gen_barricade_hammer,
        gen_melee_swing,
        gen_melee_hit,
        gen_pistol_shot,
        gen_shotgun_shot,
        gen_rifle_shot,
        gen_reload_click,
        gen_dry_fire,
        gen_zombie_groan,
        gen_zombie_alert,
        gen_zombie_attack,
        gen_bandage_wrap,
        gen_suture_stitch,
        gen_pill_use,
        gen_eat_food,
        gen_drink_water,
        gen_ui_click,
    ]

    for gen in generators:
        gen()

    print(f"=== Successfully synthesized {len(generators)} WAV files! ===")

if __name__ == "__main__":
    main()
