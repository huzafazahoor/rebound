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
    }
}
