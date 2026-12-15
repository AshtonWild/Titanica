using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// Eye of the titan. Parent this to the body. Pitch comes from the titan.
    /// The walk used to snap the view sideways and roll it on every step, which made people sick.
    /// Now it is a small, smooth vertical bob with no roll, and impacts nudge position more than angle.
    /// </summary>
    public class BattleCamera : MonoBehaviour
    {
        public TitanController titan;
        public float eyeHeight = 7.05f;
        public float eyeForward = 0.55f;

        [Tooltip("0 turns the walking bob off completely.")]
        [Range(0f, 1f)]
        public float bobAmount = 0.35f;
        [Range(0f, 1f)]
        public float shakeAmount = 0.6f;

        Vector3 _shake;
        float _cinema;
        float _cinemaEnds;

        /// <summary>0 in the titan's eyes, 1 out in front of him for a cinematic.</summary>
        public float Cinema => _cinema;
        float _shakePitch;
        float _phase;
        float _move;

        void LateUpdate()
        {
            float speed = titan != null && titan.IsAlive ? titan.PlanarSpeed : 0f;
            float top = titan != null ? Mathf.Max(1f, titan.moveSpeed) : 7f;
            float dt = Time.deltaTime;

            // Ease in and out of the bob so starting and stopping never jolts.
            _move = Mathf.MoveTowards(_move, Mathf.Clamp01(speed / top), dt * 2.5f);
            _phase += dt * Mathf.PI * 2f / 1.05f * _move;

            // Two footfalls per cycle, matching GiantBody. A rounded dip, not a kick.
            float dip = (1f - Mathf.Abs(Mathf.Cos(_phase))) * 0.14f * _move * bobAmount;
            float pitchBob = Mathf.Sin(_phase * 2f) * 0.5f * _move * bobAmount;

            float settle = 1f - Mathf.Exp(-10f * dt);
            _shake = Vector3.Lerp(_shake, Vector3.zero, settle);
            _shakePitch = Mathf.Lerp(_shakePitch, 0f, settle);

            float pitch = titan != null ? titan.pitch : 18f;
            if (GiantArms.Instance != null)
                pitch += GiantArms.Instance.CameraTilt;
            transform.localRotation = Quaternion.Euler(pitch + pitchBob + _shakePitch, 0f, 0f);
            Vector3 lean = GiantArms.Instance != null ? GiantArms.Instance.CameraLean : Vector3.zero;
            transform.localPosition = new Vector3(0f, eyeHeight - dip, eyeForward) + lean + _shake;

            // The roar: glide out in front of the titan, a little to the side, looking up at his face.
            // Slow eases at both ends and no roll, so it never lurches.
            _cinema = Mathf.MoveTowards(_cinema, Time.time < _cinemaEnds ? 1f : 0f, dt / 0.7f);
            if (_cinema > 0f && titan != null)
            {
                float w = _cinema * _cinema * (3f - 2f * _cinema);
                Transform body = titan.transform;
                Vector3 face = body.position + Vector3.up * 7.6f;
                Vector3 spot = body.position + body.rotation * new Vector3(4.5f, 6.6f, 11.5f);
                Quaternion look = Quaternion.LookRotation(face - spot, Vector3.up);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, spot, w),
                    Quaternion.Slerp(transform.rotation, look, w));
            }
        }

        /// <summary>Show the titan from outside for this many seconds, then glide back behind his eyes.</summary>
        public void Cinematic(float seconds)
        {
            _cinemaEnds = Time.time + seconds;
        }

        public void Shake(float amount)
        {
            amount *= shakeAmount;
            Vector3 jolt = Random.insideUnitSphere * amount * 0.6f;
            jolt.y = -Mathf.Abs(jolt.y) - amount * 0.25f;
            _shake += jolt;
            _shakePitch += amount * 1.6f;
        }
    }
}
