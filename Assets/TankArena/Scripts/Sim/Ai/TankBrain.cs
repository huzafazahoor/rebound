using System;

namespace TankArena.Sim
{
    /// <summary>Anything that drives a tank: the player's input or an AI.</summary>
    public interface ITankBrain
    {
        /// <summary>Called once per tick for a living tank.</summary>
        TankInput Think(World world, Tank self);
    }

    /// <summary>
    /// How good an AI is. Each team has one (the tuning panel edits it live), and each tank's
    /// personality is layered on top. All values 0-1 except <see cref="ReactionTime"/> (seconds).
    /// </summary>
    public sealed class AiSkill
    {
        /// <summary>0 hangs back at long range, 1 closes in.</summary>
        public float Aggression = 0.5f;
        /// <summary>0 sprays, 1 shoots where it means to.</summary>
        public float Accuracy = 0.75f;
        /// <summary>How long a clear shot must be seen before firing.</summary>
        public float ReactionTime = 0.22f;
        /// <summary>Chance of noticing and dodging an incoming shell.</summary>
        public float Dodge = 0.5f;
        /// <summary>How hard it looks for shots off walls.</summary>
        public float BankShots = 0.5f;

        public AiSkill Clone() => (AiSkill)MemberwiseClone();

        public void CopyFrom(AiSkill other)
        {
            Aggression = other.Aggression;
            Accuracy = other.Accuracy;
            ReactionTime = other.ReactionTime;
            Dodge = other.Dodge;
            BankShots = other.BankShots;
        }

        public const float MinReaction = 0.08f;
        public const float MaxReaction = 0.6f;

        /// <summary>
        /// A random but always playable team AI: no slider at an extreme that makes a match dull
        /// (a team that never shoots straight, or never moves up).
        /// </summary>
        public static AiSkill Roll(Rng rng) => new AiSkill
        {
            Aggression = rng.Range(0.2f, 0.9f),
            Accuracy = rng.Range(0.55f, 0.95f),
            ReactionTime = rng.Range(0.12f, 0.4f),
            Dodge = rng.Range(0.25f, 0.9f),
            BankShots = rng.Range(0.15f, 0.95f),
        };

        /// <summary>One or two words for the most distinctive sliders, e.g. "Aggressive, sharpshooter".</summary>
        public string Describe()
        {
            // Each trait scores how far its slider sits from the middle; the strongest two are named.
            var traits = new System.Collections.Generic.List<(float strength, string word)>
            {
                (Math.Abs(Aggression - 0.55f) * 1.4f, Aggression >= 0.55f ? "Aggressive" : "Cautious"),
                (Math.Abs(Accuracy - 0.75f) * 2.5f, Accuracy >= 0.75f ? "Sharpshooter" : "Wild aim"),
                (Math.Abs(ReactionTime - 0.22f) * 4f, ReactionTime <= 0.22f ? "Quick trigger" : "Slow trigger"),
                (Math.Abs(Dodge - 0.55f) * 1.4f, Dodge >= 0.55f ? "Evasive" : "Stands firm"),
                (Math.Abs(BankShots - 0.55f) * 1.3f, BankShots >= 0.55f ? "Bank-shot fan" : "Direct fire"),
            };
            traits.Sort((a, b) => b.strength.CompareTo(a.strength));
            if (traits[0].strength < 0.18f) return "Balanced";
            if (traits[1].strength < 0.18f) return traits[0].word;
            return traits[0].word + ", " + traits[1].word.ToLowerInvariant();
        }
    }
}
