using System;
using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>One wave, edited as an asset. The manager strings these together.</summary>
    [CreateAssetMenu(fileName = "Wave", menuName = "Titanica/Wave")]
    public class WaveDefinition : ScriptableObject
    {
        [Tooltip("Shout under the wave number. Example: THEY'VE BROUGHT HORSES")]
        public string banner;

        public float spawnInterval = 0.4f;

        [Tooltip("The earth golem boss rises out of the ground for this wave (solo).")]
        public bool earthGolem;
        public List<SpawnGroup> groups = new List<SpawnGroup>();

        [Serializable]
        public class SpawnGroup
        {
            public Enemy prefab;
            public int count = 6;

            [Tooltip("Spawn this group in a clump instead of scattered around the field.")]
            public bool cluster;
        }
    }
}
