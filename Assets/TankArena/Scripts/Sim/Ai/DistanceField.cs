using System;
using System.Collections.Generic;

namespace TankArena.Sim
{
    /// <summary>
    /// Travel cost from one tile to every tile within a budget (Dijkstra, 8-connected, no corner
    /// cutting, crates solid). The AI scores every reachable tile as a place to stand, then walks the
    /// parent links back to get there, so one search serves both the choice and the path.
    /// </summary>
    public sealed class DistanceField
    {
        private const float Diagonal = 1.41421356f;

        private readonly int _width;
        private readonly float[] _cost;
        private readonly int[] _parent;
        private readonly int[] _stamp;
        private readonly int[] _heap;
        private readonly float[] _heapKey;
        private int _heapCount;
        private int _search;
        private int _start;

        /// <summary>Every tile reached by the last <see cref="Build"/>, as y * width + x.</summary>
        public readonly List<int> Reached = new List<int>();

        public DistanceField(int width, int height)
        {
            _width = width;
            int n = width * height;
            _cost = new float[n];
            _parent = new int[n];
            _stamp = new int[n];
            _heap = new int[n * 8];
            _heapKey = new float[n * 8];
        }

        public int Width => _width;

        public void Build(ArenaMap map, int sx, int sy, float maxCost)
        {
            _search++;
            _heapCount = 0;
            Reached.Clear();
            if (map.IsSolid(sx, sy)) return;

            _start = sy * _width + sx;
            Set(_start, 0f, -1);
            Push(_start, 0f);

            while (_heapCount > 0)
            {
                int cur = Pop(out float key);
                if (key > _cost[cur]) continue;   // stale entry
                Reached.Add(cur);
                int cx = cur % _width, cy = cur / _width;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (map.IsSolid(nx, ny)) continue;
                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (map.IsSolid(cx + dx, cy) || map.IsSolid(cx, cy + dy))) continue;
                    float c = key + (diagonal ? Diagonal : 1f);
                    if (c > maxCost) continue;
                    int next = ny * _width + nx;
                    if (_stamp[next] == _search && _cost[next] <= c) continue;
                    Set(next, c, cur);
                    Push(next, c);
                }
            }
        }

        public bool Contains(int index) => _stamp[index] == _search;

        public float Cost(int index) => _stamp[index] == _search ? _cost[index] : float.PositiveInfinity;

        /// <summary>Tile centres from the start (excluded) to <paramref name="goal"/>.</summary>
        public void PathTo(int goal, List<Vec2> path)
        {
            path.Clear();
            if (!Contains(goal)) return;
            for (int i = goal; i != _start && i >= 0; i = _parent[i])
                path.Add(ArenaMap.CellCenter(i % _width, i / _width));
            path.Reverse();
        }

        private void Set(int node, float cost, int parent)
        {
            _stamp[node] = _search;
            _cost[node] = cost;
            _parent[node] = parent;
        }

        private void Push(int node, float key)
        {
            if (_heapCount >= _heap.Length) return;
            int i = _heapCount++;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (_heapKey[p] <= key) break;
                _heap[i] = _heap[p];
                _heapKey[i] = _heapKey[p];
                i = p;
            }
            _heap[i] = node;
            _heapKey[i] = key;
        }

        private int Pop(out float key)
        {
            int top = _heap[0];
            key = _heapKey[0];
            _heapCount--;
            int last = _heap[_heapCount];
            float lastKey = _heapKey[_heapCount];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= _heapCount) break;
                if (c + 1 < _heapCount && _heapKey[c + 1] < _heapKey[c]) c++;
                if (_heapKey[c] >= lastKey) break;
                _heap[i] = _heap[c];
                _heapKey[i] = _heapKey[c];
                i = c;
            }
            if (_heapCount > 0)
            {
                _heap[i] = last;
                _heapKey[i] = lastKey;
            }
            return top;
        }
    }
}
