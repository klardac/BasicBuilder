using UnityEngine;
using UnityEngine.Events;

namespace BasicBuilder
{
    /// <summary>
    /// Opens and closes a door's leaves in Play mode: call <see cref="Open"/>, <see cref="Close"/> or
    /// <see cref="Toggle"/>, or let it open by itself when someone comes near. Added and kept up to date by a door
    /// <see cref="BuilderOpeningModel"/> that has Openable on; it stays after a bake.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Door")]
    public sealed class BuilderDoor : MonoBehaviour
    {
        // the leaves (pivots on their hinges) and the way each turns to open: +1 or -1 about the door's up
        [SerializeField, HideInInspector] internal Transform[] leaves = new Transform[0];
        [SerializeField, HideInInspector] internal float[] directions = new float[0];
        // each leaf's turn when shut (empty: none, as 2.43's leaves under their model), so a leaf may be the door itself
        [SerializeField, HideInInspector] internal Quaternion[] shut = new Quaternion[0];

        [Tooltip("How far the leaves turn when open (°). Set on the door model.")]
        public float openAngle = 90f;

        [Min(1f), Tooltip("How fast the leaves turn (° per second).")]
        public float speed = 180f;

        [Tooltip("Open when Play mode starts.")]
        public bool startOpen;

        [Tooltip("Close by itself a while after it was opened.")]
        public bool autoClose;

        [Min(0f), Tooltip("How long it stays open before it closes by itself (s).")]
        public float autoCloseDelay = 3f;

        [Tooltip("Open by itself while someone is near, close when they leave.")]
        public bool openWhenNear;

        [Min(0.1f), Tooltip("How near (m) counts as near, from the middle of the doorway.")]
        public float nearDistance = 1.5f;

        [Tooltip("Who opens it: objects with this tag (or under one that has it). Empty: anything with a CharacterController or a moving Rigidbody.")]
        public string nearTag = "Player";

        [Tooltip("Called when the door starts to open.")]
        public UnityEvent opened = new UnityEvent();

        [Tooltip("Called when the door starts to close.")]
        public UnityEvent closed = new UnityEvent();

        float angle;
        [Tooltip("An occlusion portal in the doorway (Building > Add Occlusion Portals): shut while the door is shut, open otherwise.")]
        public OcclusionPortal portal;

        bool open;
        float nextCheck, closeAt;

        /// <summary>How far it is open now (°).</summary>
        public float Angle => angle;

        /// <summary>Whether the door is open or opening.</summary>
        public bool IsOpen => open;

        public void Open() => SetOpen(true);
        public void Close() => SetOpen(false);
        public void Toggle() => SetOpen(!open);

        public void SetOpen(bool value) => SetOpen(value, false);

        /// <summary>Opens or shuts it; <paramref name="instant"/>: at once, else turning (it may turn back half way).</summary>
        public void SetOpen(bool value, bool instant)
        {
            if (instant) { angle = value ? openAngle : 0f; Pose(); }
            if (value) closeAt = now + autoCloseDelay;
            // only a door that is moving, waiting to close or watching for people runs each frame (M4.5)
            enabled = openWhenNear || !instant || value && autoClose;
            if (open == value) return;
            open = value;
            (open ? opened : closed)?.Invoke();
        }

        // before any Start, so a script may open the door in its own
        void Awake()
        {
            open |= startOpen;
            angle = open ? openAngle : 0f;
            now = Time.time;
            if (open) closeAt = now + autoCloseDelay;
            Pose();
            enabled = openWhenNear || open && autoClose;
        }

        void Update() => Step(Time.deltaTime, Time.time);

        // the clock it goes by (Play mode's, or a test's)
        float now;

        /// <summary>One frame: <paramref name="dt"/> seconds on, at <paramref name="time"/>.</summary>
        internal void Step(float dt, float time)
        {
            now = time;
            if (openWhenNear && time >= nextCheck)
            {
                nextCheck = time + 0.15f;
                SetOpen(SomeoneNear());
            }
            if (open && autoClose && !openWhenNear && time >= closeAt) SetOpen(false);
            float target = open ? openAngle : 0f;
            if (Mathf.Approximately(angle, target))
            {
                // still: no more frames until it is told to move again
                if (!openWhenNear && !(open && autoClose)) enabled = false;
                return;
            }
            angle = Mathf.MoveTowards(angle, target, speed * dt);
            Pose();
        }

        void Pose()
        {
            if (portal != null) portal.open = angle > 0.5f;
            PoseLeaves();
        }

        void PoseLeaves()
        {
            for (int i = 0; i < leaves.Length; i++)
                if (leaves[i] != null) leaves[i].localRotation = (i < shut.Length ? shut[i] : Quaternion.identity) * Quaternion.Euler(0f, (i < directions.Length ? directions[i] : 1f) * angle, 0f);
        }

        /// <summary>The middle of the doorway: the closed leaves' middle, wherever they are turned.</summary>
        public Vector3 Centre
        {
            get
            {
                var c = Vector3.zero;
                int n = 0;
                foreach (var l in leaves)
                {
                    var mf = l != null ? l.GetComponent<MeshFilter>() : null;
                    if (mf == null || mf.sharedMesh == null) continue;
                    c += l.parent.TransformPoint(l.localPosition + (n < shut.Length ? shut[n] : Quaternion.identity) * mf.sharedMesh.bounds.center);
                    n++;
                }
                return n > 0 ? c / n : transform.position + transform.up;
            }
        }

        // shared by every door and grown when full, so looking round makes no garbage
        static Collider[] found = new Collider[32];

        bool SomeoneNear()
        {
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(Centre, nearDistance, found, ~0, QueryTriggerInteraction.Collide)) == found.Length)
                found = new Collider[found.Length * 2];
            for (int i = 0; i < count; i++)
            {
                var c = found[i];
                if (c.transform.IsChildOf(transform)) continue;
                if (!string.IsNullOrEmpty(nearTag))
                {
                    for (var t = c.transform; t != null; t = t.parent) if (t.gameObject.tag == nearTag) return true;
                }
                else if (c.GetComponentInParent<CharacterController>() != null || c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return true;
            }
            return false;
        }

        void OnDrawGizmosSelected()
        {
            if (!openWhenNear) return;
            Gizmos.color = new Color(0.3f, 0.85f, 0.45f, 0.5f);
            Gizmos.DrawWireSphere(Centre, nearDistance);
        }
    }
}
