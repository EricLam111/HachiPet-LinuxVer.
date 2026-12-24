"""Stage the same two skins, speech clips and notices for both native shells."""
import argparse
import json
from pathlib import Path
from shutil import copyfile

ROOT = Path(__file__).resolve().parents[1]
WEB = ROOT / "web"
CODE = "index.html body.js brain.js draw.js gl.js grow.js pet.js skins.js sound.js toy.js ui.js".split()
VOICE = "done_a done_b long_a hang_a pop_a pop_b panic_a hug_a wake_a poke_a".split()
POSES = "hang noodle_free noodle_held noodle_panic noodle_reach noodle_work sit sit_happy sit_hug sit_sleep toy_fish".split()
DOCUMENTS = [
    "LICENSE", "VOICE_LICENSE.md", "ARTWORK_LICENSE.md", "LICENSES/CC-BY-NC-SA-4.0.txt",
    "NOTICE.md", "README.md", "BUILD.md", "CONTRIBUTING.md", "BRIDGE.md",
]


def checked_file(root, relative):
    path = root / relative
    if path.resolve() != path or not path.is_file():
        raise SystemExit(f"Missing file or unexpected link: {relative}")
    return path


def stage(target):
    if target.exists() or target.is_symlink():
        raise SystemExit("Choose a fresh build directory.")
    assets = CODE + [f"voice/{name}.m4a" for name in VOICE]
    for skin in ("anime", "tang"):
        poses = POSES + (["sit_blink"] if skin == "anime" else [])
        info = f"art/{skin}/art.json"
        cfg = json.loads(checked_file(WEB, info).read_text(encoding="utf-8"))
        if sorted(cfg["images"]) != sorted(poses):
            raise SystemExit(f"Unexpected pose list for {skin}")
        assets.append(info)
        assets.extend(f"art/{skin}/{pose}.png" for pose in poses)
    files = [(checked_file(WEB, name), target / name) for name in assets]
    files.extend((checked_file(ROOT, name), target.parent / name) for name in DOCUMENTS)
    for _, dest in files:
        if dest.exists() or dest.is_symlink():
            raise SystemExit(f"Output exists: {dest.name}")
    for src, dest in files:
        dest.parent.mkdir(exist_ok=True, parents=True)
        copyfile(src, dest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("destination", type=Path)
    stage(parser.parse_args().destination)
