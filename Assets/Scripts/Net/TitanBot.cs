using System.Collections;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// The computer giant for mage practice. It waits at its post while the mage drafts, then hunts:
    /// mostly the mage, sometimes whichever of the mage's units is in its face.
    /// It's beatable on purpose: it walks slower than the mage runs, pauses between moves,
    /// and aims at where the mage is, not where the mage is going.
    /// </summary>
    [RequireComponent(typeof(TitanController))]
    public class TitanBot : MonoBehaviour
    {
        [Tooltip("Pause after each move, in seconds. Lower is harder.")]
        public Vector2 restBetweenMoves = new Vector2(0.7f, 1.3f);
        [Tooltip("A unit this much closer than the mage gets smashed first.")]
        public float unitPreference = 0.6f;

        TitanController _titan;
        Vector3 _post;
        float _postYaw;
        int _move;

        void Start()
        {
            _titan = GetComponent<TitanController>();
            _post = transform.position;
            _postYaw = transform.eulerAngles.y;
            _titan.DemoActive = true;
            Hold();
            StartCoroutine(Run());
        }

        void Hold()
        {
            _titan.DemoGoal = transform.position;
            _titan.DemoFace = transform.position + transform.forward * 10f;
        }

        bool Fighting
        {
            get
            {
                NetGame game = NetGame.Instance;
                return game != null && game.Phase.Value == VersusPhase.Battle && _titan.Health > 0f;
            }
        }

        IEnumerator Run()
        {
            while (true)
            {
                if (!Fighting)
                {
                    // Back to its post between rounds, facing the gate.
                    _titan.DemoGoal = _post;
                    _titan.DemoFace = _post + Quaternion.Euler(0f, _postYaw, 0f) * Vector3.forward * 10f;
                    yield return null;
                    continue;
                }

                if (_titan.IsStunned)
                {
                    Hold();
                    yield return null;
                    continue;
                }

                Enemy unit = PickTarget(out MagePlayer mageTarget);
                bool isMage = mageTarget != null;
                if (unit == null && !isMage)
                {
                    yield return null;
                    continue;
                }

                // Close in until the target is under the working hand, or give up and rethink.
                bool ready = false;
                float started = Time.time;
                while (Valid(unit, mageTarget) && Fighting && !_titan.IsStunned && Time.time - started < 4f)
                {
                    Vector3 p = isMage ? mageTarget.transform.position : unit.BodyPosition;
                    p.y = 0f;
                    Vector3 from = transform.position;
                    from.y = 0f;
                    Vector3 dir = p - from;
                    dir = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
                    _titan.DemoFace = p;
                    _titan.DemoGoal = p - dir * _titan.handReach;

                    Vector3 reach = from + transform.forward * _titan.handReach;
                    if (Vector3.Distance(reach, p) < 1.8f)
                    {
                        ready = true;
                        break;
                    }

                    yield return null;
                }

                if (!ready || !Valid(unit, mageTarget) || !Fighting || _titan.IsStunned)
                    continue;

                Hold();
                yield return Act(isMage);
                yield return new WaitForSeconds(Random.Range(restBetweenMoves.x, restBetweenMoves.y));
            }
        }

        static bool Valid(Enemy unit, MagePlayer mage) =>
            mage != null ? mage.Alive.Value : unit != null && unit.IsAlive && !unit.IsHeld;

        /// <summary>The mage, unless one of its units is a lot closer. Returns the unit, or null with the mage set.</summary>
        Enemy PickTarget(out MagePlayer mageTarget)
        {
            mageTarget = null;
            MagePlayer mage = MagePlayer.Instance;
            bool mageUp = mage != null && mage.Alive.Value;
            float mageDist = mageUp ? Flat(mage.transform.position) : float.MaxValue;

            Enemy nearest = null;
            float best = float.MaxValue;
            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (!e.IsAlive || e.IsHeld)
                    continue;
                float d = Flat(e.BodyPosition);
                if (d < best)
                {
                    best = d;
                    nearest = e;
                }
            }

            if (nearest != null && (!mageUp || best < mageDist * unitPreference))
                return nearest;
            if (mageUp)
                mageTarget = mage;
            return null;
        }

        float Flat(Vector3 p)
        {
            Vector3 d = p - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        IEnumerator Act(bool isMage)
        {
            TitanHand hand = _titan.ActiveHand;
            if (hand == null)
                yield break;

            int move = _move++;
            if (isMage)
            {
                // The mage gets slams, and now and then a clap.
                if (move % 4 == 3 && _titan.leftHand != null && _titan.rightHand != null && _titan.leftHand.CanClap && _titan.rightHand.CanClap)
                {
                    Vector3 point = transform.position + transform.forward * _titan.handReach;
                    _titan.leftHand.StartClap(point, hand == _titan.leftHand);
                    _titan.rightHand.StartClap(point, hand == _titan.rightHand);
                }
                else
                {
                    hand.PressSmash();
                }

                yield return new WaitForSeconds(0.9f);
                yield break;
            }

            switch (move % 3)
            {
                case 0:
                    hand.PressSmash();
                    yield return new WaitForSeconds(0.9f);
                    break;

                case 1:
                    // Pick one up and throw it at the mage.
                    hand.PressGrab();
                    yield return new WaitForSeconds(0.8f);
                    if (hand.IsHolding)
                    {
                        MagePlayer mage = MagePlayer.Instance;
                        float until = Time.time + 1f;
                        while (Time.time < until)
                        {
                            if (mage != null)
                                _titan.DemoFace = mage.transform.position;
                            yield return null;
                        }

                        hand.PressGrab();
                    }

                    yield return new WaitForSeconds(0.6f);
                    break;

                case 2:
                    hand.PressFlick();
                    yield return new WaitForSeconds(1f);
                    break;
            }
        }
    }
}
