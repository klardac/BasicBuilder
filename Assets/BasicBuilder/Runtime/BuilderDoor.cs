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

        [Tooltip("How far the leaves turn when open (°). Set on the door model.")]
        public float openAngle = 90f;

        [Min(1f), Tooltip("How fast the leaves turn (° per second).")]
        public float speed = 180f;

        [Tooltip("Open when Play mode starts.")]
        public bool startOpen;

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
        bool open;
        float nextCheck;

        /// <summary>Whether the door is open or opening.</summary>
        public bool IsOpen => open;

        public void Open() => SetOpen(true);
        public void Close() => SetOpen(false);
        public void Toggle() => SetOpen(!open);

        public void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            (open ? opened : closed)?.Invoke();
        }

        void Start()
        {
            open = startOpen;
            angle = open ? openAngle : 0f;
            Pose();
        }

        void Update()
        {
            if (openWhenNear && Time.time >= nextCheck)
            {
                nextCheck = Time.time + 0.15f;
                SetOpen(SomeoneNear());
            }
            float target = open ? openAngle : 0f;
            if (Mathf.Approximately(angle, target)) return;
            angle = Mathf.MoveTowards(angle, target, speed * Time.deltaTime);
            Pose();
        }

        void Pose()
        {
            for (int i = 0; i < leaves.Length; i++)
                if (leaves[i] != null) leaves[i].localRotation = Quaternion.Euler(0f, (i < directions.Length ? directions[i] : 1f) * angle, 0f);
        }

        /// <summary>The middle of the doorway (between the hinges, a metre up).</summary>
        public Vector3 Centre
        {
            get
            {
                if (leaves.Length == 0) return transform.position + transform.up;
                var c = Vector3.zero;
                int n = 0;
                foreach (var l in leaves) if (l != null) { c += l.position; n++; }
                return (n > 0 ? c / n : transform.position) + transform.up;
            }
        }

        bool SomeoneNear()
        {
            foreach (var c in Physics.OverlapSphere(Centre, nearDistance, ~0, QueryTriggerInteraction.Collide))
            {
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
