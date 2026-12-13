using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// The physical body leaves the enemy's hierarchy at spawn so the nav agent cannot teleport it.
    /// This tag on the body's root points back at the enemy, so a collider still finds who it belongs to.
    /// </summary>
    public class RagdollOwner : MonoBehaviour
    {
        public Enemy Owner;
    }
}
