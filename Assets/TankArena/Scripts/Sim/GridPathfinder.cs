using System;
using System.Collections.Generic;

namespace TankArena.Sim
{
    /// <summary>
    /// A* over the arena grid, 8-connected, never cutting a wall's corner. Buffers are reused, so a
    /// search allocates nothing once the pathfinder exists. Crates count as solid: tanks drive
    /// round them (or shoot them, which is the AI's call, not the pathfinder's).
    /// </summary>
    public sealed class GridPathfinder
    {
        private const float Diagonal = 1.41421356f;

        private readonly int _width;
        private readonly int _height;
        private readonly float[] _g;
        private readonly int[] _parent;
        private readonly int[] _stamp;      // == _search when the node was touched this search
        private readonly bool[] _closed;
        private readonly int[] _heap;       // node indices, ordered by _heapF
        private readonly float[] _heapF;    // f of each heap entry when it was pushed
        private int _heapCount;
        private int _search;

        /// <summary>Nodes expanded by the last search (shown in the Dev View).</summary>
        public int LastExpanded { get; private set; }

        public GridPathfinder(int width, int height)
        {
            _width = width;
            _height = height;
            int n = width * height;
            _g = new float[n];
            _parent = new int[n];
            _stamp = new int[n];
            _closed = new bool[n];
            // A node can be pushed again each time a neighbour finds a shorter way to it (up to 8).
            _heap = new int[n * 8];
            _heapF = new float[n * 8];
        }

        /// <summary>
        /// Finds a path from <paramref name="from"/> to <paramref name="to"/>. On success
        /// <paramref name="path"/> holds tile centres after the start tile, ending at <paramref name="to"/>.
        /// </summary>
        public bool FindPath(ArenaMap map, Vec2 from, Vec2 to, List<Vec2> path)
        {
            path.Clear();
            LastExpanded = 0;
            int sx = ArenaMap.CellOf(from.X), sy = ArenaMap.CellOf(from.Y);
            int tx = ArenaMap.CellOf(to.X), ty = ArenaMap.CellOf(to.Y);
            if (map.IsSolid(sx, sy) || map.IsSolid(tx, ty)) return false;
            if (sx == tx && sy == ty) { path.Add(to); return true; }

            _search++;
            _heapCount = 0;
            int start = sy * _width + sx, goal = ty * _width + tx;
            Touch(start, 0f, -1);
            Push(start, Heuristic(sx, sy, tx, ty));

            while (_heapCount > 0)
            {
                int cur = Pop();
                if (_closed[cur]) continue;
                _closed[cur] = true;
                LastExpanded++;
                if (cur == goal) break;

                int cx = cur % _width, cy = cur / _width;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (map.IsSolid(nx, ny)) continue;
                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (map.IsSolid(cx + dx, cy) || map.IsSolid(cx, cy + dy))) continue;

                    int next = ny * _width + nx;
                    float g = _g[cur] + (diagonal ? Diagonal : 1f);
                    if (_stamp[next] == _search && (_closed[next] || g >= _g[next])) continue;
                    Touch(next, g, cur);
                    Push(next, g + Heuristic(nx, ny, tx, ty));
                }
            }

            if (_stamp[goal] != _search || !_closed[goal]) return false;

            // Walk back from the goal, then reverse.
            for (int i = _parent[goal]; i != start && i >= 0; i = _parent[i])
                path.Add(ArenaMap.CellCenter(i % _width, i / _width));
            path.Reverse();
            path.Add(to);
            return true;
        }

        private void Touch(int node, float g, int parent)
        {
            if (_stamp[node] != _search)
            {
                _stamp[node] = _search;
                _closed[node] = false;
            }
            _g[node] = g;
            _parent[node] = parent;
        }

        private static float Heuristic(int x, int y, int tx, int ty)
        {
            int dx = Math.Abs(x - tx), dy = Math.Abs(y - ty);
            int min = Math.Min(dx, dy);
            return (dx + dy - 2 * min) + Diagonal * min;
        }

        // Binary min-heap of (f, node). A node pushed again with a better f leaves its old entry
        // behind; that one is skipped when popped because the node is already closed.
        private void Push(int node, float f)
        {
            if (_heapCount >= _heap.Length) return;
            int i = _heapCount++;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (_heapF[p] <= f) break;
                _heap[i] = _heap[p];
                _heapF[i] = _heapF[p];
                i = p;
            }
            _heap[i] = node;
            _heapF[i] = f;
        }

        private int Pop()
        {
            int top = _heap[0];
            _heapCount--;
            int last = _heap[_heapCount];
            float f = _heapF[_heapCount];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= _heapCount) break;
                if (c + 1 < _heapCount && _heapF[c + 1] < _heapF[c]) c++;
                if (_heapF[c] >= f) break;
                _heap[i] = _heap[c];
                _heapF[i] = _heapF[c];
                i = c;
            }
            if (_heapCount > 0)
            {
                _heap[i] = last;
                _heapF[i] = f;
            }
            return top;
        }

        /// <summary>
        /// True if a circle of <paramref name="radius"/> can slide straight from a to b without
        /// touching a solid tile. Used to skip path corners that aren't needed.
        /// </summary>
        public static bool IsClearLine(ArenaMap map, Vec2 a, Vec2 b, float radius)
        {
            float len = Vec2.Distance(a, b);
            int steps = Math.Max(1, (int)MathF.Ceiling(len / 0.1f));
            for (int i = 0; i <= steps; i++)
            {
                Vec2 p = Vec2.Lerp(a, b, i / (float)steps);
                int minX = ArenaMap.CellOf(p.X - radius), maxX = ArenaMap.CellOf(p.X + radius);
                int minY = ArenaMap.CellOf(p.Y - radius), maxY = ArenaMap.CellOf(p.Y + radius);
                for (int cy = minY; cy <= maxY; cy++)
                for (int cx = minX; cx <= maxX; cx++)
                {
                    if (!map.IsSolid(cx, cy)) continue;
                    var closest = new Vec2(SimMath.Clamp(p.X, cx, cx + 1), SimMath.Clamp(p.Y, cy, cy + 1));
                    if (Vec2.DistanceSq(p, closest) < radius * radius) return false;
                }
            }
            return true;
        }
    }
}
