using TankArena.Sim;
using UnityEngine;

namespace TankArena.Game
{
    /// <summary>
    /// One tank on screen: hull, turret, health pips, and a ring when the player is driving it.
    /// Drawn between the last two simulation ticks so motion stays smooth at any frame rate.
    /// </summary>
    public sealed class TankView : MonoBehaviour
    {
        private const float SpriteScale = 1.2f;   // 76 px hull = 0.71 units, about the 0.72 collision circle
        private const int MaxPips = 5;

        private SpriteRenderer _body;
        private SpriteRenderer _barrel;
        private SpriteRenderer _ring;
        private SpriteRenderer _hitFlash;
        private readonly SpriteRenderer[] _pips = new SpriteRenderer[MaxPips];
        private Transform _pipRoot;
        private TeamArt _team;
        private GameArt _art;
        private int _lastHp;
        private float _flash;

        public int TankId { get; private set; }
        public Vector3 Position => transform.position;

        public void Init(GameArt art, Tank tank)
        {
            _art = art;
            _team = art.Team(tank.Team);
            TankId = tank.Id;
            _lastHp = tank.Hp;
            name = $"Tank {tank.Id} ({_team.Name} {tank.Slot + 1})";

            _ring = SpriteFactory.NewRenderer("Ring", transform, SpriteFactory.Ring, Layers.TankRing, Color.white);
            _ring.transform.localScale = Vector3.one * 1.15f;
            _ring.enabled = false;

            _body = SpriteFactory.NewRenderer("Body", transform, _team.Body, Layers.TankBody);
            _body.transform.localScale = Vector3.one * SpriteScale;

            _barrel = SpriteFactory.NewRenderer("Barrel", transform, _team.Barrel, Layers.TankBarrel);
            _barrel.transform.localScale = Vector3.one * SpriteScale;

            _hitFlash = SpriteFactory.NewRenderer("HitFlash", _body.transform, _team.Body, Layers.TankBody + 1, new Color(1, 1, 1, 0));
            if (art.FlashMaterial != null) _hitFlash.material = art.FlashMaterial;   // the hull's shape in flat white
            else _hitFlash.enabled = false;

            _pipRoot = new GameObject("Pips").transform;
            _pipRoot.SetParent(transform, false);
            _pipRoot.localPosition = new Vector3(0f, 0.56f, 0f);
            for (int i = 0; i < MaxPips; i++)
            {
                _pips[i] = SpriteFactory.NewRenderer("Pip", _pipRoot, SpriteFactory.Dot, Layers.Overlay);
                _pips[i].transform.localScale = Vector3.one * 0.13f;
            }
        }

        public void Render(Tank tank, float alpha, bool driven, int maxHp)
        {
            transform.position = Vec2.Lerp(tank.PrevPos, tank.Pos, alpha).ToV3();

            if (!tank.Alive)
            {
                _body.sprite = _art.WreckBody != null ? _art.WreckBody : _team.Body;
                _body.color = new Color(0.45f, 0.45f, 0.45f, 0.9f);
                _body.sortingOrder = Layers.Wreck;
                _barrel.enabled = false;
                _ring.enabled = false;
                _hitFlash.enabled = false;
                _pipRoot.gameObject.SetActive(false);
                return;
            }

            _body.transform.localRotation = SimUnity.SpriteRotation(tank.PrevBodyAngle, tank.BodyAngle, alpha);
            _barrel.transform.localRotation = SimUnity.SpriteRotation(tank.PrevTurretAngle, tank.TurretAngle, alpha);

            if (tank.Hp < _lastHp) _flash = 1f;
            _lastHp = tank.Hp;
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 6f);
            _hitFlash.color = new Color(1f, 1f, 1f, _flash * 0.85f);

            _ring.enabled = driven;
            if (driven)
            {
                float pulse = 1.1f + 0.06f * Mathf.Sin(Time.time * 6f);
                _ring.transform.localScale = Vector3.one * pulse;
                _ring.color = Color.Lerp(Color.white, _team.Color, 0.25f);
            }

            int shown = Mathf.Clamp(maxHp, 1, MaxPips);
            float spacing = 0.16f;
            for (int i = 0; i < MaxPips; i++)
            {
                bool on = i < shown;
                _pips[i].enabled = on;
                if (!on) continue;
                _pips[i].transform.localPosition = new Vector3((i - (shown - 1) * 0.5f) * spacing, 0f, 0f);
                _pips[i].color = i < tank.Hp ? _team.Color : new Color(0.12f, 0.12f, 0.14f, 0.8f);
            }
        }
    }
}
