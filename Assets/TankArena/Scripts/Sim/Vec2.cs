using System;

namespace TankArena.Sim
{
    /// <summary>
    /// Small 2D vector for the simulation. The simulation has no UnityEngine reference, so it can
    /// run headless (tests, fast-forward, AI look-ahead) and the view layer converts at the edge.
    /// </summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly float X;
        public readonly float Y;

        public Vec2(float x, float y) { X = x; Y = y; }

        public static readonly Vec2 Zero = new Vec2(0f, 0f);
        public static readonly Vec2 Right = new Vec2(1f, 0f);
        public static readonly Vec2 Up = new Vec2(0f, 1f);

        public float LengthSq => X * X + Y * Y;
        public float Length => MathF.Sqrt(X * X + Y * Y);

        public Vec2 Normalized
        {
            get
            {
                float len = Length;
                return len > 1e-6f ? new Vec2(X / len, Y / len) : Zero;
            }
        }

        /// <summary>Angle in radians, counter-clockwise from +X.</summary>
        public float Angle => MathF.Atan2(Y, X);

        /// <summary>Rotated 90 degrees counter-clockwise.</summary>
        public Vec2 Perp => new Vec2(-Y, X);

        public static Vec2 FromAngle(float radians) => new Vec2(MathF.Cos(radians), MathF.Sin(radians));

        public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        public static float Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static float DistanceSq(Vec2 a, Vec2 b) => (a - b).LengthSq;
        public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => new Vec2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

        /// <summary>Clamps the length to at most <paramref name="max"/>.</summary>
        public Vec2 ClampLength(float max)
        {
            float sq = LengthSq;
            if (sq <= max * max) return this;
            float len = MathF.Sqrt(sq);
            return new Vec2(X / len * max, Y / len * max);
        }

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator *(float s, Vec2 a) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator /(Vec2 a, float s) => new Vec2(a.X / s, a.Y / s);

        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public override string ToString() => $"({X:0.###}, {Y:0.###})";
    }

    public static class SimMath
    {
        public const float Pi = MathF.PI;
        public const float TwoPi = MathF.PI * 2f;

        /// <summary>Wraps an angle to (-pi, pi].</summary>
        public static float WrapAngle(float a)
        {
            a %= TwoPi;
            if (a > Pi) a -= TwoPi;
            else if (a <= -Pi) a += TwoPi;
            return a;
        }

        /// <summary>Turns <paramref name="from"/> toward <paramref name="to"/> by at most <paramref name="maxStep"/> radians.</summary>
        public static float RotateTowards(float from, float to, float maxStep)
        {
            float delta = WrapAngle(to - from);
            if (MathF.Abs(delta) <= maxStep) return WrapAngle(to);
            return WrapAngle(from + MathF.Sign(delta) * maxStep);
        }

        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);

        /// <summary>
        /// Earliest t in [0, 1] at which the segment a→b enters a circle, or -1 if it never does.
        /// Returns 0 if a already lies inside the circle.
        /// </summary>
        public static float SegmentCircle(Vec2 a, Vec2 b, Vec2 center, float radius)
        {
            Vec2 d = b - a;
            Vec2 f = a - center;
            float c = f.LengthSq - radius * radius;
            if (c <= 0f) return 0f;
            float aa = d.LengthSq;
            if (aa < 1e-12f) return -1f;
            float bb = 2f * Vec2.Dot(f, d);
            float disc = bb * bb - 4f * aa * c;
            if (disc < 0f) return -1f;
            float t = (-bb - MathF.Sqrt(disc)) / (2f * aa);
            return t >= 0f && t <= 1f ? t : -1f;
        }

        /// <summary>Squared distance from point p to segment a→b.</summary>
        public static float PointSegmentDistanceSq(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a;
            float len = ab.LengthSq;
            float t = len > 1e-12f ? Clamp01(Vec2.Dot(p - a, ab) / len) : 0f;
            return Vec2.DistanceSq(p, a + ab * t);
        }
    }
}
