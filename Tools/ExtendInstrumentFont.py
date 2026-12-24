"""Build the Vietnamese extension of the bundled Balsamiq Sans font.

Requires fontTools. The existing glyph outlines, metrics and hinting are
retained. New Vietnamese glyphs use the original vowel and accent outlines.
The result has a separate family name and the same SIL OFL 1.1 license.
"""
from pathlib import Path
import unicodedata as ud

from fontTools.ttLib import TTFont
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib.tables._g_l_y_f import Glyph, GlyphCoordinates
from fontTools.ttLib.tables.ttProgram import Program
from array import array

folder = Path(__file__).resolve().parents[1] / "Data" / "fonts"
font = TTFont(folder / "BalsamiqSans-Regular.ttf")
glyf = font["glyf"]
metrics = font["hmtx"]
cmap = font.getBestCmap()
glyph_order = list(font.getGlyphOrder())

def bounds(name):
    glyph = glyf[name]
    glyph.recalcBounds(glyf)
    return glyph.xMin, glyph.yMin, glyph.xMax, glyph.yMax

def add_glyph(name, glyph, advance, lsb):
    glyf[name] = glyph
    metrics[name] = (advance, lsb)
    if name not in glyph_order:
        glyph_order.append(name)
    font.setGlyphOrder(list(glyph_order))

# The curved portion of the original question mark gives us the hook-above
# accent in the same handwritten style. Keep its dot out of this contour.
question = glyf[cmap[ord("?")]]
n = question.endPtsOfContours[0] + 1
points = question.coordinates[:n]
min_x = min(x for x, y in points)
min_y = min(y for x, y in points)
hook = Glyph()
hook.numberOfContours = 1
hook.coordinates = GlyphCoordinates([(round((x-min_x)*.40), round((y-min_y)*.32)) for x, y in points])
hook.flags = array("B", question.flags[:n])
hook.endPtsOfContours = [n-1]
hook.program = Program()
hook.program.fromBytecode([])
add_glyph("bawamiHook", hook, 0, 0)

marks = {"\u0300":"grave", "\u0301":"acute", "\u0303":"tilde",
         "\u0309":"bawamiHook", "\u0323":"dotaccent"}

def compose(ch):
    # Compose the vowel-shape accent first (circumflex, breve or horn),
    # then add the tone mark. NFC lets us use existing accented bases.
    decomp = ud.normalize("NFD", ch)
    tone = next(m for m in decomp[1:] if m in marks)
    base = ud.normalize("NFC", "".join(m for m in decomp if m != tone))
    base_name = cmap[ord(base)]
    if base == "i" and tone != "\u0323":
        base_name = cmap[0x131]
    mark_name = marks[tone]
    bx0, by0, bx1, by1 = bounds(base_name)
    mx0, my0, mx1, my1 = bounds(mark_name)
    # The horn is on the right, so align the tone over the body of the
    # original o/u instead of centering it over the protruding horn.
    if "\u031b" in decomp:
        x0, _, x1, body_top = bounds(cmap[ord(decomp[0])])
        cx = (x0 + x1) / 2
        top = body_top
    else:
        cx = (bx0 + bx1) / 2
        top = by1
    if tone == "\u0323":
        dy = min(0, by0) - 65 - my1
    else:
        dy = top + 48 - my0
    dx = cx - (mx0 + mx1) / 2
    pen = TTGlyphPen(glyf)
    pen.addComponent(base_name, (1, 0, 0, 1, 0, 0))
    pen.addComponent(mark_name, (1, 0, 0, 1, round(dx), round(dy)))
    glyph = pen.glyph()
    name = f"uni{ord(ch):04X}"
    if name in glyph_order:
        name += ".bawami"
    advance, lsb = metrics[base_name]
    add_glyph(name, glyph, advance, lsb)
    for table in font["cmap"].tables:
        if table.isUnicode() and table.format in (4, 12):
            table.cmap[ord(ch)] = name

for codepoint in range(0x1EA0, 0x1EFA):
    if codepoint not in cmap:
        compose(chr(codepoint))

# A distinct name avoids conflicts with the unmodified original font.
family = "BaWaMI Instrument Sans"
names = {1:family, 2:"Regular", 3:"BaWaMIInstrumentSans-Regular-1.0",
         4:family+" Regular", 6:"BaWaMIInstrumentSans-Regular",
         16:family, 17:"Regular"}
for record in list(font["name"].names):
    if record.nameID in names:
        font["name"].setName(names[record.nameID], record.nameID,
                             record.platformID, record.platEncID, record.langID)
for name_id, value in names.items():
    font["name"].setName(value, name_id, 3, 1, 0x409)
font.save(folder / "BaWaMIInstrumentSans-Regular.ttf")
