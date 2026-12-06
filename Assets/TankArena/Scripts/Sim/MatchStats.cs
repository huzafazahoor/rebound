using System.Collections.Generic;

namespace TankArena.Sim
{
    /// <summary>One tank's numbers over a whole match (a slot keeps its tank from round to round).</summary>
    public sealed class TankStats
    {
        public int Team;
        public int Slot;
        public int Shots;
        /// <summary>Hits on enemies.</summary>
        public int Hits;
        /// <summary>Hits on enemies with a shell that had already bounced off a wall.</summary>
        public int BankHits;
        public int Kills;
        public int Deaths;
        /// <summary>Hits on its own team, itself included.</summary>
        public int TeamHits;
        public int RoundsPlayed;

        public float Accuracy => Shots > 0 ? (float)Hits / Shots : 0f;

        /// <summary>Ranks tanks for "MVP": kills count most, then damage, then fewer deaths.</summary>
        public float Score => Kills * 3f + Hits + BankHits * 0.5f - Deaths * 1.5f - TeamHits * 2f;
    }

    /// <summary>
    /// Totals each tank's shots, hits, bank-shot hits, kills and deaths across a match, from the
    /// simulation's events. Call <see cref="BeginRound"/> when a round starts, then
    /// <see cref="Observe"/> for every event.
    /// </summary>
    public sealed class MatchStats
    {
        private readonly TankStats[,] _stats = new TankStats[2, Lineup.MaxPerTeam];
        private readonly HashSet<int> _bouncedShells = new HashSet<int>();
        private World _world;

        public MatchStats() => Reset();

        public void Reset()
        {
            for (int team = 0; team < 2; team++)
            for (int slot = 0; slot < Lineup.MaxPerTeam; slot++)
                _stats[team, slot] = new TankStats { Team = team, Slot = slot };
            _bouncedShells.Clear();
            _world = null;
        }

        public TankStats Get(int team, int slot) => _stats[team, slot];

        public void BeginRound(World world)
        {
            _world = world;
            _bouncedShells.Clear();
            foreach (Tank t in world.Tanks) For(t).RoundsPlayed++;
        }

        public void Observe(SimEvent e)
        {
            if (_world == null) return;
            switch (e.Type)
            {
                case SimEventType.ShellFired:
                    For(_world.Tanks[e.A]).Shots++;
                    break;
                case SimEventType.ShellBounced:
                    _bouncedShells.Add(e.ShellId);
                    break;
                case SimEventType.TankHit:
                {
                    Tank target = _world.Tanks[e.A], shooter = _world.Tanks[e.B];
                    TankStats s = For(shooter);
                    if (shooter.Team == target.Team) s.TeamHits++;
                    else
                    {
                        s.Hits++;
                        if (_bouncedShells.Contains(e.ShellId)) s.BankHits++;
                    }
                    break;
                }
                case SimEventType.TankDestroyed:
                {
                    Tank target = _world.Tanks[e.A], shooter = _world.Tanks[e.B];
                    For(target).Deaths++;
                    if (shooter.Team != target.Team) For(shooter).Kills++;
                    break;
                }
            }
        }

        private TankStats For(Tank t) => _stats[t.Team, t.Slot < Lineup.MaxPerTeam ? t.Slot : Lineup.MaxPerTeam - 1];

        /// <summary>The tank with the best <see cref="TankStats.Score"/> among those that played, or null.</summary>
        public TankStats Mvp(int tanksPerTeam)
        {
            TankStats best = null;
            for (int team = 0; team < 2; team++)
            for (int slot = 0; slot < tanksPerTeam && slot < Lineup.MaxPerTeam; slot++)
            {
                TankStats s = _stats[team, slot];
                if (s.RoundsPlayed == 0) continue;
                if (best == null || s.Score > best.Score) best = s;
            }
            return best;
        }
    }
}
