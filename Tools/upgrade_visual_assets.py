#!/usr/bin/env python3
"""
LAST BLOCK - Visual Overhaul Sprite & VFX Generator
Upgrades entity sprites to high-detail 48x48 shaded pixel art, adds seamless terrain
variations, 2.5D beveled walls, soft contact shadows, melee slash arcs, shell casings,
fallen infected corpses, interior rugs/furniture, and volumetric light halos.
"""

import os
import sys
import math
import random
import struct
import zlib

# Import shared palette & Canvas helpers from generate_pixel_art
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from generate_pixel_art import (
    Canvas, save_png, shade, lerp, with_alpha,
    CLEAR, OUTLINE, DARK_BLACK, WHITE,
    OLIVE, DARK_OLIVE, LIGHT_OLIVE, DRY_GRASS, DRY_GRASS_LIGHT, NEEDLE_DARK,
    RUST, DARK_RUST, LIGHT_RUST, BRIGHT_RUST,
    CONCRETE, LIGHT_CONCRETE, DARK_CONCRETE, DEEP_CONCRETE,
    WET_ASPHALT, LIGHT_ASPHALT, ASPHALT_CRACK, ROAD_LINE, ROAD_LINE_LIGHT, ROAD_LINE_DARK,
    WOOD, DARK_WOOD, LIGHT_WOOD, WOOD_NAIL,
    BLOOD_CRITICAL, BLOOD_DRIED, BLOOD_FRESH,
    GLASS_CYAN, GLASS_LIGHT, GLASS_DARK,
    SKIN, SKIN_SHADOW, INFECTED_SKIN, INFECTED_DARK,
    HAZMAT_YELLOW, HAZMAT_DARK, HAZMAT_LIGHT,
    DIRTY_WHITE, DIRTY_WHITE_SHADOW, CLINIC_TEAL,
    STEEL_DARK, STEEL_MED, STEEL_LIGHT,
    FIRE_YELLOW, FIRE_ORANGE, FIRE_AMBER, FIRE_RED
)


def fill_poly_circle_shaded(c, cx, cy, rx, ry, base_col, light_dir=(-0.5, -0.5)):
    """Draws a shaded organic ellipse with directional lighting for 2.5D top-down volume."""
    lx, ly = light_dir
    for y in range(int(cy - ry - 1), int(cy + ry + 2)):
        for x in range(int(cx - rx - 1), int(cx + rx + 2)):
            nx = (x - cx) / max(1.0, rx)
            ny = (y - cy) / max(1.0, ry)
            d2 = nx * nx + ny * ny
            if d2 <= 1.0:
                dot = nx * lx + ny * ly
                rim = d2 ** 0.7
                factor = 1.0 + dot * 0.24 - rim * 0.16
                c.set(x, y, shade(base_col, factor))


def thick_line(c, x0, y0, x1, y1, radius, col, highlight_col=None):
    """Draws a thick rounded limb segment with optional top highlight."""
    steps = max(abs(x1 - x0), abs(y1 - y0), 1) * 2
    for s in range(steps + 1):
        t = s / float(steps)
        px = int(round(x0 + (x1 - x0) * t))
        py = int(round(y0 + (y1 - y0) * t))
        c.circle(px, py, radius, col, fill=True)
        if highlight_col is not None and radius >= 2:
            c.set(px, py - 1, highlight_col)


def gen_upgraded_entities(entities_dir):
    print("Generating 48x48 High-Detail Entities, Corpses & Combat VFX...")
    os.makedirs(entities_dir, exist_ok=True)

    def draw_survivor_torso_and_head(c, stance_lean=0):
        # 1. Tactical survival rucksack on back (-X, left side x=9..18, y=15..33)
        c.fill_rect(9, 16, 8, 16, DARK_WOOD)
        c.fill_rect(10, 17, 6, 14, WOOD)
        # Rolled olive sleeping mat strapped on top/back of pack
        c.fill_rect(7, 18, 3, 12, DARK_OLIVE)
        c.line(8, 18, 8, 29, OLIVE)
        # Side pouches & leather straps with brass buckles
        c.fill_rect(11, 14, 5, 2, DARK_OLIVE)
        c.fill_rect(11, 32, 5, 2, DARK_OLIVE)
        c.line(13, 16, 13, 31, DARK_BLACK)
        c.set(13, 20, ROAD_LINE_LIGHT)
        c.set(13, 27, ROAD_LINE_LIGHT)

        # 2. Broad hooded parka shoulders (x=15..28, y=12..36)
        fill_poly_circle_shaded(c, 21 + stance_lean, 24, 6.5, 10.5, OLIVE, (-0.3, -0.6))
        # Shoulder seam & chest rig webbing
        c.line(19 + stance_lean, 15, 24 + stance_lean, 17, DARK_OLIVE)
        c.line(19 + stance_lean, 33, 24 + stance_lean, 31, DARK_OLIVE)
        c.line(17 + stance_lean, 18, 25 + stance_lean, 19, DARK_WOOD)
        c.line(17 + stance_lean, 30, 25 + stance_lean, 29, DARK_WOOD)
        # Ammo pouch on rig
        c.fill_rect(23 + stance_lean, 19, 3, 3, DARK_WOOD)
        c.fill_rect(23 + stance_lean, 26, 3, 3, DARK_WOOD)

        # 3. Hood collar ring & survivor head (center x=22, y=24)
        c.circle(21 + stance_lean, 24, 6, DARK_OLIVE, fill=True)
        fill_poly_circle_shaded(c, 22 + stance_lean, 24, 5.0, 5.0, (56, 64, 45, 255), (-0.4, -0.5))
        # Face / visor / respirator profile facing +X (right)
        c.fill_rect(25 + stance_lean, 21, 3, 6, SKIN_SHADOW)
        c.fill_rect(26 + stance_lean, 22, 2, 4, SKIN)
        # Dark respirator mask across lower nose/mouth + goggles glint
        c.fill_rect(26 + stance_lean, 23, 3, 2, STEEL_DARK)
        c.set(27 + stance_lean, 21, GLASS_LIGHT)
        c.set(27 + stance_lean, 26, GLASS_LIGHT)

    # 1. player_unarmed.png (48x48)
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c)
    thick_line(c, 23, 15, 32, 19, 2, OLIVE, LIGHT_OLIVE)
    thick_line(c, 23, 33, 32, 29, 2, DARK_OLIVE, OLIVE)
    # Fingerless tactical gloves
    c.circle(33, 19, 2, DARK_WOOD, fill=True)
    c.set(34, 19, SKIN)
    c.circle(33, 29, 2, DARK_WOOD, fill=True)
    c.set(34, 29, SKIN)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_unarmed.png"))

    # 2. player_melee.png (48x48) - gripping steel crowbar
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c, stance_lean=1)
    thick_line(c, 23, 15, 31, 20, 2, OLIVE, LIGHT_OLIVE)
    thick_line(c, 23, 33, 31, 27, 2, DARK_OLIVE, OLIVE)
    c.circle(32, 21, 2, SKIN_SHADOW, fill=True)
    c.circle(32, 26, 2, SKIN_SHADOW, fill=True)
    # Detailed crowbar held ready diagonally forward
    c.line(29, 28, 42, 16, STEEL_DARK)
    c.line(29, 27, 42, 15, RUST)
    c.line(30, 27, 36, 21, BRIGHT_RUST)
    # Curved steel pry-claw at tip
    c.line(41, 16, 44, 15, STEEL_LIGHT)
    c.line(44, 15, 43, 12, STEEL_LIGHT)
    c.set(42, 12, WHITE)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_melee.png"))

    # 3. player_axe.png (48x48) - heavy fireman/wood axe
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c, stance_lean=1)
    thick_line(c, 23, 15, 32, 21, 2, OLIVE, LIGHT_OLIVE)
    thick_line(c, 23, 33, 29, 27, 2, DARK_OLIVE, OLIVE)
    c.circle(32, 21, 2, SKIN, fill=True)
    c.circle(29, 27, 2, SKIN_SHADOW, fill=True)
    # Wooden haft
    c.line(26, 29, 41, 17, DARK_WOOD)
    c.line(26, 28, 41, 16, LIGHT_WOOD)
    # Heavy crimson & steel axe blade
    c.fill_rect(38, 14, 5, 6, RUST)
    c.line(43, 13, 44, 20, STEEL_LIGHT)
    c.line(42, 14, 43, 19, WHITE)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_axe.png"))

    # 4. player_pistol.png (48x48) - two-handed Weaver tactical pistol stance
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c)
    thick_line(c, 23, 16, 32, 22, 2, OLIVE, LIGHT_OLIVE)
    thick_line(c, 23, 32, 32, 25, 2, DARK_OLIVE, OLIVE)
    c.fill_rect(31, 22, 4, 4, SKIN)
    # Detailed semi-auto pistol
    c.fill_rect(35, 22, 9, 3, STEEL_DARK)
    c.line(35, 22, 43, 22, STEEL_LIGHT)
    c.set(36, 22, WHITE)     # rear sight
    c.set(43, 22, FIRE_ORANGE) # tritium front sight
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_pistol.png"))

    # 5. player_shotgun.png (48x48) - pump-action combat shotgun
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c, stance_lean=1)
    thick_line(c, 23, 15, 35, 22, 2, OLIVE, LIGHT_OLIVE)  # left hand on pump
    thick_line(c, 23, 33, 28, 26, 2, DARK_OLIVE, OLIVE)   # right hand on grip
    # Wood stock tucked into shoulder
    c.fill_rect(22, 24, 6, 3, DARK_WOOD)
    # Receiver
    c.fill_rect(28, 23, 6, 3, STEEL_DARK)
    c.line(28, 23, 33, 23, STEEL_MED)
    # Ribbed wooden pump forend
    c.fill_rect(34, 23, 6, 3, WOOD)
    c.line(34, 25, 39, 25, DARK_WOOD)
    # Long twin barrel + mag tube
    c.fill_rect(40, 23, 6, 2, STEEL_LIGHT)
    c.line(40, 25, 45, 25, STEEL_DARK)
    c.circle(36, 22, 2, SKIN, fill=True)
    c.circle(29, 26, 2, SKIN_SHADOW, fill=True)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_shotgun.png"))

    # 6. player_rifle.png (48x48) - assault carbine with curved mag
    c = Canvas(48, 48, CLEAR)
    draw_survivor_torso_and_head(c, stance_lean=1)
    thick_line(c, 23, 15, 35, 22, 2, OLIVE, LIGHT_OLIVE)
    thick_line(c, 23, 33, 28, 26, 2, DARK_OLIVE, OLIVE)
    # Stock + dust cover receiver
    c.fill_rect(22, 24, 5, 3, DARK_WOOD)
    c.fill_rect(27, 23, 7, 3, STEEL_DARK)
    c.line(28, 23, 33, 23, STEEL_LIGHT)
    # Curved magazine jutting slightly to side
    c.line(32, 26, 34, 29, RUST)
    c.line(33, 26, 35, 29, DARK_RUST)
    # Wooden handguard + gas tube + muzzle brake
    c.fill_rect(34, 23, 5, 3, WOOD)
    c.line(39, 24, 46, 24, STEEL_LIGHT)
    c.fill_rect(44, 23, 2, 3, STEEL_DARK)
    c.circle(35, 22, 2, SKIN, fill=True)
    c.circle(28, 26, 2, SKIN_SHADOW, fill=True)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "player_rifle.png"))

    # 7. zombie_walker.png (48x48) - shambling tattered corpse
    c = Canvas(48, 48, CLEAR)
    # Asymmetric hunched shoulders in torn bloodied coat
    fill_poly_circle_shaded(c, 20, 24, 6.0, 10.0, DARK_CONCRETE, (-0.4, -0.4))
    # Torn cloth tatters & exposed crimson wound on back/shoulder
    c.fill_rect(16, 17, 5, 4, BLOOD_DRIED)
    c.fill_rect(17, 18, 3, 2, BLOOD_CRITICAL)
    c.line(15, 28, 22, 30, DEEP_CONCRETE)
    # Asymmetric outstretched shambling arms (+X)
    thick_line(c, 22, 15, 36, 18, 2, DARK_CONCRETE, CONCRETE)
    thick_line(c, 21, 33, 34, 30, 2, DEEP_CONCRETE, DARK_CONCRETE)
    # Necrotic hands & bloodied fingers
    c.circle(37, 18, 2, INFECTED_SKIN, fill=True)
    c.set(39, 17, BLOOD_CRITICAL)
    c.set(39, 19, BLOOD_DRIED)
    c.circle(35, 30, 2, INFECTED_SKIN, fill=True)
    c.set(37, 30, BLOOD_CRITICAL)
    # Mottled decaying head tilted slightly
    fill_poly_circle_shaded(c, 22, 24, 5.0, 4.8, INFECTED_SKIN, (-0.3, -0.5))
    c.fill_rect(19, 21, 3, 3, INFECTED_DARK)  # patchy hair/rot
    c.set(25, 22, DARK_BLACK)                 # hollow eye
    c.set(25, 26, DARK_BLACK)
    c.set(26, 24, BLOOD_CRITICAL)             # bloody mouth
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "zombie_walker.png"))

    # 8. zombie_sprinter.png (48x48) - feral crimson-jawed runner
    c = Canvas(48, 48, CLEAR)
    fill_poly_circle_shaded(c, 18, 24, 6.5, 8.2, (48, 36, 34, 255), (-0.4, -0.4))
    # Spine ridge & blood splatter across upper back
    c.line(13, 24, 21, 24, BLOOD_DRIED)
    c.fill_rect(20, 20, 5, 8, BLOOD_DRIED)
    # Long feral lunging arms reaching wide and forward
    thick_line(c, 20, 15, 39, 16, 2, (58, 42, 38, 255), RUST)
    thick_line(c, 20, 33, 39, 32, 2, (45, 32, 30, 255), DARK_RUST)
    # Razor claws
    for cy_off in (16, 32):
        c.circle(39, cy_off, 2, INFECTED_SKIN, fill=True)
        c.line(40, cy_off - 1, 43, cy_off - 2, BLOOD_FRESH)
        c.line(40, cy_off + 1, 43, cy_off + 2, BLOOD_CRITICAL)
    # Gaunt feral head thrust forward
    fill_poly_circle_shaded(c, 23, 24, 4.6, 4.2, INFECTED_SKIN, (-0.3, -0.4))
    c.set(26, 22, BLOOD_FRESH)  # glowing red feral eyes
    c.set(26, 26, BLOOD_FRESH)
    c.fill_rect(25, 23, 3, 2, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "zombie_sprinter.png"))

    # 9. zombie_hazmat.png (48x48) - bulky armored CBRN responder
    c = Canvas(48, 48, CLEAR)
    # Twin steel SCBA oxygen tanks on back (x=7..15, y=15..33)
    c.fill_rect(8, 16, 7, 7, STEEL_DARK)
    c.fill_rect(9, 17, 5, 5, STEEL_LIGHT)
    c.fill_rect(8, 25, 7, 7, STEEL_DARK)
    c.fill_rect(9, 26, 5, 5, STEEL_LIGHT)
    # Black corrugated breather hose curving to helmet
    c.line(14, 19, 20, 20, DARK_BLACK)
    # Heavy padded yellow CBRN suit torso with hazard stripes
    fill_poly_circle_shaded(c, 21, 24, 7.2, 11.5, HAZMAT_YELLOW, (-0.4, -0.5))
    c.line(18, 14, 24, 15, DARK_BLACK)
    c.line(18, 34, 24, 33, DARK_BLACK)
    # Blood smear on torn chest seam
    c.fill_rect(23, 25, 4, 4, BLOOD_DRIED)
    # Heavy reaching hazmat sleeves + thick rubber gauntlets
    thick_line(c, 23, 14, 36, 18, 3, HAZMAT_YELLOW, HAZMAT_LIGHT)
    thick_line(c, 23, 34, 36, 30, 3, HAZMAT_DARK, HAZMAT_YELLOW)
    c.circle(37, 18, 3, STEEL_DARK, fill=True)
    c.circle(37, 30, 3, STEEL_DARK, fill=True)
    c.set(39, 18, BLOOD_CRITICAL)
    # Domed CBRN hood + cracked cyan faceplate with blood inside
    fill_poly_circle_shaded(c, 23, 24, 6.0, 5.8, HAZMAT_LIGHT, (-0.4, -0.5))
    c.fill_rect(26, 20, 4, 8, GLASS_DARK)
    c.fill_rect(27, 21, 2, 6, GLASS_CYAN)
    c.set(27, 22, WHITE)
    c.fill_rect(27, 24, 2, 2, BLOOD_CRITICAL)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "zombie_hazmat.png"))

    # 10. Fallen Zombie Corpses (48x48) - persistent ground bodies!
    def make_corpse(filename, suit_col, limb_col, head_col, extra_tank=False):
        cc = Canvas(48, 48, CLEAR)
        # Irregular dark blood pool beneath torso
        cc.ellipse(23, 25, 14, 9, with_alpha(BLOOD_DRIED, 215), fill=True)
        cc.ellipse(25, 24, 9, 6, with_alpha(BLOOD_CRITICAL, 225), fill=True)
        # Sprawled legs (-X)
        thick_line(cc, 19, 22, 9, 18, 2, DARK_CONCRETE)
        thick_line(cc, 19, 27, 10, 31, 2, DEEP_CONCRETE)
        # Torso
        fill_poly_circle_shaded(cc, 24, 24, 7.5, 5.2, suit_col, (-0.3, -0.5))
        if extra_tank:
            cc.fill_rect(20, 21, 6, 6, STEEL_MED)
        # Sprawled arms (+X)
        thick_line(cc, 28, 20, 38, 15, 2, limb_col)
        thick_line(cc, 28, 28, 37, 33, 2, limb_col)
        # Head slumped forward
        cc.circle(33, 24, 4, head_col, fill=True)
        cc.fill_rect(24, 23, 5, 3, BLOOD_DRIED)
        cc.outline_solid()
        save_png(cc, os.path.join(entities_dir, filename))

    make_corpse("corpse_walker.png", DARK_CONCRETE, CONCRETE, INFECTED_SKIN)
    make_corpse("corpse_sprinter.png", (52, 36, 34, 255), DARK_RUST, INFECTED_SKIN)
    make_corpse("corpse_hazmat.png", HAZMAT_DARK, HAZMAT_YELLOW, HAZMAT_LIGHT, extra_tank=True)

    # 11. Soft radial contact shadow (64x64)
    c = Canvas(64, 64, CLEAR)
    for y in range(64):
        for x in range(64):
            nx = (x - 31.5) / 26.0
            ny = (y - 31.5) / 18.0
            d = math.sqrt(nx * nx + ny * ny)
            if d < 1.0:
                alpha = int(135 * ((1.0 - d) ** 1.85))
                c.set(x, y, (8, 10, 12, alpha))
    save_png(c, os.path.join(entities_dir, "fx_shadow_soft.png"))

    # 12. Dynamic crescent melee slash arc (48x48, facing +X)
    c = Canvas(48, 48, CLEAR)
    for y in range(48):
        for x in range(48):
            dx = x - 12.0
            dy = y - 24.0
            r = math.hypot(dx, dy)
            ang = math.degrees(math.atan2(dy, dx))
            if abs(ang) <= 56.0 and 16.0 <= r <= 31.0:
                ang_fade = 1.0 - (abs(ang) / 56.0) ** 1.6
                # Sharp outer leading edge at r=29..31, soft trailing wake r=16..28
                if r >= 28.0:
                    edge_t = 1.0 - (r - 28.0) / 3.2
                    alpha = int(245 * ang_fade * max(0.0, edge_t))
                    c.set(x, y, (245, 248, 255, alpha))
                else:
                    wake_t = (r - 16.0) / 12.0
                    alpha = int(165 * ang_fade * (wake_t ** 1.7))
                    col = lerp(STEEL_LIGHT, WHITE, wake_t)
                    c.set(x, y, with_alpha(col, alpha))
    save_png(c, os.path.join(entities_dir, "fx_slash_arc.png"))

    # 13. Upgraded Muzzle Flash (32x32)
    c = Canvas(32, 32, CLEAR)
    for y in range(32):
        for x in range(32):
            dx = x - 5.0
            dy = y - 16.0
            if dx < -3:
                continue
            r = math.hypot(dx * 0.65, dy * 1.25)
            ang = math.atan2(dy, max(0.5, dx))
            spikes = 0.72 + 0.28 * math.cos(ang * 6.0)
            max_r = 14.0 * spikes
            if r < max_r:
                t = 1.0 - r / max_r
                if t > 0.68:
                    col = WHITE
                elif t > 0.38:
                    col = FIRE_YELLOW
                else:
                    col = FIRE_ORANGE
                c.set(x, y, with_alpha(col, int(255 * (t ** 0.8))))
    save_png(c, os.path.join(entities_dir, "fx_muzzle_flash.png"))

    # 14. Upgraded Ballistic Tracer Bullet (24x8)
    c = Canvas(24, 8, CLEAR)
    for x in range(2, 23):
        t = (x - 2) / 20.0
        col = WHITE if t > 0.78 else (FIRE_YELLOW if t > 0.45 else FIRE_ORANGE)
        alpha = int(255 * (t ** 1.3))
        c.set(x, 3, with_alpha(col, alpha))
        c.set(x, 4, with_alpha(col, alpha))
        if t > 0.55:
            c.set(x, 2, with_alpha(FIRE_AMBER, int(alpha * 0.45)))
            c.set(x, 5, with_alpha(FIRE_AMBER, int(alpha * 0.45)))
    save_png(c, os.path.join(entities_dir, "fx_bullet.png"))

    # 15. Shell casings & Spark & Volumetric Light Halo
    c = Canvas(12, 12, CLEAR)
    c.fill_rect(3, 5, 6, 3, ROAD_LINE)
    c.line(3, 5, 8, 5, ROAD_LINE_LIGHT)
    c.set(3, 6, DARK_WOOD)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "fx_shell_brass.png"))

    c = Canvas(12, 12, CLEAR)
    c.fill_rect(3, 5, 4, 3, BLOOD_CRITICAL)
    c.fill_rect(7, 5, 2, 3, ROAD_LINE_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(entities_dir, "fx_shell_red.png"))

    c = Canvas(16, 16, CLEAR)
    c.line(2, 8, 13, 8, FIRE_YELLOW)
    c.line(8, 2, 8, 13, FIRE_YELLOW)
    c.line(4, 4, 12, 12, FIRE_ORANGE)
    c.line(4, 12, 12, 4, FIRE_ORANGE)
    c.fill_rect(7, 7, 3, 3, WHITE)
    save_png(c, os.path.join(entities_dir, "fx_spark.png"))

    c = Canvas(64, 64, CLEAR)
    for y in range(64):
        for x in range(64):
            d = math.hypot(x - 31.5, y - 31.5) / 31.0
            if d < 1.0:
                a = int(95 * ((1.0 - d) ** 2.4))
                c.set(x, y, (255, 236, 190, a))
    save_png(c, os.path.join(entities_dir, "fx_light_halo.png"))

    # 16. Directional Blood Spray Decal (32x32, sprays toward +X)
    c = Canvas(32, 32, CLEAR)
    rng = random.Random(901)
    for _ in range(28):
        dist = rng.uniform(3.0, 23.0)
        ang = rng.gauss(0.0, 0.36)
        bx = int(5 + math.cos(ang) * dist)
        by = int(16 + math.sin(ang) * dist)
        rad = 2 if dist < 12 else 1
        col = BLOOD_CRITICAL if rng.random() < 0.55 else BLOOD_DRIED
        c.circle(bx, by, rad, with_alpha(col, 225), fill=True)
    save_png(c, os.path.join(entities_dir, "decal_blood_3.png"))


def gen_upgraded_tiles_and_props(tiles_dir, world_dir):
    print("Generating Seamless Tile Variants, 2.5D Walls & Interior/Street Decor...")
    os.makedirs(tiles_dir, exist_ok=True)
    os.makedirs(world_dir, exist_ok=True)
    rng = random.Random(4042)

    # --- SEAMLESS GRASS VARIANTS (4 variants) ---
    for idx, fname in enumerate(["tile_grass.png", "tile_grass_2.png", "tile_grass_3.png", "tile_grass_flowers.png"]):
        c = Canvas(32, 32, OLIVE)
        # Subtle organic soil/moss patches (wrapped modulo 32 so edges match seamlessly!)
        for _ in range(18):
            px, py = rng.randrange(32), rng.randrange(32)
            col = DARK_OLIVE if rng.random() < 0.6 else DRY_GRASS
            for dy in range(-2, 3):
                for dx in range(-2, 3):
                    if dx * dx + dy * dy <= 4 and rng.random() < 0.7:
                        c.set((px + dx) % 32, (py + dy) % 32, col)
        # Fine pixel blades
        for _ in range(26):
            bx, by = rng.randrange(32), rng.randrange(32)
            bcol = LIGHT_OLIVE if rng.random() < 0.5 else DRY_GRASS_LIGHT
            c.set(bx, by, bcol)
            c.set(bx, (by - 1) % 32, bcol)
            c.set(bx, (by + 1) % 32, NEEDLE_DARK)
        if idx == 2:
            # Tiny grey field stones
            for sx, sy in [(9, 14), (23, 24)]:
                c.fill_rect(sx, sy, 2, 2, CONCRETE)
                c.set(sx, sy, LIGHT_CONCRETE)
        elif idx == 3:
            # Pale wild chamomile / dry dandelions
            for fx, fy in [(7, 9), (19, 15), (25, 26), (12, 24)]:
                c.set(fx, fy, DIRTY_WHITE)
                c.set((fx + 1) % 32, fy, ROAD_LINE_LIGHT)
        save_png(c, os.path.join(tiles_dir, fname))

    # --- SEAMLESS ASPHALT VARIANTS & CROSSWALK ---
    for idx, fname in enumerate(["tile_asphalt.png", "tile_asphalt_2.png", "tile_asphalt_cracked.png"]):
        c = Canvas(32, 32, WET_ASPHALT)
        for y in range(32):
            for x in range(32):
                v = rng.uniform(0.93, 1.07)
                c.set(x, y, shade(WET_ASPHALT, v))
                if rng.random() < 0.06:
                    c.set(x, y, LIGHT_ASPHALT)
        if idx == 1:
            # Subtle dark oil sheen puddle
            c.ellipse(16, 17, 6, 4, ASPHALT_CRACK, fill=True)
            c.ellipse(15, 16, 3, 2, (20, 23, 27, 255), fill=True)
        elif idx == 2:
            # Branched tar crack inside tile interior (staying off 0/31 borders for clean tiling)
            c.line(6, 7, 15, 16, ASPHALT_CRACK)
            c.line(15, 16, 25, 23, ASPHALT_CRACK)
            c.line(15, 16, 11, 25, ASPHALT_CRACK)
            c.line(7, 7, 16, 15, LIGHT_ASPHALT)
        save_png(c, os.path.join(tiles_dir, fname))

    # Crosswalk tile
    c = Canvas(32, 32, WET_ASPHALT)
    for y in range(32):
        for x in range(32):
            c.set(x, y, shade(WET_ASPHALT, rng.uniform(0.94, 1.06)))
    c.fill_rect(4, 6, 24, 8, DIRTY_WHITE_SHADOW)
    c.fill_rect(5, 7, 22, 6, DIRTY_WHITE)
    c.fill_rect(4, 19, 24, 8, DIRTY_WHITE_SHADOW)
    c.fill_rect(5, 20, 22, 6, DIRTY_WHITE)
    # Scuff wear marks on stripes
    for _ in range(28):
        c.set(rng.randint(4, 27), rng.randint(6, 27), WET_ASPHALT)
    save_png(c, os.path.join(tiles_dir, "tile_road_crosswalk.png"))

    # Cracked sidewalk variant
    c = Canvas(32, 32, CONCRETE)
    for y in range(32):
        for x in range(32):
            c.set(x, y, shade(CONCRETE, rng.uniform(0.95, 1.05)))
    c.stroke_rect(0, 0, 32, 32, DARK_CONCRETE)
    c.line(1, 1, 30, 1, LIGHT_CONCRETE)
    c.line(16, 0, 16, 31, DARK_CONCRETE)
    # Moss creeping in slab joint + crack
    c.line(16, 8, 22, 16, DARK_CONCRETE)
    for my in range(10, 22, 2):
        c.set(16, my, DARK_OLIVE)
        c.set(15, my + 1, OLIVE)
    save_png(c, os.path.join(tiles_dir, "tile_sidewalk_cracked.png"))

    # Dirt variant 2
    c = Canvas(32, 32, DARK_WOOD)
    for y in range(32):
        for x in range(32):
            c.set(x, y, shade((88, 68, 48, 255), rng.uniform(0.90, 1.10)))
    for px, py in [(8, 10), (21, 18), (14, 25)]:
        c.fill_rect(px, py, 2, 2, CONCRETE)
    save_png(c, os.path.join(tiles_dir, "tile_dirt_2.png"))

    # --- UPGRADED 2.5D BEVELED WALLS (Top parapet + textured face + dark base AO) ---
    # 1. wall_brick.png
    c = Canvas(32, 32, DEEP_CONCRETE)
    # Top concrete parapet cap (y=0..6) giving 2.5D roof-edge thickness!
    c.fill_rect(0, 0, 32, 2, LIGHT_CONCRETE)
    c.fill_rect(0, 2, 32, 4, CONCRETE)
    c.line(0, 6, 31, 6, OUTLINE)
    # Brick courses (y=7..28)
    course_h = 5
    for row_idx, y0 in enumerate(range(7, 29, course_h)):
        offset = 8 if (row_idx % 2 == 1) else 0
        for bx in range(-8, 32, 16):
            x_start = bx + offset
            for px in range(max(0, x_start + 1), min(32, x_start + 15)):
                for py in range(y0 + 1, min(29, y0 + course_h)):
                    base_b = RUST if (bx + row_idx * 7) % 3 != 0 else DARK_RUST
                    if py == y0 + 1:
                        base_b = shade(base_b, 1.18)
                    elif py == y0 + course_h - 1:
                        base_b = shade(base_b, 0.82)
                    c.set(px, py, shade(base_b, rng.uniform(0.95, 1.05)))
    # Bottom ambient occlusion plinth (y=29..31)
    c.fill_rect(0, 29, 32, 2, DARK_CONCRETE)
    c.fill_rect(0, 31, 32, 1, OUTLINE)
    save_png(c, os.path.join(tiles_dir, "wall_brick.png"))

    # 2. wall_concrete.png
    c = Canvas(32, 32, CONCRETE)
    c.fill_rect(0, 0, 32, 2, DIRTY_WHITE_SHADOW)
    c.fill_rect(0, 2, 32, 4, LIGHT_CONCRETE)
    c.line(0, 6, 31, 6, DARK_BLACK)
    for y in range(7, 29):
        for x in range(32):
            v = rng.uniform(0.94, 1.06)
            col = shade(CONCRETE if y < 22 else DARK_CONCRETE, v)
            c.set(x, y, col)
    c.line(0, 17, 31, 17, DEEP_CONCRETE)
    c.line(15, 7, 15, 17, DEEP_CONCRETE)
    # Formwork tie holes & rust drip
    for hx in (7, 23):
        c.set(hx, 11, DARK_BLACK)
        c.line(hx, 12, hx, 15, DARK_RUST)
    c.fill_rect(0, 29, 32, 2, DEEP_CONCRETE)
    c.fill_rect(0, 31, 32, 1, OUTLINE)
    save_png(c, os.path.join(tiles_dir, "wall_concrete.png"))

    # 3. wall_wood.png
    c = Canvas(32, 32, DARK_WOOD)
    c.fill_rect(0, 0, 32, 2, LIGHT_WOOD)
    c.fill_rect(0, 2, 32, 4, WOOD)
    c.line(0, 6, 31, 6, OUTLINE)
    for row_y in range(7, 29, 6):
        for y in range(row_y, min(29, row_y + 5)):
            tone = LIGHT_WOOD if y == row_y else (DARK_WOOD if y == row_y + 4 else WOOD)
            for x in range(32):
                c.set(x, y, shade(tone, rng.uniform(0.94, 1.06)))
        c.line(0, min(28, row_y + 5), 31, min(28, row_y + 5), OUTLINE)
    c.fill_rect(0, 29, 32, 3, OUTLINE)
    save_png(c, os.path.join(tiles_dir, "wall_wood.png"))

    # --- NEW WORLD PROPS & INTERIOR DECOR ---
    # 1. prop_table_wood.png (32x32) - dining/study table with map & tin mug
    c = Canvas(32, 32, CLEAR)
    c.fill_rect(4, 6, 24, 20, DARK_WOOD)
    c.fill_rect(5, 7, 22, 18, WOOD)
    c.line(5, 7, 26, 7, LIGHT_WOOD)
    for lx in range(7, 25, 4):
        c.line(lx, 8, lx, 23, shade(WOOD, 0.92))
    # Scattered map sheet & mug on tabletop
    c.fill_rect(9, 11, 8, 6, DIRTY_WHITE)
    c.line(10, 13, 15, 13, DARK_CONCRETE)
    c.line(10, 15, 14, 15, RUST)
    c.circle(22, 16, 2, STEEL_LIGHT, fill=True)
    c.set(22, 16, DARK_WOOD)
    c.outline_solid()
    save_png(c, os.path.join(world_dir, "prop_table_wood.png"))

    # 2. prop_chair.png (32x32)
    c = Canvas(32, 32, CLEAR)
    c.fill_rect(10, 10, 12, 12, WOOD)
    c.stroke_rect(10, 10, 12, 12, DARK_WOOD)
    c.fill_rect(10, 8, 12, 3, LIGHT_WOOD)  # backrest
    c.outline_solid()
    save_png(c, os.path.join(world_dir, "prop_chair.png"))

    # 3. prop_sandbags.png (32x32) - military checkpoint sandbag wall
    c = Canvas(32, 32, CLEAR)
    bags = [(8, 12), (18, 12), (13, 17), (7, 21), (19, 21)]
    for bx, by in bags:
        c.ellipse(bx + 3, by + 2, 6, 3, (132, 120, 88, 255), fill=True)
        c.ellipse(bx + 3, by + 2, 6, 3, DARK_WOOD, fill=False)
        c.line(bx, by + 1, bx + 5, by + 1, (156, 144, 108, 255))
    c.outline_solid()
    save_png(c, os.path.join(world_dir, "prop_sandbags.png"))

    # 4. prop_barrel_rust.png (32x32) - industrial steel drum
    c = Canvas(32, 32, CLEAR)
    fill_poly_circle_shaded(c, 16, 16, 9, 9, RUST, (-0.4, -0.5))
    c.circle(16, 16, 7, DARK_RUST, fill=False)
    c.circle(16, 16, 5, STEEL_DARK, fill=True)
    c.circle(14, 14, 1, DARK_BLACK, fill=True)
    c.set(18, 17, ROAD_LINE)
    c.outline_solid()
    save_png(c, os.path.join(world_dir, "prop_barrel_rust.png"))

    # 5. prop_bush.png (32x32) - overgrown thorny shrub
    c = Canvas(32, 32, CLEAR)
    blobs = [(12, 17, 6), (20, 17, 6), (16, 12, 6), (16, 19, 7)]
    for bx, by, br in blobs:
        fill_poly_circle_shaded(c, bx, by, br, br, DARK_OLIVE, (-0.4, -0.5))
    for _ in range(22):
        px, py = rng.randint(8, 24), rng.randint(8, 24)
        if c.get(px, py)[3] > 0:
            c.set(px, py, LIGHT_OLIVE if rng.random() < 0.6 else DRY_GRASS_LIGHT)
    c.outline_solid()
    save_png(c, os.path.join(world_dir, "prop_bush.png"))

    # 6. decal_rug.png (64x48) - faded Eastern European woven carpet
    c = Canvas(64, 48, CLEAR)
    c.fill_rect(2, 2, 60, 44, (98, 42, 36, 235))
    c.stroke_rect(2, 2, 60, 44, DARK_WOOD)
    c.stroke_rect(5, 5, 54, 38, ROAD_LINE_DARK)
    c.stroke_rect(8, 8, 48, 32, DARK_OLIVE)
    # Central geometric medallion
    c.ellipse(32, 24, 12, 8, ROAD_LINE_DARK, fill=False)
    c.ellipse(32, 24, 7, 4, (68, 28, 25, 235), fill=True)
    # Fringe on left & right ends
    for fy in range(3, 45, 2):
        c.set(0, fy, DIRTY_WHITE_SHADOW)
        c.set(1, fy, DIRTY_WHITE_SHADOW)
        c.set(62, fy, DIRTY_WHITE_SHADOW)
        c.set(63, fy, DIRTY_WHITE_SHADOW)
    # Subtle wear/dust
    for _ in range(90):
        rx, ry = rng.randint(4, 59), rng.randint(4, 43)
        c.set(rx, ry, shade(c.get(rx, ry), rng.uniform(0.85, 1.08)))
    save_png(c, os.path.join(world_dir, "decal_rug.png"))

    # 7. decal_trash.png (32x32) - scattered newspapers, tin cans & debris
    c = Canvas(32, 32, CLEAR)
    # Crumpled newspaper pages
    c.fill_rect(7, 12, 7, 5, with_alpha(DIRTY_WHITE_SHADOW, 215))
    c.line(8, 14, 12, 14, DARK_CONCRETE)
    c.fill_rect(19, 18, 6, 5, with_alpha(DIRTY_WHITE, 200))
    c.line(20, 20, 23, 20, DARK_CONCRETE)
    # Crushed tin can & twigs
    c.fill_rect(14, 21, 3, 2, RUST)
    c.set(16, 21, STEEL_LIGHT)
    c.line(11, 8, 17, 10, DARK_WOOD)
    save_png(c, os.path.join(world_dir, "decal_trash.png"))


def main():
    base_dir = os.path.normpath("e:/OurGame/Assets/Resources/Sprites")
    gen_upgraded_entities(os.path.join(base_dir, "Entities"))
    gen_upgraded_tiles_and_props(os.path.join(base_dir, "Tiles"), os.path.join(base_dir, "World"))
    print("Visual Overhaul Sprites & Tiles generated successfully!")


if __name__ == "__main__":
    main()
