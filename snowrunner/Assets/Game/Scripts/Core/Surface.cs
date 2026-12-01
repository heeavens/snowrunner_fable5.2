using UnityEngine;

namespace Offroad
{
    public enum SurfaceType { Asphalt, Gravel, Dirt, Grass, Mud, Rock, Snow, Ice, Wood, Concrete }

    public enum TyreType { Highway, AllTerrain, Offroad, Mud, Chains }

    public enum SoftType : byte { None = 0, Mud = 1, Snow = 2 }

    /// <summary>Grip and soil-interaction tables. Rows are surfaces, columns are tyres.</summary>
    public static class TyreModel
    {
        static readonly float[,] grip =
        {
            //  Hwy    AT     OR     Mud    Chains
            { 1.05f, 0.98f, 0.90f, 0.80f, 0.70f }, // Asphalt
            { 0.76f, 0.86f, 0.90f, 0.86f, 0.84f }, // Gravel
            { 0.66f, 0.80f, 0.86f, 0.88f, 0.82f }, // Dirt
            { 0.52f, 0.66f, 0.74f, 0.80f, 0.74f }, // Grass
            { 0.26f, 0.42f, 0.58f, 0.76f, 0.70f }, // Mud
            { 0.84f, 0.86f, 0.86f, 0.80f, 0.72f }, // Rock
            { 0.26f, 0.42f, 0.52f, 0.50f, 0.84f }, // Snow
            { 0.09f, 0.13f, 0.16f, 0.16f, 0.62f }, // Ice
            { 0.86f, 0.85f, 0.82f, 0.78f, 0.70f }, // Wood
            { 1.00f, 0.95f, 0.88f, 0.80f, 0.72f }, // Concrete
        };

        // How aggressively a spinning tyre digs into soft ground.
        static readonly float[] dig = { 1.45f, 1.05f, 0.85f, 0.6f, 0.75f };
        // Fraction of grip kept once the tyre is sunk to its rim.
        static readonly float[] sunkGripKeep = { 0.3f, 0.48f, 0.62f, 0.86f, 0.8f };
        static readonly float[] rolling = { 0.010f, 0.013f, 0.016f, 0.020f, 0.022f };

        public static float Grip(SurfaceType s, TyreType t) => grip[(int)s, (int)t];
        public static float Dig(TyreType t) => dig[(int)t];
        public static float SunkGripKeep(TyreType t) => sunkGripKeep[(int)t];
        public static float Rolling(TyreType t) => rolling[(int)t];

        public static string Name(TyreType t)
        {
            switch (t)
            {
                case TyreType.Highway: return "Дорожные";
                case TyreType.AllTerrain: return "Универсальные";
                case TyreType.Offroad: return "Внедорожные";
                case TyreType.Mud: return "Грязевые";
                default: return "Цепи";
            }
        }

        public static string Description(TyreType t)
        {
            switch (t)
            {
                case TyreType.Highway: return "Лучшее сцепление на асфальте. В грязи бесполезны.";
                case TyreType.AllTerrain: return "Компромисс между трассой и грунтом.";
                case TyreType.Offroad: return "Уверенно держат грунт, гравий и неглубокую грязь.";
                case TyreType.Mud: return "Крупный протектор самоочищается. Лучший выбор для топи.";
                default: return "Максимальное сцепление на снегу и льду.";
            }
        }

        /// <summary>Gameplay rating 0..1 used by the garage stat bars.</summary>
        public static float Rating(TyreType t, SurfaceType s) => Mathf.Clamp01(Grip(s, t) / 1.05f);
    }

    public static class SoftSoil
    {
        // Bearing capacity (Pa) of the untouched surface and how fast it stiffens as it compacts.
        public static float BearingBase(SoftType t) => t == SoftType.Snow ? 22000f : 30000f;
        public static float BearingCompaction(SoftType t) => t == SoftType.Snow ? 420000f : 240000f;
        public static float SinkRate(SoftType t) => t == SoftType.Snow ? 0.7f : 0.42f;
        // metres dug per second per m/s of tyre slip (slip is capped at 8 m/s)
        public static float DigRate(SoftType t) => t == SoftType.Snow ? 0.004f : 0.0065f;
        public static float Viscosity(SoftType t) => t == SoftType.Snow ? 1800f : 4600f;
        public static SurfaceType Surface(SoftType t) => t == SoftType.Snow ? SurfaceType.Snow : SurfaceType.Mud;
    }
}
