using System;
using System.Collections.Generic;

namespace TankArena.Sim
{
    /// <summary>A generated round: the grid plus where each team's tanks start.</summary>
    public sealed class GeneratedArena
    {
        public ArenaMap Map;
        /// <summary>Spawns[team][slot], tile centres.</summary>
        public Vec2[][] Spawns;
        public ulong Seed;
        /// <summary>How many layouts were rejected before this one passed the checks.</summary>
        public int Attempts;
    }

    /// <summary>
    /// Builds a fair random arena from a seed:
    /// - 180-degree rotational symmetry, so both teams get the same map;
    /// - a clear area around every spawn;
    /// - every open tile reachable from every spawn, with crates counted as solid, so no tank ever
    ///   has to shoot its way out and the AI can always path to the enemy.
    /// </summary>
    public static class MapGenerator
    {
        public const int DefaultWidth = 24;
        public const int DefaultHeight = 14;
        public const int MaxAttempts = 64;
        /// <summary>Layouts with less open floor than this share of the grid are rejected as too cramped.</summary>
        public const float MinFloorShare = 0.35f;

        public static GeneratedArena Generate(ulong seed, MatchRules rules, int width = DefaultWidth, int height = DefaultHeight)
        {
            int perTeam = SimMath.Clamp(rules.TanksPerTeam, 1, 4);
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var rng = new Rng(Rng.Derive(seed, (ulong)attempt));
                if (TryBuild(rng, rules, width, height, perTeam, out GeneratedArena arena))
                {
                    arena.Seed = seed;
                    arena.Attempts = attempt + 1;
                    return arena;
                }
            }

            // Every attempt failed (only possible with extreme settings): fall back to an open arena.
            var open = new ArenaMap(width, height);
            AddBorder(open);
            return new GeneratedArena { Map = open, Spawns = SpawnPoints(open, perTeam), Seed = seed, Attempts = MaxAttempts };
        }

        private static bool TryBuild(Rng rng, MatchRules rules, int width, int height, int perTeam, out GeneratedArena arena)
        {
            arena = null;
            var map = new ArenaMap(width, height);
            AddBorder(map);

            Vec2[][] spawns = SpawnPoints(map, perTeam);
            bool[] reserved = new bool[width * height];
            foreach (Vec2[] team in spawns)
            foreach (Vec2 s in team)
            {
                int sx = ArenaMap.CellOf(s.X), sy = ArenaMap.CellOf(s.Y);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (map.InBounds(sx + dx, sy + dy)) reserved[(sy + dy) * width + sx + dx] = true;
            }

            // Walls: short pieces, each placed together with its mirror image.
            int pieces = (int)MathF.Round(4f + 10f * SimMath.Clamp01(rules.WallDensity));
            for (int i = 0; i < pieces; i++)
                PlacePiece(map, rng, reserved);

            // Seal pockets that walls cut off. Symmetric because the map and the spawns are.
            int sx0 = ArenaMap.CellOf(spawns[0][0].X), sy0 = ArenaMap.CellOf(spawns[0][0].Y);
            bool[] reach = FloodFill(map, sx0, sy0);
            foreach (Vec2[] team in spawns)
            foreach (Vec2 s in team)
                if (!reach[ArenaMap.CellOf(s.Y) * width + ArenaMap.CellOf(s.X)]) return false;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (!reach[y * width + x] && map[x, y] == Tile.Floor) map[x, y] = Tile.Wall;

            // Crates: one mirrored pair at a time, rejected if it would cut any open tile off.
            float p = SimMath.Clamp01(rules.CrateDensity) * 0.3f;
            int totalFloor = map.Count(Tile.Floor);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                map.Mirror(x, y, out int mx, out int my);
                if (y * width + x >= my * width + mx) continue; // visit each mirrored pair once
                if (map[x, y] != Tile.Floor || reserved[y * width + x] || reserved[my * width + mx]) continue;
                if (!rng.Chance(p)) continue;

                map[x, y] = Tile.Crate;
                map[mx, my] = Tile.Crate;
                int floorNow = totalFloor - 2;
                if (CountReachable(map, sx0, sy0) == floorNow)
                {
                    totalFloor = floorNow;
                }
                else
                {
                    map[x, y] = Tile.Floor;
                    map[mx, my] = Tile.Floor;
                }
            }

            // Too cramped to be fun? Try another layout.
            if (totalFloor < width * height * MinFloorShare) return false;

            arena = new GeneratedArena { Map = map, Spawns = spawns };
            return true;
        }

        private static void AddBorder(ArenaMap map)
        {
            for (int x = 0; x < map.Width; x++) { map[x, 0] = Tile.Wall; map[x, map.Height - 1] = Tile.Wall; }
            for (int y = 0; y < map.Height; y++) { map[0, y] = Tile.Wall; map[map.Width - 1, y] = Tile.Wall; }
        }

        /// <summary>Team 0 starts on the left edge, team 1 at the mirrored cells on the right.</summary>
        public static Vec2[][] SpawnPoints(ArenaMap map, int perTeam)
        {
            var team0 = new Vec2[perTeam];
            var team1 = new Vec2[perTeam];
            for (int i = 0; i < perTeam; i++)
            {
                int x = 2;
                int y = 1 + (int)((map.Height - 2) * (i + 0.5f) / perTeam);
                team0[i] = ArenaMap.CellCenter(x, y);
                map.Mirror(x, y, out int mx, out int my);
                team1[i] = ArenaMap.CellCenter(mx, my);
            }
            return new[] { team0, team1 };
        }

        private static readonly (int dx, int dy)[][] Shapes =
        {
            new[] { (0, 0) },                                   // block
            new[] { (0, 0), (1, 0) },                           // short bar
            new[] { (0, 0), (1, 0), (2, 0) },                   // bar
            new[] { (0, 0), (1, 0), (2, 0), (3, 0) },           // long bar
            new[] { (0, 0), (0, 1), (0, 2) },                   // post
            new[] { (0, 0), (1, 0), (0, 1) },                   // corner
            new[] { (0, 0), (1, 0), (2, 0), (0, 1), (0, 2) },   // big L
            new[] { (0, 0), (1, 0), (0, 1), (1, 1) },           // pillar
        };

        private static void PlacePiece(ArenaMap map, Rng rng, bool[] reserved)
        {
            (int dx, int dy)[] shape = Shapes[rng.Range(0, Shapes.Length)];
            bool flipX = rng.Chance(0.5f), flipY = rng.Chance(0.5f), swap = rng.Chance(0.5f);
            int ox = rng.Range(2, map.Width - 2);
            int oy = rng.Range(1, map.Height - 1);

            Span<(int x, int y)> cells = stackalloc (int, int)[shape.Length];
            for (int i = 0; i < shape.Length; i++)
            {
                int dx = shape[i].dx, dy = shape[i].dy;
                if (swap) (dx, dy) = (dy, dx);
                if (flipX) dx = -dx;
                if (flipY) dy = -dy;
                int x = ox + dx, y = oy + dy;
                if (x < 1 || y < 1 || x > map.Width - 2 || y > map.Height - 2) return;
                map.Mirror(x, y, out int mx, out int my);
                if (reserved[y * map.Width + x] || reserved[my * map.Width + mx]) return;
                cells[i] = (x, y);
            }

            foreach ((int x, int y) in cells)
            {
                map[x, y] = Tile.Wall;
                map.Mirror(x, y, out int mx, out int my);
                map[mx, my] = Tile.Wall;
            }
        }

        /// <summary>4-connected flood fill over floor tiles.</summary>
        public static bool[] FloodFill(ArenaMap map, int startX, int startY)
        {
            var seen = new bool[map.Width * map.Height];
            if (map.IsSolid(startX, startY)) return seen;
            var stack = new Stack<int>();
            stack.Push(startY * map.Width + startX);
            seen[startY * map.Width + startX] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % map.Width, y = i / map.Width;
                Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
            }
            return seen;

            void Visit(int x, int y)
            {
                if (map.IsSolid(x, y)) return;
                int j = y * map.Width + x;
                if (seen[j]) return;
                seen[j] = true;
                stack.Push(j);
            }
        }

        public static int CountReachable(ArenaMap map, int startX, int startY)
        {
            bool[] seen = FloodFill(map, startX, startY);
            int n = 0;
            foreach (bool b in seen) if (b) n++;
            return n;
        }
    }
}
