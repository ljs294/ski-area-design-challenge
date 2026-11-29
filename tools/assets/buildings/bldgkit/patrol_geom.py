"""The ski patrol hut's derived geometry (patrolhut.json; task 4.50), in millimetres, with no Blender: the Gate 1
drawings (lift-reference tools/patrol_drawings.py) and the model (bldgkit/patrol_hut.py) both read these numbers, so
the two cannot disagree.

Frame: u along the ridge (+u the far gable, -u the entry gable and porch), v toward the view side (+v, downhill, the
deck), z up from the finished floor; the origin is the centre of the enclosed footprint on the finished floor.
"""
import math


class Geom:
    def __init__(g, S):
        g.S = S
        g.L, g.Wd = S["footprint"]["length"], S["footprint"]["width"]
        g.hu, g.hv = g.L / 2, g.Wd / 2
        g.plate = S["plate"]
        g.t = S["pitch"][0] / S["pitch"][1]                 # rise over run
        r = S["roof"]
        g.k = r["thick"] / math.cos(math.atan(g.t))         # the roof's thickness, measured plumb
        g.ridgeU = g.plate + g.hv * g.t                     # the roof's underside over the ridge (the gables' apex)
        g.ridgeT = g.ridgeU + g.k                           # its top
        g.eaveV = g.hv + r["eave"]
        g.eaveU = g.plate - r["eave"] * g.t                 # the roof's underside at the eave edge
        g.eaveT = g.eaveU + g.k
        g.upf = -g.hu - S["porch"]["depth"]                 # the porch's front edge
        g.uR0, g.uR1 = g.upf - r["rake"], g.hu + r["rake"]  # the roof's ends
        g.grade, g.deep = S["floor"]["grade"], S["floor"]["postDepth"]
        g.vDeck = g.hv + S["deck"]["depth"]
        g.deckZ0 = -(S["deck"]["board"] + S["deck"]["rim"])  # the deck's and porch floor's underside
        lt = S["leanTo"]
        g.uLT = g.hu + lt["depth"]
        g.ltSlope = (lt["high"] - lt["low"]) / lt["depth"]
        g.uLTR = g.uLT + lt["overhang"]
        g.ops = {o["id"]: o for o in S["openings"]}
        g.railRuns = g._rail_runs()

    def under(g, v):
        """The roof's underside over v."""
        return g.plate + (g.hv - abs(v)) * g.t

    def top(g, v):
        return g.under(v) + g.k

    def ltUnder(g, u):
        lt = g.S["leanTo"]
        return lt["high"] - g.ltSlope * (u - g.hu)

    def stair(g, st):
        """(edge u, direction, riser, tread, steps above grade, steps to postDepth): the stair keeps its pitch on down
        to the posts' depth, so the terrain clips it at the right step on any slope."""
        d = 1 if st["edge"] == "+u" else -1
        u0 = g.hu if d > 0 else g.upf
        r = (0 - g.grade) / st["risers"]
        n_all = int((0 - g.deep) // r)
        return u0, d, r, st["tread"], st["risers"] - 1, n_all

    def wallpt(g, wall, at, z, out=0.0):
        """A point on a wall's outer face: (u, v, z); `at` runs along u on the +-v walls, along v on the +-u walls."""
        if wall == "+v":
            return (at, g.hv + out, z)
        if wall == "-v":
            return (at, -g.hv - out, z)
        if wall == "-u":
            return (-g.hu - out, at, z)
        return (g.hu + out, at, z)

    def _rail_runs(g):
        """The railing's runs: (axis, the fixed coordinate, from, to), on the deck's and porch's open edges, broken at
        the two stairs."""
        S = g.S
        ins = S["railing"]["inset"]
        s2 = [s for s in S["stairs"] if s["edge"] == "-u"][0]
        s1 = [s for s in S["stairs"] if s["edge"] == "+u"][0]
        ve = g.vDeck - ins
        return [("u", ve, g.upf + ins, g.hu),                                    # E1 the view edge
                ("v", g.upf + ins, -g.hv + ins, s2["at"] - s2["width"] / 2),     # E2 the porch front, -v of S2
                ("v", g.upf + ins, s2["at"] + s2["width"] / 2, ve),              # E2, +v of S2
                ("v", g.hu - ins, g.hv, s1["at"] - s1["width"] / 2),             # E3 the deck's end
                ("v", g.hu - ins, s1["at"] + s1["width"] / 2, ve),
                ("u", -g.hv + ins, g.upf + ins, -g.hu)]                          # E4 the porch's back edge

    def rail_posts(g, run):
        """The posts' positions along one run, evenly spaced at most `postSpacing` apart, both ends included."""
        ax, c, a0, a1 = run
        n = max(1, math.ceil((a1 - a0) / g.S["railing"]["postSpacing"]))
        return [a0 + (a1 - a0) * i / n for i in range(n + 1)]
