#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Regenerates the sample SVGs in samples/svg (deterministic: fixed random seeds).

usage: python3 samples/generate.py [outDir]   (default: samples/svg next to this script)
"""
import math, random, os, sys
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "svg")
def w(name, s): open(os.path.join(OUT, name), 'w').write(s)

# ---------------------------------------------------------------- 1. landscape poster
def poster():
    random.seed(7)
    p = []
    p.append('''<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="800" height="600" viewBox="0 0 800 600">
<defs>
  <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#0b1d4f"/><stop offset="0.45" stop-color="#6a3d8f"/>
    <stop offset="0.75" stop-color="#f08a5d"/><stop offset="1" stop-color="#ffd38a"/>
  </linearGradient>
  <radialGradient id="sun" cx="0.5" cy="0.5" r="0.5" fx="0.42" fy="0.38">
    <stop offset="0" stop-color="#fffbe0"/><stop offset="0.6" stop-color="#ffd166"/><stop offset="1" stop-color="#ff8c42"/>
  </radialGradient>
  <filter id="glow" x="-50%" y="-50%" width="200%" height="200%">
    <feGaussianBlur in="SourceGraphic" stdDeviation="18" result="b"/>
    <feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <filter id="soft"><feGaussianBlur stdDeviation="3"/></filter>
  <linearGradient id="m1" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3b2c5e"/><stop offset="1" stop-color="#1c1633"/></linearGradient>
  <linearGradient id="m2" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5a3a6e"/><stop offset="1" stop-color="#2a1f45"/></linearGradient>
  <linearGradient id="m3" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#7d4a75"/><stop offset="1" stop-color="#3e2a55"/></linearGradient>
  <linearGradient id="fade" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="white" stop-opacity="0.55"/><stop offset="1" stop-color="white" stop-opacity="0"/>
  </linearGradient>
  <mask id="reflMask" maskContentUnits="userSpaceOnUse"><rect x="0" y="430" width="800" height="170" fill="url(#fade)"/></mask>
  <pattern id="grass" width="12" height="12" patternUnits="userSpaceOnUse" patternTransform="rotate(20)">
    <rect width="12" height="12" fill="#1f3b2d"/>
    <path d="M0 12 L3 2 L6 12 M6 12 L9 4 L12 12" stroke="#2f5d43" stroke-width="1.2" fill="none"/>
  </pattern>
  <marker id="dot" viewBox="0 0 10 10" refX="5" refY="5" markerWidth="5" markerHeight="5"><circle cx="5" cy="5" r="4" fill="#ffe8a3"/></marker>
  <path id="arc" d="M120 120 Q400 20 680 120"/>
  <clipPath id="frame"><rect x="20" y="20" width="760" height="560" rx="28"/></clipPath>
  <g id="bird"><path d="M0 0 q6 -6 12 0 q6 -6 12 0" fill="none" stroke="#1a1030" stroke-width="2" stroke-linecap="round"/></g>
</defs>
<g clip-path="url(#frame)">
<rect width="800" height="600" fill="url(#sky)"/>
''')
    # stars
    for i in range(160):
        x, y = random.uniform(20, 780), random.uniform(20, 260)
        r = random.choice([0.6, 0.9, 1.3])
        p.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r}" fill="white" opacity="{random.uniform(0.3,1):.2f}"/>')
    p.append('<circle cx="400" cy="400" r="90" fill="url(#sun)" filter="url(#glow)"/>')
    def ridge(base, amp, n, seed):
        random.seed(seed); pts = []
        for i in range(n + 1):
            x = i * 800 / n
            y = base - amp * (0.5 + 0.5 * math.sin(i * 0.7 + seed)) - random.uniform(0, amp * 0.6)
            pts.append((x, y))
        d = f"M0 600 L{pts[0][0]:.1f} {pts[0][1]:.1f} "
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            mx = (x0 + x1) / 2
            d += f"Q{x0:.1f} {y0:.1f} {mx:.1f} {(y0+y1)/2:.1f} "
        return d + "L800 600 Z"
    p.append('<g id="land">')
    p.append(f'<path d="{ridge(400, 110, 18, 3)}" fill="url(#m3)" opacity="0.85"/>')
    p.append(f'<path d="{ridge(430, 90, 24, 5)}" fill="url(#m2)"/>')
    p.append(f'<path d="{ridge(450, 60, 30, 9)}" fill="url(#m1)"/>')
    p.append('</g>')
    # lake + reflection
    p.append('<rect x="0" y="440" width="800" height="160" fill="#22305e"/>')
    p.append('<g mask="url(#reflMask)" filter="url(#soft)"><use xlink:href="#land" transform="matrix(1 0 0 -1 0 880)"/>'
             '<circle cx="400" cy="480" r="90" fill="url(#sun)" opacity="0.6"/></g>')
    for i in range(40):
        y = 450 + i * 4
        x = 400 + random.uniform(-160, 160)
        L = random.uniform(20, 120) * (1 - i / 50)
        p.append(f'<line x1="{x-L:.1f}" y1="{y}" x2="{x+L:.1f}" y2="{y}" stroke="#ffd9a0" stroke-opacity="{0.5-i*0.01:.2f}" stroke-width="1.5" stroke-dasharray="{random.randint(4,14)} {random.randint(3,9)}"/>')
    # foreground grass hill
    p.append('<path d="M0 600 L0 540 C150 500 260 560 400 545 S650 500 800 530 L800 600 Z" fill="url(#grass)" stroke="#0f2219" stroke-width="2"/>')
    # birds via use
    for i in range(9):
        p.append(f'<use xlink:href="#bird" transform="translate({250+i*37+random.uniform(-10,10):.0f},{180+math.sin(i)*30:.0f}) scale({0.7+random.random()*0.6:.2f})"/>')
    # constellation polyline with markers
    p.append('<polyline points="560,70 600,95 640,80 690,110 720,90 760,130" fill="none" stroke="#ffe8a3" stroke-opacity="0.5" stroke-width="1" marker-start="url(#dot)" marker-mid="url(#dot)" marker-end="url(#dot)"/>')
    # title on path
    p.append('<text font-family="DejaVu Serif, serif" font-size="40" font-weight="bold" fill="#fff4d6" stroke="#3a1d4f" stroke-width="1" letter-spacing="4">'
             '<textPath xlink:href="#arc" startOffset="50%" text-anchor="middle">EVENING OVER THE LAKE</textPath></text>')
    p.append('<text x="400" y="585" text-anchor="middle" font-family="DejaVu Sans, sans-serif" font-size="14" fill="#cfe8d5" opacity="0.9">'
             'gradients · <tspan font-style="italic">masks</tspan> · <tspan fill="#ffd166">filters</tspan> · patterns · markers · textPath</text>')
    p.append('</g><rect x="20" y="20" width="760" height="560" rx="28" fill="none" stroke="#fff" stroke-opacity="0.35" stroke-width="3"/></svg>')
    w('1-poster.svg', '\n'.join(p))

# ---------------------------------------------------------------- 2. mandala (generated geometry, use/transform heavy)
def mandala():
    p = ['''<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="800" height="600" viewBox="-400 -300 800 600">
<defs>
  <radialGradient id="bg" r="0.75"><stop offset="0" stop-color="#1b2a41"/><stop offset="1" stop-color="#05070c"/></radialGradient>
  <linearGradient id="petal" x1="0" y1="0" x2="0" y2="1" spreadMethod="reflect"><stop offset="0" stop-color="#ff6b6b"/><stop offset="0.5" stop-color="#feca57"/><stop offset="1" stop-color="#48dbfb"/></linearGradient>
  <linearGradient id="rep" x1="0" y1="0" x2="0.1" y2="0.1" spreadMethod="repeat"><stop offset="0" stop-color="#ff9ff3"/><stop offset="1" stop-color="#5f27cd"/></linearGradient>
  <radialGradient id="core" fx="0.3" fy="0.3"><stop offset="0" stop-color="#fff"/><stop offset="0.3" stop-color="#feca57"/><stop offset="1" stop-color="#ee5253"/></radialGradient>
  <path id="p1" d="M0 -40 C25 -80 25 -150 0 -190 C-25 -150 -25 -80 0 -40 Z"/>
  <path id="p2" d="M0 -60 C12 -90 40 -110 0 -140 C-40 -110 -12 -90 0 -60 Z"/>
  <g id="ring1"><use xlink:href="#p1" fill="url(#petal)" stroke="#0a0f1a" stroke-width="1.5" opacity="0.85"/></g>
</defs>
<rect x="-400" y="-300" width="800" height="600" fill="url(#bg)"/>''']
    for i in range(24):
        p.append(f'<use xlink:href="#ring1" transform="rotate({i*15})"/>')
    for i in range(36):
        p.append(f'<use xlink:href="#p2" transform="rotate({i*10+5}) scale(1.35)" fill="url(#rep)" fill-opacity="0.6" stroke="#fff" stroke-opacity="0.4" stroke-width="0.7"/>')
    # spirograph-ish curves
    for k, (R, r, d, col) in enumerate([(150, 52, 70, '#48dbfb'), (120, 33, 60, '#feca57'), (95, 21, 50, '#ff6b6b')]):
        pts = []
        for t in range(0, 2400):
            a = t * math.pi / 180 * 0.8
            x = (R - r) * math.cos(a) + d * math.cos((R - r) / r * a)
            y = (R - r) * math.sin(a) - d * math.sin((R - r) / r * a)
            pts.append(f"{x:.2f},{y:.2f}")
        p.append(f'<polyline points="{" ".join(pts)}" fill="none" stroke="{col}" stroke-width="0.8" stroke-opacity="0.75" stroke-linejoin="round"/>')
    # evenodd star rosette
    pts = []
    for i in range(23):
        a = i * 2 * math.pi * 9 / 23 - math.pi / 2
        pts.append(f"{60*math.cos(a):.2f},{60*math.sin(a):.2f}")
    p.append(f'<polygon points="{" ".join(pts)}" fill="url(#core)" fill-rule="evenodd" stroke="#2e1a47" stroke-width="1"/>')
    # dashed concentric rings
    for i, r in enumerate(range(200, 300, 12)):
        p.append(f'<circle r="{r}" fill="none" stroke="hsl({i*40},80%,65%)" stroke-width="{1+i%3}" stroke-dasharray="{2+i} {4+i*2}" stroke-dashoffset="{i*7}" stroke-linecap="round" opacity="0.7"/>')
    # dots grid clipped to circle
    p.append('<clipPath id="cc"><circle r="290"/></clipPath><g clip-path="url(#cc)" opacity="0.35">')
    for x in range(-400, 401, 20):
        for y in range(-300, 301, 20):
            if x * x + y * y > 300 * 300 - 20000:
                p.append(f'<rect x="{x-2}" y="{y-2}" width="4" height="4" transform="rotate(45 {x} {y})" fill="#c8d6e5"/>')
    p.append('</g></svg>')
    w('2-mandala.svg', '\n'.join(p))

# ---------------------------------------------------------------- 3. dashboard (CSS, text, charts, symbols, shadows)
def dashboard():
    random.seed(11)
    p = ['''<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="800" height="600" viewBox="0 0 800 600">
<style>
  .card { fill: #ffffff; stroke: #e3e8ef; stroke-width: 1; }
  .title { font: bold 15px "DejaVu Sans", sans-serif; fill: #1f2d3d; }
  .muted { font: 11px "DejaVu Sans", sans-serif; fill: #8492a6; }
  .kpi { font: bold 28px "DejaVu Sans", sans-serif; fill: #1f2d3d; }
  .up { fill: #13ce66; } .down { fill: #ff4949; }
  .grid line { stroke: #eef1f6; stroke-width: 1; }
  .axis text { font: 10px "DejaVu Sans", sans-serif; fill: #8492a6; text-anchor: middle; }
  .bars rect:nth-child(odd) { fill: #20a0ff; }
  .bars rect:nth-child(even) { fill: #7fc6ff; }
  rect[data-hl="1"] { fill: #f7ba2a !important; }
  #legend > g:hover text { text-decoration: underline; }
  .icon { fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round; }
</style>
<defs>
  <filter id="shadow" x="-10%" y="-10%" width="130%" height="140%">
    <feOffset in="SourceAlpha" dx="0" dy="3" result="o"/><feGaussianBlur in="o" stdDeviation="4" result="b"/>
    <feColorMatrix in="b" type="matrix" values="0 0 0 0 0.12  0 0 0 0 0.18  0 0 0 0 0.3  0 0 0 0.25 0" result="s"/>
    <feMerge><feMergeNode in="s"/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <linearGradient id="area" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#7e57c2" stop-opacity="0.45"/><stop offset="1" stop-color="#7e57c2" stop-opacity="0"/></linearGradient>
  <linearGradient id="hdr" x1="0" x2="1"><stop offset="0" stop-color="#2b5876"/><stop offset="1" stop-color="#4e4376"/></linearGradient>
  <pattern id="hatch" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="6" height="6" fill="#fde2e2"/><line x1="0" y1="0" x2="0" y2="6" stroke="#ff4949" stroke-width="2"/></pattern>
  <clipPath id="chartClip"><rect x="40" y="250" width="440" height="160"/></clipPath>
  <symbol id="i-user" viewBox="0 0 24 24"><circle class="icon" cx="12" cy="8" r="4"/><path class="icon" d="M4 21c0-4 4-6 8-6s8 2 8 6"/></symbol>
  <symbol id="i-cart" viewBox="0 0 24 24"><path class="icon" d="M3 3h2l3 12h11l2-8H6"/><circle class="icon" cx="9" cy="20" r="1.5"/><circle class="icon" cx="18" cy="20" r="1.5"/></symbol>
  <symbol id="i-bolt" viewBox="0 0 24 24" preserveAspectRatio="xMidYMid meet"><path d="M13 2L4 14h7l-1 8 9-12h-7z" fill="currentColor"/></symbol>
</defs>
<rect width="800" height="600" fill="#f5f7fa"/>
<rect width="800" height="64" fill="url(#hdr)"/>
<text x="24" y="40" style="font: bold 22px 'DejaVu Sans', sans-serif; fill: white">Analytics <tspan font-weight="normal" fill-opacity="0.7">/ Q3 overview</tspan></text>
<g transform="translate(700 20)"><circle cx="12" cy="12" r="16" fill="#ffffff" fill-opacity="0.15"/><use xlink:href="#i-user" width="24" height="24" color="white"/></g>
''']
    kpis = [("Revenue", "$48.2k", "+12.4%", True, "#i-bolt", "#f7ba2a"), ("Orders", "1,284", "+3.1%", True, "#i-cart", "#20a0ff"),
            ("Visitors", "32,910", "−4.7%", False, "#i-user", "#7e57c2")]
    for i, (n, v, c, up, ic, col) in enumerate(kpis):
        x = 24 + i * 256
        p.append(f'<g filter="url(#shadow)" transform="translate({x} 84)"><rect class="card" width="240" height="120" rx="10"/>'
                 f'<rect width="6" height="120" rx="3" fill="{col}"/>'
                 f'<text class="muted" x="22" y="30">{n.upper()}</text><text class="kpi" x="22" y="70">{v}</text>'
                 f'<text x="22" y="98" class="{"up" if up else "down"}" style="font: 12px DejaVu Sans">{"▲" if up else "▼"} {c} <tspan class="muted">vs last month</tspan></text>'
                 f'<circle cx="200" cy="40" r="22" fill="{col}" fill-opacity="0.15"/><use xlink:href="{ic}" x="188" y="28" width="24" height="24" style="color:{col}"/></g>')
    # line/area chart card
    p.append('<g filter="url(#shadow)"><rect class="card" x="24" y="224" width="480" height="220" rx="10"/></g>')
    p.append('<text class="title" x="44" y="246">Traffic <tspan class="muted" dx="6">last 30 days</tspan></text>')
    p.append('<g class="grid">' + ''.join(f'<line x1="40" x2="480" y1="{250+i*40}" y2="{250+i*40}"/>' for i in range(5)) + '</g>')
    vals = [80 + 50 * math.sin(i / 4) + random.uniform(-15, 15) + i * 1.5 for i in range(31)]
    pts = [(40 + i * 440 / 30, 410 - v) for i, v in enumerate(vals)]
    d = f"M{pts[0][0]:.1f} {pts[0][1]:.1f}" + "".join(
        f" C{(a[0]+b[0])/2:.1f} {a[1]:.1f} {(a[0]+b[0])/2:.1f} {b[1]:.1f} {b[0]:.1f} {b[1]:.1f}" for a, b in zip(pts, pts[1:]))
    p.append(f'<g clip-path="url(#chartClip)"><path d="{d} L480 410 L40 410 Z" fill="url(#area)"/>'
             f'<path d="{d}" fill="none" stroke="#7e57c2" stroke-width="2.5" stroke-linejoin="round"/></g>')
    for i in range(0, 31, 5):
        x, y = pts[i]
        p.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="4" fill="white" stroke="#7e57c2" stroke-width="2"/>')
    p.append('<g class="axis">' + ''.join(f'<text x="{40+i*440/30:.1f}" y="428">{i+1}</text>' for i in range(0, 31, 5)) + '</g>')
    # donut chart
    p.append('<g filter="url(#shadow)"><rect class="card" x="520" y="224" width="256" height="220" rx="10"/></g>')
    p.append('<text class="title" x="540" y="246">Channels</text>')
    shares = [(0.42, "#20a0ff", "Direct"), (0.27, "#13ce66", "Search"), (0.18, "#f7ba2a", "Social"), (0.13, "url(#hatch)", "Other")]
    cx, cy, R, r = 610, 340, 70, 42; a0 = -math.pi / 2
    for s, col, _ in shares:
        a1 = a0 + s * 2 * math.pi; large = 1 if s > 0.5 else 0
        P = lambda a, rr: (cx + rr * math.cos(a), cy + rr * math.sin(a))
        (x0, y0), (x1, y1), (x2, y2), (x3, y3) = P(a0, R), P(a1, R), P(a1, r), P(a0, r)
        p.append(f'<path d="M{x0:.2f} {y0:.2f} A{R} {R} 0 {large} 1 {x1:.2f} {y1:.2f} L{x2:.2f} {y2:.2f} A{r} {r} 0 {large} 0 {x3:.2f} {y3:.2f} Z" fill="{col}" stroke="white" stroke-width="2"/>')
        a0 = a1
    p.append(f'<text x="{cx}" y="{cy+6}" text-anchor="middle" class="kpi" style="font-size:18px">68%</text>')
    p.append('<g id="legend">' + ''.join(
        f'<g transform="translate(700 {300+i*22})"><rect width="12" height="12" rx="2" fill="{c}"/><text class="muted" x="18" y="10">{n} {int(s*100)}%</text></g>'
        for i, (s, c, n) in enumerate(shares)) + '</g>')
    # bar chart
    p.append('<g filter="url(#shadow)"><rect class="card" x="24" y="464" width="752" height="120" rx="10"/></g>')
    p.append('<text class="title" x="44" y="488">Hourly orders</text>')
    p.append('<g class="bars">')
    for i in range(24):
        h = 20 + 60 * abs(math.sin(i / 3.5)) + random.uniform(0, 10)
        hl = ' data-hl="1"' if i == 14 else ''
        p.append(f'<rect x="{60+i*29}" y="{570-h:.1f}" width="20" height="{h:.1f}" rx="3"{hl}/>')
    p.append('</g>')
    p.append('<text x="466" y="478" text-anchor="middle" style="font: bold 11px DejaVu Sans; fill: #f7ba2a">peak</text>')
    p.append('</svg>')
    w('3-dashboard.svg', '\n'.join(p))

# ---------------------------------------------------------------- 4. stress: fractal tree + 6000 shapes + nested clips/masks/opacity
def stress():
    random.seed(42)
    p = ['''<svg xmlns="http://www.w3.org/2000/svg" width="800" height="600" viewBox="0 0 800 600">
<defs>
  <linearGradient id="g" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#0f2027"/><stop offset="0.5" stop-color="#203a43"/><stop offset="1" stop-color="#2c5364"/></linearGradient>
  <radialGradient id="leaf"><stop offset="0" stop-color="#ffe29f"/><stop offset="0.7" stop-color="#ffa99f" stop-opacity="0.8"/><stop offset="1" stop-color="#ff719a" stop-opacity="0"/></radialGradient>
  <mask id="vign"><rect width="800" height="600" fill="white"/><circle cx="400" cy="300" r="420" fill="black" fill-opacity="0.0"/>
    <rect width="800" height="600" fill="url(#vg)"/></mask>
  <radialGradient id="vg" r="0.7"><stop offset="0.6" stop-color="white"/><stop offset="1" stop-color="#333"/></radialGradient>
  <clipPath id="c1"><circle cx="400" cy="300" r="280"/></clipPath>
  <clipPath id="c2" clip-path="url(#c1)"><rect x="60" y="20" width="680" height="520" rx="60" transform="rotate(-6 400 300)"/></clipPath>
  <filter id="turb" x="0" y="0" width="100%" height="100%"><feTurbulence type="fractalNoise" baseFrequency="0.012" numOctaves="3" seed="4"/>
    <feColorMatrix type="matrix" values="0 0 0 0 0.2  0 0 0 0 0.4  0 0 0 0 0.5  0 0 0 0.35 0"/></filter>
</defs>
<rect width="800" height="600" fill="url(#g)"/>
<rect width="800" height="600" filter="url(#turb)"/>
<g mask="url(#vign)">''']
    # random translucent polygons (voronoi-ish confetti)
    p.append('<g opacity="0.55">')
    for i in range(1500):
        x, y = random.uniform(0, 800), random.uniform(0, 600)
        n = random.randint(3, 7); rr = random.uniform(3, 14); a = random.uniform(0, 6.28)
        pts = " ".join(f"{x+rr*math.cos(a+k*6.283/n):.1f},{y+rr*math.sin(a+k*6.283/n):.1f}" for k in range(n))
        p.append(f'<polygon points="{pts}" fill="hsl({int(180+60*math.sin(x/120))},70%,{40+int(y/20)}%)" fill-opacity="{random.uniform(0.2,0.8):.2f}"/>')
    p.append('</g>')
    # fractal tree clipped by nested clip
    segs = []; leaves = []
    def br(x, y, ang, L, d):
        if d == 0 or L < 2:
            leaves.append((x, y)); return
        x2, y2 = x + L * math.cos(ang), y + L * math.sin(ang)
        segs.append((x, y, x2, y2, d))
        for da in (-0.42 + random.uniform(-0.12, 0.12), 0.38 + random.uniform(-0.12, 0.12)):
            br(x2, y2, ang + da, L * random.uniform(0.68, 0.8), d - 1)
    br(400, 590, -math.pi / 2, 120, 12)
    p.append('<g clip-path="url(#c2)">')
    for x1, y1, x2, y2, d in segs:
        p.append(f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="#2b1d14" stroke-width="{d*0.9:.1f}" stroke-linecap="round"/>')
    for x, y in leaves:
        p.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{random.uniform(4,9):.1f}" fill="url(#leaf)"/>')
    p.append('</g>')
    # lissajous with various joins and group opacity
    for k, (a, b, j, col) in enumerate([(3, 4, 'miter', '#00d2ff'), (5, 4, 'round', '#f9d423'), (7, 6, 'bevel', '#ff4e50')]):
        pts = " ".join(f"{400+330*math.sin(a*t/200+k):.1f},{300+250*math.sin(b*t/200):.1f}" for t in range(0, 1257, 3))
        p.append(f'<g opacity="0.5"><polyline points="{pts}" fill="none" stroke="{col}" stroke-width="6" stroke-linejoin="{j}"/>'
                 f'<polyline points="{pts}" fill="none" stroke="white" stroke-width="1"/></g>')
    p.append('</g>')
    p.append(f'<text x="790" y="590" text-anchor="end" font-family="DejaVu Sans Mono, monospace" font-size="12" fill="white" fill-opacity="0.8">{len(segs)} branches · {len(leaves)} leaves · 1500 polygons</text></svg>')
    w('4-stress.svg', '\n'.join(p))

poster(); mandala(); dashboard(); stress()
