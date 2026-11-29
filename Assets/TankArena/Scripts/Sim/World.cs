using System;
using System.Collections.Generic;

namespace TankArena.Sim
{
    public enum RoundState { Running, Team0Won, Team1Won, Draw }

    /// <summary>
    /// One round of the game, stepped at a fixed 60 Hz. Pure C#: the Unity layer feeds it inputs
    /// and draws the result, and tests or the AI can run it headless. Given the same arena, rules
    /// and inputs it produces exactly the same result every time.
    /// </summary>
    public sealed class World
    {
        public const int TickRate = 60;
        public const float Dt = 1f / TickRate;

        public readonly MatchRules Rules;
        public readonly ArenaMap Map;
        public readonly GeneratedArena Arena;
        public readonly List<Tank> Tanks = new List<Tank>();
        public readonly List<Shell> Shells = new List<Shell>();

        /// <summary>Everything that happened during the last <see cref="Step"/>.</summary>
        public readonly List<SimEvent> Events = new List<SimEvent>();

        public int Tick { get; private set; }
        public float Time => Tick * Dt;
        public float TimeLeft => MathF.Max(0f, Rules.RoundTime - Time);
        public RoundState State { get; private set; } = RoundState.Running;
        public bool IsOver => State != RoundState.Running;

        private int _nextShellId;

        public World(MatchRules rules, GeneratedArena arena)
        {
            Rules = rules;
            Arena = arena;
            Map = arena.Map.Clone();

            for (int team = 0; team < 2; team++)
            {
                Vec2[] spawns = arena.Spawns[team];
                for (int slot = 0; slot < spawns.Length; slot++)
                {
                    float facing = team == 0 ? 0f : SimMath.Pi;
                    Tanks.Add(new Tank
                    {
                        Id = Tanks.Count,
                        Team = team,
                        Slot = slot,
                        Pos = spawns[slot],
                        PrevPos = spawns[slot],
                        BodyAngle = facing,
                        TurretAngle = facing,
                        PrevBodyAngle = facing,
                        PrevTurretAngle = facing,
                        Hp = Math.Max(1, rules.MaxHp),
                    });
                }
            }
        }

        public int AliveCount(int team)
        {
            int n = 0;
            foreach (Tank t in Tanks) if (t.Team == team && t.Alive) n++;
            return n;
        }

        public int TeamHp(int team)
        {
            int hp = 0;
            foreach (Tank t in Tanks) if (t.Team == team && t.Alive) hp += t.Hp;
            return hp;
        }

        /// <summary>Advances one tick. <paramref name="inputs"/> is indexed by tank id.</summary>
        public void Step(IReadOnlyList<TankInput> inputs)
        {
            Events.Clear();
            if (IsOver) return;

            MoveTanks(inputs);
            FireShells(inputs);
            MoveShells();
            CollideShells();
            RemoveDeadShells();

            Tick++;
            CheckRoundOver();
        }

        // ---------------------------------------------------------------- tanks

        private void MoveTanks(IReadOnlyList<TankInput> inputs)
        {
            float r = Rules.TankRadius;
            foreach (Tank t in Tanks)
            {
                t.PrevPos = t.Pos;
                t.PrevBodyAngle = t.BodyAngle;
                t.PrevTurretAngle = t.TurretAngle;
                if (!t.Alive) { t.Velocity = Vec2.Zero; continue; }

                TankInput input = t.Id < inputs.Count ? inputs[t.Id] : default;
                Vec2 move = Sanitize(input.Move).ClampLength(1f);

                t.ReloadTimer = MathF.Max(0f, t.ReloadTimer - Dt);
                if (input.HasAim && float.IsFinite(input.AimAngle))
                    t.TurretAngle = SimMath.RotateTowards(t.TurretAngle, input.AimAngle, Rules.TurretTurnSpeed * Dt);
                if (move.LengthSq > 0.0025f)
                    t.BodyAngle = SimMath.RotateTowards(t.BodyAngle, move.Angle, Rules.BodyTurnSpeed * Dt);

                t.Pos += move * (Rules.TankSpeed * Dt);
            }

            // Push overlapping tanks apart, then out of walls (walls win).
            for (int iter = 0; iter < 2; iter++)
            {
                for (int i = 0; i < Tanks.Count; i++)
                {
                    Tank a = Tanks[i];
                    if (!a.Alive) continue;
                    for (int j = i + 1; j < Tanks.Count; j++)
                    {
                        Tank b = Tanks[j];
                        if (!b.Alive) continue;
                        Vec2 d = b.Pos - a.Pos;
                        float distSq = d.LengthSq;
                        float min = 2f * r;
                        if (distSq >= min * min) continue;
                        float dist = MathF.Sqrt(distSq);
                        Vec2 n = dist > 1e-5f ? d / dist : (a.Id < b.Id ? Vec2.Right : -Vec2.Right);
                        Vec2 push = n * ((min - dist) * 0.5f);
                        a.Pos -= push;
                        b.Pos += push;
                    }
                }
                foreach (Tank t in Tanks)
                    if (t.Alive) t.Pos = ResolveWalls(Map, t.Pos, r);
            }

            foreach (Tank t in Tanks)
                t.Velocity = (t.Pos - t.PrevPos) / Dt;
        }

        private static Vec2 Sanitize(Vec2 v) =>
            float.IsFinite(v.X) && float.IsFinite(v.Y) ? v : Vec2.Zero;

        /// <summary>Pushes a circle out of every solid tile it overlaps.</summary>
        public static Vec2 ResolveWalls(ArenaMap map, Vec2 pos, float r)
        {
            for (int iter = 0; iter < 4; iter++)
            {
                bool moved = false;
                int minX = ArenaMap.CellOf(pos.X - r), maxX = ArenaMap.CellOf(pos.X + r);
                int minY = ArenaMap.CellOf(pos.Y - r), maxY = ArenaMap.CellOf(pos.Y + r);
                for (int cy = minY; cy <= maxY; cy++)
                for (int cx = minX; cx <= maxX; cx++)
                {
                    if (!map.IsSolid(cx, cy)) continue;
                    var closest = new Vec2(SimMath.Clamp(pos.X, cx, cx + 1), SimMath.Clamp(pos.Y, cy, cy + 1));
                    Vec2 d = pos - closest;
                    float distSq = d.LengthSq;
                    if (distSq >= r * r) continue;

                    if (distSq < 1e-10f)
                    {
                        // Centre is inside the tile: leave through the nearest face.
                        float left = pos.X - cx, right = cx + 1 - pos.X, down = pos.Y - cy, up = cy + 1 - pos.Y;
                        float m = MathF.Min(MathF.Min(left, right), MathF.Min(down, up));
                        if (m == left) pos = new Vec2(cx - r, pos.Y);
                        else if (m == right) pos = new Vec2(cx + 1 + r, pos.Y);
                        else if (m == down) pos = new Vec2(pos.X, cy - r);
                        else pos = new Vec2(pos.X, cy + 1 + r);
                    }
                    else
                    {
                        float dist = MathF.Sqrt(distSq);
                        pos += d / dist * (r - dist);
                    }
                    moved = true;
                }
                if (!moved) break;
            }
            return pos;
        }

        // ---------------------------------------------------------------- shells

        private void FireShells(IReadOnlyList<TankInput> inputs)
        {
            foreach (Tank t in Tanks)
            {
                if (!t.Alive || t.Id >= inputs.Count || !inputs[t.Id].Fire) continue;
                if (t.ReloadTimer > 0f || t.ShellsInFlight >= Rules.MaxShellsPerTank) continue;

                var shell = new Shell
                {
                    Id = _nextShellId++,
                    OwnerId = t.Id,
                    Team = t.Team,
                    Pos = t.Pos,
                    PrevPos = t.Pos,
                    Dir = Vec2.FromAngle(t.TurretAngle),
                    BouncesLeft = Math.Max(0, Rules.ShellBounces),
                    InitialBounces = Math.Max(0, Rules.ShellBounces),
                    FiredAtTick = Tick,
                };
                Shells.Add(shell);
                t.ShellsInFlight++;
                t.ShotsFired++;
                t.ReloadTimer = Rules.ReloadTime;
                Emit(SimEventType.ShellFired, t.Pos, t.Id, shell.Id, shellId: shell.Id);
            }
        }

        /// <summary>Stops a shell at the first tank its path enters.</summary>
        private struct TankHitSink : IShellSegmentSink
        {
            public World World;
            public Shell Shell;
            public int HitTank;

            public float OnSegment(Vec2 a, Vec2 b, int bouncesLeft)
            {
                float best = -1f;
                float hitR = World.Rules.TankRadius + World.Rules.ShellRadius;
                // Same rule as Shell.CanHitOwner, using the bounce count of this piece of the path.
                bool canHitOwner = Shell.LeftOwner && bouncesLeft < Shell.InitialBounces;
                foreach (Tank t in World.Tanks)
                {
                    if (!t.Alive) continue;
                    if (t.Id == Shell.OwnerId && !canHitOwner) continue;
                    if (!World.Rules.FriendlyFire && t.Team == Shell.Team) continue;
                    float s = SimMath.SegmentCircle(a, b, t.Pos, hitR);
                    if (s >= 0f && (best < 0f || s < best)) { best = s; HitTank = t.Id; }
                }
                return best;
            }

            public void OnBounce(Vec2 at, int cellX, int cellY)
            {
                World.Emit(SimEventType.ShellBounced, at, Shell.Id, -1, cellX, cellY, Shell.Id);
            }
        }

        private void MoveShells()
        {
            float step = Rules.ShellSpeed * Dt;
            float clearR = Rules.TankRadius + Rules.ShellRadius + 0.01f;

            // Indexed loop: the list doesn't change during the pass.
            for (int i = 0; i < Shells.Count; i++)
            {
                Shell s = Shells[i];
                if (!s.Alive) continue;
                s.PrevPos = s.Pos;

                var sink = new TankHitSink { World = this, Shell = s, HitTank = -1 };
                Vec2 pos = s.Pos, dir = s.Dir;
                int bounces = s.BouncesLeft;
                ShellStop stop = ShellPhysics.Move(Map, ref pos, ref dir, ref bounces, step, ref sink, out int cx, out int cy);
                s.Pos = pos; s.Dir = dir; s.BouncesLeft = bounces;

                if (!s.LeftOwner && Vec2.Distance(s.Pos, Tanks[s.OwnerId].Pos) > clearR)
                    s.LeftOwner = true;

                switch (stop)
                {
                    case ShellStop.Sink:
                        s.Alive = false;
                        DamageTank(Tanks[sink.HitTank], s.OwnerId, s.Pos, s.Id);
                        break;
                    case ShellStop.Crate:
                        s.Alive = false;
                        Map[cx, cy] = Tile.Floor;
                        Emit(SimEventType.CrateBroken, ArenaMap.CellCenter(cx, cy), s.Id, -1, cx, cy, s.Id);
                        break;
                    case ShellStop.Expired:
                    case ShellStop.Stuck:
                        s.Alive = false;
                        Emit(SimEventType.ShellExpired, s.Pos, s.Id, -1, shellId: s.Id);
                        break;
                }
            }
        }

        private void DamageTank(Tank target, int shooterId, Vec2 at, int shellId)
        {
            if (!target.Alive) return;
            target.Hp--;
            Tank shooter = Tanks[shooterId];
            if (shooter.Team != target.Team) shooter.Hits++;
            Emit(SimEventType.TankHit, at, target.Id, shooterId, shellId: shellId);
            if (target.Alive) return;

            target.DiedAtTick = Tick;
            if (shooter.Team != target.Team) shooter.Kills++;
            Emit(SimEventType.TankDestroyed, target.Pos, target.Id, shooterId, shellId: shellId);
        }

        /// <summary>
        /// Shells that meet in mid-air destroy each other. Uses the closest approach of the two
        /// moves this tick, so fast shells flying head-on can't pass through each other. A tank's
        /// own shells never collide: with a fast reload they fly closer together than the hit distance.
        /// </summary>
        private void CollideShells()
        {
            float hitDist = Rules.ShellRadius * 2f + 0.06f;
            for (int i = 0; i < Shells.Count; i++)
            {
                Shell a = Shells[i];
                if (!a.Alive) continue;
                for (int j = i + 1; j < Shells.Count; j++)
                {
                    Shell b = Shells[j];
                    if (!b.Alive || b.OwnerId == a.OwnerId) continue;
                    Vec2 d0 = a.PrevPos - b.PrevPos;
                    Vec2 dv = (a.Pos - a.PrevPos) - (b.Pos - b.PrevPos);
                    float dvSq = dv.LengthSq;
                    float t = dvSq > 1e-12f ? SimMath.Clamp01(-Vec2.Dot(d0, dv) / dvSq) : 0f;
                    Vec2 closest = d0 + dv * t;
                    if (closest.LengthSq > hitDist * hitDist) continue;

                    a.Alive = false;
                    b.Alive = false;
                    Vec2 at = Vec2.Lerp(Vec2.Lerp(a.PrevPos, a.Pos, t), Vec2.Lerp(b.PrevPos, b.Pos, t), 0.5f);
                    Emit(SimEventType.ShellsCollided, at, a.Id, b.Id);
                    break;
                }
            }
        }

        private void RemoveDeadShells()
        {
            for (int i = Shells.Count - 1; i >= 0; i--)
            {
                Shell s = Shells[i];
                if (s.Alive) continue;
                Tanks[s.OwnerId].ShellsInFlight--;
                Shells.RemoveAt(i);
            }
        }

        // ---------------------------------------------------------------- round

        private void CheckRoundOver()
        {
            int alive0 = AliveCount(0), alive1 = AliveCount(1);
            RoundState result = RoundState.Running;

            if (alive0 == 0 && alive1 == 0) result = RoundState.Draw;
            else if (alive0 == 0) result = RoundState.Team1Won;
            else if (alive1 == 0) result = RoundState.Team0Won;
            else if (Time >= Rules.RoundTime)
            {
                int hp0 = TeamHp(0), hp1 = TeamHp(1);
                result = hp0 > hp1 ? RoundState.Team0Won : hp1 > hp0 ? RoundState.Team1Won : RoundState.Draw;
            }

            if (result == RoundState.Running) return;
            State = result;
            Emit(SimEventType.RoundOver, Vec2.Zero, WinningTeam, -1);
        }

        /// <summary>0 or 1 once the round is won, otherwise -1.</summary>
        public int WinningTeam => State == RoundState.Team0Won ? 0 : State == RoundState.Team1Won ? 1 : -1;

        private void Emit(SimEventType type, Vec2 pos, int a, int b, int cellX = -1, int cellY = -1, int shellId = -1) =>
            Events.Add(new SimEvent { Type = type, Pos = pos, A = a, B = b, CellX = cellX, CellY = cellY, ShellId = shellId });

        /// <summary>A fingerprint of the full simulation state, for determinism checks.</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            void Mix(int v) { h ^= (uint)v; h *= 1099511628211UL; }
            void MixF(float v) => Mix(BitConverter.SingleToInt32Bits(v));

            Mix(Tick);
            Mix((int)State);
            foreach (Tank t in Tanks)
            {
                MixF(t.Pos.X); MixF(t.Pos.Y); MixF(t.BodyAngle); MixF(t.TurretAngle);
                Mix(t.Hp); MixF(t.ReloadTimer); Mix(t.ShellsInFlight);
            }
            foreach (Shell s in Shells)
            {
                Mix(s.Id); MixF(s.Pos.X); MixF(s.Pos.Y); MixF(s.Dir.X); MixF(s.Dir.Y); Mix(s.BouncesLeft);
            }
            Mix(Map.Version);
            return h;
        }
    }
}
