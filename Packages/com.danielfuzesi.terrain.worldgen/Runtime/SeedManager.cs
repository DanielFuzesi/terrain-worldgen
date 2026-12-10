using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen
{
    [DefaultExecutionOrder(-3)]
    public class SeedManager : MonoBehaviour
    {
        public static SeedManager Instance { get; private set; }

        // Global noise seeeds
        public int TemperatureSeed { get; private set; }
        public int HumiditySeed { get; private set; }
        public int ElevationSeed { get; private set; }
        public int WarpSeed { get; private set; }

        // One seed for every landform and the erosion; the shader steps it per landform.
        public int LandformSeed { get; private set; }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                if (transform.parent == null) DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            TemperatureSeed = WorldgenMath.GenerateRandomInt();
            HumiditySeed = WorldgenMath.GenerateRandomInt();
            ElevationSeed = WorldgenMath.GenerateRandomInt();
            WarpSeed = WorldgenMath.GenerateRandomInt();

            LandformSeed = WorldgenMath.GenerateRandomInt();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
