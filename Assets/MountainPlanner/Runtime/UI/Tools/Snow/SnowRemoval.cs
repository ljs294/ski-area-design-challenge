using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Bug Bash 2 BB105: what taking one snowmaking part out takes with it, worked out once for the card's Remove, the Remove
    /// tool and the Delete key, so all three say and do the same (<see cref="RemoveSnow"/> is the command).
    /// A gun, a hydrant or an inline pump goes alone. A water line takes the hydrants and inline pumps on it (one a branch
    /// ends on stays, as the branch's end); the guns on those hydrants stay, unhooked, or go with it when asked. A pump
    /// house leaves a junction where its lines met it.
    /// </summary>
    public readonly struct SnowRemoval
    {
        /// <summary>The part, or none when there is no such part.</summary>
        public readonly SnowId Part;
        /// <summary>"Gun", "Hydrant", "Inline pump", "Water line", "Pump house" or "Junction".</summary>
        public readonly string Kind;
        /// <summary>The part's own name where it has one ("Line 3", "H12"), else its kind.</summary>
        public readonly string Name;
        /// <summary>Why it can't be removed (a line's end, a junction lines end on), or null.</summary>
        public readonly string Problem;
        /// <summary>The hydrants and inline pumps on a water line that go with it.</summary>
        public readonly int Hydrants, Pumps;
        /// <summary>The guns on the hydrants that go: they stay unhooked, or go too when asked.</summary>
        public readonly IReadOnlyList<SnowId> Guns;
        /// <summary>Everything the map should light for it: the part, what goes with it, and those guns.</summary>
        public readonly IReadOnlyList<SnowId> Lit;

        SnowRemoval(SnowId part, string kind, string name, string problem, int hydrants, int pumps, IReadOnlyList<SnowId> guns, IReadOnlyList<SnowId> lit)
        {
            Part = part; Kind = kind; Name = name; Problem = problem; Hydrants = hydrants; Pumps = pumps; Guns = guns; Lit = lit;
        }

        public bool Any => !Part.IsNone;
        public bool Allowed => Any && Problem == null;
        /// <summary>A water line or a pump house: the Remove tool asks for a second click before these go.</summary>
        public bool Big => Kind == "Water line" || Kind == "Pump house";

        static readonly SnowId[] None = new SnowId[0];

        public static SnowRemoval Of(SnowNetwork net, SnowId id)
        {
            if (net == null || id.IsNone) return default;
            if (net.FindGun(id) is SnowGun) return new SnowRemoval(id, "Gun", "Gun", null, 0, 0, None, new[] { id });
            if (net.FindPipe(id) is SnowPipe pipe)
            {
                int hydrants = 0, pumps = 0;
                var guns = new List<SnowId>();
                var lit = new List<SnowId> { id };
                foreach (var t in net.TapsOn(pipe.Id))
                {
                    if (net.PipesAt(t.Id).Count > 0) continue;   // a branch ends on it: it stays as the branch's end
                    lit.Add(t.Id);
                    if (t.Kind == SnowNodeKind.Hydrant) hydrants++;
                    else if (t.Kind == SnowNodeKind.Pump) pumps++;
                    if (net.GunOn(t.Id) is SnowGun g) { guns.Add(g.Id); lit.Add(g.Id); }
                }
                // Its own ends go with it where no other line meets them: a free end's hydrant, and that hydrant's gun.
                foreach (var end in pipe.From == pipe.To ? new[] { pipe.From } : new[] { pipe.From, pipe.To })
                {
                    var n = net.FindNode(end);
                    if (n == null || n.IsTap || n.Kind == SnowNodeKind.House || net.PipesAt(end).Count > 1) continue;
                    lit.Add(end);
                    if (n.Kind == SnowNodeKind.Hydrant) hydrants++;
                    if (net.GunOn(end) is SnowGun g) { guns.Add(g.Id); lit.Add(g.Id); }
                }
                return new SnowRemoval(id, "Water line", SnowSnap.Name(pipe), null, hydrants, pumps, guns, lit);
            }
            var house = net.FindHouse(id);
            var node = house == null ? net.FindNode(id) : null;
            if (node != null && node.Kind == SnowNodeKind.House) house = net.FindHouse(node.House);
            if (house != null) return new SnowRemoval(house.Id, "Pump house", house.Name, null, 0, 0, None, new[] { house.Id });
            if (node == null) return default;
            string kind = node.Kind == SnowNodeKind.Hydrant ? "Hydrant" : node.Kind == SnowNodeKind.Pump ? "Inline pump"
                        : node.Kind == SnowNodeKind.Intake ? "Intake" : node.Kind == SnowNodeKind.Outlet ? "Outlet" : "Junction";
            string name = SnowSnap.Label(net, node);
            if (string.IsNullOrEmpty(name)) name = kind;
            if (!node.IsTap) return new SnowRemoval(id, kind, name, "It's a water line's end: remove the line instead.", 0, 0, None, new[] { id });
            if (net.PipesAt(id).Count > 0) return new SnowRemoval(id, kind, name, "A water line ends on it: remove that line first.", 0, 0, None, new[] { id });
            if (net.GunOn(id) is SnowGun on) return new SnowRemoval(id, kind, name, null, 0, 0, new[] { on.Id }, new[] { id, on.Id });
            return new SnowRemoval(id, kind, name, null, 0, 0, None, new[] { id });
        }

        /// <summary>The command: the part, and with <paramref name="withGuns"/> the guns on what goes with it. Null when it can't go.</summary>
        public DesignCommand Command(long revision, bool withGuns)
        {
            if (!Allowed) return null;
            if (!withGuns || Guns.Count == 0) return new RemoveSnow(revision, new[] { Part });
            var ids = new List<SnowId>(Guns.Count + 1);
            ids.AddRange(Guns);   // the guns first: each still stands on its hydrant then
            ids.Add(Part);
            return new RemoveSnow(revision, ids);
        }

        /// <summary>What goes with it, for the card and the tool: "takes 12 hydrants and 1 inline pump; its 12 guns go too".</summary>
        public string Takes(bool withGuns)
        {
            string with = "";
            if (Hydrants > 0) with = SnowSnap.Count(Hydrants, "hydrant");
            if (Pumps > 0) with += (with.Length > 0 ? " and " : "") + SnowSnap.Count(Pumps, "inline pump");
            string guns = Guns == null || Guns.Count == 0 ? ""
                        : withGuns ? (Guns.Count == 1 ? "its gun goes too" : $"its {Guns.Count:N0} guns go too")
                        : (Guns.Count == 1 ? "its gun stays, unhooked" : $"its {Guns.Count:N0} guns stay, unhooked");
            if (with.Length == 0) return guns;
            return "takes " + with + (guns.Length > 0 ? "; " + guns : "");
        }

        /// <summary>The toast once it's gone: "Line 3 removed with 12 hydrants and 12 guns".</summary>
        public string Done(bool withGuns)
        {
            var parts = new List<string>();
            if (Hydrants > 0) parts.Add(SnowSnap.Count(Hydrants, "hydrant"));
            if (Pumps > 0) parts.Add(SnowSnap.Count(Pumps, "inline pump"));
            int guns = Guns?.Count ?? 0;
            if (withGuns && guns > 0) parts.Add(SnowSnap.Count(guns, "gun"));
            string s = Name + " removed";
            if (parts.Count > 0) s += " with " + (parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1]);
            if (!withGuns && guns > 0) s += guns == 1 ? " · its gun is unhooked" : $" · {guns:N0} guns are unhooked";
            return s;
        }
    }
}
