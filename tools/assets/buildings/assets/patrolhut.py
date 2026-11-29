"""The ski patrol hut (patrolhut.json; task 4.50), from bldgkit/patrol_hut.py. build_buildings.py names it `patrolhut`."""
from bldgkit import patrol_hut

KIND = "patrol_hut"
LODS = patrol_hut.LODS
SPEC = "patrolhut.json"
WALL = patrol_hut.WALL
GROUND = -0.61   # the AO bake's ground: the hut's grade, 2 ft under its floor (patrolhut.json floor.grade)


def build(spec, lod):
    return patrol_hut.build(spec, lod)
