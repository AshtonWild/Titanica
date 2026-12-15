using System.Collections;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// The computer giant for mage practice. It waits at its post while the mage drafts, then hunts the mage's army.
    /// It uses whatever powers the goblin cards gave it, shakes werewolves off after a moment of panic,
    /// and fumbles while the mage's lightning has it blinded. Now and then it swats at a cloud that flies too low.
    /// It's beatable on purpose: it pauses between moves and aims at where things are, not where they're going.
    /// </summary>
    [RequireComponent(typeof(TitanController))]
    public class TitanBot : MonoBehaviour
    {
        [Tooltip("Pause after each move, in seconds. Lower is harder.")]
        public Vector2 restBetweenMoves = new Vector2(0.6f, 1.1f);

        TitanController _titan;
        TitanPowers _powers;
        Vector3 _post;
        float _postYaw;
        int _move;
        float _wolfPatience;

        void Start()
        {
            _titan = GetComponent<TitanController>();
            _powers = GetComponent<TitanPowers>();
            _post = transform.position;
            _postYaw = transform.eulerAngles.y;
            _titan.DemoActive = true;
            Hold();
            _wolfPatience = Random.Range(1.5f, 3f);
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

        bool Blinded => _titan.Blindness > 0.45f;

        void Update()
        {
            // Werewolves: a moment of flailing, then the keys get mashed (or it roars them off).
            if (Werewolf.Latched.Count == 0 || !_titan.IsAlive)
                return;
            if (Werewolf.LongestHold < _wolfPatience)
                return;
            _wolfPatience = Random.Range(1.5f, 3f);
            if (_powers != null && _powers.Has(GiantPower.Roar) && Random.value < 0.5f && _powers.Roar())
                return;
            Werewolf.ShakeOffAll(true);
        }

        IEnumerator Run()
        {
            while (true)
            {
                if (!Fighting)
                {
                    if (_powers != null)
                        _powers.SetRage(false);
                    // Back to its post between rounds, facing the gate.
                    _titan.DemoGoal = _post;
                    _titan.DemoFace = _post + Quaternion.Euler(0f, _postYaw, 0f) * Vector3.forward * 10f;
                    yield return null;
                    continue;
                }

                if (_titan.IsStunned || _titan.Airborne || Blinded)
                {
                    Hold();
                    yield return null;
                    continue;
                }

                Enemy unit = PickTarget(out int crowd);
                UseRage(crowd);
                if (unit == null)
                {
                    yield return SwatMage();
                    continue;
                }

                // Big crowd close by: roar first and pick them off while they shake.
                if (crowd >= 6 && _powers != null && _powers.Has(GiantPower.Roar) && Random.value < 0.35f && _powers.Roar())
                {
                    yield return new WaitForSeconds(0.8f);
                    continue;
                }

                float distance = Flat(unit.BodyPosition);
                if (distance > 16f && _powers != null && _powers.Has(GiantPower.Boulder) && Random.value < 0.5f)
                {
                    _titan.DemoFace = unit.BodyPosition;
                    yield return new WaitForSeconds(0.35f);
                    _powers.ThrowBoulder(unit.BodyPosition);
                    yield return new WaitForSeconds(Random.Range(restBetweenMoves.x, restBetweenMoves.y));
                    continue;
                }

                if (distance > 10f && distance < 22f && _powers != null && _powers.Has(GiantPower.Jump) && Random.value < 0.3f)
                {
                    _titan.DemoFace = unit.BodyPosition;
                    yield return new WaitForSeconds(0.4f);
                    _powers.Leap();
                    yield return new WaitForSeconds(1.6f);
                    continue;
                }

                // Close in until the target is under the working hand, or give up and rethink.
                bool ready = false;
                float started = Time.time;
                while (Valid(unit) && Fighting && !_titan.IsStunned && !Blinded && Time.time - started < 4f)
                {
                    Vector3 p = unit.BodyPosition;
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

                if (!ready || !Valid(unit) || !Fighting || _titan.IsStunned)
                    continue;

                Hold();
                yield return Act();
                yield return new WaitForSeconds(Random.Range(restBetweenMoves.x, restBetweenMoves.y));
            }
        }

        void UseRage(int crowd)
        {
            if (_powers == null || !_powers.Has(GiantPower.Rage))
                return;
            if (!_powers.Raging && (crowd >= 8 || _titan.Health01 < 0.45f))
                _powers.SetRage(true);
            else if (_powers.Raging && crowd <= 1 && _titan.Health01 >= 0.45f)
                _powers.SetRage(false);
        }

        /// <summary>No army left on the field: try to bat the mage's cloud if it's flying low enough.</summary>
        IEnumerator SwatMage()
        {
            MagePlayer mage = MagePlayer.Instance;
            if (mage == null)
            {
                yield return null;
                yield break;
            }

            Vector3 p = mage.transform.position;
            if (p.y - transform.position.y > 9f)
            {
                Hold();
                _titan.DemoFace = p;
                yield return null;
                yield break;
            }

            Vector3 flat = p - transform.position;
            flat.y = 0f;
            _titan.DemoFace = p;
            _titan.DemoGoal = p - (flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward) * _titan.handReach;
            if (flat.magnitude < _titan.handReach + 2f && _titan.ActiveHand != null)
            {
                _titan.ActiveHand.PressSmash();
                yield return new WaitForSeconds(1.2f);
            }

            yield return null;
        }

        static bool Valid(Enemy unit) => unit != null && unit.IsAlive && !unit.IsHeld;

        /// <summary>The nearest unit, and how many are within 20 m.</summary>
        Enemy PickTarget(out int crowd)
        {
            crowd = 0;
            Enemy nearest = null;
            float best = float.MaxValue;
            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (!e.IsAlive || e.IsHeld || e.peaceful)
                    continue;
                float d = Flat(e.BodyPosition);
                if (d < 20f)
                    crowd++;
                if (d < best)
                {
                    best = d;
                    nearest = e;
                }
            }

            return nearest;
        }

        float Flat(Vector3 p)
        {
            Vector3 d = p - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        IEnumerator Act()
        {
            TitanHand hand = _titan.ActiveHand;
            if (hand == null)
                yield break;

            switch (_move++ % 4)
            {
                case 0:
                case 3:
                    hand.PressSmash();
                    yield return new WaitForSeconds(0.7f);
                    break;

                case 1:
                    // Pick one up and throw it at the mage's cloud.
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
                    yield return new WaitForSeconds(0.8f);
                    break;
            }
        }
    }
}
