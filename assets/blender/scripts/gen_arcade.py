"""Schedule 2 arcade props. Make the Blender sources, FBX files and embedded game meshes.

Run with Blender in background mode, e.g. blender -b -t 3 --python-exit-code 1 -P
assets/blender/scripts/gen_arcade.py. The compact mesh has one flat palette material,
so the two props need no second AssetBundle or particular Unity editor version.
"""
import math
import struct
import sys
import zlib
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import ASSETS_DIR, TEXTURES_DIR, MeshBuilder, reset_scene, save_and_export

RUNTIME = Path(ASSETS_DIR).parent / "src" / "Schedule2" / "Resources" / "Arcade"
ATLAS = "arcade_palette.png"
# Offset warm print inks against cold grey-blue chamfers. Shared by both props.
INKS = {
    "ink": "161B27", "void": "0D1019", "slate": "323C4B", "edge": "53606D",
    "storm": "414C60", "metal": "82929A", "silver": "BAC2BA", "chalk": "F6E5B8",
    "rubber": "222734", "petrol": "194251", "sea": "19757A", "mint": "36B7A7",
    "glass": "8DF2CC", "coral": "FF5739", "gold": "FFB228", "lemon": "FFE782",
    "umber": "552C24", "brick": "953827", "verm": "D74B28", "peach": "FF8050",
    "mocha": "75402C", "copper": "A95B35", "hide": "CF8046", "sand": "F0BE75",
    "pine": "253D38", "fern": "425C45", "olive": "678152", "lime": "96AB68",
    "wine": "53253A", "rose": "B63450", "pink": "FA6680", "bubble": "FFAF9A",
}
COLORS = tuple(INKS)
QUARTER = math.pi * .5


def write_palette():
    # Point sampled 8 x 4 grid. Emit bottom row first in UV space.
    def chunk(tag, contents):
        return (struct.pack(">I", len(contents)) + tag + contents +
                struct.pack(">I", zlib.crc32(tag + contents)))

    pixels = b""
    for row in reversed(range(4)):
        stripe = b"".join(bytes.fromhex(INKS[c]) * 16 for c in COLORS[row * 8: row * 8 + 8])
        pixels += (b"\0" + stripe) * 16
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B", 128, 64, 8, 2, 0, 0, 0)) +
           chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))
    path = Path(TEXTURES_DIR) / ATLAS
    if not path.exists() or path.read_bytes() != png:
        path.write_bytes(png)


class Prop(MeshBuilder):
    """Authored profile along Y, with chamfers in a deliberately chunky art scale."""
    def __init__(self, name):
        reset_scene()
        write_palette()
        super().__init__(name)
        self.paper = self.mat("NightShiftEnamel", ATLAS, roughness=.89)

    def tint(self, faces, ink):
        idx = COLORS.index(ink)
        u, v = (idx % 8 + .5) / 8, (idx // 8 + .5) / 4
        self._apply_uv_and_mat(faces, self.paper, rect_uv=(u-.027, v-.048, u+.027, v+.048))

    def slab(self, ink, center, size, angle=0, bevel=0):
        # Chamfer the corners across the silhouette and trim the end faces.
        if bevel == 0:
            faces = self.add_box(center, size, self.paper, rot_euler=(angle, 0, 0))
        else:
            x, y, z = [v * .5 for v in size]
            b = min(x*.45, y*.45, z*.45, bevel)
            transform = Matrix.Translation(Vector(center)) @ Matrix.Rotation(angle, 4, "X")
            rows = []
            for j, inset in ((-y, b*.62), (-y+b, 0), (y-b, 0), (y, b*.62)):
                w, h = x-inset, z-inset
                contour = [(w-b,h), (-w+b,h), (-w,h-b), (-w,-h+b),
                           (-w+b,-h), (w-b,-h), (w,-h+b), (w,h-b)]
                rows.append([self.bm.verts.new(transform @ Vector((i,j,k))) for i,k in contour])
            faces = [self.bm.faces.new(rows[0]), self.bm.faces.new(rows[-1][::-1])]
            for f, g in zip(rows, rows[1:]):
                for i in range(8):
                    faces.append(self.bm.faces.new([f[i-1], g[i-1], g[i], f[i]]))
        self.tint(faces, ink)

    def band(self, ink, y0, y1, width, end=None, z=0, facets=12):
        faces = self.add_prism((0,(y1+y0)*.5,z), width, width if end is None else end,
                               y1-y0, facets, self.paper, rot_euler=(-QUARTER,0,0))
        self.tint(faces, ink)
        return faces

    def pin(self, ink, x,y,z, width, depth=.004):
        self.tint(self.add_prism((x,y,z), width,width,depth,8,self.paper,rot_euler=(0,QUARTER,0)), ink)

    def graphic(self, ink, x, yz):
        # Raised enamel decals. Triangulate the visible face in Blender.
        verts = [self.bm.verts.new((x,y,z)) for y,z in yz]
        face = self.bm.faces.new(verts)
        face.normal_update()
        if face.normal.x*x < 0:
            face.normal_flip()
        self.tint([face], ink)

    def finish(self):
        obj = self.finalize()
        obj.data.calc_loop_triangles()
        # Little-endian indexed geometry. Unity is Y-up and uses the opposite winding.
        data = obj.data
        RUNTIME.mkdir(exist_ok=True, parents=True)
        with (RUNTIME / (self.name+".s2m")).open("wb") as out:
            out.write(struct.pack("<4sHHB", b"S2M1", len(data.vertices), len(data.loop_triangles), len(INKS)))
            for color in INKS.values():
                out.write(bytes.fromhex(color))
            for v in data.vertices:
                out.write(struct.pack("<fff", v.co.x, v.co.z, v.co.y))
            for tri in data.loop_triangles:
                a,b,c = tri.vertices
                u,v = data.uv_layers.active.data[tri.loops[0]].uv
                assert tri.area > 1e-10 and 0 < u < 1 and 0 < v < 1
                out.write(struct.pack("<HHHB", a,c,b, int(v*4)*8 + int(u*8)))
        return save_and_export(obj,self.name)


def build_uzi():
    p = Prop("arcade_uzi")
    # Rattler. Split-tone shell, raised turquoise lightning and a hot orange number tab.
    p.slab("ink", (0,-.049,-.024), (.079,.290,.068), bevel=.011)
    p.slab("slate", (0,-.052,.009), (.085,.307,.077), bevel=.010)
    p.slab("storm", (0,-.046,.046), (.077,.261,.017), bevel=.006)
    p.slab("edge", (0,-.055,.054), (.042,.226,.007))
    p.slab("ink", (0,-.042,.058), (.028,.175,.006))
    p.slab("rubber", (0,-.201,.000), (.089,.033,.106), bevel=.009)
    p.slab("sea", (0,-.185,.005), (.087,.010,.094), bevel=.004)
    p.slab("ink", (0,-.219,.003), (.063,.005,.070), bevel=.003)
    p.slab("mint", (0,-.222,.018), (.039,.003,.005))
    for i in range(3):
        p.slab("storm", (0,-.222,.002-i*.010), (.041-i*.007,.003,.003))
    p.slab("ink", (0,-.168,.059), (.060,.039,.016), bevel=.004)
    p.slab("storm", (0,-.011,.066), (.024,.034,.020), bevel=.004)
    p.slab("edge", (0,-.011,.078), (.045,.044,.011), bevel=.004)
    p.slab("ink", (0,.095,.046), (.052,.048,.014), bevel=.005)
    p.slab("gold", (0,.104,.065), (.008,.014,.027))
    # Exaggerated, broad edge guards and a contrasting ribbed front piece.
    for s in (-1,1):
        p.slab("storm", (s*.025,-.164,.074), (.011,.041,.030), -.17, .003)
        p.slab("glass", (s*.025,-.186,.078), (.006,.003,.008))
        p.slab("ink", (s*.020,.104,.060), (.009,.031,.028), .16, .003)
        p.slab("petrol", (s*.0428,-.089,.002), (.004,.153,.053), bevel=.002)
        p.slab("sea", (s*.045,-.121,-.012), (.002,.079,.004))
        p.slab("coral", (s*.045,-.154,.013), (.003,.016,.013))
        p.slab("chalk", (s*.0468,-.154,.013), (.001,.010,.003))
        p.graphic("mint",s*.0454,[(-.068,.023),(-.028,.023),(-.050,.005),(-.032,.005),
                                  (-.091,-.023),(-.065,-.003),(-.083,-.003)])
        for y, length in ((-.127,.017),(-.109,.007),(.036,.014)):
            p.slab("metal",(s*.0427,y,.031),(.001,length,.002),.035)
        for y in (-.174,-.002,.065):
            p.pin("ink",s*.043,y,-.017,.007)
            p.pin("metal",s*.045,y,-.017,.004)
        for i in range(3):
            p.slab("edge", (s*.0433,.013+.013*i,.013), (.003,.006,.025), -.31)
    p.slab("rubber",(0,.095,-.010),(.072,.124,.080), bevel=.009)
    for i in range(6):
        p.slab("petrol" if i < 5 else "mint",(0,.051+.018*i,-.014),(.083,.010,.082), bevel=.004)
    p.band("storm",.144,.172,.039,.035)
    p.band("ink",.171,.211,.025)
    p.band("metal",.181,.188,.026)
    p.band("slate",.203,.233,.032,.028)
    p.band("ink",.232,.235,.020)
    p.band("void",.234,.236,.013)
    # A single solid lower silhouette, outlined in navy with inset contrasting panels.
    p.slab("ink",(0,-.094,-.133),(.050,.063,.204),-.132,.005)
    p.slab("rubber",(0,-.089,-.098),(.063,.082,.131),-.132,.008)
    p.slab("storm",(0,-.108,-.229),(.056,.074,.026),-.132,.004)
    p.slab("coral",(0,-.105,-.214),(.052,.064,.012),-.132)
    p.slab("ink",(0,.020,-.081),(.028,.016,.064),-.13,.004)
    p.slab("ink",(0,-.019,-.111),(.029,.080,.011),-.035)
    p.slab("gold",(0,-.028,-.071),(.015,.012,.038),-.33)
    p.slab("gold",(0,-.028,-.090),(.015,.019,.009),.18)
    for s in (-1,1):
        p.slab("petrol",(s*.032,-.092,-.100),(.004,.060,.094),-.132)
        for i in range(5):
            p.slab("sea",(s*.034,-.096+.002*i,-.135+.015*i),(.003,.046,.004),-.30)
        p.pin("ink",s*.034,-.085,-.066,.006)
        p.slab("edge",(s*.0254,-.111,-.187),(.002,.005,.039),-.132)
    return p.finish()


def build_rpg():
    p = Prop("arcade_rpg")
    # Eviction Notice. Oversized, angular silhouette, mismatched paint and copper rings.
    p.band("pine",-.630,.310,.069)
    p.band("ink",-.664,-.605,.101,.082)
    p.band("edge",-.680,-.657,.106,.101)
    p.band("void",-.683,-.680,.088)
    p.band("slate",-.684,-.683,.050)
    p.band("ink",-.685,-.684,.042)
    p.band("copper",-.614,-.583,.081)
    p.band("olive",-.586,-.458,.074)
    p.band("sand",-.505,-.493,.075)
    p.band("pine",-.490,-.478,.075)
    p.band("fern",-.462,-.425,.078)
    p.band("rubber",-.439,-.115,.080)
    for i in range(7):
        u = -.430 + i*.044
        p.band("mocha" if i in (0,6) else "copper",u,u+.041,.083)
    for s in (-1,1):
        for i in range(3):
            p.slab("hide",(s*.0815,-.364+i*.047,.008),(.004,.031,.010), .19 if i==2 else -.24)
    p.band("ink",-.143,-.092,.089)
    p.band("sand",-.116,-.098,.090)
    p.band("fern",-.095,.225,.075)
    p.band("lime",-.070,-.054,.077)
    p.band("olive",.014,.210,.078)
    p.band("pine",.181,.227,.081)
    p.band("storm",.216,.310,.083)
    for stop in (.224,.265,.305):
        p.band("ink",stop,stop+.012,.087)
    p.band("edge",.310,.328,.088,.080)
    p.band("ink",.328,.333,.063)
    p.band("rubber",.331,.420,.046)
    p.band("hide",.360,.374,.050)
    p.band("pine",.396,.456,.057,.096)
    p.band("olive",.456,.550,.096,.104)
    p.band("lime",.549,.562,.105)
    p.band("ink",.562,.601,.104,.100)
    p.band("gold",.600,.623,.101,.097)
    p.band("verm",.623,.717,.097,.048)
    p.band("brick",.717,.742,.048,.027)
    p.band("chalk",.742,.755,.027,.017)
    # Hand-painted checks and vents sit on alternating facets.
    for j in range(2):
        y = .565+j*.017
        cells = p.band("ink",y,y+.017,.1045-.0017*j,.1028-.0017*j)
        for face in cells:
            if abs(face.normal.y)>.5:
                continue
            index = round(math.atan2(face.normal.z,face.normal.x)*6/math.pi-.5)
            if (index+j)%2==0:
                p.tint([face],"chalk")
    p.slab("ink",(0,-.019,-.069),(.105,.194,.057),bevel=.013)
    p.slab("slate",(0,-.058,-.167),(.066,.092,.187),-.195,.012)
    p.slab("ink",(0,-.076,-.251),(.070,.094,.027),-.195,.007)
    p.slab("rubber",(0,.243,-.138),(.055,.077,.151),.17,.008)
    p.slab("gold",(0,.255,-.204),(.059,.079,.021),.17,.004)
    p.slab("ink",(0,.050,-.126),(.032,.020,.070),.15)
    p.slab("ink",(0,.017,-.157),(.032,.088,.018),-.10)
    p.slab("coral",(0,.011,-.111),(.024,.021,.044),-.25)
    for s in (-1,1):
        for y, z, w in ((-.540,.016,.023),(-.524,.022,.012),(-.514,-.020,.008)):
            p.slab("lime",(s*.072,y,z),(.003,w,.005),-.13)
        p.slab("mocha",(s*.033,-.060,-.180),(.006,.067,.107),-.195)
        for i in range(3):
            p.slab("copper",(s*.036,-.065+.004*i,-.212+.023*i),(.004,.051,.010),.12)
        p.slab("pine",(s*.077,.086,.002),(.007,.160,.044),bevel=.003)
        for i in range(3):
            y=.039+i*.032
            p.graphic("gold",s*.0815,[(y-.014,.019),(y+.003,.019),(y+.020,.002),
                                      (y+.003,-.014),(y-.014,-.014),(y+.002,.002)])
        p.pin("metal",s*.081,.146,.002,.006)
    # Asymmetrical teal glass and the little striped tab read clearly in first person.
    p.slab("ink",(-.041,.014,.083),(.073,.123,.053),bevel=.009)
    p.slab("storm",(-.054,.018,.138),(.099,.156,.076),bevel=.013)
    p.slab("ink",(-.054,-.066,.139),(.089,.023,.063),bevel=.007)
    p.slab("sea",(-.054,-.078,.139),(.065,.008,.040),bevel=.003)
    p.slab("glass",(-.054,-.083,.139),(.037,.004,.007))
    p.slab("coral",(-.054,.081,.138),(.103,.016,.071),bevel=.006)
    p.slab("gold",(0,.263,.110),(.019,.028,.065))
    return p.finish()


ARCADE_BUILDERS = [("arcade_uzi", build_uzi), ("arcade_rpg", build_rpg)]

if __name__ == "__main__":
    for name, build in ARCADE_BUILDERS:
        print(name, build())
