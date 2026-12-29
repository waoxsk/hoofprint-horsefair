import re
from pathlib import Path

# Rescue Horses' story titles as the fair shows them (Window.RescueTitle): fair.rescue.<origin id> = English title.
# Read from the Rescue mod's source when it is there; the list below is the one of Rescue Horses 1.8.0.
RESCUE_180 = [("field", "Left Behind"), ("wire", "The Old Wire Fence"), ("school", "Worn-Out School Horse"), ("storm", "Washed Ashore"),
              ("sport", "Retired Too Soon"), ("hills", "Wild on the Hills"), ("mud", "The Muddy Paddock"), ("auction", "Last Lot at the Auction"),
              ("pet", "Pampered Pet"), ("unwanted", "Unexpected and Unwanted"), ("ditch", "Stuck in the Ditch"), ("drought", "The Dry Paddock"),
              ("wound", "The Wound Nobody Cleaned"), ("flood", "After the Flood"), ("grass", "Too Much Spring Grass"), ("alone", "Broken and Alone"),
              ("pony", "Unwanted Pony")]


def rescue_titles():
    p = Path.home() / "hoofprint-rescue" / "plugin" / "Plugin.cs"
    try:
        found = re.findall(r'^\s*new\("([a-z]+)", "([^"]+)"', p.read_text(encoding="utf-8"), re.M)
        if found: return found
    except OSError:
        pass
    return RESCUE_180


LIT = r'"((?:[^"\\]|\\.)*)"'
# the order of the sections in the language files (the window from top to bottom, then the rest)
ORDER = ["button", "window", "buy", "search", "filter", "gender", "details", "mine", "sell", "form", "task", "hint", "chal",
         "progress", "why", "toast", "note", "journal", "error", "fair"]


def extra(src):
    """Also returns every Tr text of the mod's files, grouped by section (make_lang skips them later as already
    known), so each section is one block in the language files."""
    found = []
    for f in ("Window.cs", "Journal.cs", "Challenges.cs", "Plugin.cs"):
        for k, v in re.findall(r'Tr\.(?:T|F|Game)\(\s*"([\w.]+)"\s*,\s*' + LIT, src.get(f, "")):
            found.append((k, v.replace('\\"', '"').replace("\\\\", "\\")))
    found += table(src)
    seen, out = set(), []
    for sec in ORDER + sorted({k.split(".")[0] for k, _ in found} - set(ORDER)):
        for k, v in found:
            if k.split(".")[0] == sec and k not in seen:
                seen.add(k); out.append((k, v))
    return out


def table(src):
    out = []
    # the challenge tasks of the seller's form (Challenges.cs Kinds): task.<id> = name, task.<id>.hint = grey hint
    c = src["Challenges.cs"]; c = c[c.index("Kinds ="):]; c = c[:c.index("};")]
    for i, label, hint in re.findall(r'new\("(\w+)",\s*"([^"]+)",.*?,\s*"([^"]+)"\),', c):
        out.append(("task." + i, label))
        out.append(("task." + i + ".hint", hint))
    out += [("fair.rescue." + i, t) for i, t in rescue_titles()]
    return out
