using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// Rides on each bone of a thrown or flicked body for a few seconds. Anything alive it slams into
    /// is knocked flat, or killed outright if it came in fast enough. Bowling, with people.
    /// </summary>
    public class ThrownBody : MonoBehaviour
    {
        public Enemy Owner;
        public float Until;

        const float KnockSpeed = 5f;
        const float KillSpeed = 13f;

        void OnCollisionEnter(Collision collision)
        {
            if (Time.time > Until)
            {
                Destroy(this);
                return;
            }

            Enemy other = Enemy.FromCollider(collision.collider);
            if (other == null || other == Owner || !other.IsAlive || other.IsHeld)
                return;

            float speed = collision.relativeVelocity.magnitude;
            if (speed < KnockSpeed)
                return;

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : other.BodyPosition;
            if (speed >= KillSpeed)
                other.Smash(point, 9f, 3f, 0.7f);
            else
                other.Knock(point, speed * 0.6f, 4f, 0.9f, 1.8f);

            CombatEvents.RaiseBowled(Owner, other);
        }
    }
}
