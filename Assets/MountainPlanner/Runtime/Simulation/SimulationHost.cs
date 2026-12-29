using System;
using System.Threading;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// The real time the host paces itself by, in microseconds from any fixed start. App passes a stopwatch; tests pass a
    /// fake they move by hand. Wall clocks stay out of the simulation (AGENTS.md): this is the one door, and nothing it
    /// says reaches the world's state (TM-03).
    /// </summary>
    public interface IRealTime
    {
        long Microseconds { get; }
    }

    /// <summary>
    /// SI-02: the worker that owns a <see cref="SimWorld"/>. It turns real time into ticks at the chosen speed (TM-02 v2), takes
    /// commands from one queue at tick boundaries (SI-03 v2), runs skips at full fidelity in batches (TM-06 v2, TM-14) and
    /// publishes snapshots through a triple buffer (SI-16). Speed and skips never change a result (TM-03): they change only how
    /// many steps run per real second. When the machine can't keep up the clock runs slower and says so (SI-11 honest
    /// slowdown); nothing queues up to catch up later beyond <see cref="Pacing.MaxBacklogRealTicks"/>.
    ///
    /// Threads: <see cref="Send"/> and <see cref="Latest"/> are for any one reader thread; everything else runs on the worker.
    /// Constructed without a thread (<c>threaded: false</c>), the caller drives <see cref="Service"/> itself (tests, the
    /// headless runner).
    /// </summary>
    public sealed class SimulationHost : IDisposable
    {
        public readonly Pacing Pacing;
        readonly SimWorld _world;
        readonly IRealTime _time;
        readonly CommandQueue _queue;
        readonly SnapshotBuffers _buffers;
        readonly Wake _wake = new Wake();
        /// <summary>SI-17: where the worker's snow tiles wait for the screen (the reader's, allocated once).</summary>
        public readonly TileStagingRing Staging = new TileStagingRing();
        /// <summary>Task 4.08 PR A: where the fine trail snow's tiles wait for the screen's atlas.</summary>
        public readonly FineStagingRing FineStaging = new FineStagingRing();
        readonly Thread _thread;
        volatile bool _stop;

        // ---- the worker's own ----
        long _lastMicros;
        long _accMicros;          // motion microseconds owed
        int _speed = 1;           // active HUD preset (1..4, or 0 for custom fine speed)
        int _requestedMultiplier; // 1..64, or 0 for uncapped Max live-skip speed
        bool _wasDayRate;
        bool _paused = true;
        /// <summary>Held (<see cref="SimCommandKind.Hold"/>): nothing steps, not even a skip, until the release.</summary>
        bool _held;
        bool _dirty = true;
        long _ticksRun;
        SkipKind _skip;
        long _skipFrom, _skipTo;
        // SI-11: what the clock was asked for and what it ran, over about a second
        long _windowStart, _windowAsked, _windowRan;
        int _sustained = 1000;
        // BG-01: per-step timings, µs
        readonly int[] _timings = new int[256];
        readonly int[] _sorted = new int[256];
        int _timingCount, _timingNext;
        long _published;

        /// <summary>The longest a skip batch runs before it publishes its progress, real µs.</summary>
        public const int SkipBatchMicros = 50_000;
        /// <summary>A skip batch's tick cap, for a real-time source that doesn't move (tests).</summary>
        public const int SkipBatchMaxSteps = 20_000;
        /// <summary>TM-03 v2: the longest a Max live-skip batch runs before publishing a live snapshot, real µs.</summary>
        public const int MaxSpeedBatchMicros = 25_000;
        /// <summary>TM-03 v2: a Max live-skip batch's step cap, for a fake clock that doesn't advance during a pass (tests).</summary>
        public const int MaxSpeedBatchMaxSteps = 2_000;

        /// <summary>
        /// Task 4.34: a quiet skip stages no snow or fine tiles for the screen while it runs (the screen shows a dialog, not the
        /// mountain) and stages every tile once when it ends, so the screen updates once. The rings are the screen's, not the
        /// state (SI-17), so the bytes are the same either way (tests prove it). Set by the driver; read by the worker.
        /// </summary>
        public bool QuietSkips { get => _quietSkips; set => _quietSkips = value; }
        volatile bool _quietSkips;

        /// <summary>
        /// Task 4.34: the snow hour's threads while a skip runs (0: <see cref="Pacing.SnowThreads"/>, as in play). Any count
        /// gives the same bytes (BG-02 v4, <see cref="SnowHour"/>); a skip has the machine to itself, play shares it with the frame.
        /// </summary>
        public int SkipSnowThreads { get => _skipSnowThreads; set => _skipSnowThreads = Math.Max(0, value); }
        volatile int _skipSnowThreads;

        /// <summary>Task 4.34 (dev, -skipprofile): time each skip, and keep its report in <see cref="LastSkipProfile"/>.</summary>
        public bool ProfileSkips { get => _profileSkips; set => _profileSkips = value; }
        volatile bool _profileSkips;
        SkipProfile _profile;
        long _profileFromMs;
        /// <summary>The last profiled skip's report (null: none yet), for the log.</summary>
        public string LastSkipProfile => _lastSkipProfile;
        volatile string _lastSkipProfile;

        /// <summary>
        /// Task 4.34: snow and trail tiles the screen hasn't taken yet: due on the worker, or staged and not released. After a
        /// quiet skip the whole field is due at once and reaches the screen over several frames; a report waits for 0. Read
        /// from the main thread (the due counts are plain ints: a moment stale at worst, so the caller asks again).
        /// </summary>
        public long ScreenOwed => _world.Snow.TilesDue + _world.FineTilesDue
                                  + (Staging.Written - Staging.Released) + (FineStaging.Written - FineStaging.Released);

        /// <param name="held">Start held (as <see cref="SimCommandKind.Hold"/>, with no command to race the first Play).</param>
        public SimulationHost(SimWorld world, IRealTime time, bool threaded = true, bool held = false)
        {
            _held = held;
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            Pacing = world.Pacing;
            _requestedMultiplier = Pacing.PresetSpeeds[0];
            _wasDayRate = _world.DayRateNow;
            _queue = new CommandQueue(512);
            _buffers = new SnapshotBuffers(Pacing);
            _lastMicros = _windowStart = _time.Microseconds;
            PublishNow();
            if (threaded)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "Simulation" };
                _thread.Start();
            }
        }

        /// <summary>The world, for the caller of <see cref="Service"/> only (no thread): never touch it while a worker runs.</summary>
        public SimWorld WorldUnsafe => _world;

        /// <summary>Queues a command for the worker (refused, with an event, when the queue is full).</summary>
        public bool Send(in SimCommand c)
        {
            bool ok = _queue.TryAdd(c);
            _wake.Set();
            return ok;
        }

        public bool Send(SimCommandKind kind, long a = 0, object payload = null) => Send(SimCommand.Of(kind, a, payload));

        /// <summary>The newest snapshot (the reader's to hold until it asks again).</summary>
        public SimSnapshot Latest => _buffers.Latest;

        /// <summary>
        /// GU-16: the skiers' places, beside the snapshot. It is its own triple buffer, published by a pointer swap once
        /// a tick, because at thousands of skiers the column is far larger than SI-16's 64 KB (BG-11).
        /// </summary>
        public SkierRenderBuffers SkierRender => _world.SkierRender;


        /// <summary>
        /// What stopped the worker, or null. A thread that throws dies quietly: the clock simply stops, every snapshot
        /// stays as it was, and nothing says why — which is how a crash on one player's save (Gilford, 2026-11-09)
        /// looked like a hang for a quarter of an hour. Whoever is driving reads this and says so.
        /// </summary>
        public Exception Failure { get; private set; }

        void Run()
        {
            try
            {
                while (!_stop)
                {
                    int wait = Service();
                    if (_stop) break;
                    _wake.Wait(wait);
                }
            }
            catch (Exception e)
            {
                Failure = e;
                _stop = true;
            }
        }

        /// <summary>
        /// One pass of the worker: commands, then the ticks the real time owes (or a skip's batch), then a snapshot if
        /// anything changed. Returns how long the worker may wait before the next pass, ms (−1: until a command).
        /// </summary>
        public int Service()
        {
            long now = _time.Microseconds;
            long dt = Math.Max(0, now - _lastMicros);
            _lastMicros = now;
            TakeCommands();
            int wait;
            if (_held) wait = -1;   // until the release wakes it; the real time that passes meanwhile is owed to no one
            else if (_skip != SkipKind.None)
            {
                RunSkipBatch();
                wait = _skip != SkipKind.None ? 0 : NextWait();
            }
            else if (!_paused && MaxSpeedMode)
            {
                RunMaxBatch();
                wait = (!_paused && !_held && MaxSpeedMode) ? 0 : NextWait();
            }
            else
            {
                if (!_paused) RunOwed(dt);
                wait = NextWait();
            }
            UpdateSustained(now);
            // SI-17: the snow's due tiles to the screen, after the steps (and while paused, so an edit's snow still shows).
            bool quiet = _quietSkips && _skip != SkipKind.None;
            if (!quiet && _world.StageSnow(Staging, _paused || _held || _skip != SkipKind.None) > 0) _dirty = true;
            if (!quiet && _world.StageFine(FineStaging) > 0) _dirty = true;
            // Task 4.15 (HY-08): a snowmaking solve asked for while paused lands now, not after ticks that never come.
            if ((_paused || _held) && _world.SolveSnowNow()) _dirty = true;
            if (_dirty)
            {
                long p0 = _profile != null ? _time.Microseconds : 0;
                PublishNow();
                if (_profile != null) _profile.PublishUs += _time.Microseconds - p0;
            }
            // Tiles still due (the ring is full, or a tile staged a moment ago): come back soon rather than sleep. Task 4.08: the
            // fine trail tiles too, or a paint while paused waits for the next command to reach the screen (finding PA-1).
            if (!quiet && (_world.Snow.TilesDue > 0 || _world.FineTilesDue > 0) && (wait < 0 || wait > 10)) wait = 10;
            return wait;
        }

        bool MaxSpeedMode => _requestedMultiplier == 0;

        int EffectiveMultiplier(out bool nightCapped)
        {
            if (MaxSpeedMode)
            {
                nightCapped = false;
                return Pacing.Speeds[Pacing.Speeds.Length - 1];
            }
            if (!_world.DayRateNow && _requestedMultiplier > Pacing.MaxNightSpeed)
            {
                nightCapped = true;
                return Pacing.MaxNightSpeed;
            }
            nightCapped = false;
            return _requestedMultiplier;
        }

        int PresetForMultiplier(int mult)
        {
            for (int i = 0; i < Pacing.PresetSpeeds.Length; i++)
                if (Pacing.PresetSpeeds[i] == mult) return i + 1;
            return 0;
        }

        int NextWait()
        {
            if (_paused) return -1;
            if (MaxSpeedMode) return 0;
            long tickMicros = Pacing.TickMs * 1000L;
            long need = tickMicros - _accMicros;
            int perSecond = EffectiveMultiplier(out _);
            long realMicros = need <= 0 ? 0 : need / Math.Max(1, perSecond);
            return (int)Math.Max(1, Math.Min(20, realMicros / 1000));
        }

        void TakeCommands()
        {
            while (_queue.TryTake(out var c))
            {
                _dirty = true;
                if (c.IsHosts) { HostCommand(c); continue; }
                // SI-03 v2: while paused (and between steps) a world command applies at once; while running it waits for the
                // next tick's start. Both stamp it with the tick it took effect at.
                if (_paused || _held || _skip != SkipKind.None) _world.ApplyNow(c);
                else _world.Stage(c);
            }
        }

        void HostCommand(in SimCommand c)
        {
            switch (c.Kind)
            {
                case SimCommandKind.SetSpeed:
                    _speed = (int)Math.Max(1, Math.Min(Pacing.PresetSpeeds.Length, c.A));
                    _requestedMultiplier = Pacing.PresetSpeeds[_speed - 1];
                    _paused = false;
                    break;
                case SimCommandKind.SetSpeedMultiplier:
                {
                    int maxMult = Pacing.Speeds[Pacing.Speeds.Length - 1];
                    int m = (int)Math.Max(0, Math.Min(maxMult, c.A));
                    _requestedMultiplier = m;
                    _speed = PresetForMultiplier(m);
                    _paused = false;
                    break;
                }
                case SimCommandKind.Pause:
                    _paused = true;
                    break;
                case SimCommandKind.Resume:
                    _paused = false;
                    break;
                case SimCommandKind.TogglePause:
                    _paused = !_paused;
                    break;
                case SimCommandKind.SkipToMorning:
                case SimCommandKind.SkipToNextThird:
                case SimCommandKind.SkipToNextMonth:
                {
                    var kind = c.Kind == SimCommandKind.SkipToMorning ? SkipKind.Morning
                        : c.Kind == SimCommandKind.SkipToNextThird ? SkipKind.NextThird : SkipKind.NextMonth;
                    if (_skip != SkipKind.None || !_world.SkipTarget(kind, out long target)) { _world.Reject(c, SimRefusal.SkipNotAllowed); break; }
                    _skip = kind;
                    _skipFrom = _world.FaceMs;
                    _skipTo = target;
                    _world.Events.Add(_world.Tick, SimEventType.SkipStarted, -1, target, (ushort)kind);
                    break;
                }
                case SimCommandKind.SaveState:
                    if (c.Payload is SimStateRequest request) request.Answer(_world);
                    break;
                case SimCommandKind.Hold:
                    _held = true;
                    break;
                case SimCommandKind.Release:
                    _held = false;
                    _accMicros = 0;   // nothing is owed from the hold
                    break;
                case SimCommandKind.CancelSkip:
                    if (_skip == SkipKind.None) { _world.Reject(c, SimRefusal.NoChange); break; }
                    _world.Events.Add(_world.Tick, SimEventType.SkipCancelled, -1, _world.FaceMs, (ushort)_skip);
                    EndSkip();
                    break;
            }
        }

        /// <summary>Ticks the real time owes at the effective speed, each step timed (BG-01); the backlog is capped (honest slowdown).</summary>
        void RunOwed(long realMicros)
        {
            bool isDay = _world.DayRateNow;
            if (isDay != _wasDayRate)
            {
                _wasDayRate = isDay;
                _accMicros = 0;   // never carry a high-speed day backlog into the 240x night clock (or vice versa)
            }
            long perSecond = EffectiveMultiplier(out _);
            long tickMicros = Pacing.TickMs * 1000L;
            long asked = realMicros * perSecond;
            _windowAsked += asked;
            _accMicros += asked;
            long cap = perSecond * Pacing.MaxBacklogRealTicks * tickMicros;
            if (_accMicros > cap) _accMicros = cap;
            while (_accMicros >= tickMicros && !_stop && !_held && !_paused && !MaxSpeedMode)
            {
                long owed = _accMicros / tickMicros;
                int k = RunStep((int)Math.Min(owed, Pacing.IdleTickFactor));
                _accMicros -= k * tickMicros;
                _windowRan += k * tickMicros;
                // Entering night from a high-speed day clears leftover backlog immediately so night stays normalized.
                if (_world.DayRateNow != _wasDayRate)
                {
                    bool nowDay = _world.DayRateNow;
                    _wasDayRate = nowDay;
                    if (!nowDay) { _accMicros = 0; break; }
                }
                // A command arriving mid-backlog takes effect at the next tick, not after the whole backlog.
                if (_queue.Count > 0) TakeCommands();
                if (_skip != SkipKind.None) break;
            }
        }

        /// <summary>TM-03 v2: Preset 4 Max live-skip mode runs bounded worker batches while publishing live snapshots.</summary>
        void RunMaxBatch()
        {
            long start = _time.Microseconds;
            int steps = 0;
            _accMicros = 0;
            while (!_stop && !_held && !_paused && MaxSpeedMode && _skip == SkipKind.None)
            {
                RunStep(Pacing.IdleTickFactor);
                if (++steps >= MaxSpeedBatchMaxSteps || _time.Microseconds - start >= MaxSpeedBatchMicros) break;
                if (_queue.Count > 0) { TakeCommands(); if (_skip != SkipKind.None || _held || _paused || !MaxSpeedMode) break; }
            }
            _wasDayRate = _world.DayRateNow;
        }

        void RunSkipBatch()
        {
            long start = _time.Microseconds;
            int steps = 0;
            _world.SnowThreadsNow = _skipSnowThreads;   // task 4.34: the hour's threads while the skip runs
            if (_profileSkips && _profile == null) { _profile = new SkipProfile(_time); _profileFromMs = _world.FaceMs; }
            _world.Profile = _profile;
            try
            {
                while (_world.FaceMs < _skipTo && !_stop)
                {
                    RunStep(Pacing.IdleTickFactor);
                    if (++steps >= SkipBatchMaxSteps || _time.Microseconds - start >= SkipBatchMicros) break;
                    if (_queue.Count > 0) { TakeCommands(); if (_skip == SkipKind.None || _held) return; }
                }
            }
            finally
            {
                _world.SnowThreadsNow = 0;
                _world.Profile = null;
                if (_profile != null) { _profile.Batches++; _profile.BatchUs += _time.Microseconds - start; }
            }
            if (_world.FaceMs >= _skipTo)
            {
                _world.Events.Add(_world.Tick, SimEventType.SkipFinished, -1, _world.FaceMs, (ushort)_skip);
                EndSkip();
            }
        }

        void EndSkip()
        {
            // Task 4.34: a quiet skip staged nothing; the screen takes the whole field (and the trails' fine snow) once, now.
            if (_quietSkips) _world.StageEverything();
            if (_profile != null)
            {
                _lastSkipProfile = _profile.Report((_world.FaceMs - _profileFromMs) / SimWorld.DayMs);
                _profile = null;
            }
            _skip = SkipKind.None;
            _accMicros = 0;   // the skip landed: nothing owed from before it (the player's speed and pause stay as they were)
            _dirty = true;
        }

        int RunStep(int maxTicks)
        {
            long t0 = _time.Microseconds;
            int k = _world.Step(maxTicks);
            long t1 = _time.Microseconds;
            if (_world.Profile != null) { _world.Profile.StepUs += t1 - t0; _world.Profile.Ticks += k; }
            int per = (int)Math.Min(int.MaxValue, (t1 - t0) / Math.Max(1, k));
            _timings[_timingNext] = per;
            _timingNext = (_timingNext + 1) & 255;
            if (_timingCount < 256) _timingCount++;
            _ticksRun += k;
            _dirty = true;
            return k;
        }

        void UpdateSustained(long now)
        {
            if (now - _windowStart < 1_000_000) return;
            if (!_paused && _skip == SkipKind.None && _windowAsked > 0)
            {
                int s = (int)Math.Min(1000, _windowRan * 1000 / _windowAsked);
                if (s != _sustained) { _sustained = s; _dirty = true; }
            }
            _windowStart = now;
            _windowAsked = _windowRan = 0;
        }

        void PublishNow()
        {
            var s = _buffers.Back;
            _world.Write(s);
            // GU-16 v2 (4.13): the skiers' places go over with every snapshot, beside it, so the screen draws the same tick.
            _world.PublishSkierRender();
            int eff = EffectiveMultiplier(out bool nightCapped);
            s.Seq = ++_published;
            s.Speed = _speed;
            s.TicksPerRealTick = eff;
            s.RequestedMultiplier = _requestedMultiplier;
            s.MaxSpeedMode = MaxSpeedMode;
            s.NightRateCapped = nightCapped;
            s.Paused = _paused;
            s.Held = _held;
            s.SustainedPermille = _sustained;
            s.Skip = _skip;
            long span = _skipTo - _skipFrom;
            s.SkipPermille = _skip == SkipKind.None || span <= 0 ? 0 : (int)Math.Min(1000, (_world.FaceMs - _skipFrom) * 1000 / span);
            s.TicksRun = _ticksRun;
            s.StagedTiles = Staging.Written;
            s.FineStagedTiles = FineStaging.Written;
            Timings(out s.TickMeanMicros, out s.TickP99Micros);
            _buffers.Publish();
            _dirty = false;
        }

        void Timings(out int mean, out int p99)
        {
            mean = p99 = 0;
            if (_timingCount == 0) return;
            long sum = 0;
            for (int i = 0; i < _timingCount; i++) { _sorted[i] = _timings[i]; sum += _timings[i]; }
            mean = (int)(sum / _timingCount);
            // Selected in place, not sorted: Unity's Mono allocates in Array.Sort (~128 B a publish, task 4.13's garbage).
            p99 = Select(_sorted, _timingCount, Math.Min(_timingCount - 1, _timingCount * 99 / 100));
        }

        /// <summary>The <paramref name="k"/>-th smallest of the first <paramref name="n"/> values (Hoare's quickselect, in place).</summary>
        internal static int Select(int[] a, int n, int k)
        {
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int pivot = a[(lo + hi) >> 1], i = lo, j = hi;
                while (i <= j)
                {
                    while (a[i] < pivot) i++;
                    while (a[j] > pivot) j--;
                    if (i <= j) { int t = a[i]; a[i] = a[j]; a[j] = t; i++; j--; }
                }
                if (k <= j) hi = j;
                else if (k >= i) lo = i;
                else break;
            }
            return a[k];
        }

        public void Dispose()
        {
            _stop = true;
            _wake.Set();
            _thread?.Join(2000);
            _wake.Dispose();
        }
    }

    /// <summary>
    /// SI-12 v2: a save's request for the simulation's state. The worker answers at the next tick boundary (between steps,
    /// or at once while paused); the caller waits a bounded time and saves without a simulation if it never comes. It's left
    /// to the collector, never disposed: a late answer must find its signal still there.
    /// </summary>
    public sealed class SimStateRequest
    {
        readonly ManualResetEventSlim _done = new ManualResetEventSlim(false);
        SimStateCapture _capture;
        byte[] _bytes;
        /// <summary>The state's bytes: encoded on first read, on the reader's thread (the save's task), not the worker's.</summary>
        public byte[] Bytes
        {
            get
            {
                if (_bytes == null && _capture != null)
                {
                    try { _bytes = _capture.Encode(); }
                    catch (Exception e) { Error = e.Message; }
                }
                return _bytes;
            }
        }
        public string Error { get; private set; } = "";
        /// <summary>After <see cref="Bytes"/>: the encoded blocks' sizes (the save's log).</summary>
        public string BlockSizes => _capture?.BlockSizes ?? "";

        internal void Answer(SimWorld w)
        {
            try
            {
                _capture = w.CaptureState();   // the worker only copies (task 4.07 PR A2)
                w.Events.Add(w.Tick, SimEventType.StateSaved, -1, 0);
            }
            catch (Exception e) { Error = e.Message; }
            _done.Set();
        }

        /// <summary>Waits up to <paramref name="milliseconds"/> for the worker's copy of the state; true when it came. The
        /// encoding happens at the first read of <see cref="Bytes"/>.</summary>
        public bool Wait(int milliseconds) => _done.Wait(milliseconds) && _capture != null;
    }

    /// <summary>
    /// The sun's clock from the simulation (0.3 §10's promise): <see cref="IGameClock"/> fed on the main thread from each
    /// snapshot, the label date as the sun's (WX-04).
    /// </summary>
    public sealed class SimGameClock : IGameClock
    {
        public ViewTime Now { get; private set; }
        public event Action<ViewTime> Changed;

        /// <summary>Takes a snapshot's time; true (and <see cref="Changed"/>) when it moved.</summary>
        public bool Feed(SimSnapshot s)
        {
            if (s == null) return false;
            var t = new ViewTime(s.ViewYear, s.ViewDayOfYear, s.SecondOfDay);
            if (t == Now) return false;
            Now = t;
            Changed?.Invoke(t);
            return true;
        }
    }

    /// <summary>
    /// RP-07 v2/v3's render clock: maintains two synchronized tracks per lift — exact sim rope travel
    /// (<see cref="SimSeconds"/> / <see cref="Seconds"/>) interpolated between the two newest snapshots, and a
    /// presentation-only visual rope clock (<see cref="VisualSeconds"/>) capped at <see cref="Pacing.MaxVisualChairSpeed"/>
    /// that stops immediately on pause/hold/closing and smoothly phase-locks back (modulo carrier interval, forward-only)
    /// when speed drops back to or below the cap. Engine-free and allocation-free after construction.
    /// </summary>
    public sealed class RopeClock
    {
        readonly ulong[] _newIds, _oldIds, _visIds;
        readonly long[] _newMs, _oldMs;
        readonly LiftRunState[] _newState;
        readonly int[] _newIntervalMs;
        readonly double[] _visMs, _visScratch, _prevSimMs, _prevSimScratch;
        readonly int _maxVisualChairSpeed;
        int _newCount, _oldCount, _visCount;
        long _newTick = -1, _oldTick = -1, _seq = -1;
        double _drawTick;
        int _ticksPerSecond;
        bool _paused, _held, _maxMode;

        public RopeClock(Pacing p)
        {
            _maxVisualChairSpeed = Math.Max(1, p.MaxVisualChairSpeed);
            _newIds = new ulong[p.MaxLifts]; _oldIds = new ulong[p.MaxLifts]; _visIds = new ulong[p.MaxLifts];
            _newMs = new long[p.MaxLifts]; _oldMs = new long[p.MaxLifts];
            _newState = new LiftRunState[p.MaxLifts];
            _newIntervalMs = new int[p.MaxLifts];
            _visMs = new double[p.MaxLifts]; _visScratch = new double[p.MaxLifts];
            _prevSimMs = new double[p.MaxLifts]; _prevSimScratch = new double[p.MaxLifts];
        }

        /// <summary>The tick the simulation layer is drawn at.</summary>
        public double DrawTick => _drawTick;

        /// <summary>True when visual chair motion is currently capped below the simulation speed.</summary>
        public bool VisualCapped { get; private set; }

        /// <summary>Once a frame: the newest snapshot and the real seconds since the last frame.</summary>
        public void Advance(SimSnapshot s, double realSeconds, int tickMs)
        {
            if (s != null && s.Seq != _seq)
            {
                _seq = s.Seq;
                if (s.Tick != _newTick)
                {
                    Array.Copy(_newIds, _oldIds, _newCount); Array.Copy(_newMs, _oldMs, _newCount);
                    _oldCount = _newCount; _oldTick = _newTick;
                    _newCount = s.LiftCount;
                    Array.Copy(s.LiftIds, _newIds, _newCount); Array.Copy(s.RunMs, _newMs, _newCount);
                    Array.Copy(s.LiftStates, _newState, _newCount); Array.Copy(s.IntervalMs, _newIntervalMs, _newCount);
                    _newTick = s.Tick;
                    if (_oldTick < 0)
                    {
                        _oldTick = _newTick;
                        Array.Copy(_newIds, _oldIds, _newCount); Array.Copy(_newMs, _oldMs, _newCount);
                        _oldCount = _newCount;
                        _drawTick = _newTick;
                    }
                }
                else
                {
                    // Same tick, a new design (lifts added or gone): take the newest ropes as they are.
                    _newCount = s.LiftCount;
                    Array.Copy(s.LiftIds, _newIds, _newCount); Array.Copy(s.RunMs, _newMs, _newCount);
                    Array.Copy(s.LiftStates, _newState, _newCount); Array.Copy(s.IntervalMs, _newIntervalMs, _newCount);
                }
                // Reconcile per-lift visual clocks by ID without allocating.
                for (int i = 0; i < _newCount; i++)
                {
                    int prev = Find(_visIds, _visCount, _newIds[i]);
                    if (prev >= 0)
                    {
                        _visScratch[i] = _visMs[prev];
                        _prevSimScratch[i] = _prevSimMs[prev];
                    }
                    else
                    {
                        double init = SimMsAtIndex(i);
                        _visScratch[i] = init;
                        _prevSimScratch[i] = init;
                    }
                }
                Array.Copy(_newIds, _visIds, _newCount);
                Array.Copy(_visScratch, _visMs, _newCount);
                Array.Copy(_prevSimScratch, _prevSimMs, _newCount);
                _visCount = _newCount;

                _paused = s.Paused;
                _held = s.Held;
                _maxMode = s.MaxSpeedMode;
                _ticksPerSecond = (_paused || _held) ? 0 : s.TicksPerRealTick * (1000 / Math.Max(1, tickMs));
                VisualCapped = !_paused && !_held && (_maxMode || s.TicksPerRealTick > _maxVisualChairSpeed);
            }
            if (_newTick < 0) return;
            if (realSeconds < 0) realSeconds = 0;
            _drawTick += realSeconds * _ticksPerSecond;
            if (_drawTick > _newTick) _drawTick = _newTick;
            if (_drawTick < _oldTick) _drawTick = _oldTick;   // fell behind (a skip, a hitch): catch up to the older snapshot

            // Advance visual rope track per lift: capped at MaxVisualChairSpeed, stops immediately on pause/hold/closing,
            // and eases smoothly (forward-only, modulo carrier interval) into phase lock when dropping below the cap.
            for (int i = 0; i < _newCount; i++)
            {
                double targetMs = SimMsAtIndex(i);
                double simStep = Math.Max(0.0, targetMs - _prevSimMs[i]);
                _prevSimMs[i] = targetMs;
                if (_paused || _held) continue;
                bool running = _newState[i] == LiftRunState.Running || (_newState[i] == LiftRunState.Planned && simStep > 0);
                if (!running) continue;
                if (VisualCapped)
                {
                    _visMs[i] += realSeconds * 1000.0 * _maxVisualChairSpeed;
                }
                else if (simStep > 0)
                {
                    double iv = _newIntervalMs[i] > 0 ? _newIntervalMs[i] : 6000.0;
                    double proposed = _visMs[i] + simStep;
                    double err = ((targetMs - proposed) % iv + iv) % iv;
                    if (err > iv * 0.5) err -= iv;
                    if (Math.Abs(err) < 0.5) _visMs[i] = proposed + err;
                    else if (err > 0)
                    {
                        double ease = Math.Min(err, Math.Max(simStep * 0.6, realSeconds * 1500.0));
                        _visMs[i] = proposed + ease;
                    }
                    else
                    {
                        // Strictly forward-only: slow down to at most 0.5x sim rate so chairs never roll backwards.
                        double ease = Math.Min(-err, simStep * 0.5);
                        _visMs[i] = proposed - ease;
                    }
                }
            }
        }

        double SimMsAtIndex(int n)
        {
            long newMs = _newMs[n];
            int o = Find(_oldIds, _oldCount, _newIds[n]);
            if (o < 0 || _newTick <= _oldTick) return newMs;
            long oldMs = _oldMs[o];
            double f = (_drawTick - _oldTick) / (_newTick - _oldTick);
            return oldMs + (newMs - oldMs) * f;
        }

        /// <summary>A lift's exact simulation rope travel at the drawn tick, seconds; 0 for a lift no snapshot has yet.</summary>
        public double SimSeconds(ulong liftId)
        {
            int n = Find(_newIds, _newCount, liftId);
            return n < 0 ? 0 : SimMsAtIndex(n) / 1000.0;
        }

        /// <summary>Alias for <see cref="SimSeconds"/> (exact simulation rope travel).</summary>
        public double Seconds(ulong liftId) => SimSeconds(liftId);

        /// <summary>A lift's presentation visual rope travel (capped at MaxVisualChairSpeed), seconds; 0 if unknown.</summary>
        public double VisualSeconds(ulong liftId)
        {
            int n = Find(_visIds, _visCount, liftId);
            return n < 0 ? 0 : _visMs[n] / 1000.0;
        }

        static int Find(ulong[] ids, int count, ulong id)
        {
            int lo = 0, hi = count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (ids[mid] == id) return mid;
                if (ids[mid] < id) lo = mid + 1; else hi = mid - 1;
            }
            return -1;
        }
    }
}
