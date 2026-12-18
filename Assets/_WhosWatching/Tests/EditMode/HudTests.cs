using NUnit.Framework;
using UnityEngine;

namespace WhosWatching.Tests
{
    public class HudTests
    {
        static readonly Vector2 Size = new(1280, 720);

        [Test] public void OnScreenPointIsUnchanged()
        {
            bool off = HudMath.EdgeClamp(new Vector2(700, 300), false, Size, 50, out var at, out _);
            Assert.That(off, Is.False);
            Assert.That(at, Is.EqualTo(new Vector2(700, 300)));
        }

        [Test] public void OffRightClampsToRightEdgePointingRight()
        {
            bool off = HudMath.EdgeClamp(new Vector2(3000, 360), false, Size, 50, out var at, out float angle);
            Assert.That(off, Is.True);
            Assert.That(at.x, Is.EqualTo(1230).Within(0.01f));
            Assert.That(at.y, Is.EqualTo(360).Within(0.01f));
            Assert.That(angle, Is.EqualTo(90).Within(0.01f));
        }

        [Test] public void CornerStaysInsideMargin()
        {
            HudMath.EdgeClamp(new Vector2(-5000, -5000), false, Size, 50, out var at, out float angle);
            Assert.That(at.x, Is.InRange(50f, 1230f)); Assert.That(at.y, Is.InRange(50f, 670f));
            Assert.That(angle, Is.LessThan(0)); // up-left
        }

        [Test] public void BehindCameraIsMirroredAndAlwaysOffScreen()
        {
            // A point projected to the right while behind the camera is really to the left/back.
            bool off = HudMath.EdgeClamp(new Vector2(900, 360), true, Size, 50, out var at, out float angle);
            Assert.That(off, Is.True);
            Assert.That(at.x, Is.LessThan(640));
            Assert.That(angle, Is.EqualTo(-90).Within(0.01f));
            // Dead behind points down (turn around).
            HudMath.EdgeClamp(new Vector2(640, 360), true, Size, 50, out at, out angle);
            Assert.That(angle, Is.EqualTo(180).Within(0.01f));
            Assert.That(at.y, Is.EqualTo(670).Within(0.01f));
        }

        [TestCase(0, 1f, 0f)] [TestCase(1, 1f, 0.5f)] [TestCase(2, 1f, 0.75f)] [TestCase(3, 1f, 0.9f)]
        [TestCase(2, 0.5f, 0.375f)] [TestCase(3, 0f, 0f)]
        public void VignetteStrength(int watchers, float intensity, float expected) =>
            Assert.That(GazeScreenFX.Strength(watchers, intensity), Is.EqualTo(expected).Within(0.001f));

        [Test] public void StrengthGrowsWithWatchers()
        {
            Assert.That(GazeScreenFX.Strength(2, 1), Is.GreaterThan(GazeScreenFX.Strength(1, 1)));
            Assert.That(GazeScreenFX.Strength(3, 1), Is.GreaterThan(GazeScreenFX.Strength(2, 1)));
        }

        [Test] public void HeartbeatInRange()
        {
            for (float t = 0; t < 3; t += 0.01f)
                Assert.That(GazeScreenFX.Heartbeat(t), Is.InRange(0f, 1f));
            Assert.That(GazeScreenFX.Heartbeat(0.055f), Is.GreaterThan(0.9f));
        }
    }
}
