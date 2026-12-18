using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB111, a review flag: <c>-cardpinshots &lt;folder&gt;</c> opens and pins cards by script on whatever game opens
    /// with three trails and two lifts (<c>-drawnresort</c>, or a save with <c>-continue</c>) and takes one picture: a pinned
    /// trail card (unfolded) and a pinned lift card in their row, another trail's card in the column. It then opens a second
    /// lift's card and logs what stayed open (the pinned cards do, the trail card that wasn't pinned doesn't), and quits with
    /// 0 when that is so. Nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartCardPinShots(string[] args)
        {
            int i = Array.IndexOf(args, "-cardpinshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(CardPinShots(args[i + 1]));
        }

        IEnumerator CardPinShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(900));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null || Hud == null) yield return null;
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 180; i++) yield return null;
            var doc = Design.Document;
            if (doc.Trails.Count < 3 || doc.Lifts.Count < 2)
            {
                Debug.LogError($"[CardPinShots] this game has {doc.Trails.Count} trails and {doc.Lifts.Count} lifts: three and two are needed");
                Application.Quit(1);
                yield break;
            }
            ulong a = TrailRowOf(doc.Trails[0].Id.Value, 0), b = TrailRowOf(doc.Trails[1].Id.Value, 0);
            ulong first = doc.Lifts[0].Id.Value, second = doc.Lifts[1].Id.Value;

            Hud.OpenTrailCardFor(a);
            Hud.SetTrailCardMoreForTest(true);
            for (int i = 0; i < 5; i++) yield return null;
            Hud.ClickTrailCardPin(a);
            Hud.OpenLiftCardFor(first);
            for (int i = 0; i < 5; i++) yield return null;
            Hud.ClickLiftCardPin(first);
            Hud.OpenTrailCardFor(b);
            for (int i = 0; i < 30; i++) yield return null;
            Debug.Log($"[CardPinShots] pinned a trail's and a lift's card, opened another trail's: {Hud.OpenTrailCardCount} trail cards "
                      + $"(first pinned {Hud.TrailCardPinned(a)}, second pinned {Hud.TrailCardPinned(b)}), {Hud.OpenLiftCardCount} lift cards (pinned {Hud.LiftCardPinned(first)})");
            bool ok = Hud.OpenTrailCardCount == 2 && Hud.TrailCardPinned(a) && !Hud.TrailCardPinned(b) && Hud.OpenLiftCardCount == 1 && Hud.LiftCardPinned(first);
            yield return Shot(dir, "1-pinned-cards");

            Hud.OpenLiftCardFor(second);
            for (int i = 0; i < 10; i++) yield return null;
            Debug.Log($"[CardPinShots] opened a second lift's card: {Hud.OpenTrailCardCount} trail cards (the pinned one {Hud.TrailCardShown(a)}, "
                      + $"the other {Hud.TrailCardShown(b)}), {Hud.OpenLiftCardCount} lift cards");
            ok &= Hud.OpenTrailCardCount == 1 && Hud.TrailCardShown(a) && !Hud.TrailCardShown(b) && Hud.OpenLiftCardCount == 2;
            Debug.Log($"[CardPinShots] {(ok ? "PASS" : "FAIL")}");
            if (Flow.AppFlow.Instance != null) Flow.AppFlow.Instance.QuitScripted(ok ? 0 : 1);
            else Application.Quit(ok ? 0 : 1);
        }
    }
}
