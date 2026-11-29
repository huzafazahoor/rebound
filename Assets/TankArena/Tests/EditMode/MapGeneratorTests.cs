using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    public class MapGeneratorTests
    {
        private static IEnumerable<TestCaseData> Settings()
        {
            for (int perTeam = 1; perTeam <= 4; perTeam++)
            {
                yield return new TestCaseData(perTeam, 0.35f, 0.5f).SetName($"{perTeam} per team, default density");
                yield return new TestCaseData(perTeam, 1f, 1f).SetName($"{perTeam} per team, max density");
            }
            yield return new TestCaseData(2, 0f, 0f).SetName("2 per team, empty");
        }

        [TestCaseSource(nameof(Settings))]
        public void EveryArena_IsFairAndFullyConnected(int perTeam, float crates, float walls)
        {
            var rules = new MatchRules { TanksPerTeam = perTeam, CrateDensity = crates, WallDensity = walls };

            for (ulong seed = 0; seed < 300; seed++)
            {
                GeneratedArena arena = MapGenerator.Generate(seed, rules);
                ArenaMap map = arena.Map;
                string at = $"seed {seed}\n{Draw(map)}";

                // Mirror-symmetric under a 180-degree turn.
                for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    map.Mirror(x, y, out int mx, out int my);
                    Assert.That(map[x, y], Is.EqualTo(map[mx, my]), $"({x}, {y}) vs ({mx}, {my}) {at}");
                }

                // Closed border.
                for (int x = 0; x < map.Width; x++)
                    Assert.That(map[x, 0] == Tile.Wall && map[x, map.Height - 1] == Tile.Wall, at);
                for (int y = 0; y < map.Height; y++)
                    Assert.That(map[0, y] == Tile.Wall && map[map.Width - 1, y] == Tile.Wall, at);

                // Spawns: right count, mirrored, and a clear 3x3 around each.
                Assert.That(arena.Spawns[0].Length, Is.EqualTo(perTeam));
                Assert.That(arena.Spawns[1].Length, Is.EqualTo(perTeam));
                for (int i = 0; i < perTeam; i++)
                {
                    Vec2 a = arena.Spawns[0][i], b = arena.Spawns[1][i];
                    Assert.That(Vec2.Distance(map.Mirror(a), b), Is.LessThan(1e-4f), at);
                    foreach (Vec2 s in new[] { a, b })
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        Assert.That(map[ArenaMap.CellOf(s.X) + dx, ArenaMap.CellOf(s.Y) + dy], Is.EqualTo(Tile.Floor), $"spawn {s} {at}");
                }

                // Every open tile reachable from the first spawn (crates count as solid).
                Vec2 s0 = arena.Spawns[0][0];
                int reachable = MapGenerator.CountReachable(map, ArenaMap.CellOf(s0.X), ArenaMap.CellOf(s0.Y));
                Assert.That(reachable, Is.EqualTo(map.Count(Tile.Floor)), $"unreachable floor {at}");

                Assert.That(map.Count(Tile.Floor), Is.GreaterThanOrEqualTo(map.Width * map.Height * MapGenerator.MinFloorShare), at);
                if (walls > 0f)
                    Assert.That(arena.Attempts, Is.LessThan(MapGenerator.MaxAttempts), $"fell back to an empty arena {at}");
            }
        }

        [Test]
        public void SameSeed_SameArena()
        {
            var rules = new MatchRules();
            for (ulong seed = 0; seed < 50; seed++)
            {
                Assert.That(Draw(MapGenerator.Generate(seed, rules).Map),
                    Is.EqualTo(Draw(MapGenerator.Generate(seed, rules).Map)), $"seed {seed}");
            }
        }

        [Test]
        public void DifferentSeeds_GiveVariedArenas()
        {
            var rules = new MatchRules();
            var seen = new HashSet<string>();
            for (ulong seed = 0; seed < 100; seed++) seen.Add(Draw(MapGenerator.Generate(seed, rules).Map));
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(95));
        }

        [Test]
        public void DefaultDensity_HasWallsAndCrates()
        {
            var rules = new MatchRules();
            int walls = 0, crates = 0;
            for (ulong seed = 0; seed < 50; seed++)
            {
                ArenaMap map = MapGenerator.Generate(seed, rules).Map;
                int border = 2 * map.Width + 2 * (map.Height - 2);
                walls += map.Count(Tile.Wall) - border;
                crates += map.Count(Tile.Crate);
            }
            Assert.That(walls / 50f, Is.GreaterThan(10f), "average inner wall tiles");
            Assert.That(crates / 50f, Is.GreaterThan(6f), "average crates");
        }

        [Test]
        public void Match_DerivesTheSameRoundsFromTheSameSeed()
        {
            var a = new Match(new MatchRules(), 42);
            var b = new Match(new MatchRules(), 42);
            for (int round = 0; round < 5; round++)
            {
                a.StartNextRound();
                b.StartNextRound();
                Assert.That(a.RoundSeed, Is.EqualTo(b.RoundSeed));
                Assert.That(Draw(a.World.Map), Is.EqualTo(Draw(b.World.Map)));
            }

            ulong seed5 = a.RoundSeed;
            string map5 = Draw(a.World.Map);
            a.World.Map[5, 5] = Tile.Floor;   // damage the live map...
            a.ReplayRound();
            Assert.That(a.RoundSeed, Is.EqualTo(seed5));
            Assert.That(Draw(a.World.Map), Is.EqualTo(map5), "...a replay starts from the original layout");
        }

        public static string Draw(ArenaMap map)
        {
            var sb = new StringBuilder();
            for (int y = map.Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < map.Width; x++)
                    sb.Append(map[x, y] == Tile.Wall ? '#' : map[x, y] == Tile.Crate ? 'c' : '.');
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
