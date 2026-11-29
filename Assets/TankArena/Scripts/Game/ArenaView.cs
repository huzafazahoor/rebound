using System.Collections.Generic;
using TankArena.Sim;
using UnityEngine;

namespace TankArena.Game
{
    /// <summary>Draws the arena grid: floor, metal walls, wooden crates (which vanish when broken).</summary>
    public sealed class ArenaView : MonoBehaviour
    {
        private const float BlockScale = 2.15f;   // Kenney's 56 px crates fill most of a 128 px tile

        private readonly Dictionary<int, SpriteRenderer> _blocks = new Dictionary<int, SpriteRenderer>();
        private GameArt _art;
        private ArenaMap _map;
        private Transform _root;

        public void Build(GameArt art, ArenaMap map, ulong seed)
        {
            _art = art;
            _map = map;
            if (_root != null) Destroy(_root.gameObject);
            _root = new GameObject("Arena").transform;
            _root.SetParent(transform, false);
            _blocks.Clear();

            var rng = new Rng(seed ^ 0xF100F);
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                Vector3 centre = ArenaMap.CellCenter(x, y).ToV3();
                Sprite floor = art.Floor[rng.Range(0, art.Floor.Length)];
                var f = SpriteFactory.NewRenderer("Floor", _root, floor, Layers.Floor);
                f.transform.localPosition = centre;
                // Tiles are 128 px; a hair over 1 unit hides seams between them.
                f.transform.localScale = Vector3.one * 1.004f;

                Tile tile = map[x, y];
                if (tile == Tile.Floor) continue;

                bool border = x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1;
                var block = SpriteFactory.NewRenderer(tile == Tile.Wall ? "Wall" : "Crate", _root,
                    tile == Tile.Wall ? art.Wall : art.Crate, Layers.Block,
                    border ? new Color(0.72f, 0.74f, 0.8f) : Color.white);
                block.transform.localPosition = centre;
                block.transform.localScale = Vector3.one * BlockScale;
                // A small random turn on crates keeps a grid of them from looking stamped.
                if (tile == Tile.Crate) block.transform.localRotation = Quaternion.Euler(0, 0, rng.Range(-6f, 6f));
                _blocks[y * map.Width + x] = block;
            }
        }

        /// <summary>Hides a crate that the simulation just broke.</summary>
        public void BreakCrate(int x, int y)
        {
            if (_map == null) return;
            if (_blocks.TryGetValue(y * _map.Width + x, out SpriteRenderer sr) && sr != null)
                sr.gameObject.SetActive(false);
        }
    }
}
