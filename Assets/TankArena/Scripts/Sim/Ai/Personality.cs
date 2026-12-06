namespace TankArena.Sim
{
    public enum PersonalityKind { Brawler, Sniper, Guardian }

    /// <summary>
    /// How one AI tank likes to fight. Rolled at random for every tank each round (with a little
    /// noise on every number), then scaled by its team's <see cref="AiSkill"/> sliders.
    /// </summary>
    public sealed class Personality
    {
        public PersonalityKind Kind;
        public string Callsign;

        /// <summary>Distance it likes to fight from, in tiles.</summary>
        public float PreferredRange;
        /// <summary>How much it avoids tiles that enemies can see.</summary>
        public float ExposureFear;
        /// <summary>Pull toward the target when no firing position is in reach.</summary>
        public float Approach;
        /// <summary>Wants to stay a few tiles from a teammate (positive) or doesn't care (0).</summary>
        public float Cohesion;
        /// <summary>Willingness to take a bank shot over a direct one.</summary>
        public float BankBias;
        /// <summary>Multiplier on the team's dodge chance.</summary>
        public float DodgeBias;
        /// <summary>Tries to shoot incoming shells out of the air.</summary>
        public bool Intercepts;
        /// <summary>Cost per tile of travel when choosing where to stand.</summary>
        public float TravelCost;

        public string Label => Kind.ToString();

        private static readonly string[] Callsigns =
        {
            "Ace", "Bolt", "Rook", "Dash", "Fang", "Grit", "Hex", "Jinx", "Knox", "Lynx", "Mako", "Nova",
            "Onyx", "Pike", "Quill", "Rex", "Sable", "Tusk", "Vex", "Wren", "Yeti", "Zed", "Brick", "Echo",
        };

        /// <summary>Every callsign the game hands out (the line-up picks them without repeats).</summary>
        public static System.Collections.Generic.IReadOnlyList<string> AllCallsigns => Callsigns;

        public static Personality Roll(Rng rng)
        {
            var kind = (PersonalityKind)rng.Range(0, 3);
            Personality p = Create(kind);
            p.Callsign = Callsigns[rng.Range(0, Callsigns.Length)];
            float Noise() => 1f + rng.Range(-0.15f, 0.15f);
            p.PreferredRange *= Noise();
            p.ExposureFear *= Noise();
            p.Approach *= Noise();
            p.BankBias *= Noise();
            p.TravelCost *= Noise();
            return p;
        }

        public static Personality Create(PersonalityKind kind)
        {
            switch (kind)
            {
                case PersonalityKind.Brawler:
                    return new Personality
                    {
                        Kind = kind, PreferredRange = 3.2f, ExposureFear = 0.35f, Approach = 0.6f, Cohesion = 0f,
                        BankBias = 0.2f, DodgeBias = 0.8f, Intercepts = false, TravelCost = 0.12f,
                    };
                case PersonalityKind.Sniper:
                    return new Personality
                    {
                        Kind = kind, PreferredRange = 8.5f, ExposureFear = 1.2f, Approach = 0.25f, Cohesion = 0f,
                        BankBias = 1f, DodgeBias = 1f, Intercepts = false, TravelCost = 0.22f,
                    };
                default:
                    return new Personality
                    {
                        Kind = PersonalityKind.Guardian, PreferredRange = 5.5f, ExposureFear = 0.8f, Approach = 0.4f, Cohesion = 0.6f,
                        BankBias = 0.5f, DodgeBias = 1.3f, Intercepts = true, TravelCost = 0.18f,
                    };
            }
        }
    }
}
