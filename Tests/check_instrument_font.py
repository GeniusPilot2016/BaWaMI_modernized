"""Check the bundled instrument typeface and the advertised languages.
Requires fontTools. Run with Python 3.
"""
import json
from pathlib import Path
import unicodedata
from fontTools.ttLib import TTFont

root = Path(__file__).resolve().parents[1]
fonts = root / "Data" / "fonts"
original = TTFont(fonts / "BalsamiqSans-Regular.ttf")
extended = TTFont(fonts / "BaWaMIInstrumentSans-Regular.ttf")
base = original.getBestCmap()
current = extended.getBestCmap()
assert extended["name"].getDebugName(1) == "BaWaMI Instrument Sans"
for char, glyph in base.items():
    assert current[char] == glyph
    assert original["hmtx"][glyph] == extended["hmtx"][glyph]
    a = original["glyf"][glyph].getCoordinates(original["glyf"])
    b = extended["glyf"][glyph].getCoordinates(extended["glyf"])
    assert a == b, glyph

names = set()
for path in (root / "Data" / "instname").glob("*.txt"):
    lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    if lines:
        names.add(lines[0].strip())
names.update(("* PERC *", "Random", "Grand Piano"))
for code in "en de fr it es tr ru uk vi".split():
    translations = {} if code == "en" else json.loads(
        (root / "Data" / "localization" / f"{code}.json").read_text(encoding="utf-8")
    )
    for name in names:
        label = unicodedata.normalize("NFC", translations.get(name, name))
        missing = {c for c in label if not c.isspace() and ord(c) not in current}
        assert not missing, (code, name, missing)

surface = (root / "ClassicSurface.cs").read_text(encoding="utf-8")
assert "Localization.IsEnglish" not in surface
assert "control ? ControlFont : InstrumentFont" in surface
assert "./Data/fonts/#BaWaMI Instrument Sans" in surface
assert 'Resource Include="Data/fonts/BaWaMIInstrumentSans-Regular.ttf"' in (
    root / "BaWaMI.csproj").read_text(encoding="utf-8")
print(f"All {len(names)} instrument labels and captions are covered in nine languages.")
print(f"All {len(base)} original mapped glyphs and their metrics are unchanged.")
