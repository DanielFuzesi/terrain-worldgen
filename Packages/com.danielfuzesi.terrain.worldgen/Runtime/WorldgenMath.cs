using System;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace DanielFuzesi.Terrain.Worldgen
{
    public static class WorldgenMath
    {
        public static float NormalizeRange(float2 range, float value)
        {
            return math.saturate((value - range.x) / (range.y - range.x)); // Normalize value to [0, 1]
        }

        // Scales a float to the range of -1 and 1
        public static float ScaleNoiseRange(float2 range, float value)
        {
            float midpoint = (range.x + range.y) * 0.5f;
            float extent = (range.y - range.x) * 0.5f;
            return (value - midpoint) / extent;
        }

        public static int GenerateRandomInt()
        {
            // Generate a random seed every single time
            var rng = new System.Random();
            var buffer = new byte[4];
            rng.NextBytes(buffer);
            var seed = BitConverter.ToInt32(buffer, 0);

            // Set initial seed for random number generator
            Random.InitState(seed);

            // Return random int
            return Mathf.Abs(Random.Range(int.MinValue, int.MaxValue));
        }
    }
}
