namespace TankArena.Sim
{
    /// <summary>
    /// Who is in each team for a whole match: a personality and a callsign for every slot, with no
    /// callsign used twice. It comes from one seed, so a rematch can keep the same squads while the
    /// maps change, and every slot keeps its tank's character from round to round.
    /// </summary>
    public sealed class Lineup
    {
        public const int MaxPerTeam = 4;

        public ulong Seed { get; }
        private readonly Personality[,] _slots = new Personality[2, MaxPerTeam];

        public Lineup(ulong seed)
        {
            Seed = seed;
            var rng = new Rng(seed);

            // Shuffle the callsigns once and deal them out, so names never repeat in a match.
            var names = new string[Personality.AllCallsigns.Count];
            for (int i = 0; i < names.Length; i++) names[i] = Personality.AllCallsigns[i];
            for (int i = names.Length - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (names[i], names[j]) = (names[j], names[i]);
            }

            int next = 0;
            for (int team = 0; team < 2; team++)
            for (int slot = 0; slot < MaxPerTeam; slot++)
            {
                Personality p = Personality.Roll(new Rng(Rng.Derive(seed, 2000UL + (ulong)(team * MaxPerTeam + slot))));
                p.Callsign = names[next++];
                _slots[team, slot] = p;
            }
        }

        public Personality Get(int team, int slot) =>
            _slots[team < 0 ? 0 : team > 1 ? 1 : team, slot < 0 ? 0 : slot >= MaxPerTeam ? MaxPerTeam - 1 : slot];
    }
}
