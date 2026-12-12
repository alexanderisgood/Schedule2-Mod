#!/usr/bin/env python3
"""
Pure-Python RGBA PNG generator for Schedule 2.
Uses only the Python standard library.
Generates crisp, point-filtered parody labels, signs, eye chart, and palette swatches
matching docs/ART_STYLE_GUIDE.md.
"""

import os
import struct
import zlib

WIDTH = 256
HEIGHT = 256

# Core palette hex codes from docs/ART_STYLE_GUIDE.md
PALETTE = {
    "codeine_purple": (0x6B, 0x29, 0x85, 255),
    "codeine_dark": (0x45, 0x16, 0x57, 255),
    "percs_orange": (0xD9, 0x5C, 0x14, 255),
    "percs_orange_dark": (0x9E, 0x3D, 0x09, 255),
    "perc_blue": (0x73, 0xB8, 0xEB, 255),
    "perc_blue_dark": (0x41, 0x7E, 0xB3, 255),
    "morphine_glass": (0xC2, 0xE0, 0xEB, 255),
    "medical_red": (0xDB, 0x2E, 0x2E, 255),
    "medical_red_dark": (0x99, 0x1B, 0x1B, 255),
    "medical_blue": (0x24, 0x5C, 0xA8, 255),
    "heroin_wax": (0xDB, 0xD1, 0xB8, 255),
    "heroin_wax_crease": (0xBF, 0xB0, 0x92, 255),
    "heroin_brick": (0x9E, 0x70, 0x47, 255),
    "heroin_tape": (0xE0, 0xD1, 0xA8, 255),
    "fent_yellow": (0xF2, 0xC7, 0x1F, 255),
    "hazard_black": (0x1C, 0x1E, 0x21, 255),
    "vinyl_teal": (0x24, 0x70, 0x7A, 255),
    "steel_grey": (0x94, 0x9E, 0xA8, 255),
    "steel_dark": (0x54, 0x5C, 0x66, 255),
    "off_white": (0xF2, 0xEF, 0xE6, 255),
    "pure_white": (0xFA, 0xFA, 0xF7, 255),
    "ink_black": (0x1E, 0x20, 0x24, 255),
    "wood_brown": (0x78, 0x4D, 0x2B, 255),
    "amber_glass": (0x7A, 0x3E, 0x16, 255),
    "brass_gold": (0xD4, 0xA6, 0x2A, 255),
}

# Crisp 5x7 bitmap font (5 columns wide, 7 rows tall; each row is 5-bit mask MSB left)
FONT_5X7 = {
    "A": [0b01110, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001],
    "B": [0b11110, 0b10001, 0b10001, 0b11110, 0b10001, 0b10001, 0b11110],
    "C": [0b01111, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b01111],
    "D": [0b11110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b11110],
    "E": [0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b11111],
    "F": [0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b10000],
    "G": [0b01111, 0b10000, 0b10000, 0b10111, 0b10001, 0b10001, 0b01110],
    "H": [0b10001, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001],
    "I": [0b01110, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110],
    "J": [0b00111, 0b00010, 0b00010, 0b00010, 0b10010, 0b10010, 0b01100],
    "K": [0b10001, 0b10010, 0b10100, 0b11000, 0b10100, 0b10010, 0b10001],
    "L": [0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b11111],
    "M": [0b10001, 0b11011, 0b10101, 0b10101, 0b10001, 0b10001, 0b10001],
    "N": [0b10001, 0b11001, 0b10101, 0b10011, 0b10001, 0b10001, 0b10001],
    "O": [0b01110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110],
    "P": [0b11110, 0b10001, 0b10001, 0b11110, 0b10000, 0b10000, 0b10000],
    "Q": [0b01110, 0b10001, 0b10001, 0b10001, 0b10101, 0b10010, 0b01101],
    "R": [0b11110, 0b10001, 0b10001, 0b11110, 0b10100, 0b10010, 0b10001],
    "S": [0b01111, 0b10000, 0b10000, 0b01110, 0b00001, 0b00001, 0b11110],
    "T": [0b11111, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100],
    "U": [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110],
    "V": [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01010, 0b00100],
    "W": [0b10001, 0b10001, 0b10001, 0b10101, 0b10101, 0b11011, 0b10001],
    "X": [0b10001, 0b10001, 0b01010, 0b00100, 0b01010, 0b10001, 0b10001],
    "Y": [0b10001, 0b10001, 0b01010, 0b00100, 0b00100, 0b00100, 0b00100],
    "Z": [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b10000, 0b11111],
    "0": [0b01110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110],
    "1": [0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110],
    "2": [0b01110, 0b10001, 0b00001, 0b00110, 0b01000, 0b10000, 0b11111],
    "3": [0b11110, 0b00001, 0b00001, 0b01110, 0b00001, 0b00001, 0b11110],
    "4": [0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010],
    "5": [0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110],
    "6": [0b01110, 0b10000, 0b10000, 0b11110, 0b10001, 0b10001, 0b01110],
    "7": [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b01000, 0b01000],
    "8": [0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110],
    "9": [0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00001, 0b01110],
    "-": [0b00000, 0b00000, 0b00000, 0b11111, 0b00000, 0b00000, 0b00000],
    "/": [0b00001, 0b00010, 0b00010, 0b00100, 0b01000, 0b01000, 0b10000],
    ".": [0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b01100, 0b01100],
    ":": [0b00000, 0b01100, 0b01100, 0b00000, 0b01100, 0b01100, 0b00000],
    "+": [0b00000, 0b00100, 0b00100, 0b11111, 0b00100, 0b00100, 0b00000],
    "&": [0b01100, 0b10010, 0b10100, 0b01000, 0b10101, 0b10010, 0b01101],
    "!": [0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00000, 0b00100],
    " ": [0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000],
}


class Canvas:
    def __init__(self, width=WIDTH, height=HEIGHT, bg=(242, 239, 230, 255)):
        self.width = width
        self.height = height
        r, g, b, a = bg
        self.data = bytearray([r, g, b, a] * (width * height))

    def set_px(self, x, y, color):
        if 0 <= x < self.width and 0 <= y < self.height:
            idx = (y * self.width + x) * 4
            self.data[idx] = color[0]
            self.data[idx + 1] = color[1]
            self.data[idx + 2] = color[2]
            self.data[idx + 3] = color[3]

    def fill_rect(self, x0, y0, x1, y1, color):
        x_start = max(0, int(x0))
        x_end = min(self.width, int(x1))
        y_start = max(0, int(y0))
        y_end = min(self.height, int(y1))
        for y in range(y_start, y_end):
            row_off = y * self.width * 4
            for x in range(x_start, x_end):
                idx = row_off + x * 4
                self.data[idx] = color[0]
                self.data[idx + 1] = color[1]
                self.data[idx + 2] = color[2]
                self.data[idx + 3] = color[3]

    def stroke_rect(self, x0, y0, x1, y1, thickness, color):
        self.fill_rect(x0, y0, x1, y0 + thickness, color)
        self.fill_rect(x0, y1 - thickness, x1, y1, color)
        self.fill_rect(x0, y0, x0 + thickness, y1, color)
        self.fill_rect(x1 - thickness, y0, x1, y1, color)

    def fill_circle(self, cx, cy, radius, color):
        r2 = radius * radius
        for y in range(max(0, int(cy - radius)), min(self.height, int(cy + radius + 1))):
            dy = y - cy
            for x in range(max(0, int(cx - radius)), min(self.width, int(cx + radius + 1))):
                dx = x - cx
                if dx * dx + dy * dy <= r2:
                    self.set_px(x, y, color)

    def draw_text(self, x, y, text, scale, color, spacing=1, *, bold=0, scale_y=None):
        # A little extra stroke width keeps letters legible on point-filtered
        # labels. The vertical scale compensates for non-square UVs.
        scale_y = scale if scale_y is None else scale_y
        cursor_x = int(x)
        for ch in text.upper():
            glyph = FONT_5X7.get(ch, FONT_5X7[" "])
            for row_idx, row_bits in enumerate(glyph):
                for col_idx in range(5):
                    if row_bits & (1 << (4 - col_idx)):
                        self.fill_rect(
                            cursor_x + col_idx * scale,
                            y + row_idx * scale_y,
                            cursor_x + (col_idx + 1) * scale + bold,
                            y + (row_idx + 1) * scale_y + bold,
                            color,
                        )
            cursor_x += (5 + spacing) * scale

    def measure_text(self, text, scale, spacing=1):
        if not text:
            return 0
        return len(text) * (5 + spacing) * scale - spacing * scale

    def draw_text_centered(self, cy, text, scale, color, spacing=1, cx=128, *, bold=0, scale_y=None):
        w = self.measure_text(text, scale, spacing) + bold
        self.draw_text(cx - w // 2, cy, text, scale, color, spacing, bold=bold, scale_y=scale_y)

    def draw_medical_cross(self, cx, cy, arm_len, arm_thick, color):
        half_l = arm_len // 2
        half_t = arm_thick // 2
        self.fill_rect(cx - half_t, cy - half_l, cx + half_t, cy + half_l, color)
        self.fill_rect(cx - half_l, cy - half_t, cx + half_l, cy + half_t, color)

    def draw_hazard_stripes(self, x0, y0, x1, y1, stripe_w, color_a, color_b):
        for y in range(max(0, y0), min(self.height, y1)):
            for x in range(max(0, x0), min(self.width, x1)):
                band = ((x + y) // stripe_w) % 2
                self.set_px(x, y, color_a if band == 0 else color_b)

    def add_subtle_grit(self, amount=5, seed=42):
        # Deterministic integer LCG for gritty matte Schedule I paper grain
        s = seed & 0xFFFFFFFF
        for y in range(self.height):
            for x in range(self.width):
                s = (1664525 * s + 1013904223) & 0xFFFFFFFF
                delta = ((s >> 24) % (2 * amount + 1)) - amount
                idx = (y * self.width + x) * 4
                for c in range(3):
                    v = self.data[idx + c] + delta
                    self.data[idx + c] = 0 if v < 0 else (255 if v > 255 else v)

    def save_png(self, path):
        raw_rows = bytearray()
        stride = self.width * 4
        for y in range(self.height):
            raw_rows.append(0)  # Filter type 0 (None)
            start = y * stride
            raw_rows.extend(self.data[start : start + stride])

        compressed = zlib.compress(bytes(raw_rows), level=9)

        def chunk(tag, payload):
            crc = zlib.crc32(tag + payload) & 0xFFFFFFFF
            return struct.pack("!I", len(payload)) + tag + payload + struct.pack("!I", crc)

        ihdr = struct.pack("!IIBBBBB", self.width, self.height, 8, 6, 0, 0, 0)
        png_bytes = (
            b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", ihdr)
            + chunk(b"IDAT", compressed)
            + chunk(b"IEND", b"")
        )
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(png_bytes)


def build_schedule2_palette(out_path):
    # 4x4 grid of 64x64 color swatches covering every ART_STYLE_GUIDE material tone
    c = Canvas(bg=PALETTE["off_white"])
    swatch_colors = [
        PALETTE["codeine_purple"],
        PALETTE["percs_orange"],
        PALETTE["perc_blue"],
        PALETTE["morphine_glass"],
        PALETTE["medical_red"],
        PALETTE["heroin_wax"],
        PALETTE["heroin_brick"],
        PALETTE["heroin_tape"],
        PALETTE["fent_yellow"],
        PALETTE["hazard_black"],
        PALETTE["vinyl_teal"],
        PALETTE["steel_grey"],
        PALETTE["off_white"],
        PALETTE["pure_white"],
        PALETTE["wood_brown"],
        PALETTE["brass_gold"],
    ]
    for idx, col in enumerate(swatch_colors):
        gx = (idx % 4) * 64
        gy = (idx // 4) * 64
        c.fill_rect(gx, gy, gx + 64, gy + 64, col)
        # subtle 1px inner border in dark ink for clear visual swatch separation
        c.stroke_rect(gx, gy, gx + 64, gy + 64, 1, (30, 32, 36, 255))
    c.save_png(out_path)


def build_label_codeine(out_path):
    c = Canvas(bg=PALETTE["off_white"])
    purple, white = PALETTE["codeine_purple"], PALETTE["pure_white"]
    c.fill_rect(0, 9, 256, 72, purple)
    c.fill_rect(0, 189, 256, 247, purple)
    c.draw_text_centered(23, "HYLAND", 4, white, bold=1, scale_y=5)
    c.draw_text_centered(88, "COUGH RX", 4, PALETTE["ink_black"], bold=2, scale_y=6)
    c.fill_rect(34, 143, 222, 148, purple)
    c.draw_text_centered(158, "PROMETH-COD", 2, PALETTE["codeine_dark"], scale_y=3)
    c.draw_text_centered(204, "4 FL OZ", 3, white, bold=1, scale_y=4)
    c.add_subtle_grit(amount=3, seed=101)
    c.save_png(out_path)


def build_label_percs(out_path):
    c = Canvas(bg=PALETTE["off_white"])
    ink = PALETTE["ink_black"]
    # The clipboard samples this header at u=.05–.95, v=.65–.95.
    c.fill_rect(0, 9, 256, 94, PALETTE["percs_orange"])
    c.draw_text_centered(30, "VANCE RX", 4, PALETTE["pure_white"], bold=2, scale_y=6)
    c.draw_text_centered(111, "OXY-30", 5, ink, bold=2, scale_y=7)
    c.fill_rect(0, 179, 256, 234, PALETTE["perc_blue"])
    c.draw_text_centered(192, "30 TABLETS", 3, ink, bold=1, scale_y=4)
    c.fill_rect(0, 234, 256, 246, PALETTE["percs_orange_dark"])
    c.add_subtle_grit(amount=3, seed=202)
    c.save_png(out_path)


def build_label_morphine(out_path):
    c = Canvas(bg=PALETTE["off_white"])
    red = PALETTE["medical_red"]
    c.fill_rect(0, 39, 74, 54, red)
    c.fill_rect(182, 39, 256, 54, red)
    c.draw_medical_cross(128, 46, 66, 24, red)
    c.draw_text_centered(96, "MORPH-10", 4, PALETTE["ink_black"], bold=2, scale_y=6)
    c.draw_text_centered(153, "SULFATE", 3, PALETTE["medical_red_dark"], scale_y=4)
    c.fill_rect(0, 195, 256, 246, red)
    c.draw_text_centered(210, "HOSPITAL USE", 2, PALETTE["pure_white"], scale_y=3)
    c.add_subtle_grit(amount=3, seed=303)
    c.save_png(out_path)


def build_label_fentanyl(out_path):
    yellow, black = PALETTE["fent_yellow"], PALETTE["hazard_black"]
    c = Canvas(bg=yellow)
    for y in (0, 210):
        c.draw_hazard_stripes(0, y, 256, y + 46, 32, yellow, black)
    c.fill_rect(0, 46, 256, 54, black)
    c.fill_rect(0, 202, 256, 210, black)
    c.draw_text_centered(80, "FENT-MICRO", 3, black, bold=1, scale_y=5)
    c.fill_rect(26, 134, 230, 181, black)
    c.draw_text_centered(147, "HIGH POTENCY", 2, yellow, scale_y=3)
    c.add_subtle_grit(amount=3, seed=404)
    c.save_png(out_path)


def build_sign_vance_clinic(out_path):
    paper, teal = PALETTE["off_white"], PALETTE["vinyl_teal"]
    c = Canvas(bg=paper)
    c.stroke_rect(4, 4, 252, 252, 5, teal)
    c.draw_medical_cross(128, 47, 56, 20, PALETTE["medical_red"])
    for y, length in ((38, 57), (50, 44)):
        c.fill_rect(87 - length, y, 87, y + 6, teal)
        c.fill_rect(169, y, 169 + length, y + 6, teal)

    # The window uses the full badge. The box sign crops the two lines
    # separately at u=.05–.95, v=.41–.65 and v=.25–.41.
    c.fill_rect(4, 84, 252, 198, teal)
    c.draw_text_centered(98, "VANCE", 6, paper, bold=2)
    c.draw_text_centered(157, "PAIN CLINIC", 3, paper, bold=1, scale_y=4)
    c.draw_text_centered(211, "WALK-IN CARE", 3, PALETTE["medical_red_dark"], bold=1)
    c.add_subtle_grit(amount=2, seed=505)
    c.save_png(out_path)


def build_eye_chart_snellen(out_path):
    c = Canvas(bg=PALETTE["off_white"])
    ink = PALETTE["ink_black"]
    # The poster is 45 x 60 cm. Set the optotypes wider to suit the frame.
    c.draw_text_centered(19, "E", 12, ink, bold=2, scale_y=7)
    c.draw_text_centered(81, "F P", 8, ink, bold=1, scale_y=5)
    c.draw_text_centered(127, "T O Z", 6, ink, bold=1, scale_y=4)
    c.fill_rect(26, 163, 230, 167, PALETTE["vinyl_teal"])
    c.draw_text_centered(174, "L P E D", 4, ink, scale_y=3)
    c.draw_text_centered(202, "P E C F D", 3, ink, scale_y=2)
    c.fill_rect(26, 222, 230, 225, PALETTE["medical_red"])
    c.draw_text_centered(231, "E D F C Z P", 2, ink, scale_y=1)
    c.add_subtle_grit(amount=2, seed=606)
    c.save_png(out_path)


def build_seed_packet_label(out_path, variety, accent):
    paper = (232, 214, 175, 255)
    ink = (46, 45, 36, 255)
    leaf = (66, 94, 62, 255)
    cream = (255, 246, 217, 255)
    accent = (*accent, 255)
    c = Canvas(bg=paper)
    c.stroke_rect(8, 8, 248, 248, 3, accent)
    c.fill_rect(10, 10, 246, 42, accent)
    c.draw_text_centered(19, "FINCH SEED CO", 2, cream, spacing=2)
    c.draw_text_centered(52, "POPPY", 7, ink, bold=2, scale_y=5)
    c.draw_text_centered(96, "SEEDS", 3, ink, bold=1, scale_y=2)
    # Broad leaves and two offset side blooms stay visible in the inventory.
    for side in (-1, 1):
        for step in range(45):
            reach = min(step, 44 - step) // 2
            x = 128 + side * step
            y = 207 - step * 2 // 3
            c.fill_rect(x, y - reach, x + 1, y + reach + 1, leaf)
            c.fill_circle(128 + side * (step // 2 + 44), 208 - step, 3, leaf)
    c.fill_rect(124, 158, 132, 210, leaf)
    # Petal colours follow the corresponding mature plants in PoppyModel.
    petal = {"FIELD MIX": (201, 48, 59, 255), "EARLYBIRD": (240, 125, 66, 255),
             "LONGBLOOM": (166, 107, 176, 255)}[variety]
    for x, y, r in ((62, 158, 12), (194, 158, 12), (128, 151, 19)):
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            c.fill_circle(x + dx * r, y + dy * (r - 3), r, petal)
        c.fill_circle(x, y, r * 2 // 3, ink)
        c.fill_circle(x, y, r // 3, (238, 190, 90, 255))
    c.fill_rect(10, 207, 246, 246, accent)
    c.draw_text_centered(215, variety, 4, cream, bold=1, scale_y=3)
    c.add_subtle_grit(amount=3, seed=707)
    c.save_png(out_path)


def build_pharma_cut_label(out_path):
    paper = (232, 231, 215, 255)
    navy = (35, 63, 73, 255)
    ink = (36, 44, 48, 255)
    c = Canvas(bg=paper)
    c.stroke_rect(7, 7, 249, 249, 4, navy)
    c.fill_rect(11, 11, 245, 50, navy)
    c.draw_text_centered(23, "HYLAND SUPPLY", 2, paper)
    c.draw_text_centered(63, "PHARMA", 5, navy, bold=2, scale_y=6)
    c.draw_text_centered(117, "CUT", 7, ink, bold=2)
    c.fill_rect(23, 178, 233, 183, (144, 103, 60, 255))
    c.draw_text_centered(193, "BATCH FILLER", 2, ink)
    for x in [91, 96, 102, 107, 114, 121, 126, 137, 141, 148, 157, 163]:
        c.fill_rect(x, 218, x + 2, 235, navy)
    c.add_subtle_grit(amount=4, seed=808)
    c.save_png(out_path)


def main():
    out_dir = os.path.dirname(os.path.abspath(__file__))
    generators = {
        "schedule2_palette.png": build_schedule2_palette,
        "label_codeine.png": build_label_codeine,
        "label_percs.png": build_label_percs,
        "label_morphine.png": build_label_morphine,
        "label_fentanyl.png": build_label_fentanyl,
        "sign_vance_clinic.png": build_sign_vance_clinic,
        "eye_chart_snellen.png": build_eye_chart_snellen,
        "label_poppy_seed.png": lambda path: build_seed_packet_label(path, "FIELD MIX", (134, 53, 49)),
        "label_poppy_earlybird_seed.png": lambda path: build_seed_packet_label(path, "EARLYBIRD", (131, 75, 35)),
        "label_poppy_longbloom_seed.png": lambda path: build_seed_packet_label(path, "LONGBLOOM", (87, 67, 115)),
        "label_pharmaceutical_cut.png": build_pharma_cut_label,
    }
    for filename, fn in generators.items():
        path = os.path.join(out_dir, filename)
        fn(path)
        size = os.path.getsize(path)
        print(f"[generate_textures] Wrote {path} ({size} bytes)")


if __name__ == "__main__":
    main()
