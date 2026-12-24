using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Bug Bash 2 BB139: Unity allocates a few hundred bytes every frame for each enabled MonoBehaviour with an OnGUI, even
    /// one that returns at once, and the game must allocate nothing per frame (0.3 §8). So OnGUI lives only on small
    /// overlay components that their owner switches off when they have nothing to draw. A new OnGUI on any other script
    /// (as the winter week's caption once was, on MountainViewer itself) fails here.
    /// </summary>
    public sealed class OnGuiTests
    {
        /// <summary>Each one is enabled only while it draws: its owner says when.</summary>
        static readonly string[] Overlays =
        {
            "MountainPlanner.App.ViewerOverlay",        // MountainViewer.NeedsOverlay
            "MountainPlanner.App.WeekCaptionOverlay",   // MountainViewer.ShowWeekCaption (-winterweek only)
            "MountainPlanner.App.LiftLabOverlay",       // the Lift Lab scene only, never the game
        };

        [Test]
        public void BB139_OnlyTheSwitchableOverlaysHaveAnOnGui()
        {
            var game = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name.StartsWith("MountainPlanner.", StringComparison.Ordinal)
                            && !a.GetName().Name.StartsWith("MountainPlanner.Tests", StringComparison.Ordinal)
                            && a.GetName().Name != "MountainPlanner.Editor");
            var found = game.SelectMany(a => a.GetTypes())
                .Where(t => typeof(MonoBehaviour).IsAssignableFrom(t)
                            && t.GetMethod("OnGUI", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) != null)
                .Select(t => t.FullName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            var unexpected = found.Except(Overlays).ToArray();
            Assert.That(unexpected, Is.Empty,
                "an OnGUI on these allocates every frame while they're enabled; draw from a switchable overlay component instead");
            Assert.That(found, Does.Contain("MountainPlanner.App.ViewerOverlay"), "the check sees the game's assemblies");
        }
    }
}
