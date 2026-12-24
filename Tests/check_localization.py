"""Run with Python 3 from any directory. No WPF runtime required."""
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[1]
folder = root / "Data" / "localization"
keys = set(json.loads((folder / "english.json").read_text(encoding="utf-8")))
for code in "de fr it es tr ru uk vi".split():
    strings = json.loads((folder / (code + ".json")).read_text(encoding="utf-8"))
    assert strings.keys() == keys, (code, strings.keys() ^ keys)
    assert all(v.strip() for v in strings.values()), code
    credit = strings["Original BaWaMI by Robbi-985 (SomethingUnreal)"]
    assert "Robbi-985" in credit and "SomethingUnreal" in credit, (code, credit)

for file in root.glob("*.xaml"):
    for node in ET.parse(file).iter():
        for name, text in node.attrib.items():
            if name not in {"Title", "Text", "Header", "Content", "ToolTip"}:
                continue
            if text.startswith("{") or not re.search("[a-zA-Z]{2}", text):
                continue
            if text not in {"Hz", "ms", "SN", "44.1 kHz"}:
                assert text in keys, (file.name, text)

for file in root.glob("*.cs"):
    code = file.read_text(encoding="utf-8")
    for text in re.findall(r'Localization\.T\("([^"\n]*)"\)', code):
        assert text.replace(r"\n", "\n") in keys, (file.name, text)

probe = (root / "Engine/SpeakerDetection.cs").read_text(encoding="utf-8")
for message in re.findall(r'new\(SpeakerState\.\w+, "([^"]+)"', probe):
    assert message in keys, message

editor = (root / "InstrumentsSettings.xaml.cs").read_text(encoding="utf-8")
for label in re.findall(r'"\w+" => "([^"]+)"', editor):
    assert label in keys, label
for line in editor.splitlines():
    if re.match(r"\s*Add\(\d,", line):
        for value in re.findall(r'"([^"]+)"', line)[1:]:
            assert value in keys, value
print(f"8 languages, {len(keys)} keys each. UI string checks passed.")

original_sizes = {
    "AboutWindow.xaml": ("450", None),
    "ExportWindow.xaml": ("600", "380"),
    "InstrumentWindow.xaml": ("740", "570"),
    "MessagesWindow.xaml": ("850", "630"),
    "MonitorWindow.xaml": ("1040", "600"),
}
for filename, expected in original_sizes.items():
    window = ET.parse(root / filename).getroot()
    assert (window.get("Width"), window.get("Height")) == expected, filename

ns = {"w": "http://schemas.microsoft.com/winfx/2006/xaml/presentation"}
for filename, expected in {
    "ConfigWindow.xaml": ("650", "500"),
    "MainWindow.xaml": ("640", "510"),
    "OverrideWindow.xaml": ("270", "512"),
}.items():
    window = ET.parse(root / filename).getroot()
    canvas = window.find("w:Canvas", ns)
    assert canvas is not None
    assert (canvas.get("Width"), canvas.get("Height")) == expected, filename
    if filename == "ConfigWindow.xaml":
        transform = canvas.find("w:Canvas.LayoutTransform/w:ScaleTransform", ns)
        assert transform is not None
        assert transform.get("ScaleX") == transform.get("ScaleY") == "0.8"
for page in root.glob("*Settings.xaml"):
    control = ET.parse(page).getroot()
    assert (control.get("Width"), control.get("Height")) == ("650", "279"), page.name
print("Original window dimensions and creator usernames verified.")
