using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    public class AiTests
    {
        [Test]
        public void Pathfinder_GoesRoundAWall()
        {
            var map = TestArenas.Parse(
                "##########",
                "#........#",
                "#...#....#",
                "#...#....#",
                "#...#....#",
                "##########");
            var pf = new GridPathfinder(map.Width, map.Height);
            var path = new List<Vec2>();

            Assert.That(pf.FindPath(map, new Vec2(2.5f, 2.5f), new Vec2(6.5f, 2.5f), path), Is.True);
            Assert.That(path[path.Count - 1], Is.EqualTo(new Vec2(6.5f, 2.5f)));
            foreach (Vec2 p in path) Assert.That(map.IsSolidAt(p), Is.False, $"{p} is inside a wall");
            Assert.That(path.Exists(p => p.Y > 4f), Is.True, "goes over the top of the wall");
        }

        [Test]
        public void Pathfinder_NeverCutsAWallCorner()
        {
            var map = TestArenas.Parse(
                "######",
                "#....#",
                "#.#..#",
                "#....#",
                "######");
            var pf = new GridPathfinder(map.Width, map.Height);
            var path = new List<Vec2>();

            // From below-left of the block to above-right: the diagonal through its corner is not allowed.
            Assert.That(pf.FindPath(map, new Vec2(1.5f, 1.5f), new Vec2(3.5f, 3.5f), path), Is.True);
            Vec2 prev = new Vec2(1.5f, 1.5f);
            foreach (Vec2 p in path)
            {
                int dx = ArenaMap.CellOf(p.X) - ArenaMap.CellOf(prev.X), dy = ArenaMap.CellOf(p.Y) - ArenaMap.CellOf(prev.Y);
                if (dx != 0 && dy != 0)
                {
                    Assert.That(map.IsSolid(ArenaMap.CellOf(prev.X) + dx, ArenaMap.CellOf(prev.Y)), Is.False);
                    Assert.That(map.IsSolid(ArenaMap.CellOf(prev.X), ArenaMap.CellOf(prev.Y) + dy), Is.False);
                }
                prev = p;
            }
        }

        [Test]
        public void Pathfinder_ReportsNoPathWhenWalledOff()
        {
            var map = TestArenas.Parse(
                "#######",
                "#..#..#",
                "#..#..#",
                "#######");
            var pf = new GridPathfinder(map.Width, map.Height);
            Assert.That(pf.FindPath(map, new Vec2(1.5f, 1.5f), new Vec2(5.5f, 1.5f), new List<Vec2>()), Is.False);
        }

        [Test]
        public void AiVsAi_RoundsEndInAFight_NotATimeout()
        {
            var rules = new MatchRules();
            int eliminations = 0, rounds = 0, enemyHits = 0, friendlyHits = 0, shots = 0;
            long thinkTicks = 0, thinks = 0;
            var watch = new Stopwatch();

            for (ulong seed = 1; seed <= 20; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                var brains = new ITankBrain[world.Tanks.Count];
                var boards = new[] { new TeamBoard(), new TeamBoard() };
                var skill = new AiSkill();
                foreach (Tank t in world.Tanks) brains[t.Id] = TacticalAi.ForTank(t, seed, skill, boards[t.Team]);
                var inputs = new TankInput[world.Tanks.Count];

                while (!world.IsOver)
                {
                    for (int i = 0; i < brains.Length; i++)
                    {
                        Tank t = world.Tanks[i];
                        if (!t.Alive) { inputs[i] = default; continue; }
                        watch.Restart();
                        inputs[i] = brains[i].Think(world, t);
                        thinkTicks += watch.ElapsedTicks;
                        thinks++;
                    }
                    world.Step(inputs);
                    foreach (SimEvent e in world.Events)
                    {
                        if (e.Type == SimEventType.ShellFired) shots++;
                        if (e.Type != SimEventType.TankHit) continue;
                        if (world.Tanks[e.A].Team == world.Tanks[e.B].Team) friendlyHits++;
                        else enemyHits++;
                    }
                }

                rounds++;
                if (world.Time < rules.RoundTime) eliminations++;
            }

            double msPerThink = thinkTicks * 1000.0 / Stopwatch.Frequency / thinks;
            TestContext.WriteLine($"{eliminations}/{rounds} rounds ended by elimination, {shots} shots, " +
                                  $"{enemyHits} enemy hits, {friendlyHits} friendly hits, {msPerThink:0.000} ms per think");

            Assert.That(eliminations, Is.GreaterThanOrEqualTo(rounds * 6 / 10), "most rounds should end in a fight");
            Assert.That(enemyHits, Is.GreaterThan(0));
            Assert.That(friendlyHits, Is.LessThanOrEqualTo(enemyHits / 4), "the AI should rarely hit its own team");
            Assert.That(msPerThink, Is.LessThan(0.15), "thinking must stay cheap enough for 8 tanks at 4x speed in WebGL");
        }
    }
}
