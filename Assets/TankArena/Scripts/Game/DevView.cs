using System.Collections.Generic;
using TankArena.Sim;
using UnityEngine;

namespace TankArena.Game
{
    /// <summary>
    /// The AI made visible (Tab). For every AI tank: its path, the tile it's heading for, the shot
    /// it is lining up (with bounces) and any shell it is dodging. For the tank under the mouse:
    /// a heat map of how it scored every tile it could reach.
    /// </summary>
    public sealed class DevView : MonoBehaviour
    {
        public GameController Game;

        private static readonly Color ShotColor = new Color32(0xf5, 0xb8, 0x41, 0xff);
        private static readonly Color ThreatColor = new Color(1f, 0.25f, 0.2f, 0.9f);

        private readonly List<LineRenderer> _paths = new List<LineRenderer>();
        private readonly List<LineRenderer> _shots = new List<LineRenderer>();
        private readonly List<LineRenderer> _threats = new List<LineRenderer>();
        private readonly List<SpriteRenderer> _goals = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> _heat = new List<SpriteRenderer>();
        private readonly List<Vector3> _points = new List<Vector3>();
        private Transform _root;

        private void Awake()
        {
            _root = new GameObject("DevView").transform;
            _root.SetParent(transform, false);
        }

        private void LateUpdate()
        {
            bool on = Game != null && Game.DevView && Game.World != null && Game.Phase != Phase.Intro;
            _root.gameObject.SetActive(on);
            if (!on) return;

            World world = Game.World;
            int n = world.Tanks.Count;
            Ensure(n);

            for (int i = 0; i < _paths.Count; i++)
            {
                bool show = i < n && world.Tanks[i].Alive && i < Game.Ais.Length && !Game.IsDriven(world.Tanks[i]);
                _paths[i].enabled = _shots[i].enabled = _threats[i].enabled = _goals[i].enabled = show;
                if (!show) continue;
                DrawTank(world, world.Tanks[i], Game.Ais[i], i);
            }

            DrawHeat(world);
        }

        private void DrawTank(World world, Tank t, TacticalAi ai, int i)
        {
            Color team = Game.Art.Team(t.Team).Color;
            Vector3 pos = Game.TankViews[t.Id].Position;

            // Path to the chosen tile.
            _points.Clear();
            _points.Add(pos);
            foreach (Vec2 p in ai.Path) _points.Add(p.ToV3());
            Vector3 goal = pos;
            if (ai.GoalCell >= 0)
            {
                goal = ArenaMap.CellCenter(ai.GoalCell % world.Map.Width, ai.GoalCell / world.Map.Width).ToV3();
                if (_points.Count == 1 || (_points[_points.Count - 1] - goal).sqrMagnitude > 0.01f) _points.Add(goal);
            }
            SetLine(_paths[i], _points, new Color(team.r, team.g, team.b, 0.85f));
            _goals[i].transform.position = goal;
            _goals[i].color = new Color(team.r, team.g, team.b, 0.9f);

            // The shot being lined up.
            ShotPath shot = ai.PlannedShot;
            _points.Clear();
            if (ai.Shot != ShotKind.None)
                for (int k = 0; k < shot.Count; k++) _points.Add(shot.Points[k].ToV3());
            SetLine(_shots[i], _points, ShotColor);

            // A shell it's dodging.
            _points.Clear();
            if (ai.ThreatShellId >= 0)
            {
                foreach (Shell s in world.Shells)
                    if (s.Id == ai.ThreatShellId) { _points.Add(s.Pos.ToV3()); _points.Add(pos); break; }
            }
            SetLine(_threats[i], _points, ThreatColor);
        }

        private void DrawHeat(World world)
        {
            int id = Game.InspectedTank;
            List<CellScore> scores = id >= 0 && id < Game.Ais.Length && world.Tanks[id].Alive ? Game.Ais[id].Scores : null;
            int count = scores?.Count ?? 0;

            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                min = Mathf.Min(min, scores[i].Total);
                max = Mathf.Max(max, scores[i].Total);
            }
            float range = Mathf.Max(0.01f, max - min);
            int width = world.Map.Width;

            while (_heat.Count < count)
            {
                var sr = SpriteFactory.NewRenderer("Heat", _root, SpriteFactory.Pixel, Layers.Decal + 10);   // under tanks and crates
                sr.transform.localScale = Vector3.one * 0.92f;
                _heat.Add(sr);
            }
            for (int i = 0; i < _heat.Count; i++)
            {
                bool on = i < count;
                _heat[i].enabled = on;
                if (!on) continue;
                CellScore c = scores[i];
                float t = (c.Total - min) / range;
                _heat[i].transform.position = ArenaMap.CellCenter(c.Cell % width, c.Cell / width).ToV3();
                Color col = Color.Lerp(new Color(0.95f, 0.25f, 0.2f), new Color(0.3f, 0.95f, 0.4f), t);
                col.a = 0.18f + 0.32f * t;
                _heat[i].color = col;
            }
        }

        private void Ensure(int n)
        {
            while (_paths.Count < n)
            {
                _paths.Add(NewLine("Path", 0.08f, Layers.DevView));
                _shots.Add(NewLine("Shot", 0.07f, Layers.DevView + 1));
                _threats.Add(NewLine("Threat", 0.07f, Layers.DevView + 2));
                var ring = SpriteFactory.NewRenderer("Goal", _root, SpriteFactory.Ring, Layers.DevView);
                ring.transform.localScale = Vector3.one * 0.5f;
                _goals.Add(ring);
            }
        }

        private LineRenderer NewLine(string name, float width, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.widthMultiplier = width;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.sortingOrder = order;
            lr.material = Game.Art.LineMaterial;
            lr.textureMode = LineTextureMode.Stretch;
            return lr;
        }

        private static void SetLine(LineRenderer lr, List<Vector3> points, Color color)
        {
            lr.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++) lr.SetPosition(i, points[i] + new Vector3(0, 0, -0.1f));
            lr.startColor = lr.endColor = color;
            lr.enabled = lr.enabled && points.Count >= 2;
        }
    }
}
