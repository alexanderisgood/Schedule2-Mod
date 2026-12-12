"""Produce the lab equipment plates, product markings, and bunker wayfinding."""

from pathlib import Path
from random import Random

from generate_textures import Canvas, PALETTE


PAPER = (235, 226, 194, 255)
INK = (33, 39, 45, 255)
PURPLE = (84, 53, 119, 255)
JADE = (38, 106, 98, 255)
RUST = (154, 63, 50, 255)
GOLD = (224, 162, 62, 255)
NIGHT = (27, 42, 61, 255)
STEEL = PALETTE["steel_grey"]
ENAMEL = PALETTE["vinyl_teal"]
CREAM = PALETTE["off_white"]


def blotter():
    art = Canvas(bg=CREAM)
    for row in range(4):
        for column in range(4):
            x, y = 32 + column * 64, 32 + row * 64
            colour = (PURPLE, JADE, RUST, NIGHT)[(row + column) % 4]
            art.fill_rect(x - 31, y - 31, x + 31, y + 31, colour)
            # A sun with an eye on each perforated square.
            for dx, dy in ((0, 23), (17, 17), (23, 0), (17, -17)):
                for sign in (-1, 1):
                    art.fill_circle(x + dx * sign, y + dy * sign, 4, GOLD)
            art.fill_circle(x, y, 20, GOLD)
            for dy in range(-12, 13):
                span = 22 - abs(dy) * (abs(dy) + 1) // 12
                art.fill_rect(x - span, y + dy, x + span + 1, y + dy + 1, CREAM)
            art.fill_circle(x, y, 10, NIGHT)
            art.fill_circle(x - 3, y - 4, 3, CREAM)
    return art


def tablet(colour, dark, emblem):
    art = Canvas(bg=colour)
    art.fill_circle(128, 128, 99, dark)
    art.fill_circle(128, 127, 91, colour)
    if emblem == "+":
        art.draw_medical_cross(128, 128, 116, 37, dark)
    else:
        art.draw_text_centered(85, emblem, 12, dark, bold=4)
    art.add_subtle_grit(amount=4, seed=65)
    return art


def plate(title, detail, colour):
    art = Canvas(bg=PAPER)
    art.add_subtle_grit(amount=7, seed=15)
    art.stroke_rect(5, 5, 251, 251, 6, INK)
    art.fill_rect(13, 13, 243, 62, colour)
    art.draw_text_centered(24, "HYLAND EQUIPMENT", 2, PAPER)
    art.draw_text_centered(91, title, 4, INK)
    art.fill_rect(25, 149, 231, 155, colour)
    art.draw_text_centered(179, detail, 2, INK)
    for x in (19, 237):
        art.fill_circle(x, 229, 3, INK)
    return art


def equipment_plate(press):
    # The blotter machine has a slightly taller plate than the press.
    art = Canvas(256, 64, bg=INK)
    art.stroke_rect(2, 2, 254, 62, 2, STEEL)
    art.fill_rect(9, 9, 44, 55, GOLD if press else ENAMEL)
    art.draw_text(14, 14, "H", 5, INK if press else CREAM, bold=1)
    art.draw_text(54, 8, "HYLAND EQUIPMENT", 2, PAPER)
    if press:
        art.draw_text(54, 27, "PILL PRESS", 3, CREAM, bold=1, scale_y=4)
    else:
        art.draw_text(54, 31, "BLOTTER", 4, CREAM, bold=1, scale_y=3)
    return art


def pouch(title, subtitle, colour):
    art = Canvas(bg=(188, 194, 189, 255))
    for y in (14, 25, 230, 241):
        art.fill_rect(0, y, 256, y + 5, STEEL)
        art.fill_rect(0, y + 5, 256, y + 7, CREAM)
    art.fill_rect(9, 52, 247, 207, INK)
    art.fill_rect(13, 56, 243, 158, colour)
    scale = {"MDMA": 9, "PULSE": 7, "COOLING": 5}[title]
    art.draw_text_centered(77, title, scale, INK, bold=2, scale_y=8)
    art.draw_text_centered(171, subtitle, 3, CREAM, bold=1)
    art.add_subtle_grit(amount=3, seed=47)
    return art


def cartridge():
    art = Canvas(bg=ENAMEL)
    art.fill_rect(9, 9, 247, 247, CREAM)
    art.fill_rect(9, 9, 247, 57, INK)
    art.draw_text_centered(19, "HYLAND", 4, PAPER, bold=1)
    art.draw_text_centered(74, "BLOTTER", 5, INK, bold=2, scale_y=7)
    art.draw_text_centered(139, "CARTRIDGE", 4, ENAMEL, bold=1, scale_y=5)
    for column in range(4):
        x = 68 + 31 * column
        art.fill_rect(x, 194, x + 26, 229, (PURPLE, JADE, RUST, NIGHT)[column])
        art.fill_circle(x + 13, 211, 7, GOLD)
    art.add_subtle_grit(amount=3, seed=42)
    return art


def tone(colour, amount):
    return tuple(max(0, min(255, c + amount)) for c in colour[:3]) + (255,)


def panels(base, width, height, joint, seed):
    """Repeat one seam and its lip per panel, including across the UV boundary."""
    art = Canvas(bg=tone(base, -joint))
    rng = Random(seed)
    for y in range(0, 256, height):
        for x in range(0, 256, width):
            face = tone(base, rng.randint(-4, 4))
            art.fill_rect(x + 1, y + 1, x + width, y + height, tone(face, 7))
            art.fill_rect(x + 2, y + 2, x + width, y + height, face)
    return art


def aggregate(art, base, seed):
    # Sparse flakes stay quiet across the long sightlines in the bunker.
    rng = Random(seed)
    for _ in range(240):
        x, y = rng.randrange(3, 251), rng.randrange(3, 252)
        shade = rng.choice((-12, -7, 9))
        art.fill_rect(x, y, x + rng.randrange(2, 5), y + rng.randrange(1, 3), tone(base, shade))
    art.add_subtle_grit(amount=3, seed=seed)


def concrete():
    # Wall UVs repeat every 2.5 m. Two lifts of poured concrete per repeat.
    base = (128, 133, 128, 255)
    art = panels(base, 256, 128, 25, 21)
    rng = Random(21)
    for row in (0, 128):
        for _ in range(18):
            x = rng.randrange(3, 249)
            height = rng.randrange(5, 38)
            art.fill_rect(x, row + 2, x + rng.randrange(2, 7), row + height, tone(base, -6))
        for x in (23, 233):
            for y in (row + 21, row + 107):
                art.fill_circle(x, y + 1, 3, tone(base, 11))
                art.fill_circle(x, y, 3, tone(base, -18))
                art.fill_circle(x, y, 2, tone(base, -35))
    aggregate(art, base, 21)
    return art


def receiving_floor():
    # One floor texture spans 4 m. Broad, scored slabs in the loading area.
    base = (125, 117, 102, 255)
    art = panels(base, 128, 128, 23, 43)
    aggregate(art, base, 43)
    return art


def lab_floor():
    # Half-metre vinyl tiles with fine, low contrast grout.
    art = panels((133, 160, 148, 255), 32, 32, 16, 32)
    art.add_subtle_grit(amount=2, seed=32)
    return art


def utility_floor():
    # Dark removable steel panels with recessed corner fasteners.
    base = (77, 87, 94, 255)
    art = panels(base, 64, 64, 29, 27)
    for y in range(0, 256, 64):
        for x in range(0, 256, 64):
            for dx in (6, 58):
                for dy in (6, 58):
                    art.fill_circle(x + dx, y + dy, 2, tone(base, -20))
                    art.fill_circle(x + dx, y + dy, 1, tone(base, 12))
    art.add_subtle_grit(amount=3, seed=27)
    return art


def room_signs():
    width, height = 256, 64
    rooms = (
        ("B3", RUST, ("BULK STORES", "SUPPLIES", "VENT PLANT", "MAINTENANCE")),
        ("B2", GOLD, ("LAB WEST", "LAB EAST", "WASHDOWN", "PACKING")),
        ("B1", JADE, ("DISPATCH", "RECEIVING", "BREAK ROOM", "LOCKERS")),
    )
    art = Canvas(width * 2, height * 6, bg=INK)
    for level, (floor, colour, names) in enumerate(rooms):
        for index, room in enumerate(names):
            x = width * (index % 2)
            y = height * (2 * level + index // 2)
            art.fill_rect(x + 3, y + 3, x + width - 3, y + height - 3, PAPER)
            art.fill_rect(x + 5, y + 5, x + 48, y + height - 5, colour)
            art.draw_text(x + 10, y + 23, floor, 3, INK if colour == GOLD else PAPER)
            art.draw_text(x + 54, y + 22, room, 3, INK)
    return art


def screws(art):
    for x in (15, 240):
        for y in (15, 240):
            art.fill_circle(x, y + 1, 5, INK)
            art.fill_circle(x, y, 4, STEEL)
            art.fill_rect(x - 3, y - 1, x + 4, y + 1, INK)


def pump_plaque():
    art = Canvas(bg=ENAMEL)
    art.stroke_rect(4, 4, 252, 252, 4, CREAM)
    art.draw_text_centered(26, "PUMP", 8, CREAM, bold=2, scale_y=6)
    art.fill_rect(8, 83, 248, 205, CREAM)
    art.draw_text_centered(94, "03", 16, NIGHT, bold=5, scale_y=14)
    # Two simple wave marks under the station number.
    for x in range(38, 218):
        offset = abs((x - 38) % 36 - 18) // 2
        for y in (211, 226):
            art.fill_rect(x, y + offset, x + 1, y + offset + 6, CREAM)
    screws(art)
    art.add_subtle_grit(amount=3, seed=15)
    return art


def lift_panel():
    art = Canvas(bg=(74, 86, 90, 255))
    art.stroke_rect(0, 0, 256, 256, 5, INK)
    art.fill_rect(12, 27, 244, 71, INK)
    art.draw_text_centered(38, "SERVICE LIFT", 3, CREAM, bold=1)
    # BunkerLift.Button draws live status at +16 mm on a 445 x 553 mm
    # face. Keep the entire 264.5 x 64.4 mm readout (x52–204, y106–136) clear.
    art.fill_rect(31, 91, 225, 153, STEEL)
    art.fill_rect(31, 89, 225, 150, INK)
    art.fill_rect(37, 95, 219, 144, (14, 30, 33, 255))
    # The 84 mm raised button sits 160 mm below centre. Compensate for
    # the physical aspect ratio so its bezel stays circular on the mesh.
    for radius, colour in ((39, INK), (34, STEEL), (30, INK)):
        for dy in range(-radius, radius + 1):
            width = int(max(0, radius ** 2 - (dy * .553 / .445) ** 2) ** .5)
            if width:
                art.fill_rect(128 - width, 202 + dy, 129 + width, 203 + dy, colour)
    for step in range(14):
        art.fill_rect(53 - step, 194 + step, 54 + step, 195 + step, CREAM)
        art.fill_rect(202 - step, 209 - step, 203 + step, 210 - step, CREAM)
    screws(art)
    return art


def dispatch_board():
    art = Canvas(512, 256, bg=PAPER)
    art.add_subtle_grit(amount=8, seed=72)
    art.stroke_rect(3, 3, 509, 253, 7, INK)
    art.fill_rect(14, 14, 498, 61, JADE)
    art.draw_text(28, 25, "DISPATCH CHECKLIST", 4, PAPER)
    for index, caption in enumerate(("ASSIGN A VEHICLE", "STOCK THE PICKUP SHELF", "PLAN THE RUN IN DISPATCH")):
        y = 79 + index * 52
        art.stroke_rect(30, y + 6, 54, y + 30, 4, JADE)
        art.draw_text(73, y + 5, caption, 3, INK)
        if index < 2:
            art.fill_rect(24, y + 42, 488, y + 45, (163, 160, 140, 255))
    return art


def main():
    textures = {
        "lsd_blotter": blotter(),
        "two_cb": tablet(CREAM, (125, 98, 69, 255), "2C"),
        "ecstasy": tablet(PALETTE["perc_blue"], PALETTE["medical_blue"], "+"),
        "mdma": pouch("MDMA", "UNPRESSED", GOLD),
        "pulse_base": pouch("PULSE", "PRESS BASE", (210, 136, 97, 255)),
        "cooling_blend": pouch("COOLING", "LAB BLEND", (126, 188, 181, 255)),
        "blotter_cartridge": cartridge(),
        "blotter_station": equipment_plate(press=False),
        "pill_press": equipment_plate(press=True),
        "bunker_site": pump_plaque(),
        "bunker_b1": plate("LEVEL B1", "RECEIVING / LIVING", JADE),
        "bunker_b2": plate("LEVEL B2", "LAB / WORKSHOPS", GOLD),
        "bunker_b3": plate("LEVEL B3", "STORES / UTILITIES", RUST),
        "bunker_stairs_b2": plate("STAIRS B2", "LAB / WORKSHOPS", GOLD),
        "bunker_stairs_b3": plate("STAIRS B3", "STORES / UTILITIES", RUST),
        "bunker_concrete": concrete(),
        "bunker_utility_floor": utility_floor(),
        "bunker_lab_floor": lab_floor(),
        "bunker_receiving_floor": receiving_floor(),
        "bunker_rooms": room_signs(),
        "bunker_lift_panel": lift_panel(),
        "bunker_dispatch": dispatch_board(),
    }
    directory = Path(__file__).resolve().parent
    for name, canvas in textures.items():
        canvas.save_png(directory / f"label_{name}.png")


if __name__ == "__main__":
    main()
