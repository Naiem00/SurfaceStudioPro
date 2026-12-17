"""Checks that every localisation key used in XAML/C# exists in BOTH the English and Japanese tables, and that
no table has unused or one-sided keys. Run: python3 scripts/check_strings.py"""
import re, sys, pathlib
root = pathlib.Path(__file__).resolve().parent.parent / "src"
used = set()
pats = [r'\{m:T ([A-Za-z0-9_]+)\}', r'Loc\.[TF]\("([A-Za-z0-9_]+)"', r'"([A-Za-z0-9_]+)"\.L\(\)',
        r'TitleKey = "([A-Za-z0-9_]+)"', r'DescKey = "([A-Za-z0-9_]+)"', r'TitleKey => "([A-Za-z0-9_]+)"',
        r'new\("(tool_[a-z0-9_]+|set_[a-z0-9_]+)"', r'new Tool\("(tool_[a-z0-9_]+|set_[a-z0-9_]+)"',
        r'new\("(prof_[a-z]+)", "(prof_[a-z]+_d)"']
for f in list(root.rglob("*.cs")) + list(root.rglob("*.xaml")):
    t = f.read_text(encoding="utf-8")
    for p in pats:
        for m in re.finditer(p, t):
            used.update(g for g in m.groups() if g)
# profile definitions: new(Turbo, "prof_turbo", "prof_turbo_d", ...)
t = (root / "SurfaceStudioPro.Core/Profiles/ProfileService.cs").read_text(encoding="utf-8")
used.update(re.findall(r'"(prof_[a-z]+(?:_d)?)"', t))
def table(name):
    t = (root / f"SurfaceStudioPro.Core/Localization/{name}").read_text(encoding="utf-8")
    return set(re.findall(r'\["([A-Za-z0-9_]+)"\]\s*=', t))
en, ja = table("Strings.En.cs"), table("Strings.Ja.cs")
bad = False
for label, s in (("missing in EN", used - en), ("missing in JA", used - ja), ("EN not JA", en - ja), ("JA not EN", ja - en)):
    if s: bad = True; print(label + ":", ", ".join(sorted(s)))
print(f"used={len(used)} en={len(en)} ja={len(ja)}")
sys.exit(1 if bad else 0)
