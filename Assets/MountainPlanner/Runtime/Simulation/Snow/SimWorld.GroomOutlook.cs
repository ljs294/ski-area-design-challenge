using System;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.37, GO-14 v6 (owner 2026-12-06: "the budget graphic should show the crews you have chosen over the next 24
    /// hours"): the next 24 hours of the crews, for the screen only. From now, each plan in turn: the shift that is out
    /// (its live plan, from now on), then every coming one that starts inside the 24 hours: tonight's swing and night,
    /// tomorrow's day shift. A coming plan is made as the game will make it at that shift's start (the same tasks, crews
    /// and lanes), on a copy, with what the earlier plans leave carried into it: a push goes on from the share they
    /// reach, and a trail they finish is not worked again by the day shift. Nothing here is saved or hashed, and the
    /// live plan and tonight's preview are left as they were.
    /// </summary>
    public sealed partial class SimWorld
    {
        readonly GroomPlanSet _gOutSet = new GroomPlanSet();
        bool _oOn, _oMore, _oDrivesCut, _gOutlooking;
        int _oZero, _oSegs, _oWork, _oTransitLo, _oWant, _oFit, _oTillShort, _oPushCarry, _oCost;
        readonly int[] _oSegShift = new int[GroomView.MaxOutSegs], _oSegFrom = new int[GroomView.MaxOutSegs], _oSegTo = new int[GroomView.MaxOutSegs],
                       _oSegCrews = new int[GroomView.MaxOutSegs];
        readonly uint[] _oSegLanes = new uint[GroomView.MaxOutSegs];
        readonly byte[] _oLane = new byte[GroomView.MaxOut], _oFlags = new byte[GroomView.MaxOut];
        readonly int[] _oFrom = new int[GroomView.MaxOut], _oTo = new int[GroomView.MaxOut], _oTrail = new int[GroomView.MaxOut], _oLeft = new int[GroomView.MaxOut];
        // per layout trail, while the outlook is built: the share done after the plans so far (ppm), the job they finish
        // (0 none), the last job they gave it, its minutes inside the 24 hours and the minutes left over
        int[] _oDoneT = Array.Empty<int>(), _oGotT = Array.Empty<int>(), _oLeftT = Array.Empty<int>();
        byte[] _oFinT = Array.Empty<byte>(), _oJobT = Array.Empty<byte>();

        /// <summary>Tests: the outlook's totals, minutes (work wanted, work that fits, tilling that won't, pushing that carries on).</summary>
        internal (bool On, int Want, int Fit, int TillShort, int PushCarry, int Segments, int Pieces) GroomOutlookTotals =>
            (_oOn, _oWant, _oFit, _oTillShort, _oPushCarry, _oSegs, _oWork + (GroomView.MaxOut - 1 - _oTransitLo));

        void BuildOutlook()
        {
            _oOn = false;
            var L = _trailLayout;
            if (L == null || _fine == null || _gSetting.Length != L.Trails || _gCount == 0 || GroomPreviewOff) return;
            int n = L.Trails;
            if (_oDoneT.Length != n) { _oDoneT = new int[n]; _oGotT = new int[n]; _oLeftT = new int[n]; _oFinT = new byte[n]; _oJobT = new byte[n]; }
            Array.Clear(_oGotT, 0, n); Array.Clear(_oLeftT, 0, n); Array.Clear(_oFinT, 0, n); Array.Clear(_oJobT, 0, n);
            for (int t = 0; t < n; t++) _oDoneT[t] = -1;
            int now = (int)Math.Min(int.MaxValue - 4000, FaceMs / 60_000), end = now + 1440, today = now / 1440;
            _oZero = now; _oSegs = 0; _oWork = 0; _oTransitLo = GroomView.MaxOut - 1; _oMore = false; _oDrivesCut = false; _oCost = 0;
            for (int d = today - 1; d <= today + 1; d++)
            {
                DayTimes(d, out int dayStart, out int dayEnd);
                if (dayEnd > now && dayStart < end && dayEnd > dayStart)
                {
                    bool live = _gNight < 0 && _gDayPlanned == d && _gShiftStart[2] > 0 && now >= _gShiftStart[2] && now < _gShiftEnd[2];
                    if (live) OutCollect(now, end, true);
                    else OutPreview(now, end, true, dayStart, 0, dayEnd);
                }
                NightTimes(d, out int swingStart, out int nightStart, out int nightEnd);
                if (nightEnd > now && swingStart < end && nightEnd > swingStart)
                {
                    if (_gNight == d) OutCollect(now, end, false);
                    else OutPreview(now, end, false, swingStart, nightStart, nightEnd);
                }
            }
            // What each trail is left with goes on its last piece (a trail with no piece at all gets an empty one).
            _oWant = 0; _oFit = 0; _oTillShort = 0; _oPushCarry = 0;
            for (int t = 0; t < n; t++)
            {
                _oFit += _oGotT[t];
                if (_oLeftT[t] <= 0) continue;
                bool push = _oJobT[t] == (byte)GroomJob.Push;
                if (push) _oPushCarry += _oLeftT[t]; else _oTillShort += _oLeftT[t];
                int k = NetIndexOf(t), last = -1;
                if (k < 0) continue;
                for (int p = 0; p < _oWork; p++) if (_oTrail[p] == k && (last < 0 || _oTo[p] > _oTo[last])) last = p;
                if (last < 0)
                {
                    if (_oWork > _oTransitLo) CutDrives();
                    if (_oWork > _oTransitLo) { _oMore = true; continue; }
                    last = _oWork++;
                    _oLane[last] = 255; _oFrom[last] = now; _oTo[last] = now; _oTrail[last] = k; _oFlags[last] = (byte)(push ? 1 : 0);
                }
                _oLeft[last] = _oLeftT[t];
            }
            _oWant = _oFit + _oTillShort + _oPushCarry;
            _oOn = true;
        }

        /// <summary>A coming plan (the night's two shifts, or a day shift), made on the outlook's copy as its shift start would make it.</summary>
        void OutPreview(int now, int end, bool day, int start, int mid, int stop)
        {
            int n = _trailLayout.Trails;
            SwapPlan(_gOutSet);
            _gPreviewing = true; _gOutlooking = true;
            try
            {
                SizeGroomTasks(n);
                if (_gWarned.Length != n) _gWarned = new byte[n]; else Array.Clear(_gWarned, 0, n);
                if (_gTonight.Length != n) _gTonight = new byte[n]; else Array.Clear(_gTonight, 0, n);
                if (day) { _gShiftStart[0] = 0; _gShiftEnd[0] = 0; _gShiftStart[1] = 0; _gShiftEnd[1] = 0; _gShiftStart[2] = start; _gShiftEnd[2] = stop; }
                else { _gShiftStart[0] = start; _gShiftEnd[0] = mid; _gShiftStart[1] = mid; _gShiftEnd[1] = stop; _gShiftStart[2] = 0; _gShiftEnd[2] = 0; }
                var wx = WeatherNow;
                _gSnowing = wx.StormOrdinal >= 0 || (wx.Liquid > 0 && wx.Temp <= 340);
                BuildTasks(day);
                for (int i = 0; i < _kCount; i++)
                {
                    int t = _kTrail[i];
                    if (_oDoneT[t] < 0) continue;   // no earlier plan worked it
                    bool push = _kJob[i] == (byte)GroomJob.Push;
                    // A push the earlier plans finish is done; one they leave part done goes on from there. A trail they
                    // finish is not worked again by the day shift; a later night grooms it afresh.
                    if (push) _kDone[i] = _oFinT[t] == (byte)GroomJob.Push ? 1_000_000 : _oDoneT[t];
                    else if (_oFinT[t] != 0) _kDone[i] = day ? 1_000_000 : 0;
                    else if (_oJobT[t] == (byte)GroomJob.Till) _kDone[i] = _oDoneT[t];
                }
                DecideCrews(day);
                Schedule(Math.Max(start, now), day);
                OutCollect(now, end, day);
            }
            finally
            {
                _gPreviewing = false; _gOutlooking = false;
                SwapPlan(_gOutSet);
            }
        }

        /// <summary>The plan in hand (live, or a coming one on the copy) into the outlook: its shifts, its pieces from now
        /// to the 24 hours' end, and what it leaves each trail.</summary>
        void OutCollect(int now, int end, bool day)
        {
            for (int s = day ? 2 : 0; s < (day ? 3 : 2); s++)
            {
                int a = Math.Max(_gShiftStart[s], now), b = Math.Min(_gShiftEnd[s], end);
                if (b <= a || _oSegs >= GroomView.MaxOutSegs) continue;
                _oSegShift[_oSegs] = s; _oSegFrom[_oSegs] = a; _oSegTo[_oSegs] = b; _oSegCrews[_oSegs] = _gCrews[s];
                uint lanes = 0;
                for (int g = 0; g < _gCount; g++) if (CrewedOn(g, s)) lanes |= 1u << g;
                _oSegLanes[_oSegs] = lanes; _oSegs++;
            }
            _oCost = (int)Math.Min(int.MaxValue, (long)_oCost + _gCost);
            for (int i = 0; i < _kCount; i++)
            {
                int t = _kTrail[i], k = NetIndexOf(t);
                bool push = _kJob[i] == (byte)GroomJob.Push;
                long sum = 0;
                int got = 0, beyond = 0;
                bool any = false;
                for (int p = 0; p < _pCount; p++)
                {
                    if (_pTask[p] != i) continue;
                    any = true;
                    sum += _pPpm[p];
                    int a = Math.Max(_pFrom[p], now), b = Math.Min(_pTo[p], end);
                    beyond += Math.Max(0, _pTo[p] - Math.Max(_pFrom[p], end));
                    if (b <= a) continue;
                    got += b - a;
                    if (k < 0) continue;
                    // BB66 (Bug Bash 2): a piece that goes on from the last one (the same groomer, trail and job, no gap)
                    // joins it, so the view holds the 24 hours with far fewer pieces; the picture is the same.
                    byte lane = (byte)(_pLane[p] / 3), flags = (byte)(push ? 1 : 0);
                    if (_oWork > 0 && _oLane[_oWork - 1] == lane && _oTrail[_oWork - 1] == k && _oFlags[_oWork - 1] == flags && _oTo[_oWork - 1] == a)
                    {
                        _oTo[_oWork - 1] = b;
                        continue;
                    }
                    // Work comes first: the drives give up their room (drawn as gaps; their hours stay in the totals).
                    if (_oWork > _oTransitLo) CutDrives();
                    if (_oWork > _oTransitLo) { _oMore = true; continue; }
                    int o = _oWork++;
                    _oLane[o] = lane; _oFrom[o] = a; _oTo[o] = b; _oTrail[o] = k; _oFlags[o] = flags; _oLeft[o] = 0;
                }
                if (!any && _kDone[i] >= 1_000_000) continue;   // done by an earlier plan: not this one's
                int done = (int)Math.Min(1_000_000, _kDone[i] + sum);
                int need = _kNeed[i] > 0 ? _kNeed[i] : NeedOn(i, 0);
                int left = (int)((long)need * (1_000_000 - done) / 1_000_000);
                _oDoneT[t] = done;
                _oFinT[t] = done >= 1_000_000 ? _kJob[i] : (byte)0;
                _oJobT[t] = _kJob[i];
                _oGotT[t] += got;
                // A push goes on past the 24 hours (its pieces beyond them, and what no piece holds yet); a till that a
                // plan leaves short is short.
                _oLeftT[t] = left + (push ? beyond : 0);
            }
            for (int p = 0; p < _pCount; p++)
            {
                if (_pTask[p] != TransitTask) continue;
                int a = Math.Max(_pFrom[p], now), b = Math.Min(_pTo[p], end);
                if (b <= a) continue;
                if (_oDrivesCut) break;
                byte lane = (byte)(_pLane[p] / 3);
                int last = _oTransitLo + 1;
                if (last < GroomView.MaxOut && _oLane[last] == lane && _oTo[last] == a) { _oTo[last] = b; continue; }
                if (_oTransitLo < _oWork) { CutDrives(); break; }
                int o = _oTransitLo--;
                _oLane[o] = lane; _oFrom[o] = a; _oTo[o] = b; _oTrail[o] = -1; _oFlags[o] = 0; _oLeft[o] = 0;
            }
        }

        /// <summary>BB66: more pieces than the view holds: the drives go (none drawn, so no lane shows some and not others),
        /// and the work keeps the 24 hours on the tab; the screen says the drives aren't drawn.</summary>
        void CutDrives()
        {
            _oDrivesCut = true;
            _oTransitLo = GroomView.MaxOut - 1;
        }

        /// <summary>The outlook into the snapshot's view: minutes from its zero (the minute it was made).</summary>
        void WriteOutlook(GroomView v)
        {
            v.OutOn = _oOn; v.OutMore = _oMore; v.OutDrivesCut = _oOn && _oDrivesCut; v.OutZeroAbsMin = _oZero;
            v.OutSegCount = _oOn ? _oSegs : 0; v.OutCount = 0;
            v.OutWantMin = _oWant; v.OutFitMin = _oFit; v.OutTillShortMin = _oTillShort; v.OutPushCarryMin = _oPushCarry; v.OutCostUsd = _oCost;
            if (!_oOn) return;
            for (int s = 0; s < _oSegs; s++)
            {
                v.OutSegShift[s] = (byte)_oSegShift[s]; v.OutSegCrews[s] = (byte)Math.Min(255, _oSegCrews[s]); v.OutSegLanes[s] = _oSegLanes[s];
                v.OutSegFrom[s] = (short)(_oSegFrom[s] - _oZero); v.OutSegTo[s] = (short)(_oSegTo[s] - _oZero);
            }
            int c = 0;
            for (int p = 0; p < GroomView.MaxOut; p++)
            {
                if (p >= _oWork && p <= _oTransitLo) continue;
                v.OutLane[c] = _oLane[p]; v.OutFlags[c] = _oFlags[p];
                v.OutFrom[c] = (short)(_oFrom[p] - _oZero); v.OutTo[c] = (short)(_oTo[p] - _oZero);
                v.OutTrail[c] = (short)Math.Min(short.MaxValue, _oTrail[p]);
                v.OutLeft[c] = (short)Math.Min(short.MaxValue, _oLeft[p]);
                c++;
            }
            v.OutCount = c;
        }
    }
}
