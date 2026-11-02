import glob
import json
import os
import wave

AUDIO_DIR = os.path.normpath(r"e:\OurGame\Assets\Resources\Audio")
DATA_DIR = os.path.normpath(r"e:\OurGame\Assets\Resources\Data")

EXPECTED_SFX = [
    ("wind_loop.wav", 4.0),
    ("rain_loop.wav", 3.5),
    ("heartbeat_loop.wav", 1.2),
    ("step_grass.wav", 0.18),
    ("step_concrete.wav", 0.15),
    ("step_wood_creak.wav", 0.35),
    ("step_glass.wav", 0.30),
    ("door_open.wav", 0.45),
    ("door_bash.wav", 0.35),
    ("window_break.wav", 0.55),
    ("barricade_hammer.wav", 0.40),
    ("melee_swing.wav", 0.22),
    ("melee_hit.wav", 0.25),
    ("pistol_shot.wav", 0.45),
    ("shotgun_shot.wav", 0.65),
    ("rifle_shot.wav", 0.50),
    ("reload_click.wav", 0.40),
    ("dry_fire.wav", 0.12),
    ("zombie_groan.wav", 0.85),
    ("zombie_alert.wav", 0.60),
    ("zombie_attack.wav", 0.35),
    ("bandage_wrap.wav", 0.50),
    ("suture_stitch.wav", 0.45),
    ("pill_use.wav", 0.35),
    ("eat_food.wav", 0.45),
    ("drink_water.wav", 0.50),
    ("ui_click.wav", 0.07),
]

print("=== CHECKING TASK 1: SFX FILES ===")
audio_files = sorted(glob.glob(os.path.join(AUDIO_DIR, "*.wav")))
assert len(audio_files) == 27, f"Expected 27 wav files, got {len(audio_files)}"

for filename, expected_dur in EXPECTED_SFX:
    fpath = os.path.join(AUDIO_DIR, filename)
    assert os.path.exists(fpath), f"Missing file: {fpath}"
    with wave.open(fpath, "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        fr = wf.getframerate()
        frames = wf.getnframes()
        dur = frames / fr
        assert ch == 1, f"{filename} channels={ch} != 1"
        assert sw == 2, f"{filename} width={sw} != 2"
        assert fr == 22050, f"{filename} rate={fr} != 22050"
        assert abs(dur - expected_dur) < 0.005, f"{filename} duration {dur} != expected {expected_dur}"
        print(f"OK [SFX]: {filename:<22} {dur:.3f}s, {sw*8}-bit mono, {os.path.getsize(fpath)} bytes")

print("\n=== CHECKING TASK 2: WORLD LORE NOTES ===")
lore_path = os.path.join(DATA_DIR, "world_lore_notes.json")
assert os.path.exists(lore_path), f"Missing lore json at {lore_path}"
with open(lore_path, "r", encoding="utf-8") as f:
    lore_data = json.load(f)

assert "notes" in lore_data, "Missing 'notes' field"
notes = lore_data["notes"]
assert len(notes) == 18, f"Expected 18 notes, got {len(notes)}"

valid_locs = {"Residential", "Pharmacy", "Store", "Warehouse", "Checkpoint", "Cabin"}
ids = set()

for i, note in enumerate(notes):
    assert "id" in note and isinstance(note["id"], str) and note["id"]
    assert note["id"] not in ids, f"Duplicate id: {note['id']}"
    ids.add(note["id"])

    assert "title" in note and isinstance(note["title"], str) and note["title"]
    assert "locationType" in note and note["locationType"] in valid_locs, f"Invalid loc: {note.get('locationType')}"
    assert "dayWritten" in note and isinstance(note["dayWritten"], int)
    assert "author" in note and isinstance(note["author"], str) and note["author"]
    assert "body" in note and isinstance(note["body"], str) and len(note["body"]) > 30

    print(f"OK [LORE {i+1:02d}]: [{note['locationType']:<11}] Day {note['dayWritten']:<2} - {note['title']} ({note['author']}) [{len(note['body'])} chars]")

print("\n>>> ALL 27 WAV AUDIO FILES AND 18 LORE NOTES PASS FULL VERIFICATION! <<<")
