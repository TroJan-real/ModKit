"""Ceviri anahtarlarini (Turkce metinler) kaynaklardan toplar ve dil dosyalarini kontrol eder.
  python tools/i18n.py keys            -> tum anahtarlari JSON olarak yazar
  python tools/i18n.py check           -> her dilde eksik/fazla/yer tutucusu bozuk anahtarlari listeler (hata varsa cikis 1)
Anahtar = kodda L.T("...") / L.F("...") icindeki metin ya da XAML'daki Text/Content/ToolTip/Title/Header degeri.
"""
import html, json, re, sys, pathlib

ROOT = pathlib.Path(__file__).resolve().parent.parent / "src" / "ModKit"
LANG = ROOT / "lang"
CALL = re.compile(r'\bL\.[TF]\(\s*"((?:[^"\\]|\\.)*)"')
ATTR = re.compile(r'\b(?:Text|Content|ToolTip|Title|Header)="([^"{][^"]*)"')
ESC = {"n": "\n", "t": "\t", '"': '"', "\\": "\\", "r": "\r", "0": "\0"}

def unescape_cs(s):
    return re.sub(r'\\(u[0-9a-fA-F]{4}|.)', lambda m: chr(int(m.group(1)[1:], 16)) if m.group(1)[0] == "u" else ESC.get(m.group(1), m.group(1)), s)

def unescape_xml(s):
    return html.unescape(s)

# Kodda veri olarak duran ama ekranda gosterilirken cevrilen metinler (tema adlari, varsayilan profil adi)
EXTRA = ["Turuncu", "Gece Mavisi", "Orman", "Ametist", "Kızıl", "Gece", "Varsayılan", "ModKit yeni dille yeniden başlatılsın mı?"]

def keys():
    out = set()
    for f in ROOT.rglob("*.cs"):
        if "obj" in f.parts or "bin" in f.parts: continue
        out.update(unescape_cs(m) for m in CALL.findall(f.read_text(encoding="utf-8")))
    for f in ROOT.rglob("*.xaml"):
        if "obj" in f.parts or "bin" in f.parts: continue
        for raw in ATTR.findall(f.read_text(encoding="utf-8")):
            v = unescape_xml(raw)
            if not (raw.startswith("&#") and len(raw) < 10) and len(re.findall(r"[A-Za-zÇĞİÖŞÜçğıöşü]", v)) >= 2 and v not in ("ModKit", "Mod", "Kit", "GitHub"):
                out.add(v)
    out.update(EXTRA)
    return sorted(out, key=str.casefold)

def holes(s):
    return sorted(re.findall(r"(?<!\{)\{(\d+)[^{}]*\}", s))

def check():
    ks = set(keys()); bad = False
    for f in sorted(LANG.glob("*.json")):
        d = json.loads(f.read_text(encoding="utf-8"))
        missing = [k for k in ks if not d.get(k)]
        extra = [k for k in d if k not in ks]
        broken = [k for k in d if k in ks and d[k] and holes(k) != holes(d[k])]
        print(f"{f.stem}: {len(ks) - len(missing)}/{len(ks)} cevrili, {len(missing)} eksik, {len(extra)} kullanilmayan, {len(broken)} yer tutucusu bozuk")
        for k in missing[:10]: print("   eksik:", k[:90].replace("\n", "\\n"))
        for k in broken: print("   bozuk:", k[:90].replace("\n", "\\n"))
        bad |= bool(missing or broken)
    return 1 if bad else 0

if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    if sys.argv[1:] == ["keys"]:
        print(json.dumps(keys(), ensure_ascii=False, indent=1))
    else:
        sys.exit(check())
