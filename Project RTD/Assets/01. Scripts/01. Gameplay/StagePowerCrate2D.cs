using UnityEngine;

namespace ProjectRTD.Gameplay
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody2D))]
    public sealed class StagePowerCrate2D : MonoBehaviour
    {
        private Rigidbody2D body;
        private StageRuntime stage;
        private PlayerPartLoadout loadout;
        private Vector2 startPosition;

        // One above the stage gimmicks (entrance door, plates, press door: 4) and below the player (10+), so a
        // pushed crate never slips behind the door art it slides over. Same order = undefined draw order.
        public const int SortingOrder = 5;

        private void Start()
        {
            body = GetComponent<Rigidbody2D>();
            startPosition = body.position;
            // Scenes baked before this keep the old order on the crate art; lift it at runtime too.
            foreach (var view in GetComponentsInChildren<SpriteRenderer>(true))
                if (view.enabled && view.sortingOrder < SortingOrder) view.sortingOrder = SortingOrder;
            stage = StageRuntime.Instance;
            if (!stage || !stage.Player || !stage.Player.TryGetComponent(out loadout)) return;
            stage.ResetMechanics += ResetCrate;
            loadout.Changed += Apply;
            Apply(loadout.Current);
        }

        private void Apply(PlayerPartBuild build)
        {
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            stuck = build == null || build.Power < 3;
            if (stuck) body.constraints |= RigidbodyConstraints2D.FreezePositionX;
        }

        // ---- "too weak" feedback: a crate the player leans on but cannot move shudders in place ----
        // Only the art (child objects) shakes; the body and its collider stay put so physics is unaffected.
        private const float ShakeAmplitude = 0.045f, ShakeTilt = 1.6f, ShakeFade = 0.18f;
        private bool stuck;
        private float pushedUntil, shake;
        private Transform[] art;
        private Vector3[] artRest;
        private Quaternion[] artTilt;

        private void OnCollisionStay2D(Collision2D collision)
        {
            if (!stuck || !collision.collider.CompareTag("Player")) return;
            var input = collision.collider.GetComponentInParent<PlayerInputReader>();
            if (!input) return;
            var self = GetComponent<Collider2D>();
            // Leaning on a side, not standing on top: the player's feet are below the crate's top edge.
            if (self && collision.collider.bounds.min.y > self.bounds.max.y - 0.1f) return;
            float toward = Mathf.Sign(body.position.x - collision.collider.bounds.center.x);
            if (input.Move.x * toward > 0.3f) pushedUntil = Time.time + 0.08f;
        }

        private void LateUpdate()
        {
            bool pushing = stuck && Time.time < pushedUntil;
            if (!pushing && shake <= 0f) return;
            if (art == null)
            {
                // The crate art is dressed onto child objects at runtime, so look it up when first needed.
                var views = GetComponentsInChildren<SpriteRenderer>();
                var list = new System.Collections.Generic.List<Transform>();
                foreach (var view in views) if (view.enabled && view.transform != transform) list.Add(view.transform);
                if (list.Count == 0) { shake = 0f; return; }
                art = list.ToArray();
                artRest = new Vector3[art.Length];
                artTilt = new Quaternion[art.Length];
                for (int i = 0; i < art.Length; i++) { artRest[i] = art[i].localPosition; artTilt[i] = art[i].localRotation; }
            }
            shake = Mathf.MoveTowards(shake, pushing ? 1f : 0f, Time.deltaTime / ShakeFade);
            float t = Time.time;
            // Offsets are in world units; convert through the parent scale so a scaled crate shakes the same amount.
            float sx = Mathf.Abs(transform.lossyScale.x) > 0.0001f ? 1f / transform.lossyScale.x : 1f;
            float dx = Mathf.Sin(t * 70f) * ShakeAmplitude * shake * sx;
            float tilt = Mathf.Sin(t * 53f + 1.3f) * ShakeTilt * shake;
            for (int i = 0; i < art.Length; i++)
            {
                if (!art[i]) continue;
                art[i].localPosition = artRest[i] + new Vector3(dx, 0f, 0f);
                art[i].localRotation = artTilt[i] * Quaternion.Euler(0f, 0f, tilt);
            }
        }

        private void ResetCrate()
        {
            transform.position = startPosition;
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        private void OnDestroy()
        {
            if (stage) stage.ResetMechanics -= ResetCrate;
            if (loadout) loadout.Changed -= Apply;
        }
    }
}
