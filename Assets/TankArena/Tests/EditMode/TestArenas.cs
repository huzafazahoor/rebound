using System.Collections.Generic;

namespace TankArena.Sim.Tests
{
    /// <summary>Hand-drawn arenas for tests. '#' wall, 'c' crate, '.' floor; the top row is the highest y.</summary>
    internal static class TestArenas
    {
        public static ArenaMap Parse(params string[] rows)
        {
            int h = rows.Length, w = rows[0].Length;
            var map = new ArenaMap(w, h);
            for (int r = 0; r < h; r++)
            for (int x = 0; x < w; x++)
            {
                int y = h - 1 - r;
                map[x, y] = rows[r][x] switch
                {
                    '#' => Tile.Wall,
                    'c' => Tile.Crate,
                    _ => Tile.Floor,
                };
            }
            return map;
        }

        /// <summary>10 x 5, walls round the edge, open inside (x 1-8, y 1-3).</summary>
        public static ArenaMap Box() => Parse(
            "##########",
            "#........#",
            "#........#",
            "#........#",
            "##########");

        public static World MakeWorld(ArenaMap map, MatchRules rules, Vec2[] team0, Vec2[] team1)
        {
            var arena = new GeneratedArena { Map = map, Spawns = new[] { team0, team1 } };
            return new World(rules, arena);
        }

        public static TankInput[] Inputs(World world) => new TankInput[world.Tanks.Count];

        public static void Run(World world, TankInput[] inputs, int ticks)
        {
            for (int i = 0; i < ticks && !world.IsOver; i++) world.Step(inputs);
        }

        public static TankInput Aim(float angle, bool fire = false) =>
            new TankInput { AimAngle = angle, HasAim = true, Fire = fire };

        public static List<SimEvent> RunCollecting(World world, TankInput[] inputs, int ticks)
        {
            var all = new List<SimEvent>();
            for (int i = 0; i < ticks && !world.IsOver; i++)
            {
                world.Step(inputs);
                all.AddRange(world.Events);
            }
            return all;
        }
    }
}
