"""Puts a "Claude session" key on every free key of one Ulanzi Deck page.

  python fill_deck_page.py <page folder> [<backup folder>]

Ulanzi Studio must be closed: it reads pages only when it starts, and writes them back while it runs.
Keys already on the page are left alone. Without this, drag "Claude session" onto keys in Ulanzi Studio.
"""
import json, os, shutil, subprocess, sys, time, uuid

page = os.path.abspath(sys.argv[1])
MAIN = "com.ulanzi.ulanzistudio.claudealert"
ICON = os.path.join(os.environ["APPDATA"], "Ulanzi", "UlanziDeck", "Plugins",
                    "com.ulanzi.claudealert.ulanziPlugin", "resources", "blank.png").replace("\\", "/")
KEYS = ["%d_%d" % (c, r) for r in range(3) for c in range(5) if (c, r) not in ((3, 2), (4, 2))]  # 3_2 is the wide window

if "UlanziDeck.exe" in subprocess.run(["tasklist", "/FI", "IMAGENAME eq UlanziDeck.exe"], capture_output=True, text=True).stdout \
        and page.lower().startswith(os.environ["APPDATA"].lower()):
    sys.exit("Ulanzi Studio is running; close it first.")
mf = os.path.join(page, "manifest.json")
if len(sys.argv) > 2:
    shutil.copytree(page, os.path.join(sys.argv[2], "page_" + time.strftime("%Y%m%d_%H%M%S")))
with open(mf, encoding="utf-8") as fh:
    data = json.load(fh)
pad = next(c for c in data["Controllers"] if c["Type"] == "Keypad")["Actions"]
added = 0
for k in KEYS:
    if k in pad:
        continue
    pad[k] = {"Action": MAIN + ".session", "ActionID": str(uuid.uuid4()), "ActionParam": {}, "LinkedTitle": True,
              "Name": "Claude session", "Plugin": {"Name": "Claude Alert", "UUID": MAIN, "Version": "1.0.0"},
              "ViewParam": [{"Icon": ICON, "IconRel": "", "Text": ""}]}
    added += 1
tmp = mf + ".new"
with open(tmp, "w", encoding="utf-8") as fh:
    json.dump(data, fh, ensure_ascii=False, separators=(",", ":"))
os.replace(tmp, mf)
print("added %d keys" % added)
