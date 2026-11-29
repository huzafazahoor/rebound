using System;
using System.Collections.Generic;

namespace TankArena.Sim
{
    public enum ShotKind { None, Direct, Bank, Intercept, Crate }

    /// <summary>One tile the AI considered standing on, and why it scored what it did (for the Dev View).</summary>
    public struct CellScore
    {
        public int Cell;
        public float Total;
        public float Shoot;
        public float Range;
        public float Exposure;
        public float Travel;
        public float Crowd;
        public float Approach;
    }

    /// <summary>Where each tank on a team plans to go, so teammates spread out instead of queueing.</summary>
    public sealed class TeamBoard
    {
        public readonly Dictionary<int, Vec2> Goals = new Dictionary<int, Vec2>();
    }

    /// <summary>
    /// The game's AI. Four times a second it scores every tile it can reach as a place to stand
    /// (can it shoot from there, at its preferred range, how many enemies could shoot back, how
    /// far it is, is a teammate already there) and walks to the best one. Every tick it plans a
    /// shot (direct, off a wall, at an incoming shell, or through a crate), checks it against
    /// where every tank will be when the shell arrives, and side-steps shells it sees coming.
    /// Choices are held until something clearly better comes along, so it never dithers.
    /// </summary>
    public sealed class TacticalAi : ITankBrain
    {
        private const float DecideInterval = 0.25f;
        private const float GoalStickiness = 0.4f;
        private const float SearchBudget = 8f;
        private const float MaxShotDistance = 24f;
        /// <summary>Clearance kept between our shells' predicted path and any teammate (or ourselves).</summary>
        private const float FriendMargin = 0.3f;

        public readonly AiSkill Skill;
        public readonly Personality Personality;
        private readonly TeamBoard _board;
        private readonly Rng _rng;

        private DistanceField _field;
        private DistanceField _fieldFromTarget;
        private readonly List<Vec2> _path = new List<Vec2>();
        private readonly ShotPath _trace = new ShotPath();
        private readonly ShotPath _planned = new ShotPath();
        private readonly ShotPath _threatPath = new ShotPath();
        private readonly Dictionary<int, bool> _noticed = new Dictionary<int, bool>();
        private readonly List<Tank> _enemies = new List<Tank>();
        private readonly List<Tank> _mates = new List<Tank>();

        // Decision state.
        private float _decideTimer;
        private int _targetId = -1;
        private int _goalCell = -1;
        private float _goalChosenAt = -10f;

        // Shooting state.
        private ShotKind _shot;
        private float _shotAngle;
        private float _shotHeldFor;
        private bool _hasBank;
        private float _bankAngle;
        private float _bankExpires;
        private float _aimNoise;
        private float _aimNoiseTimer;
        private float _time;

        // Threat state.
        private int _threatShell = -1;
        private Vec2 _dodgeDir;
        private float _dodgeTimer;
        private bool _hasIntercept;
        private float _interceptAngle;

        // Movement state.
        private Vec2 _move;
        private float _stuckTime;
        private float _unstickTimer;
        private Vec2 _unstickDir;

        // Read by the Dev View.
        public readonly List<CellScore> Scores = new List<CellScore>();
        public readonly CellScore[] Top = new CellScore[3];
        public int TopCount { get; private set; }
        public string Intent { get; private set; } = "";
        public int TargetId => _targetId;
        public IReadOnlyList<Vec2> Path => _path;
        public ShotPath PlannedShot => _planned;
        public ShotKind Shot => _shot;
        public int ThreatShellId => _threatShell;
        public int GoalCell => _goalCell;
        public int FieldWidth => _field?.Width ?? 0;
        public int Decisions { get; private set; }
        /// <summary>0 early in a round, rising to 1 as time runs out (shown in the Dev View).</summary>
        public float Urgency { get; private set; }

        /// <summary>
        /// The AI for one tank in a round. Its personality comes from the round seed, so replaying a
        /// seed replays the same line-up.
        /// </summary>
        public static TacticalAi ForTank(Tank tank, ulong roundSeed, AiSkill teamSkill, TeamBoard board)
        {
            var personality = Personality.Roll(new Rng(Rng.Derive(roundSeed, 2000UL + (ulong)tank.Id)));
            return new TacticalAi(teamSkill, personality, Rng.Derive(roundSeed, 1000UL + (ulong)tank.Id), board);
        }

        public TacticalAi(AiSkill skill, Personality personality, ulong seed, TeamBoard board = null)
        {
            Skill = skill;
            Personality = personality;
            _board = board;
            _rng = new Rng(seed);
            _decideTimer = _rng.Range(0f, DecideInterval);   // spread decisions across ticks
        }

        public TankInput Think(World world, Tank me)
        {
            const float dt = World.Dt;
            _time += dt;
            if (_field == null)
            {
                _field = new DistanceField(world.Map.Width, world.Map.Height);
                _fieldFromTarget = new DistanceField(world.Map.Width, world.Map.Height);
            }

            _decideTimer -= dt;
            _aimNoiseTimer -= dt;
            _dodgeTimer -= dt;
            _unstickTimer -= dt;

            Tank target = _targetId >= 0 ? world.Tanks[_targetId] : null;
            if (_decideTimer <= 0f || target == null || !target.Alive)
            {
                Decide(world, me);
                _decideTimer = DecideInterval;
                target = _targetId >= 0 ? world.Tanks[_targetId] : null;
            }

            var input = new TankInput { HasAim = true, AimAngle = me.TurretAngle };
            if (target == null)
            {
                Intent = "Idle";
                _move = Vec2.Zero;
                return input;
            }

            if (_aimNoiseTimer <= 0f)
            {
                _aimNoise = _rng.Gaussianish() * (1f - SimMath.Clamp01(Skill.Accuracy)) * 0.09f;
                _aimNoiseTimer = 0.4f;
            }

            UpdateThreat(world, me);
            PlanShot(world, me, target);

            input.AimAngle = _shot != ShotKind.None
                ? _shotAngle + (_shot == ShotKind.Direct ? _aimNoise : _aimNoise * 0.3f)
                : (BasicLead(me.Pos, target, world.Rules.ShellSpeed) - me.Pos).Angle;
            input.Fire = ShouldFire(world, me);

            // Movement: dodge > unstick > walk to the chosen tile, plus a nudge away from close tanks.
            Vec2 desired;
            string moveIntent = null;
            if (_threatShell >= 0) { desired = _dodgeDir; moveIntent = "Dodge"; }
            else if (_unstickTimer > 0f) { desired = _unstickDir; moveIntent = "Unstick"; }
            else desired = FollowPath(world, me);
            desired = (desired + Separation(world, me)).ClampLength(1f);

            float rate = _threatShell >= 0 ? 30f : 12f;
            _move = Vec2.Lerp(_move, desired, 1f - MathF.Exp(-rate * dt));
            input.Move = _move;

            TrackStuck(world, me, desired);
            if (moveIntent != null) Intent = moveIntent;
            return input;
        }

        // ------------------------------------------------------------------ decide

        private void Decide(World world, Tank me)
        {
            Decisions++;
            ArenaMap map = world.Map;
            MatchRules rules = world.Rules;

            _enemies.Clear();
            _mates.Clear();
            foreach (Tank t in world.Tanks)
            {
                if (!t.Alive || t.Id == me.Id) continue;
                (t.Team == me.Team ? _mates : _enemies).Add(t);
            }
            if (_enemies.Count == 0) { _targetId = -1; return; }

            Tank target = PickTarget(map, me);
            _targetId = target.Id;

            int mx = ArenaMap.CellOf(me.Pos.X), my = ArenaMap.CellOf(me.Pos.Y);
            int myCell = my * map.Width + mx;
            _field.Build(map, mx, my, SearchBudget);
            _fieldFromTarget.Build(map, ArenaMap.CellOf(target.Pos.X), ArenaMap.CellOf(target.Pos.Y), 500f);
            if (_field.Reached.Count == 0) return;

            float aggression = SimMath.Clamp01(Skill.Aggression);
            float preferred = Personality.PreferredRange * Lerp(1.35f, 0.65f, aggression);
            float fear = Personality.ExposureFear * Lerp(1.4f, 0.6f, aggression);
            bool reloading = me.ShellsInFlight >= rules.MaxShellsPerTank || me.ReloadTimer > 0.25f;
            bool hurt = me.Hp <= 1 && rules.MaxHp > 1;
            if (reloading || hurt) fear *= 1.8f;

            // Urgency: as the clock runs down, caution gives way and everyone closes in, so rounds
            // end in a fight rather than two snipers waiting each other out.
            float urgency = SimMath.Clamp01((world.Time - rules.RoundTime * 0.28f) / (rules.RoundTime * 0.45f));
            fear *= 1f - 0.7f * urgency;
            preferred = Lerp(preferred, MathF.Min(preferred, 3.5f), urgency * 0.7f);
            Urgency = urgency;

            // First pass: can any reachable tile shoot the target? If not, this is a hunt.
            Scores.Clear();
            bool anyShot = false;
            foreach (int cell in _field.Reached)
            {
                Vec2 pos = ArenaMap.CellCenter(cell % map.Width, cell / map.Width);
                var s = new CellScore { Cell = cell, Travel = _field.Cost(cell) };
                bool sees = Clear(map, pos, target.Pos);
                bool safe = sees && !MateInLine(pos, target.Pos);
                float dist = Vec2.Distance(pos, target.Pos);
                s.Shoot = safe ? 1f : 0f;
                s.Range = 1f - MathF.Min(1f, MathF.Abs(dist - preferred) / MathF.Max(2f, preferred));
                foreach (Tank e in _enemies)
                {
                    if (!Clear(map, e.Pos, pos)) continue;
                    float w = e.Id == target.Id ? 0.6f : 1f;
                    if (Vec2.Distance(e.Pos, pos) < 3f) w *= 1.3f;
                    s.Exposure += w;
                }
                s.Crowd = Crowding(me, pos);
                float hunt = _fieldFromTarget.Cost(cell);
                s.Approach = float.IsInfinity(hunt) ? -60f : -hunt;   // tiles still to drive to reach the target
                anyShot |= safe;
                Scores.Add(s);
            }

            // Second pass: weigh it all up.
            int best = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < Scores.Count; i++)
            {
                CellScore s = Scores[i];
                // Hunting (no firing position in reach): every tile closer to the target must be worth
                // more than the tile of travel it costs, or the tank would sit still. With a firing
                // position available, closeness is only a tie-breaker.
                float approachWeight = anyShot
                    ? 0.03f * Personality.Approach
                    : Personality.TravelCost + 0.15f + 0.35f * Personality.Approach;
                approachWeight *= 1f + Urgency;
                float total = 2.2f * s.Shoot
                              + 1.2f * s.Range * (s.Shoot > 0f ? 1f : 0.25f)
                              - fear * s.Exposure
                              - Personality.TravelCost * s.Travel
                              - 1.3f * s.Crowd
                              + approachWeight * s.Approach;
                if (Personality.Cohesion > 0f) total += Personality.Cohesion * CohesionBonus(map, s.Cell);
                // Momentum: prefer tiles ahead of where we're already heading, so the choice doesn't flip back and forth.
                Vec2 toCell = ArenaMap.CellCenter(s.Cell % map.Width, s.Cell / map.Width) - me.Pos;
                if (_move.LengthSq > 0.09f && toCell.LengthSq > 0.25f)
                    total += 0.3f * Vec2.Dot(toCell.Normalized, _move.Normalized);
                if (s.Cell == _goalCell) total += GoalStickiness;
                if (s.Cell == myCell) total += 0.15f;
                // A fresh choice is held for a moment unless something far better turns up.
                if (s.Cell == _goalCell && _time - _goalChosenAt < 0.75f) total += 1f;
                s.Total = total;
                Scores[i] = s;
                if (total > bestScore) { bestScore = total; best = i; }
            }

            KeepTop();
            CellScore chosen = Scores[best];

            if (!anyShot)
            {
                // Hunting: nowhere in reach can shoot the target, so drive along the shortest route
                // toward it. Following that route is steadier than re-picking a far tile each time.
                HuntPath(map, myCell);
                Intent = "Hunt";
            }
            else
            {
                if (chosen.Cell != _goalCell || _path.Count == 0)
                {
                    if (chosen.Cell != _goalCell) _goalChosenAt = _time;
                    _goalCell = chosen.Cell;
                    _field.PathTo(_goalCell, _path);
                }
                if (chosen.Shoot > 0f) Intent = chosen.Cell == myCell ? "Hold & fire" : chosen.Exposure <= 0.7f ? "Flank" : "Push";
                else if ((reloading || hurt) && chosen.Exposure < 0.1f) Intent = "Take cover";
                else Intent = "Reposition";
            }
            if (_board != null) _board.Goals[me.Id] = ArenaMap.CellCenter(_goalCell % map.Width, _goalCell / map.Width);

            SearchBankShot(world, me);
        }

        /// <summary>
        /// Walks downhill on the distance-to-target field for up to <see cref="SearchBudget"/> tiles
        /// and makes that the path. Ties go to the step that best matches the current heading.
        /// </summary>
        private void HuntPath(ArenaMap map, int myCell)
        {
            int w = map.Width;
            int cur = myCell;
            _path.Clear();
            Vec2 heading = _move.LengthSq > 0.04f ? _move.Normalized : Vec2.Zero;
            for (int step = 0; step < (int)SearchBudget; step++)
            {
                int cx = cur % w, cy = cur / w;
                float here = _fieldFromTarget.Cost(cur);
                int next = -1;
                float bestKey = float.MaxValue;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (map.IsSolid(nx, ny)) continue;
                    if (dx != 0 && dy != 0 && (map.IsSolid(cx + dx, cy) || map.IsSolid(cx, cy + dy))) continue;
                    int n = ny * w + nx;
                    float c = _fieldFromTarget.Cost(n);
                    if (c >= here - 0.01f) continue;
                    float key = c - 0.05f * Vec2.Dot(new Vec2(dx, dy).Normalized, heading);
                    if (key < bestKey) { bestKey = key; next = n; }
                }
                if (next < 0) break;
                cur = next;
                _path.Add(ArenaMap.CellCenter(cur % w, cur / w));
            }
            if (cur != _goalCell) _goalChosenAt = _time;
            _goalCell = cur;
        }

        private Tank PickTarget(ArenaMap map, Tank me)
        {
            Tank best = null;
            float bestScore = float.MinValue;
            foreach (Tank e in _enemies)
            {
                float score = -Vec2.Distance(me.Pos, e.Pos) * 0.5f
                              + (Clear(map, me.Pos, e.Pos) ? 2.5f : 0f)
                              + (e.Hp < me.Hp ? 1f : 0f)
                              + (e.Id == _targetId ? 1.5f : 0f);
                if (score > bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        private bool MateInLine(Vec2 from, Vec2 to)
        {
            foreach (Tank m in _mates)
                if (SimMath.SegmentCircle(from, to, m.Pos, 0.65f) >= 0f) return true;
            return false;
        }

        private float Crowding(Tank me, Vec2 pos)
        {
            float crowd = 0f;
            foreach (Tank m in _mates)
            {
                float d = Vec2.Distance(pos, m.Pos);
                if (d < 1.6f) crowd += 1.6f - d;
                if (_board != null && _board.Goals.TryGetValue(m.Id, out Vec2 g))
                {
                    float dg = Vec2.Distance(pos, g);
                    if (dg < 1.8f) crowd += (1.8f - dg) * 1.2f;
                }
            }
            return crowd;
        }

        private float CohesionBonus(ArenaMap map, int cell)
        {
            if (_mates.Count == 0) return 0f;
            Vec2 pos = ArenaMap.CellCenter(cell % map.Width, cell / map.Width);
            float nearest = float.MaxValue;
            foreach (Tank m in _mates) nearest = MathF.Min(nearest, Vec2.Distance(pos, m.Pos));
            return nearest >= 2f && nearest <= 5f ? 1f : 0f;
        }

        private void KeepTop()
        {
            TopCount = 0;
            foreach (CellScore s in Scores)
            {
                if (TopCount < Top.Length) Top[TopCount++] = s;
                else if (s.Total > Top[Top.Length - 1].Total) Top[Top.Length - 1] = s;
                else continue;
                for (int i = TopCount - 1; i > 0 && Top[i].Total > Top[i - 1].Total; i--)
                    (Top[i], Top[i - 1]) = (Top[i - 1], Top[i]);
            }
        }

        // ------------------------------------------------------------------ shooting

        private void SearchBankShot(World world, Tank me)
        {
            _hasBank = false;
            MatchRules rules = world.Rules;
            float willingness = SimMath.Clamp01(Skill.BankShots) * Personality.BankBias;
            if (rules.ShellBounces <= 0 || willingness < 0.05f) return;

            int samples = 24 + (int)(96 * SimMath.Clamp01(willingness));
            float step = SimMath.TwoPi / samples;
            float bestTime = float.MaxValue;
            float bestAngle = 0f;
            for (int k = 0; k < samples; k++)
            {
                float angle = k * step;
                if (!BankHits(world, me, angle, out float time)) continue;
                if (time < bestTime) { bestTime = time; bestAngle = angle; }
            }
            if (bestTime == float.MaxValue) return;

            // Centre the shot: find the span of angles around the hit that still hits, aim at its middle.
            float lo = bestAngle, hi = bestAngle, fine = step / 8f;
            for (int i = 1; i <= 8 && BankHits(world, me, bestAngle - i * fine, out _); i++) lo = bestAngle - i * fine;
            for (int i = 1; i <= 8 && BankHits(world, me, bestAngle + i * fine, out _); i++) hi = bestAngle + i * fine;
            _bankAngle = SimMath.WrapAngle((lo + hi) * 0.5f);
            _hasBank = true;
            _bankExpires = _time + 0.35f;
        }

        private bool BankHits(World world, Tank me, float angle, out float time)
        {
            ShotPredictor.Trace(world.Map, me.Pos, angle, world.Rules.ShellBounces, MaxShotDistance, _trace);
            time = 0f;
            if (_trace.Count < 3) return false;   // no bounce: that's a direct shot
            return IsGoodShot(world, me, _trace, 0f, 2.3f, out time);
        }

        private void PlanShot(World world, Tank me, Tank target)
        {
            MatchRules rules = world.Rules;
            _shot = ShotKind.None;

            if (_hasIntercept)
            {
                _shot = ShotKind.Intercept;
                _shotAngle = _interceptAngle;
            }
            else
            {
                // Direct, leading the target.
                float direct = (BasicLead(me.Pos, target, rules.ShellSpeed) - me.Pos).Angle;
                ShotPredictor.Trace(world.Map, me.Pos, direct, rules.ShellBounces, MaxShotDistance, _trace);
                if (IsGoodShot(world, me, _trace, 0.08f, 1.8f, out _))
                {
                    _shot = ShotKind.Direct;
                    _shotAngle = direct;
                }
                else if (_hasBank && _time < _bankExpires)
                {
                    _shot = ShotKind.Bank;
                    _shotAngle = _bankAngle;
                }
                else if (TryCrateBreach(world, me, target, out float crateAngle))
                {
                    _shot = ShotKind.Crate;
                    _shotAngle = crateAngle;
                }
            }

            if (_shot != ShotKind.None)
                ShotPredictor.Trace(world.Map, me.Pos, _shotAngle, rules.ShellBounces, MaxShotDistance, _planned);
            else
                _planned.Count = 0;

            // Reaction time counts from when any shot became available, so a shot that switches
            // from direct to bank as the target moves doesn't reset the clock.
            _shotHeldFor = _shot != ShotKind.None ? _shotHeldFor + World.Dt : 0f;
        }

        /// <summary>No line to the target, but a crate in the way nearby: shoot it to open one up.</summary>
        private bool TryCrateBreach(World world, Tank me, Tank target, out float angle)
        {
            Vec2 to = target.Pos - me.Pos;
            float dist = to.Length;
            angle = to.Angle;
            if (dist < 1e-3f) return false;
            if (!ShellPhysics.Raycast(world.Map, me.Pos, to / dist, MathF.Min(dist, 6f), out _, out _, out _, out int cx, out int cy))
                return false;
            if (world.Map[cx, cy] != Tile.Crate) return false;
            angle = (ArenaMap.CellCenter(cx, cy) - me.Pos).Angle;
            return !MateInLine(me.Pos, ArenaMap.CellCenter(cx, cy));
        }

        private bool ShouldFire(World world, Tank me)
        {
            MatchRules rules = world.Rules;
            if (_shot == ShotKind.None) return false;
            if (me.ReloadTimer > 0f || me.ShellsInFlight >= rules.MaxShellsPerTank) return false;
            float reaction = _shot == ShotKind.Intercept ? Skill.ReactionTime * 0.5f : Skill.ReactionTime;
            if (_shotHeldFor < reaction) return false;

            // Check the shot the turret would actually fire right now.
            ShotPredictor.Trace(world.Map, me.Pos, me.TurretAngle, rules.ShellBounces, MaxShotDistance, _trace);
            switch (_shot)
            {
                case ShotKind.Crate:
                    return _trace.Stop == ShellStop.Crate && MathF.Abs(SimMath.WrapAngle(me.TurretAngle - _shotAngle)) < 0.12f;
                case ShotKind.Intercept:
                {
                    if (_threatShell < 0) return false;
                    int mate = ShotEval.FirstHit(world, _trace, me.Id, 0f, FriendMargin, out _, out _);
                    if (mate >= 0 && world.Tanks[mate].Team == me.Team) return false;
                    return MathF.Abs(SimMath.WrapAngle(me.TurretAngle - _interceptAngle)) < 0.05f;
                }
                default:
                {
                    float slack = 0.08f + (1f - SimMath.Clamp01(Skill.Accuracy)) * 0.35f;
                    return IsGoodShot(world, me, _trace, slack, _shot == ShotKind.Bank ? 2.4f : 2f, out _);
                }
            }
        }

        /// <summary>
        /// A shot worth taking: an enemy is the first tank on the path, soon enough that it can't
        /// easily drive out of the way, and if it does dodge, the shell can't come back into us or
        /// a teammate.
        /// </summary>
        private bool IsGoodShot(World world, Tank me, ShotPath path, float slack, float maxTime, out float time)
        {
            int hit = ShotEval.FirstHit(world, path, me.Id, slack, FriendMargin, out time, out _);
            if (hit < 0 || world.Tanks[hit].Team == me.Team || time > maxTime) return false;
            int miss = ShotEval.FirstHit(world, path, me.Id, 0f, FriendMargin, out _, out _, ignoreTank: hit);
            return miss < 0 || world.Tanks[miss].Team != me.Team;
        }

        public static Vec2 BasicLead(Vec2 from, Tank target, float shellSpeed)
        {
            Vec2 p = target.Pos;
            for (int i = 0; i < 3; i++)
            {
                float t = Vec2.Distance(from, p) / MathF.Max(0.1f, shellSpeed);
                p = target.Pos + target.Velocity * t;
            }
            return p;
        }

        // ------------------------------------------------------------------ threats

        private void UpdateThreat(World world, Tank me)
        {
            MatchRules rules = world.Rules;
            float danger = rules.TankRadius + rules.ShellRadius + 0.2f;
            float speed = MathF.Max(0.1f, rules.ShellSpeed);
            // Only react to shells due within about half a second: dodging earlier just makes
            // tanks weave back and forth across the arena.
            float lookAhead = speed * 0.55f;
            float dodgeChance = SimMath.Clamp01(Skill.Dodge * Personality.DodgeBias);

            int threat = -1;
            float threatTime = float.MaxValue;
            Vec2 threatDir = Vec2.Zero, threatPoint = Vec2.Zero;
            Shell threatShell = null;

            foreach (Shell s in world.Shells)
            {
                if (!s.Alive) continue;
                if (s.OwnerId == me.Id && !s.HasBounced) continue;   // can't come back until it bounces
                if (!rules.FriendlyFire && s.Team == me.Team) continue;
                if (!_noticed.TryGetValue(s.Id, out bool noticed))
                {
                    // Our own and our teammates' shells are always tracked; enemy ones only if spotted.
                    noticed = s.Team == me.Team || _rng.Chance(dodgeChance);
                    _noticed[s.Id] = noticed;
                }
                if (!noticed) continue;

                ShotPredictor.TraceShell(world.Map, s, lookAhead, _threatPath);
                float along = 0f;
                for (int i = 1; i < _threatPath.Count; i++)
                {
                    Vec2 a = _threatPath.Points[i - 1], b = _threatPath.Points[i];
                    Vec2 seg = b - a;
                    float len = seg.Length;
                    if (len < 1e-5f) continue;
                    Vec2 dir = seg / len;

                    // Closest approach between the shell and us as we're moving now: if we're
                    // already driving out of its way, there's nothing to dodge.
                    float t0 = along / speed;
                    Vec2 r0 = a - (me.Pos + me.Velocity * t0);
                    Vec2 w = dir * speed - me.Velocity;
                    float wSq = w.LengthSq;
                    float tau = wSq > 1e-8f ? SimMath.Clamp(-Vec2.Dot(r0, w) / wSq, 0f, len / speed) : 0f;
                    if ((r0 + w * tau).LengthSq < danger * danger)
                    {
                        float time = t0 + tau;
                        if (time < threatTime)
                        {
                            threatTime = time;
                            threat = s.Id;
                            threatDir = dir;
                            threatPoint = a + dir * (speed * tau);
                            threatShell = s;
                        }
                        break;
                    }
                    along += len;
                }
            }

            if (_noticed.Count > 96) PruneNoticed(world);

            if (threat < 0)
            {
                // A dodge that is working makes the threat disappear; finish it anyway, or the tank
                // would turn back into the shell's path and start the dodge all over again.
                if (_threatShell >= 0 && _dodgeTimer > 0f && ShellAlive(world, _threatShell)) return;
                _threatShell = -1;
                _hasIntercept = false;
                return;
            }

            // Commit to one dodge per shell, so the tank doesn't flip-flop while it moves.
            if (threat != _threatShell || _dodgeTimer <= 0f)
            {
                _threatShell = threat;
                _dodgeTimer = 0.45f;
                _dodgeDir = ChooseDodge(world, me, threatDir, threatPoint, threatTime);
            }

            _hasIntercept = false;
            if (Personality.Intercepts && threatTime > 0.12f && me.ReloadTimer <= 0f && threatShell.Team != me.Team)
            {
                // Head-on intercept: aim where the two shells meet.
                Vec2 p = threatShell.Pos;
                for (int i = 0; i < 3; i++)
                {
                    float t = Vec2.Distance(me.Pos, p) / (2f * speed);
                    p = threatShell.Pos + threatShell.Dir * speed * t;
                }
                _interceptAngle = (p - me.Pos).Angle;
                _hasIntercept = MathF.Abs(SimMath.WrapAngle(me.TurretAngle - _interceptAngle)) < rules.TurretTurnSpeed * threatTime * 0.6f;
            }
        }

        private Vec2 ChooseDodge(World world, Tank me, Vec2 shellDir, Vec2 closest, float timeToImpact)
        {
            MatchRules rules = world.Rules;
            float r = rules.TankRadius;
            float reach = rules.TankSpeed * MathF.Min(timeToImpact, 0.5f);
            Vec2 side = shellDir.Perp;
            Vec2[] options = { side, -side, (side + shellDir).Normalized, (-side + shellDir).Normalized, shellDir };

            Vec2 best = side;
            float bestScore = float.MinValue;
            foreach (Vec2 o in options)
            {
                bool free = GridPathfinder.IsClearLine(world.Map, me.Pos, me.Pos + o * 0.9f, r);
                Vec2 after = me.Pos + o * reach;
                float miss = MathF.Abs(Vec2.Cross(shellDir, after - closest));
                // Prefer dodging the way we're already moving, and keep the current dodge if there is one.
                float score = miss * (free ? 1f : 0.15f)
                              + 0.6f * MathF.Max(0f, Vec2.Dot(o, _move.Normalized))
                              + (_dodgeTimer > 0f && Vec2.Dot(o, _dodgeDir) > 0.5f ? 0.4f : 0f);
                if (score > bestScore) { bestScore = score; best = o; }
            }
            return best;
        }

        private static bool ShellAlive(World world, int id)
        {
            foreach (Shell s in world.Shells) if (s.Id == id) return s.Alive;
            return false;
        }

        private void PruneNoticed(World world)
        {
            var alive = new HashSet<int>();
            foreach (Shell s in world.Shells) alive.Add(s.Id);
            var dead = new List<int>();
            foreach (int id in _noticed.Keys) if (!alive.Contains(id)) dead.Add(id);
            foreach (int id in dead) _noticed.Remove(id);
        }

        // ------------------------------------------------------------------ movement

        private Vec2 FollowPath(World world, Tank me)
        {
            if (_goalCell < 0) return Vec2.Zero;
            ArenaMap map = world.Map;
            float r = world.Rules.TankRadius + 0.05f;

            while (_path.Count > 0 &&
                   (Vec2.DistanceSq(me.Pos, _path[0]) < 0.09f ||
                    (_path.Count > 1 && GridPathfinder.IsClearLine(map, me.Pos, _path[1], r))))
                _path.RemoveAt(0);

            if (_path.Count > 0) return (_path[0] - me.Pos).Normalized;

            // Arrived: settle onto the tile centre, then hold still.
            Vec2 goal = ArenaMap.CellCenter(_goalCell % map.Width, _goalCell / map.Width);
            Vec2 d = goal - me.Pos;
            float len = d.Length;
            if (len > 1.5f)
            {
                // Path was dropped (e.g. after backing out of a jam) and the goal is not next door: re-plan now.
                _decideTimer = 0f;
                return Vec2.Zero;
            }
            return len > 0.3f ? d / len * MathF.Min(1f, len * 1.5f) : Vec2.Zero;
        }

        private static Vec2 Separation(World world, Tank me)
        {
            Vec2 push = Vec2.Zero;
            foreach (Tank t in world.Tanks)
            {
                if (!t.Alive || t.Id == me.Id) continue;
                Vec2 d = me.Pos - t.Pos;
                float dist = d.Length;
                if (dist > 1.05f || dist < 1e-4f) continue;
                push += d / dist * (1.05f - dist) * 1.2f;
            }
            return push;
        }

        private void TrackStuck(World world, Tank me, Vec2 desired)
        {
            bool wantsToMove = desired.LengthSq > 0.25f;
            bool moving = me.Velocity.LengthSq > 0.36f;
            _stuckTime = wantsToMove && !moving ? _stuckTime + World.Dt : MathF.Max(0f, _stuckTime - World.Dt * 2f);
            if (_stuckTime < 0.35f || _unstickTimer > 0f) return;

            // Pick the free direction that best leaves the current heading behind.
            float r = world.Rules.TankRadius;
            Vec2 bestDir = -desired.Normalized;
            float bestScore = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vec2 dir = Vec2.FromAngle(i * SimMath.Pi / 4f);
                if (!GridPathfinder.IsClearLine(world.Map, me.Pos, me.Pos + dir * 0.8f, r)) continue;
                float score = -MathF.Max(0f, Vec2.Dot(dir, desired.Normalized)) + _rng.Range(0f, 0.6f);
                if (score > bestScore) { bestScore = score; bestDir = dir; }
            }
            _unstickDir = bestDir;
            _unstickTimer = 0.45f;
            _stuckTime = 0f;
            _path.Clear();
            _decideTimer = 0.45f;   // choose again right after backing out
        }

        // ------------------------------------------------------------------ helpers

        private static bool Clear(ArenaMap map, Vec2 from, Vec2 to)
        {
            Vec2 d = to - from;
            float dist = d.Length;
            if (dist < 1e-3f) return true;
            return !ShellPhysics.Raycast(map, from, d / dist, dist - 0.05f, out _, out _, out _, out _, out _);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
