"""Keep the labels in the settings dialog readable without a system CJK font."""
import sys
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont


def make_font(weight, characters, destination):
    source = Path("/usr/share/fonts/opentype/noto") / ("NotoSansCJK-" + weight + ".ttc")
    font = TTFont(source, fontNumber=3)  # Traditional Chinese face in the Ubuntu TTC
    if "CJK TC" not in font["name"].getDebugName(1):
        raise RuntimeError("Expected the Traditional Chinese face of Noto Sans CJK")
    options = subset.Options()
    options.layout_features = []
    options.name_IDs = ["*"]
    options.name_languages = [0x409]
    cutter = subset.Subsetter(options=options)
    cutter.populate(text=characters)
    cutter.subset(font)
    # Give the modified faces their own family and retain upstream attribution.
    family = "Mochi UI"
    full = family + " " + weight
    postscript = "MochiUI-" + weight
    labels = {1: family, 2: weight, 3: postscript, 4: full, 6: postscript, 16: family, 17: weight}
    for name in font["name"].names:
        if name.nameID in labels:
            name.string = labels[name.nameID].encode(name.getEncoding())
    cff = font["CFF "].cff
    cff.fontNames[0] = postscript
    cff.topDictIndex[0].FamilyName = family
    cff.topDictIndex[0].FullName = full
    font.save(destination / (postscript + ".otf"))


if __name__ == "__main__":
    labels = "".join(chr(i) for i in range(32, 127))
    for folder in ("src", "linux"):
        for path in Path(folder).rglob("*.cs"):
            labels += path.read_text(encoding="utf-8-sig")
    for style in ("Regular", "Bold"):
        make_font(style, labels, Path(sys.argv[1]))
