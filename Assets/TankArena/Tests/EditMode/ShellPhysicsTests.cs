using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    public class ShellPhysicsTests
    {
        private const float Eps = 1e-4f;

        private static void AssertNear(Vec2 expected, Vec2 actual, float eps = Eps)
        {
            Assert.That(Vec2.Distance(expected, actual), Is.LessThan(eps), $"expected {expected}, got {actual}");
        }

        [Test]
        public void StraightShot_BouncesOnce_ThenExpiresOnTheFarWall()
        {
            var path = ShotPredictor.Trace(TestArenas.Box(), new Vec2(2.5f, 2.5f), 0f, 1, 100f, new ShotPath());

            Assert.That(path.Stop, Is.EqualTo(ShellStop.Expired));
            Assert.That(path.Count, Is.EqualTo(3));
            AssertNear(new Vec2(2.5f, 2.5f), path.Points[0]);
            AssertNear(new Vec2(9f, 2.5f), path.Points[1]);   // right wall starts at x = 9
            AssertNear(new Vec2(1f, 2.5f), path.Points[2]);   // left wall ends at x = 1
            Assert.That(path.Length, Is.EqualTo(6.5f + 8f).Within(1e-3f));
        }

        [Test]
        public void NoBouncesLeft_ExpiresOnFirstWall()
        {
            var path = ShotPredictor.Trace(TestArenas.Box(), new Vec2(2.5f, 2.5f), 0f, 0, 100f, new ShotPath());

            Assert.That(path.Stop, Is.EqualTo(ShellStop.Expired));
            Assert.That(path.Count, Is.EqualTo(2));
            AssertNear(new Vec2(9f, 2.5f), path.End);
        }

        [Test]
        public void AngledShot_ReflectsOnlyTheAxisItHit()
        {
            var map = TestArenas.Box();
            Vec2 pos = new Vec2(2.3f, 1.5f);
            Vec2 dir = new Vec2(1f, 1f).Normalized;
            int bounces = 1;
            var sink = new NullSink();

            // Rises 2.5 to the ceiling at y = 4, moving 2.5 right on the way.
            ShellStop stop = ShellPhysics.Move(TestArenas.Box(), ref pos, ref dir, ref bounces, 2.5f * 1.41421356f + 0.01f, ref sink, out _, out _);

            Assert.That(stop, Is.EqualTo(ShellStop.None));
            Assert.That(bounces, Is.EqualTo(0));
            Assert.That(dir.X, Is.GreaterThan(0f), "horizontal motion is kept");
            Assert.That(dir.Y, Is.LessThan(0f), "vertical motion is reflected");
            Assert.That(pos.Y, Is.LessThan(4f));
            Assert.That(map.IsSolidAt(pos), Is.False);
        }

        [Test]
        public void ShotIntoAConcaveCorner_ComesStraightBack()
        {
            // From (7, 2) at 45 degrees the shell meets the inside corner at (9, 4) exactly.
            var path = ShotPredictor.Trace(TestArenas.Box(), new Vec2(7f, 2f), SimMath.Pi / 4f, 1, 4f, new ShotPath());

            Assert.That(path.Count, Is.GreaterThanOrEqualTo(3));
            AssertNear(new Vec2(9f, 4f), path.Points[1], 1e-3f);
            Vec2 back = (path.Points[2] - path.Points[1]).Normalized;
            AssertNear(new Vec2(-1f, -1f).Normalized, back, 1e-3f);
        }

        [Test]
        public void Crate_StopsTheShell_AndReportsItsCell()
        {
            var map = TestArenas.Parse(
                "##########",
                "#........#",
                "#....c...#",
                "#........#",
                "##########");
            var path = ShotPredictor.Trace(map, new Vec2(1.5f, 2.5f), 0f, 3, 100f, new ShotPath());

            Assert.That(path.Stop, Is.EqualTo(ShellStop.Crate));
            Assert.That(path.StopCellX, Is.EqualTo(5));
            Assert.That(path.StopCellY, Is.EqualTo(2));
            AssertNear(new Vec2(5f, 2.5f), path.End);
        }

        [Test]
        public void Raycast_ThroughAGapBetweenDiagonalBlocks_IsBlocked()
        {
            // Two blocks touching only at a corner: a shell can't squeeze through the point between them.
            var map = TestArenas.Parse(
                "########",
                "#......#",
                "#...#..#",
                "#..#...#",
                "#......#",
                "########");
            // Block A at (3, 2), block B at (4, 3); they meet at the point (4, 3).
            // Aim up-left from (5.5, 1.5) straight at that point.
            bool hit = ShellPhysics.Raycast(map, new Vec2(5.5f, 1.5f), new Vec2(-1f, 1f).Normalized, 20f,
                out float dist, out int nx, out int ny, out _, out _);

            Assert.That(hit, Is.True);
            Assert.That(dist, Is.EqualTo(1.5f * 1.41421356f).Within(1e-3f));
            Assert.That(nx, Is.EqualTo(1));
            Assert.That(ny, Is.EqualTo(-1), "reflects straight back instead of slipping through");
        }

        [Test]
        public void SteppedMovement_MatchesOneLongTrace()
        {
            // The simulation moves shells a tick at a time; the AI predicts in one call. They must agree.
            var rng = new Rng(1234);
            var rules = new MatchRules();
            var path = new ShotPath();

            for (int n = 0; n < 200; n++)
            {
                var arena = MapGenerator.Generate((ulong)n, rules);
                Vec2 start = arena.Spawns[0][0];
                float angle = rng.Range(-SimMath.Pi, SimMath.Pi);
                int bounces = rng.Range(0, 4);
                const float total = 30f;

                ShotPredictor.Trace(arena.Map, start, angle, bounces, total, path);

                Vec2 pos = start, dir = Vec2.FromAngle(angle);
                int b = bounces;
                var sink = new NullSink();
                float step = 7.5f / 60f;
                ShellStop stop = ShellStop.None;
                for (float travelled = 0f; travelled < total - 1e-4f && stop == ShellStop.None; travelled += step)
                {
                    float d = System.MathF.Min(step, total - travelled);
                    stop = ShellPhysics.Move(arena.Map, ref pos, ref dir, ref b, d, ref sink, out _, out _);
                }

                Assert.That(stop, Is.EqualTo(path.Stop), $"case {n}");
                Assert.That(Vec2.Distance(pos, path.End), Is.LessThan(2e-3f), $"case {n}: stepped {pos} vs traced {path.End}");
            }
        }
    }
}
