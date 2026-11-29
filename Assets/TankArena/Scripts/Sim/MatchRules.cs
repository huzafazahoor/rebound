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
    }
}
