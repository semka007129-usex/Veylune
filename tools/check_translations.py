# Проверка перевода: находит русские строки в коде, для которых нет английского перевода в Core/En.cs.
#   python tools/check_translations.py          — список непереведённых строк
#   python tools/check_translations.py --json F — сохранить их в JSON-файл
import re, glob, json, os, sys

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Veylune")
skip = {"LicenseText.cs", "En.cs", "DevTour.cs"}
strlit = re.compile(r'(?<![\\$])"((?:[^"\\\n]|\\.)*)"')

keys = []
for f in glob.glob(os.path.join(root, "**", "*.cs"), recursive=True):
    norm = f.replace(os.sep, "/")
    if os.path.basename(f) in skip or "/obj/" in norm or "/bin/" in norm:
        continue
    s = open(f, encoding="utf-8").read()
    # Служебные строки (слова для сравнения имён и т.п.) помечаются комментарием «// не текст интерфейса»
    s = "\n".join(l for l in s.split("\n") if "// не текст интерфейса" not in l)
    s = re.sub(r"//[^\n]*", "", s)
    for m in strlit.finditer(s):
        t = m.group(1)
        if t.startswith("^") or t.startswith("\\"):  # регулярные выражения — не текст интерфейса
            continue
        if re.search("[А-Яа-яЁё]", t) and t not in keys:
            keys.append(t)

en = open(os.path.join(root, "Core", "En.cs"), encoding="utf-8").read()
found = [m.group(1) for m in re.finditer(r'\["((?:[^"\\]|\\.)*)"\]\s*=', en)]
have = set(found)
dups = sorted({k for k in found if found.count(k) > 1})
if dups:
    print("ПОВТОРЯЮЩИЕСЯ КЛЮЧИ (программа упадёт при запуске):", dups)
have.add("Русский")  # название языка не переводится
missing = [k for k in keys if k not in have]
if len(sys.argv) > 2 and sys.argv[1] == "--json":
    json.dump(missing, open(sys.argv[2], "w", encoding="utf-8"), ensure_ascii=False, indent=0)
print(f"Строк в коде: {len(keys)}, без перевода: {len(missing)}")
for k in missing[:400]:
    print(k)
