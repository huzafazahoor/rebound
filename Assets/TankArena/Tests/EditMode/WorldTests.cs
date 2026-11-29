using System.Linq;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    public class WorldTests
    {
        private static Vec2 V(float x, float y) => new Vec2(x, y);

        [Test]
        public void Shell_HitsEnemyTank_AndCostsOneHp()
        {
            var rules = new MatchRules();
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(2.5f, 2.5f) }, new[] { V(7.5f, 2.5f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);

            var events = TestArenas.RunCollecting(world, inputs, 60);

            Assert.That(world.Tanks[1].Hp, Is.LessThan(rules.MaxHp));
            Assert.That(events.Any(e => e.Type == SimEventType.TankHit && e.A == 1 && e.B == 0), Is.True);
            Assert.That(world.Tanks[0].Hits, Is.GreaterThan(0));
        }

        [Test]
        public void FriendlyFireOff_ShellsPassThroughTeammates()
        {
            var rules = new MatchRules { FriendlyFire = false, ShellBounces = 1 };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules,
                new[] { V(2.5f, 2.5f), V(5.5f, 2.5f) }, new[] { V(8.3f, 1.4f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = new TankInput { AimAngle = 0f, HasAim = true };
            TestArenas.Run(world, inputs, 2);
            inputs[0].Fire = true;
            TestArenas.Run(world, inputs, 1);
            inputs[0].Fire = false;

            TestArenas.Run(world, inputs, 180);

            Assert.That(world.Tanks[1].Hp, Is.EqualTo(rules.MaxHp), "teammate untouched");
            Assert.That(world.Tanks[0].Hp, Is.EqualTo(rules.MaxHp), "shooter untouched by its own bounce");
        }

        [Test]
        public void FriendlyFireOn_TeammateInTheWayGetsHit()
        {
            var rules = new MatchRules { FriendlyFire = true };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules,
                new[] { V(2.5f, 2.5f), V(5.5f, 2.5f) }, new[] { V(8.3f, 1.4f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);

            TestArenas.Run(world, inputs, 60);

            Assert.That(world.Tanks[1].Hp, Is.LessThan(rules.MaxHp));
            Assert.That(world.Tanks[0].Hits, Is.EqualTo(0), "hitting a teammate isn't counted as a hit");
        }

        [Test]
        public void FiringPointBlankIntoAWall_DoesNotHurtTheShooter()
        {
            var rules = new MatchRules { ShellBounces = 1 };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(1.4f, 2.5f) }, new[] { V(8f, 1.4f) });
            var inputs = TestArenas.Inputs(world);
            world.Tanks[0].TurretAngle = SimMath.Pi;           // barrel against the left wall
            inputs[0] = new TankInput { AimAngle = SimMath.Pi, HasAim = true, Fire = true };
            TestArenas.Run(world, inputs, 1);
            inputs[0].Fire = false;

            var events = TestArenas.RunCollecting(world, inputs, 120);

            Assert.That(world.Tanks[0].Hp, Is.EqualTo(rules.MaxHp));
            Assert.That(events.Any(e => e.Type == SimEventType.ShellExpired), Is.True, "the shell bounced back across and expired");
        }

        [Test]
        public void FastShellsFlyingHeadOn_DestroyEachOther()
        {
            var rules = new MatchRules { ShellSpeed = 14f };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(1.6f, 2.5f) }, new[] { V(8.4f, 2.5f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);
            inputs[1] = TestArenas.Aim(SimMath.Pi, fire: true);
            TestArenas.Run(world, inputs, 1);
            inputs[0].Fire = inputs[1].Fire = false;

            var events = TestArenas.RunCollecting(world, inputs, 60);

            Assert.That(events.Any(e => e.Type == SimEventType.ShellsCollided), Is.True);
            Assert.That(world.Tanks[0].Hp, Is.EqualTo(rules.MaxHp));
            Assert.That(world.Tanks[1].Hp, Is.EqualTo(rules.MaxHp));
        }

        [Test]
        public void ShootingACrate_BreaksIt()
        {
            var map = TestArenas.Parse(
                "##########",
                "#........#",
                "#....c...#",
                "#........#",
                "##########");
            var world = TestArenas.MakeWorld(map, new MatchRules(), new[] { V(2.5f, 2.5f) }, new[] { V(8f, 1.4f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);
            TestArenas.Run(world, inputs, 1);
            inputs[0].Fire = false;

            var events = TestArenas.RunCollecting(world, inputs, 60);

            Assert.That(world.Map[5, 2], Is.EqualTo(Tile.Floor));
            Assert.That(events.Count(e => e.Type == SimEventType.CrateBroken && e.CellX == 5 && e.CellY == 2), Is.EqualTo(1));
            Assert.That(world.Arena.Map[5, 2], Is.EqualTo(Tile.Crate), "the generated arena is left untouched for replays");
        }

        [Test]
        public void TankDrivingIntoACorner_NeverOverlapsTheWalls()
        {
            var rules = new MatchRules();
            var map = TestArenas.Box();
            var world = TestArenas.MakeWorld(map, rules, new[] { V(4.5f, 2.5f) }, new[] { V(2f, 1.5f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = new TankInput { Move = new Vec2(1f, 1f).Normalized };

            for (int i = 0; i < 180; i++)
            {
                world.Step(inputs);
                AssertClearOfWalls(world.Map, world.Tanks[0].Pos, rules.TankRadius);
            }
            Assert.That(world.Tanks[0].Pos.X, Is.EqualTo(9f - rules.TankRadius).Within(1e-3f), "pressed into the corner");
            Assert.That(world.Tanks[0].Pos.Y, Is.EqualTo(4f - rules.TankRadius).Within(1e-3f));
        }

        [Test]
        public void TanksDrivingIntoEachOther_DoNotOverlap()
        {
            var rules = new MatchRules();
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(3f, 2.5f) }, new[] { V(7f, 2.6f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = new TankInput { Move = new Vec2(1f, 0f) };
            inputs[1] = new TankInput { Move = new Vec2(-1f, 0f) };

            for (int i = 0; i < 120; i++)
            {
                world.Step(inputs);
                float gap = Vec2.Distance(world.Tanks[0].Pos, world.Tanks[1].Pos);
                Assert.That(gap, Is.GreaterThanOrEqualTo(2f * rules.TankRadius - 2e-3f), $"tick {i}");
            }
        }

        [Test]
        public void ReloadTimeAndShellCap_AreEnforced()
        {
            // A long hall and slow shells: in 2 seconds they fly 4 tiles, side by side, and never reach
            // a wall or each other, so only the cap can stop the tank firing.
            var hall = TestArenas.Parse(
                "########################################",
                "#......................................#",
                "#......................................#",
                "#......................................#",
                "########################################");
            var rules = new MatchRules { ReloadTime = 0.1f, MaxShellsPerTank = 3, ShellSpeed = 2f };
            var world = TestArenas.MakeWorld(hall, rules, new[] { V(2.5f, 2.5f) }, new[] { V(37.5f, 1.4f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);

            int fired = 0;
            for (int i = 0; i < 120; i++)
            {
                world.Step(inputs);
                fired += world.Events.Count(e => e.Type == SimEventType.ShellFired);
                Assert.That(world.Tanks[0].ShellsInFlight, Is.LessThanOrEqualTo(3));
                Assert.That(world.Shells.Count(s => s.OwnerId == 0), Is.EqualTo(world.Tanks[0].ShellsInFlight));
                if (i == 4) Assert.That(fired, Is.EqualTo(1), "the 0.1 s reload blocks a second shot for 6 ticks");
            }
            Assert.That(fired, Is.EqualTo(3), "slow shells stay alive, so the cap holds it at 3");
            Assert.That(world.Shells.Count, Is.EqualTo(3), "a tank's own shells don't knock each other out");
        }

        [Test]
        public void WipingOutATeam_EndsTheRound()
        {
            var rules = new MatchRules { MaxHp = 1 };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(2.5f, 2.5f) }, new[] { V(7.5f, 2.5f) });
            var inputs = TestArenas.Inputs(world);
            inputs[0] = TestArenas.Aim(0f, fire: true);

            var events = TestArenas.RunCollecting(world, inputs, 120);

            Assert.That(world.State, Is.EqualTo(RoundState.Team0Won));
            Assert.That(world.WinningTeam, Is.EqualTo(0));
            Assert.That(events.Single(e => e.Type == SimEventType.RoundOver).A, Is.EqualTo(0));
            Assert.That(world.Tanks[1].DiedAtTick, Is.GreaterThanOrEqualTo(0));
            Assert.That(world.Tanks[0].Kills, Is.EqualTo(1));
        }

        [Test]
        public void Timeout_IsDecidedByRemainingHp()
        {
            var rules = new MatchRules { RoundTime = 1f };
            var world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(2.5f, 2.5f) }, new[] { V(7.5f, 2.5f) });
            var inputs = TestArenas.Inputs(world);
            TestArenas.Run(world, inputs, 90);
            Assert.That(world.State, Is.EqualTo(RoundState.Draw), "equal HP at the buzzer is a draw");
            Assert.That(world.Tick, Is.EqualTo(60));

            world = TestArenas.MakeWorld(TestArenas.Box(), rules, new[] { V(2.5f, 2.5f) }, new[] { V(7.5f, 2.5f) });
            inputs = TestArenas.Inputs(world);
            inputs[1] = TestArenas.Aim(SimMath.Pi, fire: true);   // lands after about 0.6 s
            TestArenas.Run(world, inputs, 90);
            Assert.That(world.State, Is.EqualTo(RoundState.Team1Won));
        }

        [Test]
        public void SameArenaAndInputs_GiveTheSameResultEveryTime()
        {
            var rules = new MatchRules();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var arena = MapGenerator.Generate(seed, rules);
                var a = new World(rules, arena);
                var b = new World(rules, arena);
                var inputRng = new Rng(seed * 7919);
                var inputs = new TankInput[a.Tanks.Count];

                for (int tick = 0; tick < 1800 && !a.IsOver; tick++)
                {
                    for (int i = 0; i < inputs.Length; i++)
                    {
                        if (tick % 20 != 0) continue;
                        inputs[i] = new TankInput
                        {
                            Move = Vec2.FromAngle(inputRng.Range(-SimMath.Pi, SimMath.Pi)) * inputRng.NextFloat(),
                            AimAngle = inputRng.Range(-SimMath.Pi, SimMath.Pi),
                            HasAim = true,
                            Fire = inputRng.Chance(0.5f),
                        };
                    }
                    a.Step(inputs);
                    b.Step(inputs);
                    Assert.That(a.StateHash(), Is.EqualTo(b.StateHash()), $"seed {seed}, tick {tick}");
                }
            }
        }

        [Test]
        public void LiveShell_StaysOnThePredictedPath()
        {
            var rules = new MatchRules { ShellBounces = 2 };
            var rng = new Rng(99);
            var path = new ShotPath();

            for (ulong seed = 1; seed <= 60; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                var inputs = new TankInput[world.Tanks.Count];
                float angle = rng.Range(-SimMath.Pi, SimMath.Pi);
                world.Tanks[0].TurretAngle = angle;
                inputs[0] = new TankInput { AimAngle = angle, HasAim = true, Fire = true };

                ShotPredictor.Trace(world.Map, world.Tanks[0].Pos, angle, rules.ShellBounces, 200f, path);

                world.Step(inputs);
                inputs[0].Fire = false;
                Shell shell = world.Shells.SingleOrDefault(s => s.OwnerId == 0);
                while (shell != null && shell.Alive && !world.IsOver)
                {
                    Assert.That(DistanceToPath(path, shell.Pos), Is.LessThan(2e-3f), $"seed {seed}, tick {world.Tick}");
                    world.Step(inputs);
                }
            }
        }

        private static float DistanceToPath(ShotPath path, Vec2 p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < path.Count; i++)
                best = System.MathF.Min(best, SimMath.PointSegmentDistanceSq(p, path.Points[i - 1], path.Points[i]));
            return System.MathF.Sqrt(best);
        }

        private static void AssertClearOfWalls(ArenaMap map, Vec2 p, float r)
        {
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                if (!map.IsSolid(x, y)) continue;
                var closest = new Vec2(SimMath.Clamp(p.X, x, x + 1), SimMath.Clamp(p.Y, y, y + 1));
                Assert.That(Vec2.Distance(p, closest), Is.GreaterThanOrEqualTo(r - 1e-3f), $"tank at {p} overlaps tile ({x}, {y})");
            }
        }
    }
}
