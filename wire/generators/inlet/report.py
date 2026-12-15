"""Validate completed survey tables, optionally for an explicit ID list."""
import ast
import math
import statistics
import struct
import sys
from collections import Counter
from pathlib import Path
from gallery import read_survey, rows, stations


def alignment(directory, ids):
    # Use unrotated wet river vertices above the sea. This is a measure of
    # raster bias in local directions, independent of the selected bearing.
    aligned = wet = 0
    for seed in ids:
        data = read_survey(directory, seed)
        for i, (level, x, z) in stations(data):
            bed = struct.unpack_from("<H", data, 96 + i*5)[0]
            if 2250 < bed < level:
                error = abs((math.degrees(math.atan2(x, z)) + 22.5) % 45 - 22.5)
                aligned += error <= 2
                wet += 1
    if wet:
        print(f"River velocities within 2° of a lattice axis   {aligned}/{wet}   {aligned/wet:.1%}")


def point(value):
    return tuple(map(float, value.split(",")))


def summarize(label, values):
    print(f"{label}   min {min(values):.2f}   median {statistics.median(values):.2f}"
          f"   max {max(values):.2f}")


def main(directory, ids):
    surveys = {row["seed"]: row for row in rows(directory, "survey.tsv")}
    if not ids:
        ids = list(surveys)
    assert len(set(ids)) == len(ids)
    plans = {seed: {} for seed in ids}
    for p in rows(directory, "sites.tsv"):
        seed = p["seed"]
        if seed not in plans:
            continue
        assert p["cause"] not in plans[seed]
        plans[seed][p["cause"]] = p
        if p["status"] == "ok":
            assert sum(ast.literal_eval(p["rejections"])) == int(p["rank"]) - 1
            assert int(p["bays"]) >= 1200 and float(p["gap_m"]) >= 90
            assert int(p["exterior_m2"]) >= 68000 and int(p["field_sites"]) > 0
        else:
            print(f'No site on {seed} under {p["cause"]}   {p["rejections"]}')
    ranked = Counter()
    rivers = {seed: set() for seed in ids}
    for port in rows(directory, "coast.tsv"):
        seed = port["seed"]
        if seed not in plans:
            continue
        ranked[seed] += 1
        assert int(port["rank"]) == ranked[seed]
        rivers[seed].add(port["catchment"])
        normal = plans[seed]["normal"]
        if normal["status"] == "ok" and port["rank"] == normal["rank"]:
            q = float(port["east_m"]), float(port["north_m"])
            assert math.dist(point(normal["landing"]), q) < 0.015
            assert port["catchment"] == normal["catchment"]
    for seed in ids:
        assert ranked[seed] == int(surveys[seed]["prospects"])
        assert len(rivers[seed]) == int(surveys[seed]["watersheds"])
        normal = plans[seed]["normal"]
        if normal["status"] == "ok":
            assert 1 <= int(normal["rank"]) <= ranked[seed] == int(normal["prospects"])
        else:
            assert sum(ast.literal_eval(normal["rejections"])) == ranked[seed]
    unique = {surveys[s]["geology_and_water"] for s in ids}
    print(f"{len(ids)} islands   {len(unique)} unique surveys   {sum(ranked.values())} ranked offers")
    alignment(directory, ids)
    pairs = [row for row in rows(directory, "similarity.tsv")
             if row["first"] in plans and row["second"] in plans]
    assert len(pairs) == len(ids) * (len(ids)-1) // 2
    if pairs:
        for field in ("north_up_iou", "principal_axis_iou"):
            pair = max(pairs, key=lambda r: float(r[field]))
            print(f'{field}   {pair["first"]} and {pair["second"]}   {pair[field]}')
    valid = [p for p in plans.values() if p["normal"]["status"] == "ok"]
    if not valid:
        return
    sectors = [0] * 8
    rejected = Counter()
    for plan in valid:
        p = plan["normal"]
        x, z = point(p["landing"])
        sectors[int((math.atan2(x, z) / math.tau + 1/16) % 1 * 8)] += 1
        rejected.update(dict(enumerate(ast.literal_eval(p["rejections"]))))
    print(f"Landings from north clockwise   {sectors}")
    print(f"Rejected before winners   {sum(rejected.values())}   {list(rejected.values())}")
    for key in ("rank", "bays", "gap_m", "exterior_m2", "carrying_m"):
        summarize(key, [float(p["normal"][key]) for p in valid])
    for cause in ("closed", "low_flow"):
        both = [(p["normal"], p[cause]) for p in valid if p[cause]["status"] == "ok"]
        changed = sum(a["catchment"] != b["catchment"] for a, b in both)
        print(f"{cause}   {len(both)} viable   {changed} switched watersheds")
        if not both:
            continue
        for key in ("landing", "wheel", "market", "bridge", "exit"):
            moved = [math.dist(point(a[key]), point(b[key])) for a, b in both]
            if cause == "closed" and key == "landing":
                # Geographic coordinates in the table are rounded to centimetres.
                assert min(moved) >= 12 - 0.015
            summarize(f"{key} shift (m)", moved)


if __name__ == "__main__":
    main(Path(sys.argv[1]), sys.argv[2:])
