using System;

namespace TankArena.Sim
{
    /// <summary>
    /// Answers "if this shell flies along this path, which tank does it hit first?", assuming every
    /// tank keeps its current velocity. Shell and tank are treated as moving points, and each
    /// straight piece of the path is solved for closest approach, so the answer accounts for
    /// targets driving across the line of fire, not just where they are now.
    /// </summary>
    public static class ShotEval
    {
        /// <param name="enemySlack">Extra hit radius granted against enemies (the shooter's tolerance).</param>
        /// <param name="friendMargin">Extra radius kept clear of teammates and the shooter.</param>
        /// <param name="ignoreTank">A tank to leave out, e.g. to ask "and if it dodges, where does the shell go?"</param>
        /// <returns>The first tank hit, or -1.</returns>
        public static int FirstHit(World world, ShotPath path, int shooterId, float enemySlack, float friendMargin,
            out float timeToHit, out float pathDistance, int ignoreTank = -1)
        {
            MatchRules rules = world.Rules;
            float speed = MathF.Max(0.1f, rules.ShellSpeed);
            float baseR = rules.TankRadius + rules.ShellRadius;
            int shooterTeam = world.Tanks[shooterId].Team;
            int best = -1;
            timeToHit = float.MaxValue;
            pathDistance = 0f;

            float travelled = 0f;
            for (int seg = 1; seg < path.Count; seg++)
            {
                Vec2 a = path.Points[seg - 1], b = path.Points[seg];
                Vec2 d = b - a;
                float len = d.Length;
                if (len < 1e-5f) continue;
                Vec2 dir = d / len;
                float t0 = travelled / speed;
                float duration = len / speed;

                foreach (Tank t in world.Tanks)
                {
                    if (!t.Alive || t.Id == ignoreTank) continue;
                    bool friend = t.Team == shooterTeam;
                    if (friend && !rules.FriendlyFire) continue;
                    float r = baseR + (friend ? friendMargin : enemySlack);

                    // Relative position over the segment: shell(τ) - tank(t0 + τ).
                    Vec2 tankAtStart = t.Pos + t.Velocity * t0;
                    Vec2 r0 = a - tankAtStart;
                    Vec2 w = dir * speed - t.Velocity;
                    float wSq = w.LengthSq;
                    float tau = wSq > 1e-8f ? SimMath.Clamp(-Vec2.Dot(r0, w) / wSq, 0f, duration) : 0f;
                    Vec2 closest = r0 + w * tau;
                    if (closest.LengthSq > r * r) continue;

                    // Back up to where the circle is first entered.
                    float hitTau = EntryTime(r0, w, r, tau);
                    float hitDistance = travelled + hitTau * speed;
                    // Matches Shell.CanHitOwner: the shooter is only at risk after the first bounce.
                    if (t.Id == shooterId && seg < 2) continue;

                    float time = t0 + hitTau;
                    if (time < timeToHit)
                    {
                        timeToHit = time;
                        best = t.Id;
                        pathDistance = hitDistance;
                    }
                }

                if (best >= 0) return best;   // nothing later on the path can come first
                travelled += len;
            }
            return best;
        }

        private static float EntryTime(Vec2 r0, Vec2 w, float r, float fallback)
        {
            float a = w.LengthSq;
            if (a < 1e-8f) return 0f;
            float b = 2f * Vec2.Dot(r0, w);
            float c = r0.LengthSq - r * r;
            if (c <= 0f) return 0f;
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return fallback;
            float t = (-b - MathF.Sqrt(disc)) / (2f * a);
            return t >= 0f ? t : fallback;
        }
    }
}
