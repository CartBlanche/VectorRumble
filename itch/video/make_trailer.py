#!/usr/bin/env python3
"""
Cuts the launch trailer from pictures the game saved itself (a DevShots build), with the game's own sounds and music.

    itch/video/capture-trailer.sh cut       (which runs this with the folders it captured)
    /usr/bin/python3 itch/video/make_trailer.py --rocket DIR --mine DIR --open DIR --match DIR --lobby DIR --editor DIR --out FILE

Each DIR holds frames/ (and log.txt, for the sounds): --rocket and --mine are VR_STUNT runs, --open is the match the cold
open, the "nowhere is safe" and the last kill come from, --match the dogfight, --lobby a host's waiting room (VR_BURST
every 0.25 s), --editor the pictures capture-editor.mjs saved of the browser editor (arena/ and ship/). --vertical makes the 9:16 version: gameplay is turned a quarter, so that the chases run down the screen
(space has no up), and the menu and end card are laid out afresh. The moments below are picture numbers in those captures, so new captures need new numbers.
Needs Pillow and ffmpeg.
"""
import argparse
import re
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
WAVES = ROOT / "Content" / "Audio" / "Waves"
FONT = str(ROOT / "Content" / "Fonts" / "Orbitron.ttf")
BANNER = ROOT / "itch" / "banner-1600x400.png"
MUSIC = WAVES / "RacingGame Game Music 1.wav"
FPS, W, H = 60, 1920, 1080
CALL_TO_ACTION = "ENJOY WI-FI / LAN GAMING AGAIN"
ADDRESS = "softsavage.itch.io/vector-rumble"
PLATFORMS = "Windows  -  macOS  -  Linux  -  Android"      # Orbitron has no middle dot
CUES = {"laserBlaster": "tx0_fire1", "rocketFire": "hax2_fire", "asteroidTouch": "damage1", "explosionMedium": "explosion1",
        "explosionLarge": "explosion3", "playerDeath": "explosion2", "playerSpawn": "phase_expire_alt",
        "powerUpSpawn": "menu_back", "hop": "menu_scroll", "powerUpTouch": "weapon_pickup_alt_retro"}

VERTICAL = False
HUD = 95        # game units at the top that hold the scores, which a turned picture leaves out

sounds = []     # (second in the trailer, wave name, playback rate, volume)


def font(size, text, width):
    f = ImageFont.truetype(FONT, size)
    try:
        f.set_variation_by_name("Bold")
    except (OSError, ValueError):
        pass
    while f.getlength(text) > width:
        size -= 2
        f = f.font_variant(size=size)
    return f


def words(image, text, y, size, fill=(255, 255, 255)):
    lines = [text]
    if VERTICAL and font(size, text, 10000).getlength(text) > W - 120:
        # too long for one line: break at the space that leaves the two halves most alike
        space = min((i for i, c in enumerate(text) if c == " "), key=lambda i: abs(len(text) - 2 * i - 1), default=None)
        if space:
            lines = [text[:space], text[space + 1:]]
    f = font(size, max(lines, key=len), W - 120)
    for i, line in enumerate(lines):
        ImageDraw.Draw(image).text((W / 2, y + (i - (len(lines) - 1) / 2) * f.size * 1.3), line, font=f, fill=fill,
                                   anchor="mm", stroke_width=6, stroke_fill=(10, 6, 30))


def caption_y():
    return 1580 if VERTICAL else 940    # a phone's own buttons cover the very bottom of a vertical video


def smooth(keys, n):
    """Camera keys: (picture, centre x, centre y in 1280x720 game units, zoom)."""
    for (a, *p), (b, *q) in zip(keys, keys[1:]):
        if a <= n <= b:
            t = (n - a) / (b - a)
            t = t * t * (3 - 2 * t)
            return [u + (v - u) * t for u, v in zip(p, q)]
    return list(keys[0][1:] if n < keys[0][0] else keys[-1][1:])


def view(path, x, y, zoom):
    image = Image.open(path).convert("RGB")
    s = image.width / 1280
    if VERTICAL:
        # a quarter turn clockwise: game (x, y) is now (720 - y, x)
        image = image.transpose(Image.ROTATE_270)
        zoom = max(zoom, 1.2)
        w, h = image.width / zoom, image.height / zoom
        left = min(max((720 - y) * s - w / 2, 0), (720 - HUD) * s - w)
        top = min(max(x * s - h / 2, 0), image.height - h)
        return image.resize((W, H), Image.LANCZOS, box=(left, top, left + w, top + h))
    w, h = image.width / zoom, image.height / zoom
    left = min(max(x * s - w / 2, 0), image.width - w)
    top = min(max(y * s - h / 2, 0), image.height - h)
    return image.resize((W, H), Image.LANCZOS, box=(left, top, left + w, top + h))


class Capture:
    def __init__(self, folder):
        self.folder = Path(folder)
        self.log = (self.folder / "log.txt").read_text() if (self.folder / "log.txt").exists() else ""

    def picture(self, n, pattern="frame{:03d}.png"):
        return self.folder / "frames" / pattern.format(n)

    def match_sounds(self, first, last, at):
        start = float(re.search(r"\[CAPTURE\] start ([\d.]+)", self.log).group(1))
        for t, cue in re.findall(r"\[SOUND\] ([\d.]+) (\S+)", self.log):
            n = (float(t) - start) * FPS
            if first <= n < last and cue in CUES:
                volume = 0.3 if cue == "laserBlaster" else 0.55
                sounds.append((at + (n - first) / FPS, CUES[cue], 1.0, volume))


def match(capture, first, last, at, caption, keys, hold=None):
    """A stretch of a match; hold = (picture to freeze on, seconds, caption while frozen)."""
    capture.match_sounds(first, last, at)
    if hold:
        # the sounds after the freeze come that much later
        edge = at + (hold[0] - first) / FPS
        for i, (t, *rest) in enumerate(sounds):
            if t >= edge:
                sounds[i] = (t + hold[1], *rest)
    for n in range(first, last):
        image = view(capture.picture(n), *smooth(keys, n))
        if hold and n == hold[0]:
            still = image.copy()
            words(still, hold[2], caption_y(), 84, (255, 190, 70))
            for _ in range(int(hold[1] * FPS)):
                yield still
        if caption and (not hold or n >= hold[0]):
            words(image, caption, caption_y(), 84)
        yield image


def lobby(capture, first, last, at, caption):
    each = 0.125    # the waiting room was saved every 0.25 s and is shown twice as fast
    for i, joined in enumerate((16, 28, 40)):
        sounds.append((at + (joined - first) * each, "menu_select3", 1.0, 0.7))
    total = int((last - first) * each * FPS)
    for k in range(total):
        n = first + int(k / FPS / each)
        z = 1.0 + 0.45 * min(1.0, k / total * 1.6)      # lean in on the list of players
        if VERTICAL:
            # the left column of the screen: title, choices and the players
            column = Image.open(capture.picture(n)).convert("RGB").crop((100, 70, 1020, 962))
            image = Image.new("RGB", (W, H), (3, 3, 12))
            image.paste(column.resize((W, column.height * W // column.width), Image.LANCZOS), (0, 260))
            words(image, caption, 1620, 80, (255, 190, 70))
            yield image
            continue
        image = view(capture.picture(n), 640 - 190 * (z - 1) / 0.45, 360 + 130 * (z - 1) / 0.45, z)
        ImageDraw.Draw(image).rectangle((0, 900, W, H), fill=(3, 3, 12))    # clear of the screen's own button hints
        words(image, caption, 990, 72, (255, 190, 70))
        yield image


def stunt(capture, first, last, at, caption, fire_sound):
    log = capture.log
    places = {int(n): (float(j), float(v)) for n, j, v in re.findall(r"\[STUNT\] at (\d+) jumper (-?\d+) victim (-?\d+)", log)}
    events = {}
    for what, n in re.findall(r"\[STUNT\] (laser|fire|hop|explosion) frame (\d+)", log):
        events.setdefault(what, []).append(int(n))
    fire, hop, boom, end = events["fire"][0], events["hop"][0], events["explosion"][0], max(places)
    jumper = lambda n: places[n][0]
    mid = lambda n: sum(places[n]) / 2
    keys = [(0, mid(0), 360, 2.0), (max(1, fire - 14), mid(max(1, fire - 14)), 360, 2.0), (fire + 22, 450 if fire_sound else mid(fire + 22), 360, 1.15 if fire_sound else 1.5),
            (hop - 26, jumper(hop - 26), 360, 1.8), (hop + 6, jumper(hop + 6), 360, 2.7), (hop + 44, jumper(hop + 44), 360, 2.4),
            (boom - 8, places[boom - 8][1], 360, 2.3), (boom + 20, places[boom][1], 360, 2.3), (boom + 90, mid(boom), 360, 1.5), (end, 640, 360, 1.0)]
    for what, name, rate, volume in (("laser", "tx0_fire1", 1.0, 0.35), ("fire", fire_sound, 1.0, 0.8), ("hop", "menu_scroll", 0.5, 1.6),
                                     ("explosion", "explosion1", 0.65, 0.8), ("explosion", "explosion2", 0.65, 0.8)):
        for n in events.get(what, []):
            if name and first <= n < last:
                sounds.append((at + (n - first) / FPS, name, rate, volume))
    for n in range(first, last):
        image = view(capture.picture(n, "frame{:04d}.png"), *smooth(keys, n))
        words(image, caption, caption_y(), 84)
        yield image


def editor(capture, part, caption, stride, at, crop):
    """The browser editor, a picture at a time (stride 1.5 plays them half as fast again); crop is the part a vertical video keeps."""
    sounds.append((at, "menu_select3", 1.0, 0.7))
    pictures = sorted((Path(capture) / part).glob("*.png"))
    for k in range(int(len(pictures) / stride)):
        shot = Image.open(pictures[int(k * stride)]).convert("RGB")
        image = Image.new("RGB", (W, H), (3, 3, 12))
        if VERTICAL:
            shot = shot.crop(crop)
            image.paste(shot.resize((W, shot.height * W // shot.width), Image.LANCZOS), (0, 300))
            words(image, caption, caption_y(), 76, (255, 190, 70))
        else:
            image.paste(shot.resize((1690, 950), Image.LANCZOS), ((W - 1690) // 2, 8))
            words(image, caption, 1022, 62, (255, 190, 70))
        yield image


def end_card(seconds, at):
    sounds.append((at, "explosion3", 0.8, 0.5))
    card = Image.new("RGB", (W, H), (3, 3, 12))
    banner = Image.open(BANNER).convert("RGB")
    if VERTICAL:
        logo = banner.crop((470, 110, 1130, 270))       # the name and tagline, large
        card.paste(logo.resize((W, logo.height * W // logo.width), Image.LANCZOS), (0, 330))
        for i, line in enumerate(("ENJOY", "WI-FI / LAN", "GAMING AGAIN")):
            words(card, line, 780 + i * 130, 100, (255, 170, 40))
        words(card, "Download it NOW from itch.io", 1220, 56)
        words(card, ADDRESS, 1310, 46, (53, 242, 255))
        words(card, "(Link below)", 1390, 38, (255, 220, 160))
        words(card, PLATFORMS, 1540, 36, (190, 190, 215))
        yield from fade_in(card, seconds)
        return
    card.paste(banner.resize((W, banner.height * W // banner.width), Image.LANCZOS), (0, 70))
    words(card, CALL_TO_ACTION, 690, 88, (255, 170, 40))
    words(card, "Download it NOW from itch.io", 820, 54)
    words(card, ADDRESS, 900, 50, (53, 242, 255))
    words(card, PLATFORMS, 995, 38, (190, 190, 215))
    yield from fade_in(card, seconds)


def fade_in(card, seconds):
    black = Image.new("RGB", (W, H))
    for k in range(int(seconds * FPS)):
        yield Image.blend(black, card, min(1.0, k / (0.35 * FPS)))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("rocket", "mine", "open", "match", "lobby", "editor", "out"):
        parser.add_argument("--" + name, required=True)
    parser.add_argument("--vertical", action="store_true")
    args = parser.parse_args()
    if args.vertical:
        global VERTICAL, W, H
        VERTICAL, W, H = True, 1080, 1920
    opening, dogfight = Capture(args.open), Capture(args.match)

    # each part is told where in the trailer it starts, so that its sounds land with its pictures
    parts = [
        lambda at: match(opening, 735, 900, at, None, [(735, 760, 420, 1.7), (775, 820, 424, 2.2), (900, 800, 420, 1.6)]),
        lambda at: lobby(Capture(args.lobby), 12, 52, at, "SAME WI-FI. CROSS-PLATFORM PLAY."),
        lambda at: match(dogfight, 420, 690, at, "UP TO FOUR PILOTS.", [(420, 660, 300, 1.35), (536, 664, 327, 1.8), (690, 640, 360, 1.2)]),
        lambda at: stunt(Capture(args.rocket), 66, 390, at, "JUMP IT.", "hax2_fire"),
        lambda at: stunt(Capture(args.mine), 96, 470, at, "OR LET THEM FIND IT.", None),
        lambda at: editor(args.editor, "arena", "BUILD YOUR OWN ARENAS...", 1.4, at, (20, 100, 1580, 1040)),
        lambda at: editor(args.editor, "ship", "...AND SHIPS. SHARE THEM.", 1.3, at, (300, 100, 1300, 1000)),
        lambda at: match(opening, 1080, 1290, at, "NOWHERE IS SAFE.", [(1080, 640, 360, 1.0), (1290, 560, 380, 1.3)]),
        lambda at: match(opening, 1375, 1550, at, "EVERY KILL COUNTS.", [(1375, 360, 400, 1.4), (1461, 303, 408, 2.2), (1550, 330, 400, 1.6)],
                         hold=(1448, 1.0, "WAIT FOR IT...")),
        lambda at: end_card(5.0, at),
    ]

    silent = Path(args.out).with_suffix(".silent.mp4")
    encoder = subprocess.Popen(["ffmpeg", "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS),
                                "-i", "-", "-c:v", "libx264", "-crf", "18", "-pix_fmt", "yuv420p", str(silent)], stdin=subprocess.PIPE)
    written = 0
    for part in parts:
        start = written / FPS
        for image in part(start):
            encoder.stdin.write(image.tobytes())
            written += 1
        print(f"part from {start:.2f} s to {written / FPS:.2f} s")
    encoder.stdin.close()
    if encoder.wait():
        sys.exit("encoding failed")

    length = written / FPS
    command = ["ffmpeg", "-v", "error", "-y", "-i", str(silent), "-i", str(MUSIC)]
    chain = [f"[1]aresample=48000,volume=0.3,atrim=0:{length:.3f},afade=t=out:st={length - 1.8:.3f}:d=1.8[m]"]
    for i, (t, name, rate, volume) in enumerate(sounds, 2):
        command += ["-i", str(WAVES / f"{name}.wav")]
        chain.append(f"[{i}]aresample=48000,asetrate={int(48000 * rate)},aresample=48000,volume={volume},adelay={int(t * 1000)}:all=1[s{i}]")
    mix = "[m]" + "".join(f"[s{i}]" for i in range(2, len(sounds) + 2))
    chain.append(f"{mix}amix=inputs={len(sounds) + 1}:duration=longest:normalize=0,alimiter=limit=0.95,apad[a]")
    command += ["-filter_complex", ";".join(chain), "-map", "0:v", "-map", "[a]", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k",
                "-t", f"{length:.3f}", "-movflags", "+faststart", args.out]
    subprocess.run(command, check=True)
    silent.unlink()
    print(f"{args.out}: {length:.1f} s, {len(sounds)} sounds")


if __name__ == "__main__":
    main()
