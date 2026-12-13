using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

namespace Titanica
{
    /// <summary>
    /// The living title screen. While the menu is up, the giant takes on a tiger and a squad of minions on its own,
    /// filmed by a slow cinematic camera. When a game is picked, the stage is cleared and the giant goes back to the start line.
    /// </summary>
    public class TitleScene : MonoBehaviour
    {
        public Enemy tigerPrefab;
        public Enemy minionPrefab;
        public int minions = 5;
        [Tooltip("How far in front of the giant each new squad appears.")]
        public float stageDistance = 24f;

        TitanController _titan;
        GiantBody _body;
        Camera _main;
        Camera _cam;
        Canvas _hud;
        Vector3 _startPos;
        float _startYaw;
        readonly List<Enemy> _cast = new List<Enemy>();
        int _move;
        bool _running;

        Vector3 _focus;
        int _shot;
        float _shotStarted;
        float _shotLength = 8f;

        IEnumerator Start()
        {
            // Let the scene finish waking (the titan picks its hands in Start).
            yield return null;
            if (!GameMode.InMenu)
                yield break;

            _titan = TitanController.Instance;
            if (_titan == null)
                yield break;

            _body = _titan.GetComponent<GiantBody>();
            _startPos = _titan.transform.position;
            _startYaw = _titan.transform.eulerAngles.y;
            _focus = _startPos + _titan.transform.forward * 10f + Vector3.up * 4f;

            if (_body != null)
                _body.ShowFromOutside();
            var hud = FindAnyObjectByType<BattleHud>();
            _hud = hud != null ? hud.GetComponentInParent<Canvas>() : null;
            if (_hud != null)
                _hud.enabled = false;

            MakeCamera();
            _titan.DemoActive = true;
            _titan.DemoGoal = _startPos;
            _titan.DemoFace = _startPos + _titan.transform.forward * 10f;
            _running = true;
            GameMode.Changed += OnModeChanged;
            StartCoroutine(Director());
        }

        void OnDestroy()
        {
            GameMode.Changed -= OnModeChanged;
        }

        void MakeCamera()
        {
            _main = Camera.main;
            var go = new GameObject("TitleCamera");
            _cam = go.AddComponent<Camera>();
            if (_main != null)
            {
                _cam.CopyFrom(_main);
                _main.enabled = false;
                var from = _main.GetUniversalAdditionalCameraData();
                var to = _cam.GetUniversalAdditionalCameraData();
                to.renderPostProcessing = from.renderPostProcessing;
                to.antialiasing = from.antialiasing;
                to.renderShadows = true;
            }

            _cam.fieldOfView = 42f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 1500f;
            PlaceCamera(1f);
        }

        void OnModeChanged(PlayMode mode)
        {
            if (mode != PlayMode.Menu)
                StopShow();
        }

        /// <summary>Clears the stage and hands the giant and the screen back to the game.</summary>
        void StopShow()
        {
            if (!_running)
                return;
            _running = false;
            StopAllCoroutines();

            foreach (Enemy e in _cast)
                Remove(e);
            _cast.Clear();

            // Anything still in a hand is dropped with the rest of the cast.
            _titan.ResetTo(_startPos, _startYaw);
            if (_body != null && !GameMode.IsMage)
                _body.ShowFromInside();
            if (_hud != null)
                _hud.enabled = true;
            if (_main != null)
                _main.enabled = true;
            if (_cam != null)
                Destroy(_cam.gameObject);
        }

        static void Remove(Enemy e)
        {
            if (e == null)
                return;
            if (e.placeholders != null)
                Destroy(e.placeholders.gameObject);
            Destroy(e.gameObject);
        }

        // ---------- The fight ----------

        void SpawnSquad()
        {
            for (int i = _cast.Count - 1; i >= 0; i--)
            {
                if (_cast[i] == null || !_cast[i].IsAlive)
                {
                    // Corpses fade on their own. Just forget them.
                    _cast.RemoveAt(i);
                }
            }

            Vector3 forward = _titan.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 center = _titan.transform.position + forward * stageDistance;
            Quaternion facing = Quaternion.LookRotation(-forward);

            if (tigerPrefab != null)
                Spawn(tigerPrefab, center + forward * 3f, facing);
            for (int i = 0; i < minions && minionPrefab != null; i++)
            {
                float side = (i - (minions - 1) * 0.5f) * 2.4f;
                Spawn(minionPrefab, center + right * side + forward * Random.Range(-1.5f, 1.5f), facing);
            }
        }

        void Spawn(Enemy prefab, Vector3 pos, Quaternion rot)
        {
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas))
                pos = hit.position;
            Enemy e = Instantiate(prefab, pos, rot);
            // The tiger joins the charge instead of wandering off.
            e.peaceful = false;
            _cast.Add(e);
        }

        int AliveCount()
        {
            int n = 0;
            foreach (Enemy e in _cast)
            {
                if (e != null && e.IsAlive)
                    n++;
            }

            return n;
        }

        Enemy NextTarget()
        {
            Enemy best = null;
            float bestScore = float.MaxValue;
            Vector3 at = _titan.transform.position;
            foreach (Enemy e in _cast)
            {
                if (e == null || !e.IsAlive || e.IsHeld)
                    continue;
                float d = Vector3.Distance(e.BodyPosition, at);
                // Leave the tiger for last: it's the finale.
                if (e.gore != Enemy.GoreKind.Bones && AliveCount() > 1)
                    d += 30f;
                if (d < bestScore)
                {
                    bestScore = d;
                    best = e;
                }
            }

            return best;
        }

        IEnumerator Director()
        {
            yield return new WaitForSeconds(0.5f);
            while (_running)
            {
                if (AliveCount() == 0)
                {
                    _titan.DemoGoal = _titan.transform.position;
                    yield return new WaitForSeconds(_cast.Count == 0 ? 0.2f : 2.2f);
                    SpawnSquad();
                    // Give them a moment to start their march.
                    yield return new WaitForSeconds(1.2f);
                    continue;
                }

                Enemy target = NextTarget();
                if (target == null)
                {
                    yield return null;
                    continue;
                }

                // Close in until the target sits under the active hand.
                float started = Time.time;
                bool ready = false;
                while (target != null && target.IsAlive && Time.time - started < 7f)
                {
                    Vector3 p = target.BodyPosition;
                    p.y = 0f;
                    Vector3 from = _titan.transform.position;
                    from.y = 0f;
                    Vector3 dir = (p - from).normalized;
                    _titan.DemoFace = p;
                    _titan.DemoGoal = p - dir * _titan.handReach;

                    Vector3 reach = from + _titan.transform.forward * _titan.handReach;
                    if (Vector3.Distance(reach, p) < 1.6f)
                    {
                        ready = true;
                        break;
                    }

                    yield return null;
                }

                if (!ready || target == null || !target.IsAlive)
                    continue;

                yield return Act();
            }
        }

        /// <summary>One move from the giant's repertoire, in rotation, so the show never repeats the same beat twice in a row.</summary>
        IEnumerator Act()
        {
            TitanHand hand = _titan.ActiveHand;
            if (hand == null)
                yield break;

            switch (_move++ % 6)
            {
                case 0:
                case 3:
                    hand.PressSmash();
                    yield return new WaitForSeconds(1.1f);
                    break;

                case 1:
                    hand.PressGrab();
                    yield return new WaitForSeconds(0.9f);
                    if (hand.IsHolding)
                    {
                        yield return new WaitForSeconds(0.9f);
                        hand.PressGrab();
                    }

                    yield return new WaitForSeconds(1f);
                    break;

                case 2:
                    TitanHand left = _titan.leftHand;
                    TitanHand right = _titan.rightHand;
                    if (left != null && right != null && left.CanClap && right.CanClap)
                    {
                        Vector3 point = _titan.transform.position + _titan.transform.forward * _titan.handReach;
                        left.StartClap(point, hand == left);
                        right.StartClap(point, hand == right);
                    }

                    yield return new WaitForSeconds(1.1f);
                    break;

                case 4:
                    hand.PressGrab();
                    yield return new WaitForSeconds(0.9f);
                    if (hand.IsHolding)
                    {
                        yield return new WaitForSeconds(0.6f);
                        hand.PressPoke();
                    }

                    yield return new WaitForSeconds(1.6f);
                    break;

                case 5:
                    hand.PressFlick();
                    yield return new WaitForSeconds(1.2f);
                    break;
            }
        }

        // ---------- The camera ----------

        void LateUpdate()
        {
            if (!_running || _cam == null)
                return;
            PlaceCamera(Time.deltaTime);
        }

        /// <summary>
        /// Three slow shots that cut every eight seconds: low and wide from the side, up from the squad's feet,
        /// and a high establishing view. No roll and no fast moves: the menu should be easy to look at.
        /// </summary>
        void PlaceCamera(float dt)
        {
            Vector3 titan = _titan.transform.position;
            Vector3 squad = titan + _titan.transform.forward * 12f;
            int counted = 0;
            Vector3 sum = Vector3.zero;
            foreach (Enemy e in _cast)
            {
                if (e == null || !e.IsAlive)
                    continue;
                sum += e.BodyPosition;
                counted++;
            }

            if (counted > 0)
                squad = sum / counted;
            Vector3 want = Vector3.Lerp(titan, squad, 0.45f) + Vector3.up * 3.5f;
            _focus = Vector3.Lerp(_focus, want, 1f - Mathf.Exp(-1.2f * dt));

            if (Time.time - _shotStarted > _shotLength)
            {
                _shot = (_shot + 1) % 3;
                _shotStarted = Time.time;
            }

            float t = Time.time - _shotStarted;
            Vector3 toSquad = squad - titan;
            toSquad.y = 0f;
            if (toSquad.sqrMagnitude < 0.01f)
                toSquad = _titan.transform.forward;
            toSquad.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, toSquad);

            Vector3 pos;
            Vector3 look;
            switch (_shot)
            {
                case 0:
                    // Low and wide from the side, drifting slowly round.
                    Quaternion orbit = Quaternion.AngleAxis(-25f + t * 3f, Vector3.up);
                    pos = _focus + orbit * (side * 24f) + Vector3.up * 1.5f;
                    look = _focus + Vector3.up * 1f;
                    break;
                case 1:
                    // Behind the squad, looking up at the giant.
                    pos = squad + toSquad * (9f + t * 0.25f) + side * 3f + Vector3.up * 1.6f;
                    look = titan + Vector3.up * 6f;
                    break;
                default:
                    // High establishing shot, rising a touch.
                    pos = _focus - toSquad * 10f + side * -22f + Vector3.up * (10f + t * 0.3f);
                    look = _focus;
                    break;
            }

            pos.y = Mathf.Max(pos.y, Terrain(pos) + 1.2f);
            _cam.transform.position = pos;
            // Turned a little left of the subject, so the fight sits in the right half, clear of the menu.
            _cam.transform.rotation = Quaternion.AngleAxis(-16f, Vector3.up) * Quaternion.LookRotation(look - pos);
        }

        static float Terrain(Vector3 p)
        {
            // Only the ground and low rocks count. Trees, units and the giant should not shove the camera into the sky.
            if (Physics.Raycast(p + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y < 4f)
                return hit.point.y;
            return 0f;
        }
    }
}
