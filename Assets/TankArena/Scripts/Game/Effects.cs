using System.Collections.Generic;
using GameKit.Core.Pooling;
using TankArena.Sim;
using UnityEngine;

namespace TankArena.Game
{
    /// <summary>A pooled sprite that plays a short flip-book, fades, then returns itself to its pool.</summary>
    public sealed class SpriteFx : MonoBehaviour
    {
        public SpriteRenderer Renderer;
        private Sprite[] _frames;
        private float _fps;
        private float _time;
        private float _life;
        private ObjectPool<SpriteFx> _pool;

        public void Play(ObjectPool<SpriteFx> pool, Sprite[] frames, float fps, float life, Color color)
        {
            _pool = pool;
            _frames = frames;
            _fps = fps;
            _life = life;
            _time = 0f;
            Renderer.color = color;
            Renderer.sprite = frames[0];
        }

        private void Update()
        {
            _time += Time.deltaTime;
            if (_time >= _life)
            {
                _pool.Release(this);
                return;
            }
            int frame = Mathf.Min(_frames.Length - 1, (int)(_time * _fps));
            Renderer.sprite = _frames[frame];
            // Fade over the last third.
            float fade = Mathf.Clamp01((_life - _time) / (_life * 0.33f));
            Color c = Renderer.color;
            c.a = fade;
            Renderer.color = c;
        }
    }

    /// <summary>Turns simulation events into explosions, smoke, muzzle flashes and screen shake.</summary>
    public sealed class EffectsView : MonoBehaviour
    {
        private GameArt _art;
        private ObjectPool<SpriteFx> _pool;
        private Sprite[] _flashFrames;

        /// <summary>Current shake strength; the camera reads it.</summary>
        public float Shake { get; private set; }

        public void Init(GameArt art)
        {
            _art = art;
            _flashFrames = new[] { art.MuzzleFlash };

            var template = new GameObject("FxTemplate");
            template.SetActive(false);
            template.transform.SetParent(transform, false);
            var fx = template.AddComponent<SpriteFx>();
            fx.Renderer = template.AddComponent<SpriteRenderer>();
            fx.Renderer.sortingOrder = Layers.Effect;
            _pool = new ObjectPool<SpriteFx>(fx, prewarm: 24, parent: transform);
        }

        private void Update()
        {
            Shake = Mathf.MoveTowards(Shake, 0f, Time.deltaTime * 2.5f);
        }

        public void Handle(World world, in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.ShellFired:
                {
                    Tank t = world.Tanks[e.A];
                    Vec2 tip = t.Pos + Vec2.FromAngle(t.TurretAngle) * 0.5f;
                    Spawn(_flashFrames, tip, 0.35f, 30f, 0.07f, SimUnity.SpriteRotation(t.TurretAngle), Color.white);
                    break;
                }
                case SimEventType.ShellExpired:
                    Spawn(_art.Smoke, e.Pos, 0.35f, 30f, 0.25f, Quaternion.identity, new Color(1, 1, 1, 0.8f));
                    break;
                case SimEventType.ShellsCollided:
                    Spawn(_art.Explosion, e.Pos, 0.45f, 30f, 0.2f, RandomSpin(), Color.white);
                    break;
                case SimEventType.CrateBroken:
                    Spawn(_art.Smoke, e.Pos, 0.9f, 22f, 0.35f, RandomSpin(), new Color(0.9f, 0.75f, 0.55f));
                    Shake = Mathf.Max(Shake, 0.15f);
                    break;
                case SimEventType.TankHit:
                    Spawn(_art.Explosion, e.Pos, 0.55f, 30f, 0.22f, RandomSpin(), Color.white);
                    Shake = Mathf.Max(Shake, 0.2f);
                    break;
                case SimEventType.TankDestroyed:
                    Spawn(_art.Explosion, e.Pos, 1.5f, 18f, 0.45f, RandomSpin(), Color.white);
                    Spawn(_art.Smoke, e.Pos, 1.3f, 10f, 0.9f, RandomSpin(), new Color(0.35f, 0.35f, 0.35f, 0.9f));
                    Shake = 0.55f;
                    break;
            }
        }

        private static Quaternion RandomSpin() => Quaternion.Euler(0, 0, Random.Range(0f, 360f));

        private void Spawn(Sprite[] frames, Vec2 at, float scale, float fps, float life, Quaternion rot, Color color)
        {
            if (frames == null || frames.Length == 0 || frames[0] == null) return;
            SpriteFx fx = _pool.Get();
            fx.transform.SetPositionAndRotation(at.ToV3(), rot);
            fx.transform.localScale = Vector3.one * scale;
            fx.Play(_pool, frames, fps, life, color);
        }
    }

    /// <summary>Draws the shells in flight, one pooled sprite per shell.</summary>
    public sealed class ShellsView : MonoBehaviour
    {
        private const float Scale = 1.5f;
        private GameArt _art;
        private ObjectPool<SpriteRenderer> _pool;
        private readonly Dictionary<int, SpriteRenderer> _views = new Dictionary<int, SpriteRenderer>();
        private readonly List<int> _gone = new List<int>();
        private readonly HashSet<int> _alive = new HashSet<int>();

        public void Init(GameArt art)
        {
            _art = art;
            var template = new GameObject("ShellTemplate");
            template.SetActive(false);
            template.transform.SetParent(transform, false);
            var sr = template.AddComponent<SpriteRenderer>();
            sr.sortingOrder = Layers.Shell;
            template.transform.localScale = Vector3.one * Scale;
            _pool = new ObjectPool<SpriteRenderer>(sr, prewarm: 16, parent: transform);
        }

        public void Render(World world, float alpha)
        {
            _alive.Clear();
            foreach (Shell s in world.Shells)
            {
                _alive.Add(s.Id);
                if (!_views.TryGetValue(s.Id, out SpriteRenderer sr))
                {
                    sr = _pool.Get();
                    sr.sprite = _art.Team(s.Team).Bullet;
                    _views[s.Id] = sr;
                }
                sr.transform.SetPositionAndRotation(Vec2.Lerp(s.PrevPos, s.Pos, alpha).ToV3(), SimUnity.SpriteRotation(s.Dir.Angle));
            }

            _gone.Clear();
            foreach (int id in _views.Keys) if (!_alive.Contains(id)) _gone.Add(id);
            foreach (int id in _gone)
            {
                _pool.Release(_views[id]);
                _views.Remove(id);
            }
        }

        public void Clear()
        {
            foreach (SpriteRenderer sr in _views.Values) _pool.Release(sr);
            _views.Clear();
        }
    }
}
