namespace TankArena.Sim
{
    /// <summary>
    /// Every gameplay number a viewer can change from the tuning panel. Values are read each tick,
    /// so a change applies live; the ones marked "next round" only matter when a round is built.
    /// Units: 1 = one tile, times in seconds, angles in radians.
    /// </summary>
    public sealed class MatchRules
    {
        public float TankSpeed = 3.2f;
        public float TankRadius = 0.36f;
        public float TurretTurnSpeed = 7f;
        public float BodyTurnSpeed = 10f;

        public float ShellSpeed = 8.5f;
        public float ShellRadius = 0.09f;
        public int ShellBounces = 1;
        public float ReloadTime = 0.55f;
        public int MaxShellsPerTank = 3;
        public bool FriendlyFire = true;

        public int MaxHp = 3;

        /// <summary>Next round: how many tanks each team fields (1-4).</summary>
        public int TanksPerTeam = 2;

        /// <summary>Next round: share of free tiles that become crates (0-1).</summary>
        public float CrateDensity = 0.35f;

        /// <summary>Next round: how many wall pieces the generator tries to place (0-1).</summary>
        public float WallDensity = 0.5f;

        public float RoundTime = 90f;
        public int RoundsToWin = 3;

        public MatchRules Clone() => (MatchRules)MemberwiseClone();

        /// <summary>
        /// Copies the settings that only take effect when a round is built (arena, team size, HP,
        /// round length), so the tuning panel can stage them without disturbing the round in play.
        /// </summary>
        public void ApplyRoundSettings(MatchRules from)
        {
            MaxHp = from.MaxHp;
            TanksPerTeam = from.TanksPerTeam;
            CrateDensity = from.CrateDensity;
            WallDensity = from.WallDensity;
            RoundTime = from.RoundTime;
        }

        /// <summary>True if <paramref name="other"/> would change anything <see cref="ApplyRoundSettings"/> copies.</summary>
        public bool RoundSettingsDiffer(MatchRules other) =>
            MaxHp != other.MaxHp || TanksPerTeam != other.TanksPerTeam || RoundTime != other.RoundTime ||
            CrateDensity != other.CrateDensity || WallDensity != other.WallDensity;
    }
}
