using System;
using TankArena.Sim;
using UnityEngine;

namespace TankArena.Game
{
    /// <summary>Every sprite the game draws, in one asset. Filled by the editor setup script.</summary>
    [CreateAssetMenu(fileName = "GameArt", menuName = "Tank Arena/Game Art")]
    public sealed class GameArt : ScriptableObject
    {
        [Header("Arena")]
        public Sprite[] Floor;
        public Sprite Wall;
        public Sprite Crate;

        [Header("Teams (0 = blue, 1 = red)")]
        public TeamArt[] Teams;
        public Sprite WreckBody;

        [Header("Effects")]
        public Sprite[] Explosion;
        public Sprite[] Smoke;
        public Sprite MuzzleFlash;
        public Sprite Tracks;
        /// <summary>Draws a sprite's shape in flat colour (hit flash). Kept as an asset so the shader ships in the build.</summary>
        public Material FlashMaterial;
        /// <summary>Plain vertex-coloured material for the Dev View's lines.</summary>
        public Material LineMaterial;

        public TeamArt Team(int team) => Teams[Mathf.Clamp(team, 0, Teams.Length - 1)];
    }

    [Serializable]
    public sealed class TeamArt
    {
        public string Name;
        public Color Color = Color.white;
        public Sprite Body;
        public Sprite Barrel;
        public Sprite Bullet;
    }

    /// <summary>Conversions between the simulation's types and Unity's.</summary>
    public static class SimUnity
    {
        public static Vector3 ToV3(this Vec2 v, float z = 0f) => new Vector3(v.X, v.Y, z);
        public static Vector2 ToV2(this Vec2 v) => new Vector2(v.X, v.Y);
        public static Vec2 ToVec2(this Vector2 v) => new Vec2(v.x, v.y);
        public static Vec2 ToVec2(this Vector3 v) => new Vec2(v.x, v.y);

        /// <summary>Kenney's sprites point up (+Y); the simulation's angle 0 points right (+X).</summary>
        public static Quaternion SpriteRotation(float simAngle) =>
            Quaternion.Euler(0f, 0f, simAngle * Mathf.Rad2Deg - 90f);

        public static Quaternion SpriteRotation(float prev, float cur, float alpha) =>
            Quaternion.Euler(0f, 0f, Mathf.LerpAngle(prev * Mathf.Rad2Deg, cur * Mathf.Rad2Deg, alpha) - 90f);
    }

    /// <summary>Draw order, back to front.</summary>
    public static class Layers
    {
        public const int Floor = -100;
        public const int Decal = -50;
        public const int Wreck = -10;
        public const int Block = 0;
        public const int TankRing = 5;
        public const int TankBody = 10;
        public const int TankBarrel = 11;
        public const int Shell = 20;
        public const int Effect = 30;
        public const int Overlay = 40;
        public const int DevView = 50;
    }
}
