"""Compare two startup-trace logs to classify each quad as window-space or book-space.

Run 3 (1280x720) and run 4 (960x720) are the same scene at two widths, both 4:3-capable,
so only the window width varies. A quad whose X tracks the window width is authored in
window space; one whose X does not move is book-space, and its anchor is fixed by the
book's own bounds.

Matching is by UV cell rather than quad index: the same glyph is the same sub-rectangle of
the 512x512 sheet at both sizes, while the index only reflects draw order.
"""
import re
import sys

# Two log formats exist, because the dedup fix changed the label:
#   run 2 and earlier: "ui quad sample1: ..."
#   run 3 onward:      "ui quad 1: ..."
# Both carry identical geometry for the same quad, so one pattern reads either.
QUAD = re.compile(
    r"ui quad (?:sample)?(\d+): kind=(\S+) format=(\d+) texture=(\d+)x(\d+) "
    r"quad=([\d.]+),([\d.]+)\.\.([\d.]+),([\d.]+) size=([\d.]+)x([\d.]+) "
    r"uv=([\d.]+),([\d.]+)\.\.([\d.]+),([\d.]+)"
)


def load(path):
    quads = []
    # A pre-dedup log records the same quad many times over, so collapse exact repeats
    # first. Without this every glyph reads as "ambiguous" simply because a static screen
    # redraws it, which is not ambiguity at all.
    seen = set()
    with open(path, "r", encoding="utf-8", errors="replace") as handle:
        for line in handle:
            m = QUAD.search(line)
            if not m:
                continue
            # Group numbers, named rather than sliced: the first version of this read the
            # quad rectangle out of the texture-size groups and reported every quad at x=512.
            tw, th = float(m.group(4)), float(m.group(5))
            x1, y1, x2, y2 = (float(m.group(i)) for i in (6, 7, 8, 9))
            u0, v0, u1, v1 = (float(m.group(i)) for i in (12, 13, 14, 15))
            quad = {
                "idx": int(m.group(1)),
                "tex": f"{int(tw)}x{int(th)}",
                "x1": x1, "y1": y1, "x2": x2, "y2": y2,
                "w": float(m.group(10)), "h": float(m.group(11)),
                "cell": (round(u1 - u0, 4), round(v1 - v0, 4)),
                "src_w": (u1 - u0) * tw, "src_h": (v1 - v0) * th,
            }
            dedupe = (quad["cell"], round(x1, 2), round(y1, 2),
                      round(quad["w"], 2), round(quad["h"], 2))
            if dedupe in seen:
                continue
            seen.add(dedupe)
            quads.append(quad)
    return quads


def key(q):
    """Identify a glyph by its UV cell, size and texture, independent of draw order."""
    return (q["cell"], round(q["src_w"], 1), round(q["src_h"], 1), q["tex"])


def main():
    wide, narrow = sys.argv[1], sys.argv[2]
    a, b = load(wide), load(narrow)
    print(f"{len(a)} quads at {wide}")
    print(f"{len(b)} quads at {narrow}\n")

    # Prefer unique matches; a repeated UV cell is ambiguous, so require one-to-one.
    #
    # "One-to-one" is too strict on its own: this glyph sheet reuses cells, and the same cell
    # legitimately appears in several rows. Those are still decidable - a repeated cell matched
    # by nearest position in the other log is not an ambiguity, it is a positional match, and
    # only a tie counts as ambiguous.
    seen = {}
    for q in b:
        seen.setdefault(key(q), []).append(q)
    claimed = set()

    tracks, fixed, ambiguous = [], [], []
    for q in a:
        cands = [c for c in seen.get(key(q), []) if id(c) not in claimed]
        if not cands:
            continue
        if len(cands) > 1:
            # Same glyph cell in several rows: nearest position is the match, and a genuine
            # tie stays ambiguous rather than being guessed.
            cands.sort(key=lambda c: abs(c["x1"] - q["x1"]) + abs(c["y1"] - q["y1"]))
            if (abs(cands[0]["x1"] - q["x1"]) + abs(cands[0]["y1"] - q["y1"]) ==
                    abs(cands[1]["x1"] - q["x1"]) + abs(cands[1]["y1"] - q["y1"])):
                ambiguous.append(q)
                continue
        other = cands[0]
        claimed.add(id(other))
        dx = other["x1"] - q["x1"]
        dy = other["y1"] - q["y1"]
        # Window width fell 1280 -> 960, a factor of 0.75. Book-space content keeps its
        # coordinates; window-space content scales by that factor.
        ratio = other["x1"] / q["x1"] if q["x1"] else 0.0
        row = (q, other, dx, dy, ratio)
        # 0.75 with a little tolerance, or sitting near the left edge where ratio is noisy.
        if abs(ratio - 0.75) < 0.02 or (q["x1"] < 40 and abs(dx) < 6):
            tracks.append(row)
        else:
            fixed.append(row)

    def show(title, rows):
        print(f"--- {title} ({len(rows)}) ---")
        for q, other, dx, dy, ratio in sorted(rows, key=lambda r: r[0]["idx"]):
            print(f"  idx {q['idx']:>3}  {q['tex']:>8}  "
                  f"wide x {q['x1']:>7.1f}  narrow x {other['x1']:>7.1f}  "
                  f"dx {dx:>7.1f}  ratio {ratio:>5.3f}")
        print()

    show("TRACKS WINDOW WIDTH (window-space authored)", tracks)
    show("DOES NOT MOVE (book-space authored)", fixed)
    if ambiguous:
        print(f"--- ambiguous, repeated UV cell ({len(ambiguous)}) ---")
        for q in sorted(ambiguous, key=lambda r: r["idx"])[:10]:
            print(f"  idx {q['idx']:>3}  {q['tex']}  x {q['x1']:.1f}")
        print()

    # Per-group stretch, which is what the fix has to reconcile.
    print("--- stretch (drawn aspect / UV-cell aspect) ---")
    for label, rows in (("window-space", tracks), ("book-space", fixed)):
        if not rows:
            continue
        ratios = [q["w"] / q["h"] / (q["src_w"] / q["src_h"]) for q, *_ in rows]
        ratios.sort()
        mid = len(ratios) // 2
        median = ratios[mid] if len(ratios) % 2 else (ratios[mid - 1] + ratios[mid]) / 2
        print(f"  {label:>13}: n={len(ratios):>3}  min {ratios[0]:.3f}  "
              f"median {median:.3f}  max {ratios[-1]:.3f}")


if __name__ == "__main__":
    main()