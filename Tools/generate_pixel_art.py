#!/usr/bin/env python3
"""
LAST BLOCK - 2D Pixel Art Generator
Generates crisp post-apocalyptic desaturated 2D pixel-art RGBA .png files
using ONLY Python standard library (zlib, struct, math, random, os).

Adheres strictly to the GDD desaturated post-industrial palette:
- Olive: #4A533B, Dark Olive: #2E3524, Dry Grass: #596145
- Rust: #8B4528, Dark Rust: #5C2C18
- Concrete: #6E7275, Light Concrete: #8A8E91, Dark Concrete: #45494C
- Wet Asphalt: #2A2E33, Asphalt Crack: #1B1E22, Faded Yellow Road Line: #9E8B46
- Wood: #6B533B, Dark Wood Plank: #4A3826
- Critical Blood Red: #9E2822, Dried Blood: #5E1714
- Glass Shard Cyan-Grey: #8BA3AD
- Skin Desaturated: #C4A88E, Infected Pale Greenish: #7A8C73, Hazmat Dirty Yellow: #A89438
- Outline: #141618
"""

import os
import sys
import math
import random
import struct
import zlib

# ==============================================================================
# PALETTE DEFINITIONS (RGBA)
# ==============================================================================
CLEAR = (0, 0, 0, 0)
OUTLINE = (20, 22, 24, 255)         # #141618
DARK_BLACK = (12, 13, 14, 255)
WHITE = (255, 255, 255, 255)

# Olive & Vegetation
OLIVE = (74, 83, 59, 255)           # #4A533B
DARK_OLIVE = (46, 53, 36, 255)      # #2E3524
LIGHT_OLIVE = (98, 110, 78, 255)
DRY_GRASS = (89, 97, 69, 255)       # #596145
DRY_GRASS_LIGHT = (115, 125, 92, 255)
NEEDLE_DARK = (28, 34, 22, 255)

# Rust & Iron Corrosion
RUST = (139, 69, 40, 255)           # #8B4528
DARK_RUST = (92, 44, 24, 255)       # #5C2C18
LIGHT_RUST = (175, 92, 56, 255)
BRIGHT_RUST = (195, 110, 68, 255)

# Concrete & Stone
CONCRETE = (110, 114, 117, 255)     # #6E7275
LIGHT_CONCRETE = (138, 142, 145, 255) # #8A8E91
DARK_CONCRETE = (69, 73, 76, 255)   # #45494C
DEEP_CONCRETE = (45, 48, 50, 255)

# Asphalt & Roads
WET_ASPHALT = (42, 46, 51, 255)     # #2A2E33
LIGHT_ASPHALT = (58, 64, 70, 255)
ASPHALT_CRACK = (27, 30, 34, 255)   # #1B1E22
ROAD_LINE = (158, 139, 70, 255)     # #9E8B46
ROAD_LINE_LIGHT = (185, 164, 85, 255)
ROAD_LINE_DARK = (118, 104, 52, 255)

# Wood & Timber
WOOD = (107, 83, 59, 255)           # #6B533B
DARK_WOOD = (74, 56, 38, 255)       # #4A3826
LIGHT_WOOD = (138, 110, 80, 255)
WOOD_NAIL = (26, 22, 18, 255)
CHINKING = (139, 126, 107, 255)

# Blood & Gore
BLOOD_CRITICAL = (158, 40, 34, 255) # #9E2822
BLOOD_DRIED = (94, 23, 20, 255)     # #5E1714
BLOOD_FRESH = (190, 52, 44, 255)

# Glass & Refraction
GLASS_CYAN = (139, 163, 173, 255)   # #8BA3AD
GLASS_LIGHT = (195, 215, 224, 255)
GLASS_DARK = (82, 102, 112, 255)

# Characters & Infected
SKIN = (196, 168, 142, 255)         # #C4A88E
SKIN_SHADOW = (156, 130, 106, 255)
INFECTED_SKIN = (122, 140, 115, 255) # #7A8C73
INFECTED_DARK = (88, 104, 82, 255)
HAZMAT_YELLOW = (168, 148, 56, 255) # #A89438
HAZMAT_DARK = (120, 104, 38, 255)
HAZMAT_LIGHT = (198, 175, 72, 255)

# Dirty Off-White & Medical
DIRTY_WHITE = (210, 208, 200, 255)
DIRTY_WHITE_SHADOW = (158, 156, 148, 255)
CLINIC_TEAL = (130, 148, 153, 255)
LINEN = (197, 192, 168, 255)

# Steel & Metal
STEEL_DARK = (52, 57, 61, 255)
STEEL_MED = (78, 85, 90, 255)
STEEL_LIGHT = (118, 128, 134, 255)

# Fire & Embers
FIRE_YELLOW = (255, 235, 140, 255)
FIRE_ORANGE = (224, 152, 56, 255)
FIRE_AMBER = (201, 110, 36, 255)
FIRE_RED = (158, 40, 34, 255)

# ==============================================================================
# COLOR HELPERS
# ==============================================================================
def shade(color, factor):
    """Adjust color brightness by factor keeping alpha."""
    r, g, b, a = color
    return (
        max(0, min(255, int(r * factor))),
        max(0, min(255, int(g * factor))),
        max(0, min(255, int(b * factor))),
        a
    )

def lerp(c1, c2, t):
    """Linear blend between two RGBA colors."""
    t = max(0.0, min(1.0, t))
    return (
        int(c1[0] + (c2[0] - c1[0]) * t),
        int(c1[1] + (c2[1] - c1[1]) * t),
        int(c1[2] + (c2[2] - c1[2]) * t),
        int(c1[3] + (c2[3] - c1[3]) * t)
    )

def with_alpha(color, alpha):
    """Return color with given alpha (0-255)."""
    return (color[0], color[1], color[2], max(0, min(255, int(alpha))))

# ==============================================================================
# CANVAS CLASS
# ==============================================================================
class Canvas:
    def __init__(self, w, h, bg=CLEAR):
        self.w = w
        self.h = h
        # rows are indexed [y][x], where y=0 is top scanline!
        self.data = [[bg for _ in range(w)] for _ in range(h)]

    def get(self, x, y):
        if 0 <= x < self.w and 0 <= y < self.h:
            return self.data[y][x]
        return CLEAR

    def set(self, x, y, color):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.data[y][x] = color

    def blend(self, x, y, color):
        """Alpha-blend color over existing pixel."""
        if not (0 <= x < self.w and 0 <= y < self.h):
            return
        sr, sg, sb, sa = color
        if sa == 0:
            return
        if sa == 255:
            self.data[y][x] = color
            return
        dr, dg, db, da = self.data[y][x]
        if da == 0:
            self.data[y][x] = color
            return
        a = sa / 255.0
        out_a = sa + da * (1.0 - a)
        out_r = (sr * a + dr * (1.0 - a) * (da / 255.0)) / (out_a / 255.0)
        out_g = (sg * a + dg * (1.0 - a) * (da / 255.0)) / (out_a / 255.0)
        out_b = (sb * a + db * (1.0 - a) * (da / 255.0)) / (out_a / 255.0)
        self.data[y][x] = (
            int(min(255, max(0, out_r))),
            int(min(255, max(0, out_g))),
            int(min(255, max(0, out_b))),
            int(min(255, max(0, out_a)))
        )

    def fill(self, color):
        for y in range(self.h):
            for x in range(self.w):
                self.data[y][x] = color

    def fill_rect(self, x, y, w, h, color):
        for j in range(max(0, y), min(self.h, y + h)):
            for i in range(max(0, x), min(self.w, x + w)):
                self.set(i, j, color)

    def stroke_rect(self, x, y, w, h, color):
        for i in range(x, x + w):
            self.set(i, y, color)
            self.set(i, y + h - 1, color)
        for j in range(y, y + h):
            self.set(x, j, color)
            self.set(x + w - 1, j, color)

    def line(self, x0, y0, x1, y1, color):
        """Bresenham's line algorithm."""
        dx = abs(x1 - x0)
        dy = abs(y1 - y0)
        sx = 1 if x0 < x1 else -1
        sy = 1 if y0 < y1 else -1
        err = dx - dy
        while True:
            self.set(x0, y0, color)
            if x0 == x1 and y0 == y1:
                break
            e2 = 2 * err
            if e2 > -dy:
                err -= dy
                x0 += sx
            if e2 < dx:
                err += dx
                y0 += sy

    def circle(self, cx, cy, r, color, fill=True):
        r_sq = r * r
        for y in range(max(0, cy - r), min(self.h, cy + r + 1)):
            for x in range(max(0, cx - r), min(self.w, cx + r + 1)):
                d_sq = (x - cx) ** 2 + (y - cy) ** 2
                if fill:
                    if d_sq <= r_sq:
                        self.set(x, y, color)
                else:
                    if (r - 1) ** 2 < d_sq <= r_sq:
                        self.set(x, y, color)

    def ellipse(self, cx, cy, rx, ry, color, fill=True):
        for y in range(max(0, cy - ry), min(self.h, cy + ry + 1)):
            for x in range(max(0, cx - rx), min(self.w, cx + rx + 1)):
                val = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2
                if fill:
                    if val <= 1.0:
                        self.set(x, y, color)
                else:
                    if 0.65 <= val <= 1.0:
                        self.set(x, y, color)

    def add_noise(self, amount=6, rect=None):
        """Add subtle noise for gritty texture."""
        x0, y0 = (0, 0) if rect is None else (rect[0], rect[1])
        w, h = (self.w, self.h) if rect is None else (rect[2], rect[3])
        for y in range(y0, y0 + h):
            for x in range(x0, x0 + w):
                r, g, b, a = self.get(x, y)
                if a > 0:
                    n = random.randint(-amount, amount)
                    self.set(x, y, (
                        max(0, min(255, r + n)),
                        max(0, min(255, g + n)),
                        max(0, min(255, b + n)),
                        a
                    ))

    def outline_solid(self, outline_color=OUTLINE):
        """Adds a 1px border around non-transparent pixels."""
        borders = []
        for y in range(self.h):
            for x in range(self.w):
                if self.get(x, y)[3] == 0:
                    for nx, ny in ((x+1, y), (x-1, y), (x, y+1), (x, y-1)):
                        if 0 <= nx < self.w and 0 <= ny < self.h and self.get(nx, ny)[3] > 0:
                            borders.append((x, y))
                            break
        for x, y in borders:
            self.set(x, y, outline_color)

# ==============================================================================
# PNG ENCODER (PURE PYTHON STANDARD LIBRARY)
# ==============================================================================
def save_png(canvas, filepath):
    """Write canvas to standard RGBA PNG format."""
    raw = bytearray()
    for y in range(canvas.h):
        raw.append(0)  # filter type 0 (None)
        for x in range(canvas.w):
            r, g, b, a = canvas.data[y][x]
            raw.extend((
                max(0, min(255, int(r))),
                max(0, min(255, int(g))),
                max(0, min(255, int(b))),
                max(0, min(255, int(a)))
            ))
    compressed = zlib.compress(bytes(raw), 9)

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)

    ihdr = struct.pack('>IIBBBBB', canvas.w, canvas.h, 8, 6, 0, 0, 0)
    out = bytearray(b'\x89PNG\r\n\x1a\n')
    out.extend(chunk(b'IHDR', ihdr))
    out.extend(chunk(b'IDAT', compressed))
    out.extend(chunk(b'IEND', b''))

    os.makedirs(os.path.dirname(os.path.abspath(filepath)), exist_ok=True)
    with open(filepath, 'wb') as f:
        f.write(out)

def make_normal_map(color_canvas, strength=2.2):
    """Generate tangent-space normal map from color canvas luminance."""
    w, h = color_canvas.w, color_canvas.h
    norm = Canvas(w, h, (128, 128, 255, 255))
    lum = [[0.0 for _ in range(w)] for _ in range(h)]
    for y in range(h):
        for x in range(w):
            r, g, b, a = color_canvas.data[y][x]
            lum[y][x] = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0

    for y in range(h):
        for x in range(w):
            xp = (x - 1) % w
            xn = (x + 1) % w
            yp = (y - 1) % h
            yn = (y + 1) % h

            # Sobel gradients
            dx = ((lum[yp][xn] + 2*lum[y][xn] + lum[yn][xn]) -
                  (lum[yp][xp] + 2*lum[y][xp] + lum[yn][xp])) / 8.0
            # Texture Y goes down, normal map Y goes UP in Unity tangent space
            dy = ((lum[yp][xp] + 2*lum[yp][x] + lum[yp][xn]) -
                  (lum[yn][xp] + 2*lum[yn][x] + lum[yn][xn])) / 8.0

            nx = -dx * strength
            ny = dy * strength
            nz = 1.0

            length = math.sqrt(nx*nx + ny*ny + nz*nz)
            if length > 0:
                nx /= length
                ny /= length
                nz /= length

            r = int(min(255, max(0, (nx * 0.5 + 0.5) * 255)))
            g = int(min(255, max(0, (ny * 0.5 + 0.5) * 255)))
            b = int(min(255, max(0, (nz * 0.5 + 0.5) * 255)))
            norm.set(x, y, (r, g, b, 255))

    return norm

# ==============================================================================
# CATEGORY 1: TILES (32x32)
# ==============================================================================
def gen_tiles(dest_dir):
    print("Generating Tiles...")

    # 1. tile_grass.png
    c = Canvas(32, 32, OLIVE)
    c.add_noise(10)
    # Dark shadow clumps
    for _ in range(12):
        bx = random.randint(0, 31)
        by = random.randint(0, 31)
        c.set(bx, by, DARK_OLIVE)
        c.set((bx + 1) % 32, by, DARK_OLIVE)
    # Grass blades
    for _ in range(26):
        gx = random.randint(0, 31)
        gy = random.randint(2, 31)
        c.set(gx, gy, DRY_GRASS)
        c.set(gx, gy - 1, DRY_GRASS_LIGHT)
        if random.random() > 0.5:
            c.set((gx + 1) % 32, gy - 2, DRY_GRASS_LIGHT)
    # Pebbles
    for _ in range(5):
        px = random.randint(0, 31)
        py = random.randint(0, 30)
        c.set(px, py, CONCRETE)
        c.set(px, py + 1, DARK_CONCRETE)
    save_png(c, os.path.join(dest_dir, "tile_grass.png"))

    # 2. tile_dirt.png
    c = Canvas(32, 32, DARK_WOOD)
    c.add_noise(14)
    for _ in range(15):
        x = random.randint(0, 31)
        y = random.randint(0, 31)
        c.set(x, y, WOOD)
        c.set((x + 1) % 32, (y + 1) % 32, (38, 28, 18, 255))
    # Small stones
    for _ in range(7):
        sx = random.randint(0, 30)
        sy = random.randint(0, 30)
        c.set(sx, sy, LIGHT_CONCRETE)
        c.set(sx + 1, sy, CONCRETE)
        c.set(sx, sy + 1, DEEP_CONCRETE)
    save_png(c, os.path.join(dest_dir, "tile_dirt.png"))

    # 3. tile_asphalt.png
    c = Canvas(32, 32, WET_ASPHALT)
    c.add_noise(7)
    # Subtle dark cracks
    c.line(4, 8, 12, 14, ASPHALT_CRACK)
    c.line(12, 14, 18, 13, ASPHALT_CRACK)
    c.line(18, 13, 26, 22, ASPHALT_CRACK)
    c.line(15, 27, 21, 29, ASPHALT_CRACK)
    # Aggregate specks
    for _ in range(12):
        ax = random.randint(0, 31)
        ay = random.randint(0, 31)
        c.set(ax, ay, LIGHT_ASPHALT)
    save_png(c, os.path.join(dest_dir, "tile_asphalt.png"))

    # 4. tile_road_line.png
    c = Canvas(32, 32, WET_ASPHALT)
    c.add_noise(7)
    # Center dashed road line (faded yellow)
    for y in range(4, 28):
        c.set(14, y, ROAD_LINE)
        c.set(15, y, ROAD_LINE_LIGHT)
        c.set(16, y, ROAD_LINE)
        c.set(17, y, ROAD_LINE_DARK)
    # Weathering / chipped paint
    chipped = [(14, 6), (15, 7), (16, 12), (17, 13), (14, 18), (15, 19), (16, 24)]
    for cx, cy in chipped:
        c.set(cx, cy, WET_ASPHALT)
        c.set(cx, (cy + 1) % 32, ASPHALT_CRACK)
    save_png(c, os.path.join(dest_dir, "tile_road_line.png"))

    # 5. tile_sidewalk.png
    c = Canvas(32, 32, CONCRETE)
    c.add_noise(8)
    # 16x16 slab expansion joints
    for i in range(32):
        c.set(i, 15, DEEP_CONCRETE)
        c.set(i, 16, LIGHT_CONCRETE)
        c.set(15, i, DEEP_CONCRETE)
        c.set(16, i, LIGHT_CONCRETE)
        # Tile borders
        c.set(i, 0, LIGHT_CONCRETE)
        c.set(i, 31, DEEP_CONCRETE)
        c.set(0, i, LIGHT_CONCRETE)
        c.set(31, i, DEEP_CONCRETE)
    # Diagonal crack in one slab
    c.line(4, 4, 10, 11, DEEP_CONCRETE)
    c.set(11, 12, ASPHALT_CRACK)
    save_png(c, os.path.join(dest_dir, "tile_sidewalk.png"))

    # 6. tile_broken_glass.png (transparent bg)
    c = Canvas(32, 32, CLEAR)
    # Sharp shards
    shards = [
        [(5, 5), (9, 7), (6, 11)],
        [(18, 4), (24, 6), (22, 10), (19, 8)],
        [(11, 14), (16, 16), (12, 21)],
        [(25, 16), (29, 20), (24, 23)],
        [(4, 22), (8, 25), (3, 28)],
        [(14, 24), (19, 27), (15, 30)],
    ]
    for pts in shards:
        for x0, y0 in pts:
            c.set(x0, y0, GLASS_CYAN)
        for i in range(len(pts)):
            x0, y0 = pts[i]
            x1, y1 = pts[(i + 1) % len(pts)]
            c.line(x0, y0, x1, y1, GLASS_DARK)
        # Specular glint
        c.set(pts[0][0], pts[0][1], WHITE)
        c.set(pts[1][0], pts[1][1], GLASS_LIGHT)
    # Tiny micro-splinters
    for _ in range(12):
        c.set(random.randint(2, 29), random.randint(2, 29), GLASS_LIGHT)
    save_png(c, os.path.join(dest_dir, "tile_broken_glass.png"))

    # 7. tile_puddle.png (transparent bg)
    c = Canvas(32, 32, CLEAR)
    # Mud edge
    c.ellipse(16, 16, 13, 10, with_alpha(DARK_WOOD, 160), fill=True)
    # Murky puddle water
    c.ellipse(16, 16, 11, 8, with_alpha(WET_ASPHALT, 210), fill=True)
    # Sky reflection streaks
    c.line(9, 14, 18, 14, with_alpha(GLASS_CYAN, 120))
    c.line(12, 16, 23, 16, with_alpha(GLASS_LIGHT, 150))
    c.line(14, 18, 20, 18, with_alpha(GLASS_CYAN, 100))
    save_png(c, os.path.join(dest_dir, "tile_puddle.png"))

    # 8. tile_wood_floor.png
    c = Canvas(32, 32, WOOD)
    c.add_noise(8)
    # 4 floorboards (8px each)
    for p in range(4):
        y = p * 8
        c.fill_rect(0, y, 32, 1, LIGHT_WOOD)
        c.fill_rect(0, y + 7, 32, 1, DARK_WOOD)
        # Grain striations
        c.line(0, y + 3, 31, y + 3, shade(WOOD, 0.9))
        c.line(0, y + 5, 31, y + 5, shade(WOOD, 1.05))
        # Nails at ends
        nx1, nx2 = (3, 28) if p % 2 == 0 else (7, 23)
        c.set(nx1, y + 2, WOOD_NAIL)
        c.set(nx1, y + 5, WOOD_NAIL)
        c.set(nx2, y + 2, WOOD_NAIL)
        c.set(nx2, y + 5, WOOD_NAIL)
    save_png(c, os.path.join(dest_dir, "tile_wood_floor.png"))

    # 9. tile_creaky_wood.png
    c = Canvas(32, 32, DARK_WOOD)
    c.add_noise(12)
    for p in range(4):
        y = p * 8
        c.fill_rect(0, y, 32, 1, WOOD)
        c.fill_rect(0, y + 7, 32, 1, OUTLINE)
    # Jagged cracks
    c.line(6, 4, 14, 11, OUTLINE)
    c.line(14, 11, 10, 19, OUTLINE)
    c.line(18, 12, 26, 17, OUTLINE)
    # Broken hole
    c.fill_rect(20, 8, 4, 3, OUTLINE)
    # Popped rusty nails
    c.set(4, 9, RUST)
    c.set(27, 25, BRIGHT_RUST)
    save_png(c, os.path.join(dest_dir, "tile_creaky_wood.png"))

    # 10. tile_pharmacy_floor.png
    c = Canvas(32, 32, DIRTY_WHITE)
    # Checkered 16x16 tiles
    c.fill_rect(0, 0, 16, 16, DIRTY_WHITE)
    c.fill_rect(16, 0, 16, 16, CLINIC_TEAL)
    c.fill_rect(0, 16, 16, 16, CLINIC_TEAL)
    c.fill_rect(16, 16, 16, 16, DIRTY_WHITE)
    c.add_noise(8)
    # Dark grout lines
    for i in range(32):
        c.set(i, 0, DARK_CONCRETE)
        c.set(i, 16, DARK_CONCRETE)
        c.set(0, i, DARK_CONCRETE)
        c.set(16, i, DARK_CONCRETE)
    # Grime stains
    c.ellipse(12, 18, 3, 2, with_alpha(DARK_WOOD, 90), fill=True)
    c.ellipse(24, 7, 4, 2, with_alpha(DEEP_CONCRETE, 80), fill=True)
    save_png(c, os.path.join(dest_dir, "tile_pharmacy_floor.png"))

    # 11. tile_store_floor.png
    c = Canvas(32, 32, (142, 139, 130, 255))
    c.add_noise(10)
    for i in range(32):
        c.set(i, 16, (100, 98, 92, 255))
        c.set(16, i, (100, 98, 92, 255))
    # Scuff marks
    c.line(6, 8, 13, 10, (50, 48, 45, 255))
    c.line(18, 22, 25, 20, (50, 48, 45, 255))
    c.line(20, 23, 27, 21, (65, 60, 55, 255))
    save_png(c, os.path.join(dest_dir, "tile_store_floor.png"))

    # 12. tile_bunker_floor.png
    c = Canvas(32, 32, STEEL_DARK)
    c.add_noise(6)
    # Diamond / square steel tread holes
    for y in range(2, 32, 4):
        for x in range(2, 32, 4):
            c.set(x, y, ASPHALT_CRACK)
            c.set(x + 1, y, STEEL_LIGHT)
            c.set(x, y + 1, STEEL_MED)
    # Corrosion patches
    c.fill_rect(10, 14, 5, 3, with_alpha(RUST, 180))
    c.fill_rect(22, 6, 4, 4, with_alpha(DARK_RUST, 160))
    save_png(c, os.path.join(dest_dir, "tile_bunker_floor.png"))

    # 13. wall_brick.png (+ wall_brick_n.png)
    c = Canvas(32, 32, DARK_RUST)
    # Top concrete cap (coping stone)
    c.fill_rect(0, 0, 32, 5, CONCRETE)
    c.fill_rect(0, 0, 32, 1, LIGHT_CONCRETE)
    c.fill_rect(0, 4, 32, 1, DEEP_CONCRETE)
    # 4 brick courses (y=5..31)
    courses = [
        (5, 11, 0),
        (12, 17, 8),
        (18, 23, 0),
        (24, 31, 8),
    ]
    for y0, y1, offset in courses:
        h = y1 - y0 + 1
        c.fill_rect(0, y0, 32, h, RUST)
        c.add_noise(8, (0, y0, 32, h))
        # Mortar line at bottom
        c.fill_rect(0, y1, 32, 1, DEEP_CONCRETE)
        # Vertical mortar joints every 16px
        for x in range(offset, 32, 16):
            c.line(x, y0, x, y1 - 1, DEEP_CONCRETE)
            c.line((x + 1) % 32, y0, (x + 1) % 32, y1 - 1, LIGHT_RUST)
    brick_path = os.path.join(dest_dir, "wall_brick.png")
    save_png(c, brick_path)
    save_png(make_normal_map(c, 2.5), os.path.join(dest_dir, "wall_brick_n.png"))

    # 14. wall_concrete.png (+ wall_concrete_n.png)
    c = Canvas(32, 32, CONCRETE)
    c.add_noise(9)
    # Beveled edges
    c.fill_rect(0, 0, 32, 2, LIGHT_CONCRETE)
    c.fill_rect(0, 30, 32, 2, DEEP_CONCRETE)
    # Anchor bolts
    c.set(4, 6, DEEP_CONCRETE)
    c.set(5, 6, LIGHT_CONCRETE)
    c.set(27, 6, DEEP_CONCRETE)
    c.set(28, 6, LIGHT_CONCRETE)
    c.set(4, 25, DEEP_CONCRETE)
    c.set(27, 25, DEEP_CONCRETE)
    # Prominent vertical crack
    c.line(16, 2, 18, 10, ASPHALT_CRACK)
    c.line(18, 10, 15, 18, ASPHALT_CRACK)
    c.line(15, 18, 19, 26, ASPHALT_CRACK)
    c.line(19, 26, 17, 31, ASPHALT_CRACK)
    # Rust drip from exposed rebar
    c.fill_rect(17, 9, 2, 2, DARK_RUST)
    c.line(18, 11, 18, 22, with_alpha(RUST, 180))
    save_png(c, os.path.join(dest_dir, "wall_concrete.png"))
    save_png(make_normal_map(c, 2.0), os.path.join(dest_dir, "wall_concrete_n.png"))

    # 15. wall_wood.png (+ wall_wood_n.png)
    c = Canvas(32, 32, DARK_WOOD)
    # 4 rounded horizontal log timbers
    for i in range(4):
        y0 = i * 8
        c.fill_rect(0, y0, 32, 2, LIGHT_WOOD)
        c.fill_rect(0, y0 + 2, 32, 4, WOOD)
        c.fill_rect(0, y0 + 6, 32, 2, DARK_WOOD)
        # Chinking mortar seam
        c.fill_rect(0, y0 + 7, 32, 1, CHINKING)
        # Wood knots
        kx = (i * 9 + 7) % 26 + 3
        c.circle(kx, y0 + 3, 1, DARK_WOOD)
        c.set(kx + 1, y0 + 3, LIGHT_WOOD)
    c.add_noise(6)
    save_png(c, os.path.join(dest_dir, "wall_wood.png"))
    save_png(make_normal_map(c, 2.2), os.path.join(dest_dir, "wall_wood_n.png"))

    # 16. roof_shingles.png
    c = Canvas(32, 32, DARK_CONCRETE)
    # 4 rows of overlapping shingles
    for row in range(4):
        y = row * 8
        c.fill_rect(0, y, 32, 7, CONCRETE)
        c.fill_rect(0, y + 7, 32, 1, OUTLINE)
        c.fill_rect(0, y, 32, 1, LIGHT_CONCRETE)
        # Shingle slots every 8px
        offset = 4 if row % 2 == 1 else 0
        for sx in range(offset, 32, 8):
            c.line(sx, y, sx, y + 6, OUTLINE)
    c.add_noise(8)
    # Rust patches
    c.fill_rect(6, 10, 4, 3, with_alpha(RUST, 160))
    c.fill_rect(20, 18, 5, 4, with_alpha(DARK_RUST, 170))
    save_png(c, os.path.join(dest_dir, "roof_shingles.png"))

    # 17. roof_metal.png
    c = Canvas(32, 32, STEEL_MED)
    # Vertical corrugated flutes (repeating 4px)
    for x in range(0, 32, 4):
        c.line(x, 0, x, 31, STEEL_LIGHT)
        c.line(x + 1, 0, x + 1, 31, STEEL_MED)
        c.line(x + 2, 0, x + 2, 31, STEEL_DARK)
        c.line(x + 3, 0, x + 3, 31, OUTLINE)
    # Heavy rust corrosion
    for _ in range(16):
        rx = random.randint(0, 28)
        ry = random.randint(0, 28)
        c.fill_rect(rx, ry, random.randint(2, 6), random.randint(2, 5), with_alpha(RUST, 190))
    # Screw heads at y=2 and y=29
    for x in range(2, 32, 4):
        c.set(x, 2, STEEL_LIGHT)
        c.set(x, 29, STEEL_LIGHT)
    save_png(c, os.path.join(dest_dir, "roof_metal.png"))

    # 18. roof_concrete.png
    c = Canvas(32, 32, DARK_CONCRETE)
    c.add_noise(12)
    # Tar seams & bituminous patches
    c.ellipse(10, 12, 6, 4, with_alpha(ASPHALT_CRACK, 210), fill=True)
    c.ellipse(22, 20, 7, 5, with_alpha(ASPHALT_CRACK, 210), fill=True)
    c.line(0, 16, 31, 16, ASPHALT_CRACK)
    # Gravel flecks
    for _ in range(18):
        c.set(random.randint(0, 31), random.randint(0, 31), LIGHT_CONCRETE)
    save_png(c, os.path.join(dest_dir, "roof_concrete.png"))

# ==============================================================================
# CATEGORY 2: WORLD PROPS (32x32, CARS 64x32, TREE 48x48)
# ==============================================================================
def gen_world(dest_dir):
    print("Generating World Props...")

    # 1. door_closed.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Heavy wooden frame
    c.fill_rect(2, 2, 28, 28, DARK_WOOD)
    c.stroke_rect(2, 2, 28, 28, OUTLINE)
    # Door panel
    c.fill_rect(5, 5, 22, 22, WOOD)
    # Beveled inner planks
    c.stroke_rect(7, 7, 18, 8, DARK_WOOD)
    c.stroke_rect(7, 17, 18, 8, DARK_WOOD)
    # Hinges on left
    c.fill_rect(3, 8, 3, 2, STEEL_DARK)
    c.fill_rect(3, 22, 3, 2, STEEL_DARK)
    # Door handle on right
    c.fill_rect(23, 15, 3, 2, ROAD_LINE)
    c.set(24, 15, ROAD_LINE_LIGHT)
    save_png(c, os.path.join(dest_dir, "door_closed.png"))

    # 2. door_open.png (32x32) - open frame, center walkthrough is CLEAR
    c = Canvas(32, 32, CLEAR)
    # Left and right frame uprights
    c.fill_rect(2, 2, 3, 28, DARK_WOOD)
    c.fill_rect(27, 2, 3, 28, DARK_WOOD)
    c.fill_rect(2, 2, 28, 3, DARK_WOOD)
    c.stroke_rect(2, 2, 3, 28, OUTLINE)
    c.stroke_rect(27, 2, 3, 28, OUTLINE)
    c.stroke_rect(2, 2, 28, 3, OUTLINE)
    # Door slab swung open on left against wall
    c.fill_rect(5, 6, 3, 20, WOOD)
    c.stroke_rect(5, 6, 3, 20, OUTLINE)
    # Bottom threshold
    c.fill_rect(5, 28, 22, 2, STEEL_MED)
    save_png(c, os.path.join(dest_dir, "door_open.png"))

    # 3. window_intact.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Frame
    c.fill_rect(3, 3, 26, 26, DARK_CONCRETE)
    c.stroke_rect(3, 3, 26, 26, OUTLINE)
    # Mullion cross
    c.fill_rect(15, 3, 2, 26, DARK_CONCRETE)
    c.fill_rect(3, 15, 26, 2, DARK_CONCRETE)
    # Glass panes (semi-transparent)
    for px, py in ((5, 5), (17, 5), (5, 17), (17, 17)):
        c.fill_rect(px, py, 10, 10, with_alpha(GLASS_CYAN, 120))
    # Diagonal reflection glare
    c.line(7, 5, 12, 10, with_alpha(WHITE, 160))
    c.line(19, 5, 24, 10, with_alpha(WHITE, 160))
    c.line(7, 17, 12, 22, with_alpha(WHITE, 160))
    c.line(19, 17, 24, 22, with_alpha(WHITE, 160))
    save_png(c, os.path.join(dest_dir, "window_intact.png"))

    # 4. window_broken.png (32x32)
    c = Canvas(32, 32, CLEAR)
    c.fill_rect(3, 3, 26, 26, DARK_CONCRETE)
    c.stroke_rect(3, 3, 26, 26, OUTLINE)
    c.fill_rect(15, 3, 2, 26, DARK_CONCRETE)
    c.fill_rect(3, 15, 26, 2, DARK_CONCRETE)
    # Jagged remaining shards
    c.fill_rect(5, 5, 4, 3, with_alpha(GLASS_CYAN, 140))
    c.set(6, 8, GLASS_LIGHT)
    c.fill_rect(21, 5, 6, 4, with_alpha(GLASS_CYAN, 140))
    c.set(20, 8, GLASS_LIGHT)
    c.fill_rect(5, 21, 5, 6, with_alpha(GLASS_CYAN, 140))
    c.fill_rect(22, 22, 5, 5, with_alpha(GLASS_CYAN, 140))
    # Center is completely transparent/shattered
    c.fill_rect(8, 8, 7, 7, CLEAR)
    c.fill_rect(17, 8, 7, 7, CLEAR)
    c.fill_rect(8, 17, 7, 7, CLEAR)
    c.fill_rect(17, 17, 7, 7, CLEAR)
    save_png(c, os.path.join(dest_dir, "window_broken.png"))

    # 5. barricade_1.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # 1 diagonal wooden plank
    for i in range(26):
        x = 3 + i
        y = 3 + i
        c.fill_rect(x - 2, y, 4, 2, WOOD)
    c.outline_solid()
    # Nails at ends
    c.set(3, 3, STEEL_LIGHT)
    c.set(4, 5, STEEL_DARK)
    c.set(27, 27, STEEL_LIGHT)
    c.set(25, 28, STEEL_DARK)
    save_png(c, os.path.join(dest_dir, "barricade_1.png"))

    # 6. barricade_2.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # 2 crossed planks
    for i in range(26):
        c.fill_rect(3 + i - 1, 3 + i, 3, 2, DARK_WOOD)
    for i in range(26):
        c.fill_rect(3 + i - 1, 28 - i, 3, 2, WOOD)
    c.outline_solid()
    # Nails
    c.set(16, 16, STEEL_LIGHT)
    c.set(4, 4, STEEL_LIGHT)
    c.set(27, 4, STEEL_LIGHT)
    c.set(4, 27, STEEL_LIGHT)
    c.set(27, 27, STEEL_LIGHT)
    save_png(c, os.path.join(dest_dir, "barricade_2.png"))

    # 7. barricade_3.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # 3 heavy planks (diagonals + horizontal)
    for i in range(26):
        c.fill_rect(3 + i - 1, 3 + i, 3, 2, DARK_WOOD)
        c.fill_rect(3 + i - 1, 28 - i, 3, 2, DARK_WOOD)
    c.fill_rect(2, 13, 28, 6, WOOD)
    # Steel reinforcement plate in middle
    c.fill_rect(10, 10, 12, 12, STEEL_MED)
    c.fill_rect(12, 12, 8, 8, RUST)
    c.outline_solid()
    # Rivets
    c.set(11, 11, STEEL_LIGHT)
    c.set(20, 11, STEEL_LIGHT)
    c.set(11, 20, STEEL_LIGHT)
    c.set(20, 20, STEEL_LIGHT)
    save_png(c, os.path.join(dest_dir, "barricade_3.png"))

    # 8. prop_bed.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Rusty bed frame
    c.fill_rect(4, 2, 24, 28, DARK_RUST)
    c.stroke_rect(4, 2, 24, 28, OUTLINE)
    # Stained mattress
    c.fill_rect(6, 4, 20, 24, DIRTY_WHITE)
    c.ellipse(14, 12, 4, 3, with_alpha(DARK_WOOD, 110), fill=True)
    c.ellipse(18, 16, 3, 2, with_alpha(BLOOD_DRIED, 120), fill=True)
    # Lumpy pillow at top
    c.fill_rect(8, 5, 16, 6, DIRTY_WHITE_SHADOW)
    c.stroke_rect(8, 5, 16, 6, OUTLINE)
    # Army blanket pulled over lower half
    c.fill_rect(6, 16, 20, 12, OLIVE)
    c.fill_rect(6, 16, 20, 2, DARK_OLIVE)
    c.stroke_rect(6, 16, 20, 12, OUTLINE)
    save_png(c, os.path.join(dest_dir, "prop_bed.png"))

    # 9. prop_shelf.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Industrial metal rack
    c.fill_rect(3, 4, 26, 24, STEEL_DARK)
    c.stroke_rect(3, 4, 26, 24, OUTLINE)
    # 3 shelves with items
    # Shelf 1: cardboard boxes
    c.fill_rect(5, 6, 10, 6, WOOD)
    c.fill_rect(16, 7, 11, 5, LIGHT_WOOD)
    # Shelf 2: metal cans & crates
    c.fill_rect(5, 14, 6, 6, STEEL_LIGHT)
    c.fill_rect(13, 14, 8, 6, DARK_WOOD)
    c.fill_rect(22, 14, 5, 6, STEEL_MED)
    # Shelf 3: boxes
    c.fill_rect(6, 22, 12, 5, WOOD)
    c.fill_rect(20, 22, 7, 5, DARK_RUST)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_shelf.png"))

    # 10. prop_med_cabinet.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # White wall cabinet
    c.fill_rect(5, 3, 22, 26, DIRTY_WHITE)
    c.fill_rect(5, 3, 22, 2, WHITE)
    c.fill_rect(5, 27, 22, 2, DIRTY_WHITE_SHADOW)
    c.stroke_rect(5, 3, 22, 26, OUTLINE)
    # Red cross in center
    c.fill_rect(14, 10, 4, 12, BLOOD_CRITICAL)
    c.fill_rect(10, 14, 12, 4, BLOOD_CRITICAL)
    # Chrome latch
    c.set(24, 16, STEEL_LIGHT)
    c.set(24, 17, STEEL_DARK)
    save_png(c, os.path.join(dest_dir, "prop_med_cabinet.png"))

    # 11. prop_fridge.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Dirty cream body
    c.fill_rect(5, 4, 22, 24, DIRTY_WHITE)
    c.fill_rect(5, 4, 2, 24, WHITE)
    c.fill_rect(25, 4, 2, 24, DIRTY_WHITE_SHADOW)
    c.stroke_rect(5, 4, 22, 24, OUTLINE)
    # Door seam
    c.line(5, 14, 26, 14, OUTLINE)
    # Handles
    c.fill_rect(23, 8, 2, 4, STEEL_LIGHT)
    c.fill_rect(23, 17, 2, 5, STEEL_LIGHT)
    # Rust at bottom
    c.fill_rect(5, 24, 22, 4, with_alpha(RUST, 180))
    save_png(c, os.path.join(dest_dir, "prop_fridge.png"))

    # 12. prop_crate.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Supply crate
    c.fill_rect(4, 4, 24, 24, WOOD)
    c.stroke_rect(4, 4, 24, 24, DARK_WOOD)
    # Diagonal braces
    c.line(5, 5, 26, 26, DARK_WOOD)
    c.line(5, 26, 26, 5, DARK_WOOD)
    c.line(6, 5, 27, 26, DARK_WOOD)
    c.line(5, 25, 25, 5, DARK_WOOD)
    # Steel corner brackets with rivets
    for cx, cy in ((4, 4), (24, 4), (4, 24), (24, 24)):
        c.fill_rect(cx, cy, 4, 4, STEEL_DARK)
        c.set(cx + 1, cy + 1, STEEL_LIGHT)
    # Stenciled star / mark
    c.fill_rect(14, 14, 4, 4, DIRTY_WHITE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_crate.png"))

    # 13. prop_sink.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Porcelain sink
    c.fill_rect(5, 5, 22, 22, DIRTY_WHITE)
    c.stroke_rect(5, 5, 22, 22, OUTLINE)
    # Inner basin
    c.ellipse(16, 16, 8, 6, (155, 160, 164, 255), fill=True)
    c.set(16, 16, OUTLINE) # drain
    # Faucet at top
    c.fill_rect(15, 6, 2, 5, STEEL_LIGHT)
    c.fill_rect(14, 6, 4, 2, STEEL_MED)
    # Rust drip into basin
    c.line(16, 11, 16, 16, RUST)
    save_png(c, os.path.join(dest_dir, "prop_sink.png"))

    # 14. prop_rain_barrel.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Steel drum
    c.circle(16, 16, 12, STEEL_DARK, fill=True)
    c.circle(16, 16, 12, OUTLINE, fill=False)
    # Rust patches on rim
    c.circle(16, 16, 11, RUST, fill=False)
    # Murky water surface inside
    c.circle(16, 16, 9, (35, 48, 56, 255), fill=True)
    # Ripple rings
    c.circle(16, 16, 6, with_alpha(GLASS_CYAN, 120), fill=False)
    c.circle(16, 16, 3, with_alpha(GLASS_LIGHT, 140), fill=False)
    save_png(c, os.path.join(dest_dir, "prop_rain_barrel.png"))

    # 15. prop_campfire_off.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Ring of stones
    stone_angles = [0, 40, 80, 120, 160, 200, 240, 280, 320]
    for deg in stone_angles:
        rad = math.radians(deg)
        sx = int(16 + 10 * math.cos(rad))
        sy = int(16 + 10 * math.sin(rad))
        c.circle(sx, sy, 3, CONCRETE, fill=True)
        c.set(sx, sy, LIGHT_CONCRETE)
    # Inner ash
    c.circle(16, 16, 7, (42, 40, 38, 255), fill=True)
    # Charred wood logs
    c.line(11, 11, 21, 21, OUTLINE)
    c.line(11, 21, 21, 11, OUTLINE)
    c.line(10, 16, 22, 16, DARK_WOOD)
    c.set(16, 16, (70, 68, 65, 255))
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_campfire_off.png"))

    # 16. prop_campfire_on.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Same stone ring
    for deg in [0, 45, 90, 135, 180, 225, 270, 315]:
        rad = math.radians(deg)
        sx = int(16 + 10 * math.cos(rad))
        sy = int(16 + 10 * math.sin(rad))
        c.circle(sx, sy, 3, CONCRETE, fill=True)
    # Char logs
    c.circle(16, 16, 7, (42, 40, 38, 255), fill=True)
    c.line(11, 12, 21, 20, OUTLINE)
    c.line(11, 20, 21, 12, OUTLINE)
    # Blazing fire core
    c.circle(16, 16, 5, FIRE_RED, fill=True)
    c.circle(16, 15, 4, FIRE_AMBER, fill=True)
    c.circle(16, 14, 3, FIRE_ORANGE, fill=True)
    c.circle(16, 13, 2, FIRE_YELLOW, fill=True)
    c.set(16, 11, FIRE_YELLOW)
    c.set(14, 12, FIRE_ORANGE)
    c.set(18, 12, FIRE_ORANGE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_campfire_on.png"))

    # 17. prop_generator.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Tubular roll cage
    c.fill_rect(5, 5, 22, 22, STEEL_DARK)
    c.stroke_rect(5, 5, 22, 22, OUTLINE)
    # Olive gas tank on top
    c.fill_rect(7, 7, 18, 6, OLIVE)
    c.fill_rect(14, 5, 4, 2, STEEL_LIGHT) # fuel cap
    # Engine body in red/rust
    c.fill_rect(7, 14, 18, 11, RUST)
    # Control panel with round gauge
    c.fill_rect(16, 16, 8, 8, DIRTY_WHITE_SHADOW)
    c.circle(20, 20, 2, DIRTY_WHITE, fill=True)
    c.set(20, 20, OUTLINE) # needle
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_generator.png"))

    # 18. prop_spike_trap.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Wooden base frame
    c.fill_rect(4, 4, 24, 24, DARK_WOOD)
    c.stroke_rect(4, 4, 24, 24, OUTLINE)
    # Sharpened stakes radiating outwards
    stakes = [(8, 8), (24, 8), (16, 16), (8, 24), (24, 24)]
    for sx, sy in stakes:
        c.circle(sx, sy, 3, WOOD, fill=True)
        c.circle(sx, sy, 3, OUTLINE, fill=False)
        c.set(sx, sy, BLOOD_CRITICAL)
    # Barbed wire strands
    c.line(8, 8, 24, 24, STEEL_LIGHT)
    c.line(8, 24, 24, 8, STEEL_LIGHT)
    c.line(4, 16, 28, 16, STEEL_LIGHT)
    save_png(c, os.path.join(dest_dir, "prop_spike_trap.png"))

    # 19. prop_streetlamp.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Cast-iron base
    c.circle(16, 25, 5, STEEL_DARK, fill=True)
    c.circle(16, 25, 5, OUTLINE, fill=False)
    # Post
    c.fill_rect(15, 8, 3, 17, STEEL_MED)
    c.stroke_rect(15, 8, 3, 17, OUTLINE)
    # Ornate bracket
    c.line(16, 10, 24, 6, STEEL_DARK)
    # Lantern housing
    c.fill_rect(22, 6, 6, 7, STEEL_DARK)
    c.fill_rect(23, 7, 4, 4, with_alpha(GLASS_CYAN, 160))
    c.fill_rect(21, 5, 8, 2, DARK_RUST) # cap
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_streetlamp.png"))

    # 20. prop_tree_pine.png (48x48)
    c = Canvas(48, 48, CLEAR)
    # Trunk base at bottom
    c.fill_rect(22, 38, 5, 8, DARK_WOOD)
    c.stroke_rect(22, 38, 5, 8, OUTLINE)
    # Concentric pine boughs from bottom tier to top
    tiers = [
        (24, 34, 18, 12, NEEDLE_DARK),
        (24, 28, 15, 10, DARK_OLIVE),
        (24, 22, 12, 8, OLIVE),
        (24, 15, 9, 7, DRY_GRASS),
        (24, 8, 5, 5, DRY_GRASS_LIGHT)
    ]
    for cx, cy, rx, ry, col in tiers:
        c.ellipse(cx, cy, rx, ry, col, fill=True)
        # Spiky jagged tips
        for deg in range(0, 360, 20):
            rad = math.radians(deg)
            tx = int(cx + (rx + 2) * math.cos(rad))
            ty = int(cy + (ry + 1) * math.sin(rad))
            c.set(tx, ty, col)
    c.add_noise(8)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_tree_pine.png"))

    # 21. prop_scrap_pile.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Rubber tire
    c.circle(12, 18, 8, ASPHALT_CRACK, fill=True)
    c.circle(12, 18, 4, CLEAR, fill=True)
    c.circle(12, 18, 8, OUTLINE, fill=False)
    # Twisted rusty sheet metal
    c.fill_rect(14, 8, 14, 10, RUST)
    c.line(14, 8, 27, 18, DARK_RUST)
    # Concrete block
    c.fill_rect(8, 6, 8, 7, CONCRETE)
    c.stroke_rect(8, 6, 8, 7, OUTLINE)
    # Twisted pipe
    c.line(4, 26, 26, 22, STEEL_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_scrap_pile.png"))

    # 22. prop_corpse.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Blood pool underneath
    c.ellipse(15, 16, 12, 9, with_alpha(BLOOD_DRIED, 220), fill=True)
    c.ellipse(14, 16, 9, 6, with_alpha(BLOOD_CRITICAL, 180), fill=True)
    # Fallen body
    # Torso (olive jacket)
    c.ellipse(14, 15, 6, 4, OLIVE, fill=True)
    # Head (pale face, dark hair)
    c.circle(8, 14, 3, SKIN, fill=True)
    c.circle(8, 14, 3, OUTLINE, fill=False)
    # Limbs
    c.line(14, 12, 22, 10, DARK_OLIVE) # arm
    c.line(14, 18, 23, 20, DARK_OLIVE) # arm
    c.line(18, 14, 26, 13, DARK_CONCRETE) # leg
    c.line(18, 16, 25, 18, DARK_CONCRETE) # leg
    # Tattered backpack
    c.fill_rect(10, 10, 5, 5, DARK_WOOD)
    # Folded note
    c.fill_rect(23, 7, 4, 3, DIRTY_WHITE)
    c.set(24, 8, BLOOD_DRIED)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "prop_corpse.png"))

    # 23. car_sedan_rust.png (64x32) - abandoned sedan facing right (+X)
    c = Canvas(64, 32, CLEAR)
    # Tires at 4 corners
    for tx in (8, 46):
        c.fill_rect(tx, 2, 8, 4, ASPHALT_CRACK)
        c.fill_rect(tx, 26, 8, 4, ASPHALT_CRACK)
    # Main body chassis (rust red)
    c.fill_rect(5, 5, 54, 22, RUST)
    c.stroke_rect(5, 5, 54, 22, OUTLINE)
    # Front hood curve (+X is front, x=45..58)
    c.fill_rect(44, 7, 14, 18, LIGHT_RUST)
    # Rear trunk (x=6..18)
    c.fill_rect(6, 7, 13, 18, DARK_RUST)
    # Cabin roof (x=20..42)
    c.fill_rect(20, 8, 23, 16, RUST)
    c.stroke_rect(20, 8, 23, 16, DARK_RUST)
    # Shattered front windshield (x=41..44)
    c.fill_rect(41, 9, 3, 14, with_alpha(GLASS_CYAN, 180))
    c.line(41, 11, 43, 15, WHITE)
    c.line(42, 16, 43, 20, WHITE)
    # Rear windshield (x=19..21)
    c.fill_rect(19, 9, 3, 14, with_alpha(GLASS_DARK, 180))
    # Headlights at right tip
    c.fill_rect(58, 7, 2, 3, DIRTY_WHITE)
    c.fill_rect(58, 22, 2, 3, DIRTY_WHITE)
    # Taillights at left tip
    c.fill_rect(5, 7, 1, 3, BLOOD_DRIED)
    c.fill_rect(5, 22, 1, 3, BLOOD_DRIED)
    c.add_noise(8, (6, 6, 52, 20))
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "car_sedan_rust.png"))

    # 24. car_pickup_olive.png (64x32) - pickup truck facing right (+X)
    c = Canvas(64, 32, CLEAR)
    # Tires
    for tx in (8, 46):
        c.fill_rect(tx, 2, 8, 4, ASPHALT_CRACK)
        c.fill_rect(tx, 26, 8, 4, ASPHALT_CRACK)
    # Body chassis (olive)
    c.fill_rect(4, 5, 56, 22, OLIVE)
    c.stroke_rect(4, 5, 56, 22, OUTLINE)
    # Open rear cargo bed (x=5..26)
    c.fill_rect(6, 7, 20, 18, DARK_OLIVE)
    # Bed floor ribs
    for ry in range(8, 24, 3):
        c.line(7, ry, 24, ry, DARK_RUST)
    # Scrap tire inside bed
    c.circle(15, 16, 4, ASPHALT_CRACK, fill=True)
    # Cab roof (x=27..43)
    c.fill_rect(27, 8, 16, 16, OLIVE)
    c.stroke_rect(27, 8, 16, 16, DARK_OLIVE)
    # Windshield (x=41..44)
    c.fill_rect(41, 9, 3, 14, with_alpha(GLASS_CYAN, 180))
    c.line(41, 10, 43, 14, WHITE)
    # Front hood (x=44..59)
    c.fill_rect(44, 7, 14, 18, LIGHT_OLIVE)
    # Headlights & bumper
    c.fill_rect(59, 7, 2, 3, DIRTY_WHITE)
    c.fill_rect(59, 22, 2, 3, DIRTY_WHITE)
    c.fill_rect(59, 10, 2, 12, STEEL_DARK)
    c.add_noise(8, (5, 6, 54, 20))
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "car_pickup_olive.png"))

# ==============================================================================
# CATEGORY 3: ENTITIES & FX (facing right +X)
# ==============================================================================
def gen_entities(dest_dir):
    print("Generating Entities & Effects...")

    def draw_player_base(c):
        """Draw survivor body facing right (+X)."""
        # Backpack on left (x=6..12, y=11..21)
        c.fill_rect(7, 11, 6, 10, DARK_WOOD)
        c.stroke_rect(7, 11, 6, 10, OUTLINE)
        # Torso / Shoulders in olive jacket (x=11..19, y=9..23)
        c.ellipse(15, 16, 5, 7, OLIVE, fill=True)
        # Head in dark cap/hood in center (x=12..18, y=13..19)
        c.circle(15, 16, 4, DARK_OLIVE, fill=True)
        # Face / nose profile facing right
        c.set(18, 16, SKIN)
        c.set(18, 15, SKIN_SHADOW)
        c.set(18, 17, SKIN_SHADOW)

    # 1. player_unarmed.png (32x32)
    c = Canvas(32, 32, CLEAR)
    draw_player_base(c)
    # Arms reaching forward right (+X)
    c.line(16, 11, 23, 13, OLIVE)
    c.line(16, 21, 23, 19, OLIVE)
    # Hands/fists clenched
    c.circle(23, 13, 2, SKIN, fill=True)
    c.circle(23, 19, 2, SKIN, fill=True)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "player_unarmed.png"))

    # 2. player_melee.png (32x32)
    c = Canvas(32, 32, CLEAR)
    draw_player_base(c)
    # Arms gripping melee weapon
    c.line(16, 11, 22, 14, OLIVE)
    c.line(16, 21, 22, 17, OLIVE)
    c.set(22, 14, SKIN)
    c.set(22, 17, SKIN)
    # Crowbar shaft extending forward right (+X)
    c.line(20, 15, 29, 15, STEEL_LIGHT)
    c.set(29, 14, STEEL_LIGHT) # hook claw
    c.set(29, 13, STEEL_LIGHT)
    c.set(20, 15, RUST) # handle grip
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "player_melee.png"))

    # 3. player_pistol.png (32x32)
    c = Canvas(32, 32, CLEAR)
    draw_player_base(c)
    # Both arms brought together pointing forward (+X)
    c.line(16, 11, 22, 15, OLIVE)
    c.line(16, 21, 22, 16, OLIVE)
    c.fill_rect(21, 14, 3, 3, SKIN)
    # Pistol pointing +X
    c.fill_rect(24, 15, 5, 2, STEEL_DARK)
    c.fill_rect(25, 14, 4, 1, STEEL_MED) # slide top
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "player_pistol.png"))

    # 4. player_rifle.png (32x32)
    c = Canvas(32, 32, CLEAR)
    draw_player_base(c)
    # Arms in rifle stance
    c.line(15, 11, 24, 14, OLIVE) # left support arm
    c.line(15, 21, 19, 17, OLIVE) # right trigger arm
    c.set(24, 14, SKIN)
    c.set(19, 17, SKIN)
    # Rifle along +X
    c.line(13, 16, 17, 16, DARK_WOOD) # stock tucked under arm
    c.fill_rect(17, 15, 5, 3, STEEL_DARK) # receiver
    c.fill_rect(22, 15, 4, 2, WOOD) # handguard
    c.line(26, 15, 30, 15, STEEL_LIGHT) # long barrel
    c.set(30, 14, STEEL_DARK) # sight
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "player_rifle.png"))

    # 5. zombie_walker.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Torso (ragged bloody grey shirt)
    c.ellipse(14, 16, 5, 7, DARK_CONCRETE, fill=True)
    c.set(13, 14, BLOOD_DRIED)
    c.set(15, 17, BLOOD_CRITICAL)
    # Rotting green head
    c.circle(14, 16, 4, INFECTED_SKIN, fill=True)
    c.set(16, 15, INFECTED_DARK) # sunken eye socket
    c.set(16, 17, INFECTED_DARK)
    # Outstretched reaching arms (+X)
    c.line(15, 11, 25, 13, DARK_CONCRETE)
    c.line(15, 21, 25, 19, DARK_CONCRETE)
    # Pale green clawed hands with bloody tips
    c.circle(25, 13, 2, INFECTED_SKIN, fill=True)
    c.circle(25, 19, 2, INFECTED_SKIN, fill=True)
    c.set(27, 13, BLOOD_CRITICAL)
    c.set(27, 19, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "zombie_walker.png"))

    # 6. zombie_sprinter.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Lean hunched body lunging forward (+X)
    c.ellipse(13, 16, 6, 5, DARK_OLIVE, fill=True)
    c.line(9, 13, 16, 13, BLOOD_DRIED)
    # Feral head
    c.circle(15, 16, 3, INFECTED_SKIN, fill=True)
    c.set(15, 15, BLOOD_CRITICAL) # gore on scalp
    # Long lunging claws thrust far right
    c.line(14, 10, 27, 12, DARK_OLIVE)
    c.line(14, 22, 27, 20, DARK_OLIVE)
    c.set(28, 12, OUTLINE) # claws
    c.set(28, 20, OUTLINE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "zombie_sprinter.png"))

    # 7. zombie_hazmat.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Heavy respirator filter pack on back (x=5..11)
    c.fill_rect(5, 11, 7, 10, STEEL_DARK)
    c.fill_rect(7, 12, 3, 8, STEEL_MED)
    # Bulky yellow suit torso
    c.ellipse(15, 16, 6, 8, HAZMAT_YELLOW, fill=True)
    c.ellipse(15, 16, 6, 8, HAZMAT_DARK, fill=False)
    # Yellow hazmat helmet
    c.circle(15, 16, 5, HAZMAT_YELLOW, fill=True)
    # Visor with crack & blood
    c.fill_rect(17, 14, 3, 4, with_alpha(GLASS_CYAN, 200))
    c.set(18, 15, BLOOD_DRIED)
    # Heavy rubber gloves reaching forward
    c.line(16, 10, 24, 12, HAZMAT_YELLOW)
    c.line(16, 22, 24, 20, HAZMAT_YELLOW)
    c.circle(24, 12, 2, STEEL_DARK, fill=True)
    c.circle(24, 20, 2, STEEL_DARK, fill=True)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "zombie_hazmat.png"))

    # 8. decal_blood_1.png (32x32)
    c = Canvas(32, 32, CLEAR)
    c.ellipse(16, 16, 7, 6, with_alpha(BLOOD_DRIED, 220), fill=True)
    c.ellipse(15, 15, 5, 4, with_alpha(BLOOD_CRITICAL, 240), fill=True)
    # High-velocity spray droplets
    droplets = [(7, 9), (9, 6), (23, 8), (26, 11), (25, 23), (21, 26), (8, 22), (6, 17)]
    for dx, dy in droplets:
        c.set(dx, dy, BLOOD_CRITICAL)
        c.set(dx + 1, dy, BLOOD_DRIED)
    save_png(c, os.path.join(dest_dir, "decal_blood_1.png"))

    # 9. decal_blood_2.png (32x32)
    c = Canvas(32, 32, CLEAR)
    # Drag streak
    c.line(6, 10, 24, 22, with_alpha(BLOOD_DRIED, 200))
    c.line(7, 11, 23, 21, with_alpha(BLOOD_CRITICAL, 240))
    c.line(8, 12, 20, 20, with_alpha(BLOOD_FRESH, 240))
    # Smeared swipe fingers
    c.line(20, 18, 26, 19, BLOOD_DRIED)
    c.line(21, 21, 27, 23, BLOOD_CRITICAL)
    c.line(19, 23, 25, 26, BLOOD_DRIED)
    save_png(c, os.path.join(dest_dir, "decal_blood_2.png"))

    # 10. fx_bullet.png (16x16) - tracer pointing right (+X)
    c = Canvas(16, 16, CLEAR)
    # Fading tail to bright tip
    c.line(2, 8, 14, 8, FIRE_ORANGE)
    c.line(6, 7, 14, 7, FIRE_YELLOW)
    c.line(6, 9, 14, 9, FIRE_AMBER)
    c.line(10, 8, 14, 8, WHITE)
    c.set(15, 8, WHITE)
    save_png(c, os.path.join(dest_dir, "fx_bullet.png"))

    # 11. fx_muzzle_flash.png (16x16) - flash pointing right (+X)
    c = Canvas(16, 16, CLEAR)
    # Starburst core at barrel tip on left
    c.circle(4, 8, 3, FIRE_RED, fill=True)
    c.circle(4, 8, 2, FIRE_YELLOW, fill=True)
    c.set(4, 8, WHITE)
    # Flame tongues bursting right
    c.line(5, 8, 14, 8, WHITE)
    c.line(5, 7, 12, 5, FIRE_YELLOW)
    c.line(5, 9, 12, 11, FIRE_YELLOW)
    c.line(7, 6, 15, 6, FIRE_ORANGE)
    c.line(7, 10, 15, 10, FIRE_ORANGE)
    save_png(c, os.path.join(dest_dir, "fx_muzzle_flash.png"))

    # 12. fx_white_pixel.png (4x4 solid white)
    c = Canvas(4, 4, WHITE)
    save_png(c, os.path.join(dest_dir, "fx_white_pixel.png"))

    # 13. fx_circle_ring.png (64x64) - acoustic ring
    c = Canvas(64, 64, CLEAR)
    cx, cy, r = 32, 32, 28
    for y in range(64):
        for x in range(64):
            dist = math.hypot(x - cx, y - cy)
            delta = abs(dist - r)
            if delta <= 1.5:
                alpha = int(255 * (1.0 - (delta / 1.5)))
                c.set(x, y, with_alpha(WHITE, alpha))
    save_png(c, os.path.join(dest_dir, "fx_circle_ring.png"))

# ==============================================================================
# CATEGORY 4: ITEM ICONS (32x32 crisp icons on transparent bg)
# ==============================================================================
def gen_icons(dest_dir):
    print("Generating Item Icons...")

    # 1. icon_knife.png
    c = Canvas(32, 32, CLEAR)
    # Blade angled from (14, 18) to (27, 5)
    c.line(14, 18, 27, 5, STEEL_LIGHT)
    c.line(15, 19, 28, 6, STEEL_MED)
    c.line(13, 17, 26, 4, STEEL_LIGHT)
    # Handle from (6, 26) to (13, 19)
    c.line(6, 26, 13, 19, DARK_WOOD)
    c.line(7, 27, 14, 20, DARK_WOOD)
    # Brass guard
    c.line(12, 21, 16, 17, ROAD_LINE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_knife.png"))

    # 2. icon_crowbar.png
    c = Canvas(32, 32, CLEAR)
    # Hex shaft
    c.line(8, 25, 23, 10, STEEL_MED)
    c.line(9, 26, 24, 11, STEEL_LIGHT)
    # Curved claw
    c.line(23, 10, 27, 7, STEEL_LIGHT)
    c.line(27, 7, 25, 5, STEEL_MED)
    # Chisel tip at bottom
    c.line(8, 25, 5, 27, STEEL_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_crowbar.png"))

    # 3. icon_axe.png
    c = Canvas(32, 32, CLEAR)
    # Wood haft
    c.line(6, 27, 23, 8, WOOD)
    c.line(7, 28, 24, 9, DARK_WOOD)
    # Iron axe head
    c.fill_rect(19, 6, 8, 6, STEEL_DARK)
    c.line(26, 5, 28, 12, STEEL_LIGHT) # cutting edge
    c.set(19, 7, STEEL_MED) # hammer poll
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_axe.png"))

    # 4. icon_pistol.png
    c = Canvas(32, 32, CLEAR)
    # Slide & barrel
    c.fill_rect(9, 10, 16, 5, STEEL_DARK)
    c.fill_rect(9, 10, 16, 2, STEEL_LIGHT) # slide highlight
    # Grip
    c.fill_rect(9, 15, 5, 9, DARK_BLACK)
    c.stroke_rect(9, 15, 5, 9, STEEL_DARK)
    # Trigger guard
    c.stroke_rect(14, 15, 4, 4, STEEL_DARK)
    c.set(16, 16, STEEL_LIGHT) # trigger
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_pistol.png"))

    # 5. icon_shotgun.png
    c = Canvas(32, 32, CLEAR)
    # Diagonal barrel & tube
    c.line(6, 25, 28, 7, STEEL_MED)
    c.line(7, 26, 29, 8, STEEL_DARK)
    # Wood stock
    c.line(4, 27, 10, 22, DARK_WOOD)
    c.line(5, 28, 11, 23, WOOD)
    # Fore-end pump
    c.line(16, 17, 19, 14, WOOD)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_shotgun.png"))

    # 6. icon_rifle.png
    c = Canvas(32, 32, CLEAR)
    # Diagonal long receiver & barrel
    c.line(4, 26, 28, 6, STEEL_MED)
    c.line(5, 27, 29, 7, STEEL_DARK)
    # Stock
    c.fill_rect(4, 23, 6, 6, DARK_WOOD)
    # Handguard
    c.line(16, 16, 22, 11, WOOD)
    # Curved magazine
    c.line(13, 20, 11, 24, STEEL_DARK)
    c.line(14, 20, 12, 24, STEEL_DARK)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_rifle.png"))

    # 7. icon_ammo_9mm.png
    c = Canvas(32, 32, CLEAR)
    # 3 brass rounds standing
    offsets = [(8, 12), (14, 10), (20, 14)]
    for ox, oy in offsets:
        c.fill_rect(ox, oy + 4, 4, 8, ROAD_LINE)
        c.fill_rect(ox + 1, oy + 4, 2, 8, ROAD_LINE_LIGHT)
        # Copper bullet tip
        c.fill_rect(ox, oy, 4, 4, RUST)
        c.fill_rect(ox + 1, oy, 2, 2, BRIGHT_RUST)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_ammo_9mm.png"))

    # 8. icon_ammo_shells.png
    c = Canvas(32, 32, CLEAR)
    # 3 red shotgun shells
    offsets = [(8, 12), (14, 10), (20, 14)]
    for ox, oy in offsets:
        # Red plastic hull
        c.fill_rect(ox, oy, 4, 8, BLOOD_CRITICAL)
        c.line(ox + 1, oy, ox + 1, oy + 7, BLOOD_FRESH)
        # Brass base
        c.fill_rect(ox, oy + 8, 4, 4, ROAD_LINE)
        c.set(ox + 1, oy + 10, ROAD_LINE_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_ammo_shells.png"))

    # 9. icon_ammo_rifle.png
    c = Canvas(32, 32, CLEAR)
    # 3 pointed rifle rounds
    offsets = [(8, 10), (14, 8), (20, 12)]
    for ox, oy in offsets:
        # Long brass casing
        c.fill_rect(ox, oy + 6, 4, 9, ROAD_LINE)
        c.fill_rect(ox + 1, oy + 6, 2, 9, ROAD_LINE_LIGHT)
        # Pointed copper tip
        c.fill_rect(ox + 1, oy + 2, 2, 4, RUST)
        c.set(ox + 1, oy, BRIGHT_RUST)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_ammo_rifle.png"))

    # 10. icon_dirty_rag.png
    c = Canvas(32, 32, CLEAR)
    c.ellipse(16, 16, 9, 8, DIRTY_WHITE, fill=True)
    c.ellipse(14, 15, 6, 5, DIRTY_WHITE_SHADOW, fill=True)
    # Dirt and blood stains
    c.ellipse(13, 14, 3, 2, DARK_WOOD, fill=True)
    c.ellipse(18, 17, 3, 2, BLOOD_DRIED, fill=True)
    c.set(19, 18, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_dirty_rag.png"))

    # 11. icon_sterile_bandage.png
    c = Canvas(32, 32, CLEAR)
    # Roll of clean white gauze
    c.circle(16, 16, 9, DIRTY_WHITE, fill=True)
    c.circle(16, 16, 9, DIRTY_WHITE_SHADOW, fill=False)
    c.circle(16, 16, 5, WHITE, fill=True)
    c.circle(16, 16, 2, STEEL_MED, fill=True) # inner core
    # Red cross tape
    c.fill_rect(15, 8, 2, 6, BLOOD_CRITICAL)
    c.fill_rect(13, 10, 6, 2, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_sterile_bandage.png"))

    # 12. icon_antiseptic.png
    c = Canvas(32, 32, CLEAR)
    # Amber bottle
    c.fill_rect(10, 11, 12, 15, (130, 65, 25, 255))
    c.fill_rect(13, 8, 6, 3, WHITE) # neck
    c.fill_rect(12, 6, 8, 3, STEEL_LIGHT) # cap
    # Label
    c.fill_rect(12, 14, 8, 8, WHITE)
    c.fill_rect(15, 16, 2, 4, BLOOD_CRITICAL)
    c.fill_rect(14, 17, 4, 2, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_antiseptic.png"))

    # 13. icon_suture_kit.png
    c = Canvas(32, 32, CLEAR)
    # Curved surgical needle
    c.circle(14, 14, 6, STEEL_LIGHT, fill=False)
    c.fill_rect(15, 15, 8, 8, CLEAR) # make it a curve arc
    # Forceps
    c.line(16, 16, 25, 25, STEEL_MED)
    c.line(17, 15, 26, 24, STEEL_LIGHT)
    # Black suture thread loop
    c.circle(12, 12, 4, OUTLINE, fill=False)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_suture_kit.png"))

    # 14. icon_splint.png
    c = Canvas(32, 32, CLEAR)
    # 2 wooden slats
    c.fill_rect(7, 6, 6, 20, WOOD)
    c.fill_rect(19, 6, 6, 20, WOOD)
    # White cloth wraps
    c.fill_rect(5, 9, 22, 4, DIRTY_WHITE)
    c.fill_rect(5, 19, 22, 4, DIRTY_WHITE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_splint.png"))

    # 15. icon_painkillers.png
    c = Canvas(32, 32, CLEAR)
    # Foil blister pack (6 pills)
    c.fill_rect(7, 6, 18, 20, STEEL_MED)
    c.stroke_rect(7, 6, 18, 20, STEEL_LIGHT)
    for py in (10, 16, 22):
        for px in (11, 18):
            c.circle(px, py, 2, WHITE, fill=True)
            c.set(px, py, CLINIC_TEAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_painkillers.png"))

    # 16. icon_antibiotics.png
    c = Canvas(32, 32, CLEAR)
    # Blister pack with 4 two-tone capsules
    c.fill_rect(7, 7, 18, 18, STEEL_LIGHT)
    c.stroke_rect(7, 7, 18, 18, STEEL_MED)
    caps = [(11, 11), (19, 11), (11, 19), (19, 19)]
    for cx, cy in caps:
        c.fill_rect(cx - 1, cy - 2, 3, 2, BLOOD_CRITICAL)
        c.fill_rect(cx - 1, cy, 3, 2, ROAD_LINE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_antibiotics.png"))

    # 17. icon_medkit.png
    c = Canvas(32, 32, CLEAR)
    # White medical trauma kit
    c.fill_rect(5, 8, 22, 17, DIRTY_WHITE)
    c.stroke_rect(5, 8, 22, 17, DIRTY_WHITE_SHADOW)
    # Handle on top
    c.stroke_rect(12, 5, 8, 3, STEEL_DARK)
    # Bold red cross
    c.fill_rect(14, 11, 4, 11, BLOOD_CRITICAL)
    c.fill_rect(10, 15, 12, 4, BLOOD_CRITICAL)
    # Metal corner brackets
    c.fill_rect(5, 8, 3, 3, STEEL_MED)
    c.fill_rect(24, 8, 3, 3, STEEL_MED)
    c.fill_rect(5, 22, 3, 3, STEEL_MED)
    c.fill_rect(24, 22, 3, 3, STEEL_MED)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_medkit.png"))

    # 18. icon_canned_food.png
    c = Canvas(32, 32, CLEAR)
    # Tin can
    c.fill_rect(8, 7, 16, 18, STEEL_MED)
    c.fill_rect(8, 7, 16, 3, STEEL_LIGHT)
    c.fill_rect(8, 22, 16, 3, STEEL_DARK)
    # Paper label
    c.fill_rect(8, 12, 16, 8, (140, 60, 45, 255))
    c.line(10, 15, 22, 15, ROAD_LINE)
    # Pull tab on lid
    c.circle(16, 8, 2, STEEL_LIGHT, fill=False)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_canned_food.png"))

    # 19. icon_fresh_meat.png
    c = Canvas(32, 32, CLEAR)
    # Raw steak
    c.ellipse(16, 16, 10, 7, BLOOD_FRESH, fill=True)
    c.ellipse(16, 16, 7, 5, BLOOD_CRITICAL, fill=True)
    # Fat trim along edge
    c.line(8, 14, 14, 10, WHITE)
    c.line(18, 22, 24, 20, WHITE)
    # Bone circle
    c.circle(13, 15, 2, WHITE, fill=True)
    c.set(13, 15, DIRTY_WHITE_SHADOW)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_fresh_meat.png"))

    # 20. icon_spoiled_food.png
    c = Canvas(32, 32, CLEAR)
    # Decayed green meat
    c.ellipse(16, 16, 10, 7, INFECTED_SKIN, fill=True)
    c.ellipse(15, 16, 6, 4, INFECTED_DARK, fill=True)
    # Putrid mold fuzz spots
    c.set(12, 14, (50, 65, 45, 255))
    c.set(19, 15, (50, 65, 45, 255))
    c.set(16, 18, (50, 65, 45, 255))
    # Dot flies
    c.set(9, 8, OUTLINE)
    c.set(22, 9, OUTLINE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_spoiled_food.png"))

    # 21. icon_mre.png
    c = Canvas(32, 32, CLEAR)
    # Military ration foil pouch
    c.fill_rect(7, 6, 18, 20, (115, 100, 65, 255))
    c.stroke_rect(7, 6, 18, 20, (85, 75, 45, 255))
    # Crimped edges
    for y in range(7, 26, 2):
        c.set(7, y, (140, 125, 80, 255))
        c.set(24, y, (140, 125, 80, 255))
    # Black stencil text
    c.line(10, 13, 21, 13, OUTLINE)
    c.line(10, 17, 18, 17, OUTLINE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_mre.png"))

    # 22. icon_clean_water.png
    c = Canvas(32, 32, CLEAR)
    # Clear water bottle
    c.fill_rect(10, 10, 12, 16, with_alpha(GLASS_CYAN, 120))
    c.fill_rect(10, 14, 12, 12, with_alpha(GLASS_LIGHT, 200)) # water level
    c.fill_rect(13, 7, 6, 3, with_alpha(GLASS_CYAN, 160)) # neck
    c.fill_rect(12, 5, 8, 3, (50, 70, 95, 255)) # blue cap
    c.line(12, 15, 12, 23, WHITE) # reflection
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_clean_water.png"))

    # 23. icon_dirty_water.png
    c = Canvas(32, 32, CLEAR)
    # Murky water bottle
    c.fill_rect(10, 10, 12, 16, with_alpha(DIRTY_WHITE, 120))
    c.fill_rect(10, 14, 12, 12, with_alpha(DARK_OLIVE, 210)) # murky water
    c.fill_rect(10, 23, 12, 3, with_alpha(DARK_WOOD, 240)) # sediment
    c.fill_rect(13, 7, 6, 3, with_alpha(DIRTY_WHITE, 140))
    c.fill_rect(12, 5, 8, 3, DARK_RUST)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_dirty_water.png"))

    # 24. icon_wood_plank.png
    c = Canvas(32, 32, CLEAR)
    # Diagonal 2x4 board
    for i in range(24):
        x = 4 + i
        y = 5 + i
        c.fill_rect(x, y - 2, 3, 5, WOOD)
    # Saw-cut end grain
    c.fill_rect(4, 3, 3, 4, LIGHT_WOOD)
    c.fill_rect(26, 25, 3, 4, DARK_WOOD)
    # Grain line
    c.line(7, 5, 25, 23, LIGHT_WOOD)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_wood_plank.png"))

    # 25. icon_nails.png
    c = Canvas(32, 32, CLEAR)
    # 3 steel nails
    nails = [
        (8, 22, 16, 10),
        (14, 25, 22, 12),
        (10, 16, 22, 8)
    ]
    for x0, y0, x1, y1 in nails:
        c.line(x0, y0, x1, y1, STEEL_LIGHT)
        # Flat nail head
        c.fill_rect(x1 - 1, y1 - 1, 3, 2, STEEL_MED)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_nails.png"))

    # 26. icon_scrap_metal.png
    c = Canvas(32, 32, CLEAR)
    # Jagged metal sheet
    pts = [(6, 12), (18, 5), (26, 14), (23, 26), (8, 24)]
    c.fill_rect(8, 8, 16, 16, STEEL_MED)
    c.fill_rect(12, 10, 10, 12, RUST)
    c.line(6, 12, 23, 26, DARK_RUST)
    # Drilled holes
    c.circle(11, 13, 1, OUTLINE, fill=True)
    c.circle(20, 20, 1, OUTLINE, fill=True)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_scrap_metal.png"))

    # 27. icon_duct_tape.png
    c = Canvas(32, 32, CLEAR)
    # Silver tape roll
    c.circle(16, 16, 10, STEEL_MED, fill=True)
    c.circle(16, 16, 10, STEEL_LIGHT, fill=False)
    # Inner cardboard tube
    c.circle(16, 16, 5, DARK_WOOD, fill=True)
    c.circle(16, 16, 3, CLEAR, fill=True)
    # Peeled tape tab
    c.line(24, 11, 28, 9, STEEL_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_duct_tape.png"))

    # 28. icon_battery.png
    c = Canvas(32, 32, CLEAR)
    # Heavy rectangular battery
    c.fill_rect(7, 9, 18, 17, STEEL_DARK)
    c.stroke_rect(7, 9, 18, 17, OUTLINE)
    # Terminals on top
    c.fill_rect(10, 6, 3, 3, BLOOD_CRITICAL) # + terminal
    c.fill_rect(19, 6, 3, 3, STEEL_LIGHT) # - terminal
    # Yellow label
    c.fill_rect(9, 15, 14, 6, ROAD_LINE)
    c.set(11, 17, BLOOD_CRITICAL) # + sign
    c.set(11, 18, BLOOD_CRITICAL)
    c.set(20, 17, OUTLINE) # - sign
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_battery.png"))

    # 29. icon_fuel_can.png
    c = Canvas(32, 32, CLEAR)
    # Jerrycan body
    c.fill_rect(8, 9, 16, 18, RUST)
    c.stroke_rect(8, 9, 16, 18, DARK_RUST)
    # Triple handle on top
    c.line(10, 6, 21, 6, DARK_RUST)
    c.line(10, 7, 10, 9, DARK_RUST)
    c.line(16, 7, 16, 9, DARK_RUST)
    c.line(21, 7, 21, 9, DARK_RUST)
    # Filler spout
    c.fill_rect(9, 4, 3, 3, STEEL_LIGHT)
    # X indentation on side
    c.line(11, 12, 20, 23, DARK_RUST)
    c.line(11, 23, 20, 12, DARK_RUST)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_fuel_can.png"))

    # 30. icon_backpack.png
    c = Canvas(32, 32, CLEAR)
    # Olive military rucksack
    c.fill_rect(8, 7, 16, 19, OLIVE)
    c.stroke_rect(8, 7, 16, 19, DARK_OLIVE)
    # Top flap
    c.fill_rect(8, 7, 16, 6, DARK_OLIVE)
    # Webbing straps & brass buckles
    c.line(12, 7, 12, 25, DARK_WOOD)
    c.line(19, 7, 19, 25, DARK_WOOD)
    c.set(12, 15, ROAD_LINE)
    c.set(19, 15, ROAD_LINE)
    # Front pocket
    c.fill_rect(10, 18, 12, 6, OLIVE)
    c.stroke_rect(10, 18, 12, 6, DARK_OLIVE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_backpack.png"))

    # 31. icon_clothing.png
    c = Canvas(32, 32, CLEAR)
    # Folded winter jacket
    c.fill_rect(6, 8, 20, 16, OLIVE)
    c.stroke_rect(6, 8, 20, 16, DARK_OLIVE)
    # Dark brown canvas shoulder yoke
    c.fill_rect(6, 8, 20, 5, DARK_WOOD)
    # Zipper line down center
    c.line(16, 8, 16, 23, STEEL_LIGHT)
    # Pocket flaps
    c.fill_rect(8, 16, 5, 4, DARK_OLIVE)
    c.fill_rect(19, 16, 5, 4, DARK_OLIVE)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_clothing.png"))

    # 32. icon_note.png
    c = Canvas(32, 32, CLEAR)
    # Aged folded paper document
    c.fill_rect(7, 5, 18, 22, DIRTY_WHITE)
    c.stroke_rect(7, 5, 18, 22, DIRTY_WHITE_SHADOW)
    # Folded corner at top right
    c.fill_rect(21, 5, 4, 4, CLEAR)
    c.line(20, 5, 24, 9, DIRTY_WHITE_SHADOW)
    # Faint handwritten text lines
    for ly in (11, 14, 17, 20):
        c.line(10, ly, 21, ly, (80, 75, 68, 255))
    # Dried blood smudge
    c.set(19, 22, BLOOD_DRIED)
    c.set(20, 23, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(dest_dir, "icon_note.png"))

# ==============================================================================
# MAIN EXECUTION & VERIFICATION
# ==============================================================================
def main():
    random.seed(1337) # Fixed seed for crisp, reproducible pixel-art detail
    base_dir = os.path.normpath("e:/OurGame/Assets/Resources/Sprites")

    tiles_dir = os.path.join(base_dir, "Tiles")
    world_dir = os.path.join(base_dir, "World")
    entities_dir = os.path.join(base_dir, "Entities")
    icons_dir = os.path.join(base_dir, "Icons")

    print(f"Starting LAST BLOCK Pixel Art Generation into: {base_dir}")
    gen_tiles(tiles_dir)
    gen_world(world_dir)
    gen_entities(entities_dir)
    gen_icons(icons_dir)

    print("\n--- Verifying Generated Files ---")
    expected_categories = {
        "Tiles": tiles_dir,
        "World": world_dir,
        "Entities": entities_dir,
        "Icons": icons_dir,
    }

    total_files = 0
    missing_or_empty = []

    for cat_name, path in expected_categories.items():
        if not os.path.exists(path):
            print(f"ERROR: Directory missing: {path}")
            missing_or_empty.append(path)
            continue
        files = [f for f in os.listdir(path) if f.endswith(".png")]
        print(f"Category '{cat_name}': {len(files)} PNGs")
        for f in files:
            full_p = os.path.join(path, f)
            sz = os.path.getsize(full_p)
            if sz == 0:
                missing_or_empty.append(full_p)
            total_files += 1

    if missing_or_empty:
        print(f"FAILED! {len(missing_or_empty)} files failed verification.")
        sys.exit(1)
    else:
        print(f"\nSUCCESS! All {total_files} pixel art PNG sprites generated and verified perfectly.")

if __name__ == "__main__":
    main()
