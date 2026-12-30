using System;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// GU-07: the factors a choice is the product of. The ids are stable so the skier card can say *why* it went that way
    /// and a later term (an amenity's pull, a park, fatigue, the walk home) is a new id rather than a new shape.
    /// </summary>
    public enum ChoiceFactor : ushort
    {
        None = 0,
        /// <summary>How well the run's posted rating suits this band: beginners want gentle, experts want steep.</summary>
        Fit = 1,
        /// <summary>The snow on it, with this band's taste (4.07 fills the conditions).</summary>
        Snow = 2,
        /// <summary>How wide it is (beginners and intermediates care; the rest don't).</summary>
        Width = 3,
        /// <summary>How many skiers are already on it, against its comfortable density.</summary>
        Crowd = 4,
        /// <summary>For a lift: how long its line is (LO-04's readout).</summary>
        Wait = 5,
        Amenity = 6,
        Park = 7,
        Fatigue = 8,
        Homing = 9,
    }

    public sealed partial class SimWorld
    {
        /// <summary>How many factors a choice records (every <see cref="ChoiceFactor"/>, by id).</summary>
        public const int ChoiceFactors = 12;

        int[] _optEdge = Array.Empty<int>(), _optScore = Array.Empty<int>();
        int _optCount;
        /// <summary>The factors of the last choice the inspected skier made, permille, for the skier card's "why".</summary>
        int[] _whyFactors = new int[ChoiceFactors];
        int _whyOption = NoOption;

        void AllocChoice(int nodes)
        {
            var net = _guestsNetwork;
            int maxDegree = 0;
            if (net != null)
                for (int v = 0; v < nodes; v++) if (net.EdgeCount[v] > maxDegree) maxDegree = net.EdgeCount[v];
            int room = maxDegree + 2 * Pacing.MaxLifts + 1;   // the lifts up from here and (RD-3) down from here
            if (_optEdge.Length < room) { _optEdge = new int[room]; _optScore = new int[room]; }
        }

        /// <summary>The band every member of the party may ski: its weakest member's (GU-05's gate by the weakest).</summary>
        int PartyBand(int lead)
        {
            int band = _guests.Band[lead];
            for (int s = _guests.Member[lead]; s >= 0; s = _guests.Member[s]) if (_guests.Band[s] < band) band = _guests.Band[s];
            return band;
        }

        /// <summary>
        /// GU-07 v3 (Pacing v24): Hybrid Trail-Map &amp; First-Hand Discovery. The party picks a target trail across the
        /// mountain using public knowledge (difficulty fit, width, length, vertical drop, grooming, public lift waits,
        /// lift ride times, and live transit time) raised to a tunable selectivity exponent, then routes purposefully
        /// toward it via O(1) <see cref="LiveStepTo"/> lookups. On encountering a lift wait past
        /// <see cref="Pacing.ReEvalWaitSeconds"/>, the party performs relative re-evaluation against the rest of the
        /// mountain (GU-08 v3) instead of a blind hard-cliff balk. Falls back to <see cref="LegacyLocalOption"/> when
        /// no skiable trail is reachable (e.g., RD-4 sightseeing ride-down-only gondolas).
        /// </summary>
        int BestOption(int lead, int node, long t)
        {
            var net = _guestsNetwork;
            if (net == null || node < 0 || node >= net.NodeCount) return NoOption;
            EnsureLiveRoutes(t);
            int band = PartyBand(lead);
            int n = net.NodeCount;
            int eCount = net.EdgeFrom.Length;
            int edgeBase = band * eCount;
            int distAt = band * n;

            int target = _guests.TargetEdge[lead];
            bool validTarget = target >= 0 && target < eCount
                               && _edgeMapAppeal[edgeBase + target] > 0
                               && (node == net.EdgeFrom[target] || LiveStepTo(band, node, net.EdgeFrom[target]) != NoOption);
            if (!validTarget)
            {
                target = PickTarget(lead, node, band, t, out int directStep);
                if (directStep != NoOption)
                {
                    if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhy(directStep, band);
                    return directStep;
                }
                if (target < 0) return LegacyLocalOption(lead, node, t);
            }

            int startNode = net.EdgeFrom[target];
            if (node == startNode)
            {
                if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhyTarget(target, node, band, 0);
                return target;
            }

            int step = LiveStepTo(band, node, startNode);
            if (step == NoOption)
            {
                SetPartyTarget(lead, -1, 0, 0);
                return LegacyLocalOption(lead, node, t);
            }

            // GU-08 v3: relative re-evaluation on a lift wait spike (never flee a 15-min line into a 35-min base line).
            if ((step & LiftOption) != 0 && (step & DownOption) == 0)
            {
                int lift = step & ~LiftOption;
                long waitMs = WaitMsOf(lift);
                if (waitMs > (long)Pacing.ReEvalWaitSeconds * 1000L)
                {
                    int liveCostNow = ComputeLiveLiftUpSec(lift);
                    int cachedCost = lift < _liveLiftUpSec.Length ? _liveLiftUpSec[lift] : liveCostNow;
                    int staleDelta = liveCostNow > cachedCost ? liveCostNow - cachedCost : 0;
                    long curUtil = CandidateUtility(lead, node, target, band, staleDelta);
                    long bestAltUtil = 0;
                    int bestAltEdge = -1;
                    int listCount = _bandTrailCount[band];
                    for (int k = 0; k < listCount; k++)
                    {
                        int e = _bandTrailEdges[edgeBase + k];
                        if (e == target) continue;
                        long u = CandidateUtility(lead, node, e, band, 0);
                        if (u > bestAltUtil) { bestAltUtil = u; bestAltEdge = e; }
                    }
                    if (bestAltEdge >= 0 && bestAltUtil * 1000L >= Math.Max(1L, curUtil) * Pacing.ReEvalSwitchMarginPermille)
                    {
                        int altStart = net.EdgeFrom[bestAltEdge];
                        int altStep = node == altStart ? bestAltEdge : LiveStepTo(band, node, altStart);
                        if (altStep != NoOption && altStep != step)
                        {
                            Events.Add(t, SimEventType.SkierBalked, lead, (int)(waitMs / 1000L));
                            PushAvoid(lead, (short)target);
                            SetPartyTarget(lead, -1, 0, 1);
                            int newTarget = PickTarget(lead, node, band, t, out int directStep);
                            if (directStep != NoOption && directStep != step)
                            {
                                if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhy(directStep, band);
                                return directStep;
                            }
                            if (newTarget >= 0)
                            {
                                int ns = net.EdgeFrom[newTarget];
                                int nextStep = node == ns ? newTarget : LiveStepTo(band, node, ns);
                                if (nextStep != NoOption)
                                {
                                    if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhyTarget(newTarget, node, band, 0);
                                    return nextStep;
                                }
                            }
                        }
                    }
                }
            }

            if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhyTarget(target, node, band, 0);
            return step;
        }

        /// <summary>GU-07 v3: keyed weighted draw over all open, base-reachable trails (plus RD-4 sightseeing lifts).</summary>
        int PickTarget(int lead, int node, int band, long t, out int directStep)
        {
            directStep = NoOption;
            var net = _guestsNetwork;
            int eCount = net.EdgeFrom.Length;
            int edgeBase = band * eCount;
            int listCount = _bandTrailCount[band];

            long total = 0;
            int kept = 0;
            int need = listCount + Pacing.MaxLifts;
            if (_pickEdges.Length < need) { _pickEdges = new int[need]; _pickWeights = new long[need]; }
            for (int k = 0; k < listCount; k++)
            {
                int e = _bandTrailEdges[edgeBase + k];
                long w = CandidateUtility(lead, node, e, band, 0);
                if (w <= 0) continue;
                _pickEdges[kept] = e;
                _pickWeights[kept] = w;
                kept++;
                total += w;
            }
            // RD-4 (rule 3): a sightseeing lift leaving this node whose top has no trails for this band, when it carries down.
            if (Pacing.RideDownScore > 0 && node < _nodeBottom.Length)
            {
                int distAt = band * net.NodeCount;
                for (int i = _nodeBottom[node]; i >= 0 && kept < _pickEdges.Length; i = _bottomNext[i])
                {
                    if (!LiftOpenToSkiers(i) || !CarriesDown(i)) continue;
                    int top = Design.Lifts[i].TopNode;
                    if (top < 0 || top >= net.NodeCount || !CanReachBase(top, band)) continue;
                    if (_bestAtNode[distAt + top] > 0) continue;
                    long baseUtil = (long)Pacing.RideDownScore * WaitFactor(WaitMsOf(i)) / 1000L;
                    long w = ApplySelectivity(baseUtil, Pacing.ChoiceSelectivityTenths);
                    if (w <= 0) continue;
                    _pickEdges[kept] = LiftOption | i;
                    _pickWeights[kept] = w;
                    kept++;
                    total += w;
                }
            }
            if (kept == 0 || total <= 0) return -1;

            int ordinal = _guests.Ordinal[lead]++;
            for (int s = _guests.Member[lead]; s >= 0; s = _guests.Member[s]) _guests.Ordinal[s]++;
            ulong key = SimKey.Hash(SeasonSeed, SimKey.ChoiceTag, (ulong)(uint)_guests.PartyId[lead], (ulong)(uint)ordinal);
            long pick = (long)(key % (ulong)total);
            int chosen = _pickEdges[kept - 1];
            for (int k = 0; k < kept; k++)
            {
                pick -= _pickWeights[k];
                if (pick < 0) { chosen = _pickEdges[k]; break; }
            }
            if ((chosen & LiftOption) != 0)
            {
                SetPartyTarget(lead, -1, 0, 0);
                directStep = chosen;
                return -1;
            }
            SetPartyTarget(lead, (short)chosen, 0, 0);
            return chosen;
        }

        int[] _pickEdges = Array.Empty<int>();
        long[] _pickWeights = Array.Empty<long>();

        /// <summary>
        /// GU-07 v3: time-efficiency utility for skiing <paramref name="edge"/> from <paramref name="node"/>:
        /// <c>(MapAppeal × TimeCostRef / (TimeCostRef + LoopSec + TransitWeight × TransitSec)) ^ Selectivity</c>,
        /// with avoid-memory penalty applied to recently disliked/rejected edges. Pure integer arithmetic (SI-09).
        /// </summary>
        long CandidateUtility(int lead, int node, int edge, int band, int extraTargetWaitSec)
        {
            var net = _guestsNetwork;
            int eCount = net.EdgeFrom.Length;
            int appeal = _edgeMapAppeal[band * eCount + edge];
            if (appeal <= 0) return 0;
            int n = net.NodeCount;
            int startNode = net.EdgeFrom[edge];
            int endNode = net.EdgeTo[edge];
            int hub = _nodeToHub[band * n + startNode];
            if (hub < 0 || hub >= _liveHubCap) return 0;
            int tableBase = (band * _liveHubCap + hub) * n;
            int transitSec = node == startNode ? 0 : _transitSec[tableBase + node];
            int loopSec = _transitSec[tableBase + endNode];
            if (transitSec == NoWayHome || loopSec == NoWayHome) return 0;

            long weightedTime = (long)loopSec + extraTargetWaitSec + (long)transitSec * Pacing.TransitTimeWeightPermille / 1000L;
            long refSec = Math.Max(1L, Pacing.TimeCostRefSeconds);
            long baseUtil = (long)appeal * refSec / (refSec + Math.Max(0L, weightedTime));
            if (edge == _guests.AvoidEdge0[lead] || edge == _guests.AvoidEdge1[lead])
                baseUtil = baseUtil * Pacing.AvoidEdgePenaltyPermille / 1000L;
            return ApplySelectivity(baseUtil, Pacing.ChoiceSelectivityTenths);
        }

        /// <summary>
        /// Exact integer power curve (scaled ×100,000 so low weights keep fine resolution) for <paramref name="tenths"/>
        /// in 5..50 (0.5 to 5.0). Uses integer squares/cubes and <see cref="Isqrt"/> with linear interpolation between
        /// half-integer knots — zero floating point or Math.Pow (SI-09).
        /// </summary>
        static long ApplySelectivity(long utilityPermille, int tenths)
        {
            long x = utilityPermille < 1 ? 1 : utilityPermille > 2000 ? 2000 : utilityPermille;
            int t = tenths < 5 ? 5 : tenths > 50 ? 50 : tenths;
            // Knots at 0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 4.5, 5.0 (scaled so x=1000 -> 100_000).
            long r = Isqrt(x * 1000L);                // sqrt(x/1000) * 1000
            int seg = (t - 5) / 5;                    // 0..9
            int frac = (t - 5) % 5;                   // 0..4 (fifths toward next half-step)
            long lo = SelectivityKnot(x, r, seg + 1);
            if (frac == 0 || seg >= 9) return Math.Max(1L, lo);
            long hi = SelectivityKnot(x, r, seg + 2);
            return Math.Max(1L, lo + (hi - lo) * frac / 5L);
        }

        static long SelectivityKnot(long x, long r, int halfSteps)
        {
            // halfSteps = 1 -> x^0.5, 2 -> x^1.0, ..., 10 -> x^5.0; output scaled ×100_000 at x=1000.
            long v = 100_000L;
            int whole = halfSteps >> 1;
            bool half = (halfSteps & 1) != 0;
            for (int i = 0; i < whole; i++) v = v * x / 1000L;
            if (half) v = v * r / 1000L;
            return v;
        }

        /// <summary>
        /// GU-07 v3 (Pacing v25): public trail-map appeal (known before skiing): ability fit × width × length × vertical drop ×
        /// grooming × per-band Mountain Sense snow preview × late-season walk penalty. Crowding remains strictly first-hand.
        /// </summary>
        int MapAppeal(int edge, int band)
        {
            long v = FitFactor(edge, band);
            v = v * WidthFactor(edge, band) / 1000L;
            v = v * LengthFactor(edge) / 1000L;
            v = v * VertFactor(edge, band) / 1000L;
            v = v * GroomFactor(edge, band) / 1000L;
            v = v * SnowSenseFactor(edge, band) / 1000L;
            v = v * WalkFactorOf(edge) / 1000L;
            return (int)Math.Max(1L, Math.Min(2000L, v));
        }

        /// <summary>
        /// GU-07 v3 (Pacing v25): blends blind (1.0×) and true relative snow quality (<see cref="QualityOf"/> ÷
        /// <see cref="StandInQuality"/>) by <see cref="Pacing.BandSnowSensePermille"/>, so experienced skiers intuitively
        /// avoid scraped/icy runs and hunt fresh powder stashes while beginners discover conditions first-hand.
        /// </summary>
        int SnowSenseFactor(int edge, int band)
        {
            int sense = band >= 0 && band < Pacing.BandSnowSensePermille.Length ? Pacing.BandSnowSensePermille[band] : 0;
            if (sense <= 0 || !HasLiveEdgeQuality) return 1000;
            int q = SnowFactor(edge, band);
            long relQ = (long)q * 1000L / StandInQuality;
            long blended = (1000L * (1000 - sense) + relQ * sense) / 1000L;
            return (int)(blended < 250L ? 250L : blended > 1500L ? 1500L : blended);
        }

        int LengthFactor(int edge)
        {
            var net = _guestsNetwork;
            long lenM = net.EdgeLengthMm[edge] / 1000L;
            if (lenM < 200L) lenM = 200L; else if (lenM > 3000L) lenM = 3000L;
            long refM = Math.Max(1L, Pacing.TrailLengthRefMetres);
            long f = 1000L + Pacing.TrailLengthWeightPermille * (lenM - refM) / refM;
            return (int)(f < 600L ? 600L : f > 1600L ? 1600L : f);
        }

        int VertFactor(int edge, int band)
        {
            var net = _guestsNetwork;
            long dropCm = edge < net.EdgeDropCm.Length ? net.EdgeDropCm[edge] : 0;
            long dropM = dropCm / 100L;
            if (dropM < 50L) dropM = 50L; else if (dropM > 1000L) dropM = 1000L;
            long refM = Math.Max(1L, Pacing.TrailVertRefMetres);
            int w = band >= 0 && band < Pacing.BandVertWeightPermille.Length ? Pacing.BandVertWeightPermille[band] : 0;
            long f = 1000L + w * (dropM - refM) / refM;
            return (int)(f < 600L ? 600L : f > 1800L ? 1800L : f);
        }

        int GroomFactor(int edge, int band)
        {
            int trail = _guestsNetwork.EdgeTrail[edge];
            if (trail < 0 || trail >= _trailGroomed.Length || _trailGroomed[trail] == 0) return 1000;
            int bonus = band >= 0 && band < Pacing.BandGroomedBonusPermille.Length ? Pacing.BandGroomedBonusPermille[band] : 0;
            int f = 1000 + bonus;
            return f < 500 ? 500 : f > 1600 ? 1600 : f;
        }

        void SetPartyTarget(int lead, short edge, byte laps, byte bad)
        {
            for (int s = lead; s >= 0; s = _guests.Member[s])
            {
                _guests.TargetEdge[s] = edge;
                _guests.TargetLaps[s] = laps;
                _guests.LastLapBad[s] = bad;
            }
        }

        void PushAvoid(int lead, short edge)
        {
            if (edge < 0 || _guests.AvoidEdge0[lead] == edge) return;
            short prev0 = _guests.AvoidEdge0[lead];
            for (int s = lead; s >= 0; s = _guests.Member[s])
            {
                _guests.AvoidEdge1[s] = prev0;
                _guests.AvoidEdge0[s] = edge;
            }
        }

        /// <summary>
        /// Fallback 1-hop local scorer retained strictly for edge cases with no skiable trail reachable (e.g., RD-4
        /// sightseeing gondola ride-down-only tops and degenerate 0-trail unit test worlds).
        /// </summary>
        int LegacyLocalOption(int lead, int node, long t)
        {
            var net = _guestsNetwork;
            if (net == null || node < 0 || node >= net.NodeCount) return NoOption;
            int band = PartyBand(lead);
            _optCount = 0;
            long total = 0;
            int e0 = net.FirstEdge[node];
            if (e0 >= 0)
                for (int e = e0; e < e0 + net.EdgeCount[node] && _optCount < _optEdge.Length; e++)
                {
                    if (!EdgeAllowed(e, band)) continue;
                    if (!CanReachBase(net.EdgeTo[e], band)) continue;
                    int score = EdgeScore(e, band);
                    if (score <= 0) continue;
                    _optEdge[_optCount] = e; _optScore[_optCount] = score; _optCount++;
                    total += score;
                }
            int bestWaitMs = int.MaxValue, bestWaitLift = -1;
            for (int i = _nodeBottom.Length > node ? _nodeBottom[node] : -1; i >= 0 && _optCount < _optEdge.Length; i = _bottomNext[i])
            {
                if (!LiftOpenToSkiers(i)) continue;
                int top = Design.Lifts[i].TopNode;
                if (top < 0 || top >= net.NodeCount) continue;
                if (!CanReachBase(top, band)) continue;
                int atTop = _bestAtNode[band * net.NodeCount + top];
                if (atTop <= 0 && CarriesDown(i)) atTop = Pacing.RideDownScore;
                if (atTop <= 0) continue;
                long waitMs = WaitMsOf(i);
                if (waitMs < bestWaitMs) { bestWaitMs = (int)Math.Min(int.MaxValue, waitMs); bestWaitLift = i; }
                int score = (int)Math.Max(1, (long)atTop * WaitFactor(waitMs) / 1000);
                _optEdge[_optCount] = LiftOption | i; _optScore[_optCount] = score; _optCount++;
                total += score;
            }
            if (!SkisHome(node, band))
                for (int i = node < _nodeTop.Length ? _nodeTop[node] : -1; i >= 0 && _optCount < _optEdge.Length; i = _topNext[i])
                {
                    if (i >= LiftsNow || !CarriesDown(i)) continue;
                    int bottom = Design.Lifts[i].BottomNode;
                    if (bottom < 0 || bottom >= net.NodeCount || !CanReachBase(bottom, band)) continue;
                    int atBottom = Math.Max(_bestAtNode[band * net.NodeCount + bottom], Pacing.RideDownScore);
                    int score = (int)Math.Max(1, (long)atBottom * WaitFactor(TopWaitMsOf(i)) / 1000);
                    _optEdge[_optCount] = DownOption | i; _optScore[_optCount] = score; _optCount++;
                    total += score;
                }
            if (_optCount == 0 || total <= 0) return NoOption;
            int ordinal = _guests.Ordinal[lead]++;
            for (int s = _guests.Member[lead]; s >= 0; s = _guests.Member[s]) _guests.Ordinal[s]++;
            ulong key = SimKey.Hash(SeasonSeed, SimKey.ChoiceTag, (ulong)(uint)_guests.PartyId[lead], (ulong)(uint)ordinal);
            long pick = (long)(key % (ulong)total);
            int chosen = _optEdge[_optCount - 1];
            for (int k = 0; k < _optCount; k++)
            {
                pick -= _optScore[k];
                if (pick < 0) { chosen = _optEdge[k]; break; }
            }
            if (_inspectSerial != 0 && _guests.Serial[lead] == _inspectSerial) RecordWhy(chosen, band);
            return chosen;
        }

        void RecordWhyTarget(int targetEdge, int node, int band, int extraWaitSec)
        {
            Array.Clear(_whyFactors, 0, _whyFactors.Length);
            _whyOption = targetEdge;
            if (targetEdge < 0 || _guestsNetwork == null || targetEdge >= _guestsNetwork.EdgeFrom.Length) return;
            _whyFactors[(int)ChoiceFactor.Fit] = FitFactor(targetEdge, band);
            _whyFactors[(int)ChoiceFactor.Width] = WidthFactor(targetEdge, band);
            _whyFactors[(int)ChoiceFactor.Snow] = SnowFactor(targetEdge, band);
            _whyFactors[(int)ChoiceFactor.Crowd] = CrowdFactor(targetEdge);
            int loopSec = LiveTransitSec(band, _guestsNetwork.EdgeTo[targetEdge], _guestsNetwork.EdgeFrom[targetEdge]);
            if (loopSec == NoWayHome) loopSec = 0;
            _whyFactors[(int)ChoiceFactor.Wait] = WaitFactor((long)(loopSec + extraWaitSec) * 1000L);
        }

        /// <summary>GU-07: the board-only part of a run's score (no crowd, no wait): what a lift's top is worth.</summary>
        int BoardScore(int edge, int band)
        {
            long v = FitFactor(edge, band);
            v = v * SnowFactor(edge, band) / 1000;
            v = v * WidthFactor(edge, band) / 1000;
            v = v * WalkFactorOf(edge) / 1000;   // GU-07 v2: a late-season walk puts guests off
            return (int)Math.Max(1, v);
        }

        int EdgeScore(int edge, int band)
        {
            var net = _guestsNetwork;
            if (net.EdgeKindOf[edge] == (byte)SimEdgeKind.Path) return 400;   // a path is a way, not a draw
            long v = BoardScore(edge, band);
            v = v * CrowdFactor(edge) / 1000;
            return (int)Math.Max(1, v);
        }

        /// <summary>GU-07: 1 − |the sign's band − its own| ÷ 2, floored so an expert can still ski a green home.</summary>
        int FitFactor(int edge, int band)
        {
            int gap = Math.Abs(_fitBand[edge] - band);
            int v = 1000 - gap * 500;
            return v < Pacing.FitFloor ? Pacing.FitFloor : v;
        }

        /// <summary>GU-07: the snow, with the band's taste. 4.07's conditions fill the taste; until then it is flat.</summary>
        int SnowFactor(int edge, int band) => QualityOf(edge, band);

        /// <summary>GU-07: beginners and intermediates want room; the rest don't mind.</summary>
        int WidthFactor(int edge, int band)
        {
            if (band > 1) return 1000;
            int cm = _guestsNetwork.EdgeWidthCm[edge];
            int v = cm * 1000 / 3048;                      // 100 ft is 1.0
            return v < 500 ? 500 : v > 1200 ? 1200 : v;
        }

        /// <summary>GU-07: 1 ÷ (1 + skiers ÷ its comfortable density), from last tick's counters.</summary>
        int CrowdFactor(int edge)
        {
            int cap = _edgeCrowd[edge];
            int on = _onEdgePrev[edge];
            return (int)((long)cap * 1000 / (cap + on));
        }

        /// <summary>GU-07: 1 ÷ (1 + the wait ÷ WaitHalfScoreSeconds), from LO-04's readout.</summary>
        int WaitFactor(long waitMs)
        {
            long halfMs = (long)Pacing.WaitHalfScoreSeconds * 1000L;
            return (int)(halfMs * 1000 / (halfMs + Math.Max(0, waitMs)));
        }

        /// <summary>GU-02: the factors behind the inspected skier's last choice, for the card's "why".</summary>
        void RecordWhy(int option, int band)
        {
            Array.Clear(_whyFactors, 0, _whyFactors.Length);
            _whyOption = option;
            if ((option & LiftOption) != 0)
            {
                int lift = option & ~LiftOption;
                _whyFactors[(int)ChoiceFactor.Wait] = WaitFactor(WaitMsOf(lift));
                return;
            }
            if ((option & DownOption) != 0)
            {
                _whyFactors[(int)ChoiceFactor.Wait] = WaitFactor(TopWaitMsOf(option & ~DownOption));
                return;
            }
            _whyFactors[(int)ChoiceFactor.Fit] = FitFactor(option, band);
            _whyFactors[(int)ChoiceFactor.Snow] = SnowFactor(option, band);
            _whyFactors[(int)ChoiceFactor.Width] = WidthFactor(option, band);
            _whyFactors[(int)ChoiceFactor.Crowd] = CrowdFactor(option);
        }
    }
}
