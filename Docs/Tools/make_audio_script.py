"""Writes AudioXL/Robot Rescue - Audio Script.xlsx and the voice-over tables + clip list in the .md from ONE list of lines,
so the sheet and the doc never drift apart. Also checks every key against AudioMapper in Assets/Scripts/SoundManager.cs.
Run:  python Docs/Tools/make_audio_script.py"""
import os
import re
import openpyxl
from openpyxl.styles import Alignment, Font

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
XLSX = os.path.join(ROOT, "AudioXL", "Robot Rescue - Audio Script.xlsx")
MD = os.path.join(ROOT, "AudioXL", "Robot Rescue - Audio Script.md")
A = "robotrescue"

ROWS = [
    "## Opening story (first launch only; 2 slides. The slide captions in the builder's BuildStory() are the same text)",
    ("Iyer's rescue truck is broken. It needs new metal parts!", "Informative", "slide1"),
    ("Let's use a magnet to find the metal parts and fix the truck!", "Encouraging", "slide2"),
    "## Level intros (one line per level, never a level number. The first one is spoken while the tutorial hand shows the same moves)",
    ("Watch the hand! Slide the magnet over a metal part, then press the green button.", "Encouraging", "levelintro1"),
    ("The belt is moving now! Catch the parts the truck needs.", "Excited", "levelintro2"),
    ("Look at the truck! Catch the parts in the right order.", "Informative", "levelintro3"),
    ("A door opens and shuts. Press the button when the light is green!", "Informative", "levelintro4"),
    ("Whoa, this belt can turn around! Catch the parts in order.", "Excited", "levelintro5"),
    "## Correct part (metal, and the part the truck needs; after the correct sound)",
    ("Yes! The axle fits. Look, the wheels spin!", "Excited", "fitted_axle"),
    ("Yay! The gear fits!", "Excited", "fitted_gear"),
    ("Great! The bracket fits!", "Cheerful", "fitted_bracket"),
    ("Well done! The bolt fits!", "Excited", "fitted_bolt"),
    "## Wrong metal part (it sticks, but the truck doesn't need it; after the wrong sound) - one picked at random",
    ("Not this one. Try another part!", "Encouraging", "spare1"),
    ("We don't need that one. Keep looking!", "Encouraging", "spare2"),
    "## Right part, wrong turn (ordered levels; after the wrong sound). The key is the part needed now",
    ("Not yet! First the axle.", "Encouraging", "notyet_axle"),
    ("Not yet! We need the bracket now.", "Encouraging", "notyet_bracket"),
    ("Not yet! We need the gear now.", "Encouraging", "notyet_gear"),
    ("Not yet! We need the bolt now.", "Encouraging", "notyet_bolt"),
    "## Not metal (wood or plastic does not stick; no sound effect, only this line) - one picked at random",
    ("Oops! That's not metal.", "Encouraging", "nostick1"),
    ("That won't stick. Find a metal part!", "Encouraging", "nostick2"),
    ("Wood and plastic don't stick. Try metal!", "Encouraging", "nostick3"),
    "## Shutter door closed (levels with the door) - one picked at random",
    ("The door is shut. Wait for green light!", "Informative", "shutterclosed1"),
    ("Wait for the green light!", "Encouraging", "shutterclosed2"),
    "## Belt turns around (last level) - one picked at random",
    ("Uh oh! The belt is turning around!", "Excited", "reverse1"),
    ("The belt is going the other way!", "Informative", "reverse2"),
    "## Moving-belt hint (after a few empty tries, with the hand)",
    ("Wait a little ahead of the part!", "Encouraging", "leadhint"),
    "## Idle (no touch for 10 s; plays with the hand tutorial) - one picked at random",
    ("Slide the magnet, then press the green button!", "Encouraging", "idle1"),
    ("Can you find a metal part?", "Cheerful", "idle2"),
    ("The robot is waiting. Let's help!", "Encouraging", "idle3"),
    "## Level outro (the robot is safe on the truck, before the win pop-up) - one picked at random",
    ("Yay! You found all the metal parts!", "Cheerful", "levelout1"),
    ("Great job! You did it!", "Cheerful", "levelout2"),
    ("Hooray! Robot rescued!", "Excited", "levelout3"),
    "## Ending story (after the last rescue; 1 slide, its caption in the builder's BuildOutro() is the same text)",
    ("Amazing! You fixed the truck and saved the robot!", "Excited", "finaloutro"),
]

entries = [r for r in ROWS if isinstance(r, tuple)]
keys = [k for _, _, k in entries]
assert len(keys) == len(set(keys)), "duplicate keys"

# --- check against AudioMapper -----------------------------------------------------------------------------------------
src = open(os.path.join(ROOT, "Assets", "Scripts", "SoundManager.cs"), encoding="utf-8").read()
mapper = src[src.index("class AudioMapper"):]
mapper_keys = set(re.findall(r'"([a-z0-9_]+)"', mapper))
missing_rows = sorted(mapper_keys - set(keys))
missing_keys = sorted(set(keys) - mapper_keys)
assert not missing_rows and not missing_keys, f"mapper keys without a row: {missing_rows}; rows without a mapper key: {missing_keys}"

# --- sheet --------------------------------------------------------------------------------------------------------------
wb = openpyxl.Workbook()
ws = wb.active
ws.title = "Sheet1"
ws.append(["voiceover_text", "emotion", "activity_name", "voiceover_title"])
for text, emotion, key in entries:
    assert emotion in ("Excited", "Cheerful", "Encouraging", "Informative"), emotion
    ws.append([text, emotion, A, key])
for col, w in zip("ABCD", (90, 16, 18, 20)):
    ws.column_dimensions[col].width = w
for row in ws.iter_rows():
    for c in row:
        c.font = Font(name="Arial", size=10, bold=c.row == 1)
        c.alignment = Alignment(vertical="top", wrap_text=c.column == 1 and c.row > 1)
wb.save(XLSX)
print(f"{len(entries)} rows -> {XLSX}  (all {len(mapper_keys)} mapper keys covered)")

# --- md: section 2 tables and the clip list, between markers ------------------------------------------------------------
def replace_block(md, begin, end, block):
    return md[:md.index(begin)] + block + md[md.index(end) + len(end):]

B2, E2 = "<!-- voice-script:begin (generated by Docs/Tools/make_audio_script.py) -->", "<!-- voice-script:end -->"
parts = [B2, "", "## 2. Voice-over script", "",
         "Voice direction: a warm, smiling big-sister / big-brother voice for ages 3-6. Slow, clear and short. "
         "Never scolding: wrong picks are always \"try again\". No line says a level number.", ""]
for r in ROWS:
    if isinstance(r, str):
        parts += ["", "### " + r[3:], "", "| Key | Line | Emotion |", "|---|---|---|"]
    else:
        text, emotion, key = r
        parts.append(f"| `{key}` | \"{text}\" | {emotion} |")
parts += ["", E2]

B4, E4 = "<!-- clip-list:begin (generated) -->", "<!-- clip-list:end -->"
clips = "\n".join([B4, "", "```"] + keys + ["```", "", E4])

md = open(MD, encoding="utf-8").read()
md = replace_block(md, B2, E2, "\n".join(parts))
md = replace_block(md, B4, E4, clips)
md = re.sub(r"\(\d+ lines\)", f"({len(entries)} lines)", md)
open(MD, "w", encoding="utf-8").write(md)
print("voice-over tables + clip list ->", MD)
