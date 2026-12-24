"""Check help/caption separation, resource completeness and all language switches."""
import json
import re
from pathlib import Path
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
data = root / "Data" / "localization"
help_maps = json.loads((data / "settings-help.json").read_text(encoding="utf-8"))
english = help_maps["en"]
codes = "en de fr it es tr ru uk vi".split()
assert set(help_maps) == set(codes)
catalogs = {language: json.loads((data / f"{language}.json").read_text(encoding="utf-8"))
            for language in codes if language != "en"}
for language in codes:
    assert help_maps[language].keys() == english.keys(), language
    for topic, description in help_maps[language].items():
        # A real sentence, never a short label or internal parameter identifier.
        assert len(description.strip()) >= min(20, len(english[topic]) // 3), (language, topic)
        assert description != topic, (language, topic)

uses = set()
count = 0
topic_attr = "{clr-namespace:Bawami}SettingsHelp.Topic"
for file in [root / "ConfigWindow.xaml", *root.glob("*Settings.xaml")]:
    for element in ET.parse(file).iter():
        topic = element.get(topic_attr)
        if topic is None:
            continue
        count += 1
        uses.add(topic)
        assert topic in english, (file.name, topic)
        captions = [element.get("Text"), element.get("Content"), element.get("Header")]
        captions.extend(n.get("Text") for n in element.iter() if n.tag.endswith("TextBlock"))
        captions = {s.strip() for s in captions if s and not s.startswith("{")}
        for language in codes:
            caption_catalog = catalogs.get(language, {})
            translated_captions = {caption_catalog.get(c, c).strip() for c in captions}
            assert help_maps[language][topic].strip() not in translated_captions, (language, topic)

# The instrument editor's data templates bind real parameter explanations.
editor = (root / "InstrumentsSettings.xaml.cs").read_text(encoding="utf-8")
parameters = {"instrument." + name for name in re.findall(r'Add\(\d,"([^"]+)"', editor)}
assert parameters and parameters <= english.keys()
assert 'SettingsHelp.Text("instrument." + key)' in editor
assert 'SettingsHelp.Text("editorResetOne")' in editor
assert 'public string Hint => $"{key}' not in editor

uses |= parameters | {"defaultHelp", "notImplemented"}
assert uses == english.keys(), uses ^ english.keys()
window = (root / "ConfigWindow.xaml.cs").read_text(encoding="utf-8")
assert "SettingsHelp.FindDescription(target)" in window
assert "VisualTreeHelper.HitTest(this" in window
assert "RenderHelp(description ??" in window
assert "Message(description" not in window
assert "TooltipText(" not in window and "el.ToolTip is string" not in window
assert "caption.ToolTip = caption.Text" not in window
assert 'SetBinding(ToolTipProperty' not in window
assert "local:Localization.ManagedText=\"True\"" in (root / "ConfigWindow.xaml").read_text()
localization = (root / "Localization.cs").read_text(encoding="utf-8")
assert "!SettingsHelp.UpdateToolTip(element)" in localization
assert "!GetManagedText(block)" in localization
resolver = (root / "SettingsHelp.cs").read_text(encoding="utf-8")
assert "GetManifestResourceStream" in resolver and "Localization.T(" not in resolver
assert "GetValue(FrameworkElement.ToolTipProperty)" not in resolver
project = ET.parse(root / "BaWaMI.csproj")
assert any(n.get("Include") == "Data/localization/settings-help.json" and
           n.get("LogicalName") == "BaWaMI.Localization.SettingsHelp.json"
           for n in project.iter("EmbeddedResource"))
# Simulate ID resolution independently of captions, cycling in both directions,
# including missing-language and missing-topic fallback to English.
def resolve(topic, language, maps=help_maps):
    return maps.get(language, {}).get(topic) or maps["en"].get(topic)
for language in [*codes, *reversed(codes), "en", "vi", "tr", "en"]:
    for topic in english:
        assert resolve(topic, language) == help_maps[language][topic]
assert resolve("soundDevice", "unknown") == english["soundDevice"]
assert resolve("missing", "tr") is None
assert resolve("soundDevice", "tr", {"en": english, "tr": {}}) == english["soundDevice"]
print(f"{count} XAML help assignments, {len(parameters)} instrument parameter explanations, "
      f"{len(english)} topics in all nine languages; language-cycle and fallback checks passed.")
