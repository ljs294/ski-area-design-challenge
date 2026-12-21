using System;
using System.Collections.Generic;
using UnityEngine;

namespace MountainPlanner.UI
{
    /// <summary>A name's box on screen (panel pixels): its centre, half its size and its slant.</summary>
    public readonly struct LabelBox
    {
        public readonly Vector2 Centre, Half;
        public readonly float Cos, Sin;
        /// <summary>BB137: the circle round the box (half its diagonal), for a cheap first test.</summary>
        public readonly float Radius;

        public LabelBox(Vector2 centre, Vector2 half, float degrees)
        {
            Centre = centre;
            Half = half;
            Radius = half.magnitude;
            float r = degrees * Mathf.Deg2Rad;
            Cos = Mathf.Cos(r);
            Sin = Mathf.Sin(r);
        }

        /// <summary>Whether two boxes overlap (separating axes: each box's two sides).</summary>
        public static bool Overlap(in LabelBox a, in LabelBox b)
        {
            var d = b.Centre - a.Centre;
            // BB137 (snowmaking drawing is slow): boxes whose circles don't meet can't overlap; most pairs end here.
            float r = a.Radius + b.Radius;
            if (d.x * d.x + d.y * d.y > r * r) return false;
            return !Apart(d, a, b, a.Cos, a.Sin) && !Apart(d, a, b, -a.Sin, a.Cos)
                && !Apart(d, a, b, b.Cos, b.Sin) && !Apart(d, a, b, -b.Sin, b.Cos);
        }

        static bool Apart(Vector2 d, in LabelBox a, in LabelBox b, float x, float y) =>
            Mathf.Abs(d.x * x + d.y * y) > a.Reach(x, y) + b.Reach(x, y);

        // Half the box's extent along the axis (x, y).
        float Reach(float x, float y) => Half.x * Mathf.Abs(Cos * x + Sin * y) + Half.y * Mathf.Abs(-Sin * x + Cos * y);
    }

    /// <summary>
    /// Names on the map that never overlap (NT7, owner 2026-10-26): every label set (lifts, Areas, runs, landmarks) is
    /// placed in one pass, highest priority first. Each name takes the first of its spots whose box is free, or hides; a
    /// set that doesn't yield (the lifts: "lift labels win") always shows and only blocks the rest. Within a set the
    /// caller's order decides (runs longest first, then by ID), so the same view always shows the same names, and a still
    /// camera places them just as it did the frame before. Allocates nothing per frame.
    /// </summary>
    public sealed class LabelPlacement
    {
        /// <summary>The sets' ranks: lower places first.</summary>
        public const int Lifts = 0, Areas = 1, Trails = 2, Landmarks = 3, Snowmaking = 4;

        readonly List<LandmarkLabelOverlay> _sets = new List<LandmarkLabelOverlay>();
        readonly List<LabelBox> _taken = new List<LabelBox>(256);

        internal void Add(LandmarkLabelOverlay set)
        {
            int at = _sets.Count;
            while (at > 0 && _sets[at - 1].Rank > set.Rank) at--;   // stable: equal ranks keep the order they came in
            _sets.Insert(at, set);
        }

        /// <summary>Call once a frame, after every set's Update and after the camera has moved. BB137 (snowmaking drawing is
        /// slow): once the camera, the screen and every set have been still for <see cref="SettleFrames"/> frames (so each
        /// name's staggered ground test has caught up), the names stay where they are and nothing is placed.</summary>
        public void Place()
        {
            if (Still()) { Skipped++; return; }
            _taken.Clear();
            Array.Fill(_heads, -1);
            _links.Clear();
            for (int i = 0; i < _sets.Count; i++) _sets[i].Place(this);
        }

        /// <summary>Frames of stillness before placing stops: more than any set's frames between ground tests.</summary>
        public const int SettleFrames = 16;
        /// <summary>Frames placement was skipped (tests).</summary>
        public int Skipped { get; private set; }

        Vector3 _eye = new Vector3(float.NaN, 0, 0);
        Quaternion _turn;
        float _fov;
        int _width, _height, _screenW, _screenH, _still;

        /// <summary>A set's names or what they're shown with changed: place them all again.</summary>
        internal void Touch() => _still = 0;

        bool Still()
        {
            Camera camera = null;
            for (int i = 0; i < _sets.Count && camera == null; i++) camera = _sets[i].Camera;
            if (camera == null) { _still = 0; return false; }
            var t = camera.transform;
            if (t.position != _eye || t.rotation != _turn || camera.fieldOfView != _fov || camera.pixelWidth != _width
                || camera.pixelHeight != _height || Screen.width != _screenW || Screen.height != _screenH)
            {
                _eye = t.position;
                _turn = t.rotation;
                _fov = camera.fieldOfView;
                _width = camera.pixelWidth;
                _height = camera.pixelHeight;
                _screenW = Screen.width;
                _screenH = Screen.height;
                _still = 0;
                return false;
            }
            return ++_still > SettleFrames;
        }

        // BB137 (snowmaking drawing is slow): the boxes placed so far, filed by screen cell, so a name is tested only against
        // the names near it (the snowmaking names alone are hundreds; testing each against every other cost milliseconds).
        const int Cell = 64, Buckets = 1024;
        readonly int[] _heads = new int[Buckets];
        readonly List<(int Box, int Next)> _links = new List<(int, int)>(1024);

        static int Bucket(int x, int y) => (int)((uint)(x * 73856093 ^ y * 19349663) % Buckets);

        static void Cells(in LabelBox box, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = Mathf.FloorToInt((box.Centre.x - box.Radius) / Cell);
            x1 = Mathf.FloorToInt((box.Centre.x + box.Radius) / Cell);
            y0 = Mathf.FloorToInt((box.Centre.y - box.Radius) / Cell);
            y1 = Mathf.FloorToInt((box.Centre.y + box.Radius) / Cell);
        }

        /// <summary>Whether <paramref name="box"/> overlaps none of the names placed so far this frame.</summary>
        internal bool Free(in LabelBox box)
        {
            Cells(box, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    for (int l = _heads[Bucket(x, y)]; l >= 0; l = _links[l].Next)
                        if (LabelBox.Overlap(_taken[_links[l].Box], box)) return false;
            return true;
        }

        /// <summary>Takes <paramref name="box"/>'s room for the names placed after it.</summary>
        internal void Take(in LabelBox box)
        {
            int index = _taken.Count;
            _taken.Add(box);
            Cells(box, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int b = Bucket(x, y);
                    _links.Add((index, _heads[b]));
                    _heads[b] = _links.Count - 1;
                }
        }

        /// <summary>How many names were placed last frame (tests).</summary>
        public int Placed => _taken.Count;

        /// <summary>Whether <paramref name="box"/> overlaps none of <paramref name="taken"/>.</summary>
        public static bool Free(List<LabelBox> taken, in LabelBox box)
        {
            for (int i = 0; i < taken.Count; i++)
                if (LabelBox.Overlap(taken[i], box)) return false;
            return true;
        }
    }
}
