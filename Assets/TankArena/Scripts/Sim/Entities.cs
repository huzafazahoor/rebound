namespace TankArena.Sim
{
    /// <summary>What a controller (player or AI) asks one tank to do for one tick.</summary>
    public struct TankInput
    {
        /// <summary>Desired movement direction; length 0-1 scales speed.</summary>
        public Vec2 Move;
        /// <summary>World angle the turret should turn toward (radians). Ignored unless <see cref="HasAim"/>.</summary>
        public float AimAngle;
        public bool HasAim;
        public bool Fire;

        public static TankInput Idle => default;
    }

    public sealed class Tank
    {
        /// <summary>Index into <see cref="World.Tanks"/> and the input array.</summary>
        public int Id;
        public int Team;
        /// <summary>Position within its team (0..TanksPerTeam-1).</summary>
        public int Slot;

        public Vec2 Pos;
        public Vec2 PrevPos;
        /// <summary>Actual velocity over the last tick, after collisions.</summary>
        public Vec2 Velocity;
        public float BodyAngle;
        public float TurretAngle;
        /// <summary>Angles at the start of the last tick, for drawing between ticks.</summary>
        public float PrevBodyAngle;
        public float PrevTurretAngle;

        public int Hp;
        public float ReloadTimer;
        public int ShellsInFlight;

        public int ShotsFired;
        public int Hits;
        public int Kills;
        /// <summary>Tick on which the tank was destroyed, or -1.</summary>
        public int DiedAtTick = -1;

        public bool Alive => Hp > 0;

        public Vec2 Facing => Vec2.FromAngle(TurretAngle);
    }

    public sealed class Shell
    {
        public int Id;
        public int OwnerId;
        public int Team;
        public Vec2 Pos;
        public Vec2 PrevPos;
        /// <summary>Unit direction of travel.</summary>
        public Vec2 Dir;
        public int BouncesLeft;
        public int InitialBounces;
        public bool Alive = true;
        /// <summary>
        /// False until the shell has cleared its own tank. Shells start at the tank's centre so
        /// a barrel pressed against a wall can't fire through it.
        /// </summary>
        public bool LeftOwner;
        public int FiredAtTick;

        public bool HasBounced => BouncesLeft < InitialBounces;

        /// <summary>
        /// A shell can only hurt the tank that fired it once it has left that tank and bounced:
        /// a shell flying straight can't come back, and a tank driving after its own shot must not
        /// count as being hit by it.
        /// </summary>
        public bool CanHitOwner => LeftOwner && HasBounced;
    }

    public enum SimEventType
    {
        ShellFired,      // A = tank, B = shell
        ShellBounced,    // A = shell, Cell = tile
        ShellExpired,    // A = shell
        CrateBroken,     // A = shell, Cell = tile
        ShellsCollided,  // A, B = shells
        TankHit,         // A = tank hit, B = shooter
        TankDestroyed,   // A = tank, B = shooter
        RoundOver,       // A = winning team, or -1 for a draw
    }

    /// <summary>Something that happened this tick, for effects, sound and stats.</summary>
    public struct SimEvent
    {
        public SimEventType Type;
        public Vec2 Pos;
        public int A;
        public int B;
        public int CellX;
        public int CellY;
        /// <summary>The shell involved (fired, bounced, hit or expired), or -1.</summary>
        public int ShellId;
    }
}
