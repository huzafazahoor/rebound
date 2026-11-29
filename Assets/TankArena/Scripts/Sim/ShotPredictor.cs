namespace TankArena.Sim
{
    /// <summary>A predicted shell path: straight pieces from the muzzle to where the shell stops.</summary>
    public sealed class ShotPath
    {
        public const int MaxPoints = 24;
        public readonly Vec2[] Points = new Vec2[MaxPoints];
        public int Count;
        public ShellStop Stop;
        /// <summary>The tile that stopped the shell (a crate or the final wall), or -1.</summary>
        public int StopCellX = -1, StopCellY = -1;
        public float Length;

        public Vec2 End => Count > 0 ? Points[Count - 1] : Vec2.Zero;
    }

    /// <summary>
    /// Predicts where a shell fired now would go, using the same <see cref="ShellPhysics.Move{TSink}"/>
    /// the simulation runs. The AI uses it for bank shots and for reading incoming fire; the Dev
    /// View draws it.
    /// </summary>
    public static class ShotPredictor
    {
        private struct RecordSink : IShellSegmentSink
        {
            public ShotPath Path;

            public float OnSegment(Vec2 a, Vec2 b, int bouncesLeft)
            {
                if (Path.Count == 0) Add(a);
                Add(b);
                Path.Length += Vec2.Distance(a, b);
                return -1f;
            }

            public void OnBounce(Vec2 at, int cellX, int cellY) { }

            private void Add(Vec2 p)
            {
                if (Path.Count < ShotPath.MaxPoints) Path.Points[Path.Count++] = p;
                else Path.Points[ShotPath.MaxPoints - 1] = p;
            }
        }

        /// <summary>
        /// Traces a shell from <paramref name="from"/> along <paramref name="angle"/> until it stops or
        /// travels <paramref name="maxDistance"/>. Fills and returns <paramref name="into"/>.
        /// </summary>
        public static ShotPath Trace(ArenaMap map, Vec2 from, float angle, int bounces, float maxDistance, ShotPath into) =>
            Trace(map, from, Vec2.FromAngle(angle), bounces, maxDistance, into);

        /// <summary>As above, with a unit direction instead of an angle.</summary>
        public static ShotPath Trace(ArenaMap map, Vec2 from, Vec2 direction, int bounces, float maxDistance, ShotPath into)
        {
            into.Count = 0;
            into.Length = 0f;
            into.StopCellX = into.StopCellY = -1;

            var sink = new RecordSink { Path = into };
            Vec2 pos = from;
            Vec2 dir = direction;
            int b = bounces;
            into.Stop = ShellPhysics.Move(map, ref pos, ref dir, ref b, maxDistance, ref sink, out int cx, out int cy);
            into.StopCellX = cx;
            into.StopCellY = cy;
            return into;
        }

        /// <summary>
        /// Continues an existing shell's flight from where it is now. Used to read incoming fire.
        /// </summary>
        public static ShotPath TraceShell(ArenaMap map, Shell shell, float maxDistance, ShotPath into) =>
            Trace(map, shell.Pos, shell.Dir, shell.BouncesLeft, maxDistance, into);
    }
}
