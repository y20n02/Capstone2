import re, sys
sys.stdout.reconfigure(encoding='utf-8')

with open('Assets/01.Scenes/Hanok_Scene.unity', encoding='utf-8') as f:
    content = f.read()

pattern = re.compile(r'm_Name:\s*"([^"]+)"')
seen = set()
for match in pattern.finditer(content):
    val = match.group(1)
    if r"\u" not in val:
        continue
    try:
        decoded = val.encode('latin-1').decode('unicode_escape')
        seen.add(decoded)
    except: pass

print("=== Hanok_Scene Korean names ===")
for n in sorted(seen):
    print(n)
