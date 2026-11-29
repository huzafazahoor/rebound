namespace TankArena.Sim
{
    /// <summary>
    /// A best-of-N match. Every round gets its own seed derived from the match seed, so one number
    /// reproduces every map in the match, and any single round can be replayed on its own.
    /// </summary>
    public sealed class Match
    {
        public readonly MatchRules Rules;
        public ulong Seed { get; private set; }

        /// <summary>Rounds started so far (1 during the first round).</summary>
        public int RoundNumber { get; private set; }
        public ulong RoundSeed { get; private set; }
        public World World { get; private set; }

        public readonly int[] Wins = new int[2];
        public int Draws { get; private set; }

        public Match(MatchRules rules, ulong seed)
        {
            Rules = rules;
            Seed = seed;
        }

        /// <summary>0 or 1 once a team has won enough rounds, otherwise -1.</summary>
        public int Winner =>
            Wins[0] >= Rules.RoundsToWin ? 0 :
            Wins[1] >= Rules.RoundsToWin ? 1 : -1;

        public bool IsOver => Winner >= 0;

        public static ulong SeedForRound(ulong matchSeed, int roundNumber) => Rng.Derive(matchSeed, (ulong)roundNumber);

        /// <summary>Builds the next round's arena and world.</summary>
        public World StartNextRound()
        {
            RoundNumber++;
            RoundSeed = SeedForRound(Seed, RoundNumber);
            World = new World(Rules, MapGenerator.Generate(RoundSeed, Rules));
            return World;
        }

        /// <summary>Plays the current round again from the start: same map, same spawns.</summary>
        public World ReplayRound()
        {
            World = new World(Rules, MapGenerator.Generate(RoundSeed, Rules));
            return World;
        }

        /// <summary>Adds the finished round to the score. Call once per round, after it ends.</summary>
        public void RecordRound()
        {
            if (World == null || !World.IsOver) return;
            switch (World.State)
            {
                case RoundState.Team0Won: Wins[0]++; break;
                case RoundState.Team1Won: Wins[1]++; break;
                case RoundState.Draw: Draws++; break;
            }
        }

        public void Restart(ulong seed)
        {
            Seed = seed;
            RoundNumber = 0;
            Wins[0] = Wins[1] = 0;
            Draws = 0;
            World = null;
        }
    }
}
