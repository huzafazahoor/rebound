using System;

namespace TankArena.Sim
{
    public enum Tile : byte
    {
        Floor = 0,
        Wall = 1,
        /// <summary>Blocks tanks and shells like a wall, but one shell breaks it.</summary>
        Crate = 2,
    }

    /// <summary>
    /// The arena grid. One tile is one world unit; tile (x, y) covers [x, x+1) x [y, y+1).
    /// Anything outside the grid counts as solid.
    /// </summary>
    public sealed class ArenaMap
    {
        public readonly int Width;
        public readonly int Height;
        private readonly Tile[] _tiles;

        /// <summary>Bumped whenever a tile changes, so cached paths and sight lines know to refresh.</summary>
        public int Version { get; private set; }

        public ArenaMap(int width, int height)
        {
            if (width < 3 || height < 3) throw new ArgumentOutOfRangeException(nameof(width), "Arena must be at least 3x3.");
            Width = width;
            Height = height;
            _tiles = new Tile[width * height];
        }

        public Tile this[int x, int y]
        {
            get => InBounds(x, y) ? _tiles[y * Width + x] : Tile.Wall;
            set
            {
                if (!InBounds(x, y)) return;
                ref Tile t = ref _tiles[y * Width + x];
                if (t == value) return;
                t = value;
                Version++;
            }
        }

        public bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public bool IsSolid(int x, int y) => this[x, y] != Tile.Floor;

        public static int CellOf(float v) => (int)MathF.Floor(v);

        public bool IsSolidAt(Vec2 p) => IsSolid(CellOf(p.X), CellOf(p.Y));

        public static Vec2 CellCenter(int x, int y) => new Vec2(x + 0.5f, y + 0.5f);

        /// <summary>The cell opposite this one under the arena's 180-degree symmetry.</summary>
        public void Mirror(int x, int y, out int mx, out int my)
        {
            mx = Width - 1 - x;
            my = Height - 1 - y;
        }

        public Vec2 Mirror(Vec2 p) => new Vec2(Width - p.X, Height - p.Y);

        public int Count(Tile type)
        {
            int n = 0;
            foreach (Tile t in _tiles) if (t == type) n++;
            return n;
        }

        public ArenaMap Clone()
        {
            var copy = new ArenaMap(Width, Height);
            Array.Copy(_tiles, copy._tiles, _tiles.Length);
            return copy;
        }
    }
}
