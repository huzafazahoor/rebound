using System;

namespace TankArena.Sim
{
    public enum ShellStop
    {
        /// <summary>Travelled the whole distance; still flying.</summary>
        None,
        /// <summary>Hit a wall with no bounces left.</summary>
        Expired,
        /// <summary>Hit a crate (the crate breaks, the shell is spent).</summary>
        Crate,
        /// <summary>The segment sink stopped it (it hit a tank).</summary>
        Sink,
        /// <summary>Safety cap on bounces inside one move was reached.</summary>
        Stuck,
    }

    /// <summary>
    /// Receives each straight piece of a shell's path. The simulation uses it to test tanks; the AI
    /// uses it to record the predicted path. Generic struct sinks keep this allocation-free.
    /// </summary>
    public interface IShellSegmentSink
    {
        /// <summary>
        /// Called for each straight piece a→b. Return a fraction in [0, 1] to stop the shell there,
        /// or a negative number to let it continue.
        /// </summary>
        float OnSegment(Vec2 a, Vec2 b, int bouncesLeft);

        /// <summary>Called when the shell reflects off a solid tile at <paramref name="at"/>.</summary>
        void OnBounce(Vec2 at, int cellX, int cellY);
    }

    public struct NullSink : IShellSegmentSink
    {
        public float OnSegment(Vec2 a, Vec2 b, int bouncesLeft) => -1f;
        public void OnBounce(Vec2 at, int cellX, int cellY) { }
    }

    /// <summary>
    /// Shell flight against the grid. The live simulation and the AI's shot prediction both call
    /// <see cref="Move{TSink}"/>, so a predicted bank shot follows exactly the path the real shell will.
    /// </summary>
    public static class ShellPhysics
    {
        /// <summary>How far a shell is pushed off a wall after a bounce, so the next ray starts in open space.</summary>
        public const float Nudge = 1e-4f;
        private const float CornerEpsilon = 1e-5f;
        private const int MaxBouncesPerMove = 16;

        /// <summary>
        /// Grid ray cast (Amanatides-Woo DDA). <paramref name="dir"/> must be normalised.
        /// On a hit, (nx, ny) is the surface normal: each component is -1, 0 or +1, and both are
        /// set when the ray hits a corner square-on, which reflects it straight back.
        /// </summary>
        public static bool Raycast(ArenaMap map, Vec2 origin, Vec2 dir, float maxDist,
            out float dist, out int nx, out int ny, out int cellX, out int cellY)
        {
            int cx = ArenaMap.CellOf(origin.X);
            int cy = ArenaMap.CellOf(origin.Y);
            nx = ny = 0;

            if (map.IsSolid(cx, cy))
            {
                dist = 0f;
                nx = -Math.Sign(dir.X);
                ny = -Math.Sign(dir.Y);
                cellX = cx; cellY = cy;
                return true;
            }

            int stepX = dir.X > 0f ? 1 : (dir.X < 0f ? -1 : 0);
            int stepY = dir.Y > 0f ? 1 : (dir.Y < 0f ? -1 : 0);
            float tDeltaX = stepX != 0 ? MathF.Abs(1f / dir.X) : float.PositiveInfinity;
            float tDeltaY = stepY != 0 ? MathF.Abs(1f / dir.Y) : float.PositiveInfinity;
            float tMaxX = stepX > 0 ? (cx + 1 - origin.X) / dir.X
                        : stepX < 0 ? (origin.X - cx) / -dir.X
                        : float.PositiveInfinity;
            float tMaxY = stepY > 0 ? (cy + 1 - origin.Y) / dir.Y
                        : stepY < 0 ? (origin.Y - cy) / -dir.Y
                        : float.PositiveInfinity;

            for (int guard = 0; guard < 4096; guard++)
            {
                if (tMaxX < tMaxY - CornerEpsilon)
                {
                    if (tMaxX > maxDist) break;
                    cx += stepX;
                    if (map.IsSolid(cx, cy))
                    {
                        dist = tMaxX; nx = -stepX; cellX = cx; cellY = cy;
                        return true;
                    }
                    tMaxX += tDeltaX;
                }
                else if (tMaxY < tMaxX - CornerEpsilon)
                {
                    if (tMaxY > maxDist) break;
                    cy += stepY;
                    if (map.IsSolid(cx, cy))
                    {
                        dist = tMaxY; ny = -stepY; cellX = cx; cellY = cy;
                        return true;
                    }
                    tMaxY += tDeltaY;
                }
                else
                {
                    // The ray passes (almost) exactly through a grid corner.
                    float t = MathF.Min(tMaxX, tMaxY);
                    if (t > maxDist) break;
                    bool sideX = map.IsSolid(cx + stepX, cy);
                    bool sideY = map.IsSolid(cx, cy + stepY);
                    bool diag = map.IsSolid(cx + stepX, cy + stepY);
                    if (sideX && sideY || (!sideX && !sideY && diag))
                    {
                        dist = t; nx = -stepX; ny = -stepY;
                        if (sideX) { cellX = cx + stepX; cellY = cy; }
                        else if (sideY) { cellX = cx; cellY = cy + stepY; }
                        else { cellX = cx + stepX; cellY = cy + stepY; }
                        return true;
                    }
                    if (sideX)
                    {
                        dist = t; nx = -stepX; cellX = cx + stepX; cellY = cy;
                        return true;
                    }
                    if (sideY)
                    {
                        dist = t; ny = -stepY; cellX = cx; cellY = cy + stepY;
                        return true;
                    }
                    cx += stepX; cy += stepY;
                    tMaxX += tDeltaX; tMaxY += tDeltaY;
                }
            }

            dist = maxDist;
            cellX = cellY = -1;
            return false;
        }

        /// <summary>
        /// Moves a shell <paramref name="distance"/> along its path, reflecting off walls while it
        /// has bounces left. Crates and walls hit with no bounces left stop it, and the sink can
        /// stop it on any segment. The out cell is the tile that stopped it (for crates).
        /// </summary>
        public static ShellStop Move<TSink>(ArenaMap map, ref Vec2 pos, ref Vec2 dir, ref int bouncesLeft,
            float distance, ref TSink sink, out int stopCellX, out int stopCellY)
            where TSink : struct, IShellSegmentSink
        {
            stopCellX = stopCellY = -1;
            float remaining = distance;

            for (int i = 0; i <= MaxBouncesPerMove; i++)
            {
                bool hit = Raycast(map, pos, dir, remaining, out float t, out int nx, out int ny, out int cx, out int cy);
                float segLen = hit ? t : remaining;
                Vec2 end = pos + dir * segLen;

                float stopAt = sink.OnSegment(pos, end, bouncesLeft);
                if (stopAt >= 0f)
                {
                    pos = Vec2.Lerp(pos, end, SimMath.Clamp01(stopAt));
                    return ShellStop.Sink;
                }

                pos = end;
                remaining -= segLen;
                if (!hit) return ShellStop.None;

                stopCellX = cx;
                stopCellY = cy;
                if (map[cx, cy] == Tile.Crate) return ShellStop.Crate;
                if (bouncesLeft <= 0) return ShellStop.Expired;

                bouncesLeft--;
                dir = new Vec2(nx != 0 ? -dir.X : dir.X, ny != 0 ? -dir.Y : dir.Y);
                pos += new Vec2(nx, ny) * Nudge;
                sink.OnBounce(pos, cx, cy);
                stopCellX = stopCellY = -1;
                if (remaining <= 0f) return ShellStop.None;
            }

            return ShellStop.Stuck;
        }
    }
}
