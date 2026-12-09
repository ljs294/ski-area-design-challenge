using System;
using System.Collections.Generic;
using System.Globalization;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.10, the style tile's winter week: the script <c>-winterweek</c> plays (tools/style-tile/winter-week.txt). One
    /// command a line, <c>#</c> starts a comment:
    /// <list type="bullet">
    /// <item><c>at &lt;face day&gt; &lt;HH:MM&gt;</c>: play on (speed 4) to that face hour of the season, then pause there.</item>
    /// <item><c>crowd &lt;n&gt;</c>: hold n skiers on the hill through the lifts' hours (0: the day's own crowd).</item>
    /// <item><c>caption &lt;text&gt;</c>: the movie's line from here on (empty: none).</item>
    /// <item><c>view &lt;x,z,distance,yaw,pitch&gt;</c>: the movie's camera from here on.</item>
    /// <item><c>shot &lt;name&gt; &lt;x,z,distance,yaw,pitch&gt; [conditions] [near=groomed|moguls|trail]</c>: a picture (pictures pass
    /// only); <c>whale</c> in place of x,z aims at the painted whale; <c>conditions</c> turns the Snow conditions layer on for
    /// it; <c>near=</c> aims at the trail snow within 400 m of x,z that shows it best (the most groomed, the strongest moguls,
    /// or the nearest trail snow), as drawn at that moment, so the picture shows what its name says.</item>
    /// <item><c>cut &lt;seconds&gt; &lt;x,z,distance,yaw,pitch&gt;</c>: a close cut in the movie at 1× (movie pass only).</item>
    /// <item><c>push &lt;light|medium|high&gt;</c> (task 4.37): puts the painted whale's trail in Push at that level, as the
    /// player's choice would. A <c>shot</c> may also say <c>depth</c> for the Snow depth layer.</item>
    /// </list>
    /// Positions are local metres from the area's centre (x east, z north); the camera aims at the ground there.
    /// </summary>
    public sealed class WinterWeek
    {
        public enum Kind { At, Crowd, Caption, View, Shot, Cut, Push }

        public struct Pose
        {
            public float X, Z, Distance, Yaw, Pitch;
            /// <summary>Aim at the painted whale's middle instead of X, Z.</summary>
            public bool AtWhale;
        }

        public struct Step
        {
            public Kind Kind;
            public int Line;
            public int FaceDay, SecondOfDay, Count;
            /// <summary><c>at +N</c>: <see cref="FaceDay"/> counts from the eve's face day.</summary>
            public bool Relative;
            public float Seconds;
            public string Name, Text;
            public Pose Pose;
            public bool Conditions;
            /// <summary><c>depth</c>: the Snow depth layer on for the shot (task 4.37).</summary>
            public bool Depth;
            /// <summary><c>near=</c>: groomed, moguls or trail (null: aim at the pose as given).</summary>
            public string Near;
        }

        public readonly List<Step> Steps = new List<Step>();

        public static bool TryParse(string[] lines, out WinterWeek week, out string error)
        {
            week = new WinterWeek();
            error = null;
            var inv = CultureInfo.InvariantCulture;
            for (int n = 0; n < lines.Length; n++)
            {
                string line = lines[n].Split('#')[0].Trim();
                if (line.Length == 0) continue;
                var part = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                var step = new Step { Line = n + 1 };
                string Fail(string why) => $"line {n + 1}: {why}: {line}";
                switch (part[0])
                {
                    case "at":
                        // Task 4.37: "+N" counts face days from the eve the run arrived at, so a script fits any -simto date.
                        step.Relative = part.Length == 3 && part[1].StartsWith("+");
                        if (part.Length != 3 || !int.TryParse(part[1], NumberStyles.Integer, inv, out step.FaceDay) || step.FaceDay < 0
                            || !TryTime(part[2], out step.SecondOfDay)) { error = Fail("at <face day> <HH:MM>"); return false; }
                        step.Kind = Kind.At;
                        break;
                    case "crowd":
                        if (part.Length != 2 || !int.TryParse(part[1], NumberStyles.Integer, inv, out step.Count) || step.Count < 0)
                        { error = Fail("crowd <n>"); return false; }
                        step.Kind = Kind.Crowd;
                        break;
                    case "caption":
                        step.Kind = Kind.Caption;
                        step.Text = line.Length > 7 ? line.Substring(7).Trim() : "";
                        break;
                    case "view":
                        if (part.Length != 2 || !TryPose(part[1], out step.Pose)) { error = Fail("view <x,z,distance,yaw,pitch>"); return false; }
                        step.Kind = Kind.View;
                        break;
                    case "shot":
                    {
                        bool ok = part.Length >= 3 && part.Length <= 6 && TryPose(part[2], out step.Pose);
                        for (int k = 3; ok && k < part.Length; k++)
                        {
                            if (part[k] == "conditions" && !step.Conditions) step.Conditions = true;
                            else if (part[k] == "depth" && !step.Depth) step.Depth = true;
                            else if ((part[k] == "near=groomed" || part[k] == "near=moguls" || part[k] == "near=trail") && step.Near == null) step.Near = part[k].Substring(5);
                            else ok = false;
                        }
                        if (!ok || (step.Near != null && step.Pose.AtWhale))
                        { error = Fail("shot <name> <x,z,distance,yaw,pitch> [conditions] [near=groomed|moguls|trail]"); return false; }
                        step.Kind = Kind.Shot;
                        step.Name = part[1];
                        break;
                    }
                    case "push":
                        if (part.Length != 2 || (part[1] != "light" && part[1] != "medium" && part[1] != "high")) { error = Fail("push <light|medium|high>"); return false; }
                        step.Kind = Kind.Push;
                        step.Text = part[1];
                        break;
                    case "cut":
                        if (part.Length != 3 || !float.TryParse(part[1], NumberStyles.Float, inv, out step.Seconds) || step.Seconds <= 0
                            || !TryPose(part[2], out step.Pose)) { error = Fail("cut <seconds> <x,z,distance,yaw,pitch>"); return false; }
                        step.Kind = Kind.Cut;
                        break;
                    default:
                        error = Fail($"no command '{part[0]}'");
                        return false;
                }
                if (step.Kind == Kind.At && week.LastAt(out var before)
                    && (step.FaceDay < before.FaceDay || (step.FaceDay == before.FaceDay && step.SecondOfDay <= before.SecondOfDay)))
                { error = Fail("each 'at' must come after the one before"); return false; }
                week.Steps.Add(step);
            }
            if (!week.LastAt(out _)) { error = "the script has no 'at'"; return false; }
            return true;
        }

        bool LastAt(out Step at)
        {
            for (int i = Steps.Count - 1; i >= 0; i--)
                if (Steps[i].Kind == Kind.At) { at = Steps[i]; return true; }
            at = default;
            return false;
        }

        static bool TryTime(string s, out int second)
        {
            second = 0;
            var hm = s.Split(':');
            if (hm.Length != 2 || !int.TryParse(hm[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)
                || !int.TryParse(hm[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) || h < 0 || h > 23 || m < 0 || m > 59) return false;
            second = h * 3600 + m * 60;
            return true;
        }

        static bool TryPose(string s, out Pose pose)
        {
            pose = default;
            var v = s.Split(',');
            if (v.Length != 5) return false;
            var inv = CultureInfo.InvariantCulture;
            if (v[0] == "whale" && v[1] == "whale") pose.AtWhale = true;
            else if (!float.TryParse(v[0], NumberStyles.Float, inv, out pose.X) || !float.TryParse(v[1], NumberStyles.Float, inv, out pose.Z)) return false;
            return float.TryParse(v[2], NumberStyles.Float, inv, out pose.Distance) && pose.Distance > 0
                   && float.TryParse(v[3], NumberStyles.Float, inv, out pose.Yaw) && float.TryParse(v[4], NumberStyles.Float, inv, out pose.Pitch);
        }
    }
}
