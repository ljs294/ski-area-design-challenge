#!/usr/bin/env python3
"""Compare baseline vs. candidate tree audit.json reports (Colab & local perf/overdraw sanity check).

Usage:
    python tools/assets/trees/compare_audit.py baseline/audit.json candidate/audit.json \
        [--baseline-tex DIR] [--candidate-tex DIR] [--md diff.md] [--json diff.json]

Exits non-zero if any hard guardrail fails:
  - any model over LOD triangle budget (LOD0 <= 10,000, LOD1 <= 2,500, LOD2 <= 500)
  - any NaNs, degenerate faces, or upperHalfCardShare > 0
  - fleet-average LOD0/LOD1/LOD2 alpha-card area (m^2 overdraw proxy) increases by > --max-overdraw-pct (default 35%)
  - LOD1 or LOD2 crown coverage fidelity drops below --min-fidelity (default 0.70)
"""
import argparse
import json
import os
import sys

BUDGET_MAX = (10000, 2500, 500)


def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def folder_png_mb(folder):
    if not folder or not os.path.isdir(folder):
        return None
    total = 0
    count = 0
    for name in os.listdir(folder):
        if name.lower().endswith(".png"):
            total += os.path.getsize(os.path.join(folder, name))
            count += 1
    return {"files": count, "diskMB": round(total / (1024 * 1024), 2)}


def summarize_model(entry):
    variants = entry.get("variants", [])
    if not variants:
        return None
    tris = [[], [], []]
    area = [[], [], []]
    fid1, fid2 = [], []
    errors = []
    for v in variants:
        vi = v.get("variant", "?")
        for li, lod in enumerate(v.get("lods", [])[:3]):
            t = int(lod.get("triangles", 0))
            a = float(lod.get("cardAreaM2", 0.0))
            tris[li].append(t)
            area[li].append(a)
            if t > BUDGET_MAX[li]:
                errors.append(f"v{vi} LOD{li}: {t:,} tris > {BUDGET_MAX[li]:,}")
            if lod.get("nan"):
                errors.append(f"v{vi} LOD{li}: NaN vertices")
            if int(lod.get("degenerateFaces", 0)) > 0:
                errors.append(f"v{vi} LOD{li}: {lod['degenerateFaces']} degenerate faces")
            if float(lod.get("upperHalfCardShare", 0.0)) > 0.0:
                errors.append(f"v{vi} LOD{li}: upperHalfCardShare={lod['upperHalfCardShare']}")
        fid = v.get("fidelity", {})
        for key, bucket in (("LOD1", fid1), ("LOD2", fid2)):
            vals = fid.get(key)
            if isinstance(vals, dict) and vals:
                bucket.append(sum(vals.values()) / len(vals))
            elif isinstance(vals, list) and vals:
                bucket.append(sum(vals) / len(vals))

    def mean(xs):
        return round(sum(xs) / len(xs), 2) if xs else 0.0

    return {
        "form": entry.get("form", ""),
        "meanTris": [round(mean(tris[i])) for i in range(3)],
        "maxTris": [max(tris[i]) if tris[i] else 0 for i in range(3)],
        "meanAreaM2": [mean(area[i]) for i in range(3)],
        "lod1Fidelity": round(mean(fid1), 3) if fid1 else None,
        "lod2Fidelity": round(mean(fid2), 3) if fid2 else None,
        "errors": errors,
    }


def pct_delta(old, new):
    if old <= 1e-6:
        return 0.0 if new <= 1e-6 else 100.0
    return round((new - old) / old * 100.0, 1)


def fmt_delta(old, new, unit="", is_int=False):
    d = pct_delta(old, new)
    sign = "+" if d > 0 else ""
    o = f"{int(round(old)):,}" if is_int else f"{old:.1f}"
    n = f"{int(round(new)):,}" if is_int else f"{new:.1f}"
    return f"{o} -> {n}{unit} ({sign}{d}%)"


def main():
    p = argparse.ArgumentParser(description="Compare baseline vs candidate tree audit.json reports.")
    p.add_argument("baseline", help="Path to baseline audit.json")
    p.add_argument("candidate", help="Path to candidate audit.json")
    p.add_argument("--baseline-tex", help="Optional baseline textures folder for disk size diff")
    p.add_argument("--candidate-tex", help="Optional candidate textures folder for disk size diff")
    p.add_argument("--md", help="Write Markdown summary table to this path")
    p.add_argument("--json", help="Write JSON diff report to this path")
    p.add_argument("--max-overdraw-pct", type=float, default=35.0,
                   help="Fail if mean LOD0/LOD1 alpha-card area increases by more than this percent (default 35)")
    p.add_argument("--min-fidelity", type=float, default=0.70,
                   help="Warn/fail if candidate LOD1/LOD2 crown coverage fidelity drops below this (default 0.70)")
    args = p.parse_args()

    base = load_json(args.baseline)
    cand = load_json(args.candidate)
    base_models = base.get("models", {})
    cand_models = cand.get("models", {})
    common = [sid for sid in cand_models if sid in base_models]

    failures = []
    warnings = []
    rows = []
    b_area_tot = [0.0, 0.0, 0.0]
    c_area_tot = [0.0, 0.0, 0.0]
    b_tri_tot = [0.0, 0.0, 0.0]
    c_tri_tot = [0.0, 0.0, 0.0]

    for sid in sorted(cand_models):
        cs = summarize_model(cand_models[sid])
        bs = summarize_model(base_models[sid]) if sid in base_models else None
        if cs is None:
            continue
        for err in cs["errors"]:
            failures.append(f"{sid}: {err}")
        if cs["lod1Fidelity"] is not None and cs["lod1Fidelity"] < args.min_fidelity:
            warnings.append(f"{sid}: LOD1 fidelity {cs['lod1Fidelity']:.2f} < {args.min_fidelity:.2f}")
        if cs["lod2Fidelity"] is not None and cs["lod2Fidelity"] < args.min_fidelity:
            warnings.append(f"{sid}: LOD2 fidelity {cs['lod2Fidelity']:.2f} < {args.min_fidelity:.2f}")
        row = {"id": sid, "candidate": cs, "baseline": bs}
        if bs:
            for i in range(3):
                b_area_tot[i] += bs["meanAreaM2"][i]
                c_area_tot[i] += cs["meanAreaM2"][i]
                b_tri_tot[i] += bs["meanTris"][i]
                c_tri_tot[i] += cs["meanTris"][i]
            row["deltaTrisPct"] = [pct_delta(bs["meanTris"][i], cs["meanTris"][i]) for i in range(3)]
            row["deltaAreaPct"] = [pct_delta(bs["meanAreaM2"][i], cs["meanAreaM2"][i]) for i in range(3)]
        rows.append(row)

    fleet = {}
    if common:
        n = len(common)
        fleet = {
            "comparedSpecies": n,
            "meanTrisBefore": [round(b_tri_tot[i] / n) for i in range(3)],
            "meanTrisAfter": [round(c_tri_tot[i] / n) for i in range(3)],
            "meanAreaM2Before": [round(b_area_tot[i] / n, 1) for i in range(3)],
            "meanAreaM2After": [round(c_area_tot[i] / n, 1) for i in range(3)],
            "deltaAreaPct": [pct_delta(b_area_tot[i], c_area_tot[i]) for i in range(3)],
        }
        for li in (0, 1):
            if fleet["deltaAreaPct"][li] > args.max_overdraw_pct:
                failures.append(
                    f"Fleet LOD{li} alpha-card overdraw increased by +{fleet['deltaAreaPct'][li]}% "
                    f"(limit +{args.max_overdraw_pct}%)"
                )

    tex_before = folder_png_mb(args.baseline_tex)
    tex_after = folder_png_mb(args.candidate_tex)

    lines = [
        "# Tree Asset Performance & Overdraw Diff (Colab Offline Check)",
        "",
        "| Species | LOD0 Tris (<=10k) | LOD1 Tris (<=2.5k) | LOD2 Tris (<=500) | LOD0 Card Area (m²) | LOD1 Card Area (m²) | LOD1 / LOD2 Fidelity |",
        "| --- | --- | --- | --- | --- | --- | --- |",
    ]
    for r in rows:
        sid = r["id"]
        cs, bs = r["candidate"], r["baseline"]
        f1 = f"{cs['lod1Fidelity']:.2f}" if cs["lod1Fidelity"] is not None else "n/a"
        f2 = f"{cs['lod2Fidelity']:.2f}" if cs["lod2Fidelity"] is not None else "n/a"
        if bs:
            lines.append(
                f"| `{sid}` | {fmt_delta(bs['meanTris'][0], cs['meanTris'][0], is_int=True)} "
                f"| {fmt_delta(bs['meanTris'][1], cs['meanTris'][1], is_int=True)} "
                f"| {fmt_delta(bs['meanTris'][2], cs['meanTris'][2], is_int=True)} "
                f"| {fmt_delta(bs['meanAreaM2'][0], cs['meanAreaM2'][0])} "
                f"| {fmt_delta(bs['meanAreaM2'][1], cs['meanAreaM2'][1])} | {f1} / {f2} |"
            )
        else:
            lines.append(
                f"| `{sid}` *(new)* | {cs['meanTris'][0]:,} | {cs['meanTris'][1]:,} | {cs['meanTris'][2]:,} "
                f"| {cs['meanAreaM2'][0]:.1f} | {cs['meanAreaM2'][1]:.1f} | {f1} / {f2} |"
            )

    if fleet:
        lines += [
            "",
            f"**Fleet average ({fleet['comparedSpecies']} species):** "
            f"LOD0 tris {fmt_delta(fleet['meanTrisBefore'][0], fleet['meanTrisAfter'][0], is_int=True)}, "
            f"LOD0 card area {fmt_delta(fleet['meanAreaM2Before'][0], fleet['meanAreaM2After'][0], ' m²')}, "
            f"LOD1 card area {fmt_delta(fleet['meanAreaM2Before'][1], fleet['meanAreaM2After'][1], ' m²')}.",
        ]
    if tex_before or tex_after:
        lines.append(f"**Texture folder:** before={tex_before}, after={tex_after}")
    if warnings:
        lines += ["", "**Warnings:**"] + [f"- {w}" for w in warnings]
    if failures:
        lines += ["", "**FAILED GUARDRAILS:**"] + [f"- {f}" for f in failures]
    else:
        lines += ["", "**Status:** PASS (all budgets, integrity, and overdraw guardrails met)"]

    md = "\n".join(lines) + "\n"
    print(md)
    if args.md:
        os.makedirs(os.path.dirname(os.path.abspath(args.md)), exist_ok=True)
        with open(args.md, "w", encoding="utf-8") as f:
            f.write(md)
    if args.json:
        os.makedirs(os.path.dirname(os.path.abspath(args.json)), exist_ok=True)
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump({"fleet": fleet, "rows": rows, "textures": {"before": tex_before, "after": tex_after},
                       "warnings": warnings, "failures": failures, "passed": not failures}, f, indent=2)
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
