using System;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial Crowd pack: the runner of a snatch event (dog, gull, raccoon, pickpocket, drone). While it carries the
    // food it is the session's recovery target, as the team's FoodThief is: a punch gets the food back, and reaching the
    // end of its run drops the food where it is. How it runs (speed, tiring, height, climbing, bob, zigzag) is per kind.
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CrowdThief : MonoBehaviour, IPunchable
    {
        [SerializeField] private Transform model;
        [SerializeField] private GameObject stolenFood;
        [Tooltip("Optional tall box for a low runner (the rider's punch only reaches 1-2.8 m up); the rider's body passes through it.")]
        [SerializeField] private Collider punchReach;
        [Header("Run (test values)")]
        [SerializeField, Min(0.1f)] private float runSpeed = 7f;
        [Tooltip("After this many seconds the runner slows to tiredSpeed (0 = never tires).")]
        [SerializeField, Min(0f)] private float tireAfter;
        [SerializeField, Min(0.1f)] private float tiredSpeed = 4.5f;
        [Tooltip("Height above the ground while running.")]
        [SerializeField, Min(0f)] private float runHeight;
        [Tooltip("Metres per second added to the height (a drone climbing out of reach).")]
        [SerializeField] private float climbRate;
        [SerializeField, Min(0f)] private float bobHeight;
        [SerializeField, Min(0f)] private float bobRate = 6f;
        [SerializeField, Min(0f)] private float zigzag;
        [SerializeField, Min(0f)] private float zigzagRate = 1.5f;
        [SerializeField, Min(1f)] private float lifetime = 25f;
        [SerializeField, Min(1f)] private float giveUpDistance = 60f;
        private Rigidbody body;
        private DeliverySession session;
        private Vector3[] route;
        private int next;
        private float startedAt, startLift;
        private Vector3 track;
        private Vector3 modelRest;
        private Collider[] shapes;
        private Collider ignoredRider;

        public bool Running { get; private set; }
        // Before a run: a punch (the snatch event decides what it means). After a run: true = food recovered.
        public event Action<CrowdThief> Punched;
        public event Action<CrowdThief, bool> Ended;
        public Transform Model => model;
        private Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();

        private void Awake()
        {
            if (model != null) modelRest = model.localPosition;
            shapes = GetComponentsInChildren<Collider>(true);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            Body.position = position;
            Body.rotation = rotation;
        }

        public void MoveTo(Vector3 position, Quaternion rotation)
        {
            if (!gameObject.activeInHierarchy) return;
            Body.MovePosition(position);
            Body.MoveRotation(rotation);
        }

        public void SetVisible(bool visible)
        {
            if (model != null) model.gameObject.SetActive(visible);
            if (shapes == null) shapes = GetComponentsInChildren<Collider>(true);
            foreach (var shape in shapes) if (shape != null) shape.enabled = visible;
            ApplyIgnore();
        }

        // Unity forgets ignored pairs when a collider is switched off, so this is applied again whenever it shows.
        public void IgnoreRider(Collider rider)
        {
            ignoredRider = rider;
            ApplyIgnore();
        }

        private void OnEnable() => ApplyIgnore();

        private void ApplyIgnore()
        {
            if (ignoredRider != null && punchReach != null && punchReach.enabled && gameObject.activeInHierarchy)
                Physics.IgnoreCollision(ignoredRider, punchReach, true);
        }

        public void Pose(float bob, float pitch, float roll = 0f)
        {
            if (model == null) return;
            model.localPosition = modelRest + Vector3.up * bob;
            model.localRotation = Quaternion.Euler(pitch, 0f, roll);
        }

        // Starts running with the food along ground points (heights are added on top).
        public void Run(DeliverySession owner, Vector3[] points)
        {
            session = owner;
            route = points;
            next = 0;
            startedAt = Time.time;
            track = transform.position;
            track.y = points.Length > 0 ? points[0].y : track.y;
            startLift = transform.position.y - track.y;
            Running = true;
            if (stolenFood != null) stolenFood.SetActive(true);
        }

        public bool ReceivePunch(Vector3 direction)
        {
            if (!gameObject.activeInHierarchy) return false;
            if (!Running) { Punched?.Invoke(this); return Punched != null; }
            if (session == null || !session.TryRecoverFood(transform)) return false;
            Stop(true);
            return true;
        }

        private void FixedUpdate()
        {
            if (!Running && stolenFood != null && stolenFood.activeSelf) stolenFood.SetActive(false);
            if (!Running || session == null || session.IsPaused) return;
            float age = Time.time - startedAt;
            if (session.IsSettled || !session.IsChasingFood || session.Target != transform || age >= lifetime
                || (session.Player != null && CrowdKit.FlatDistance(session.Player.position, transform.position) > giveUpDistance)
                || next >= route.Length) { Escape(); return; }
            var toward = CrowdKit.Flat(route[next] - track);
            float speed = tireAfter > 0f && age >= tireAfter ? tiredSpeed : runSpeed;
            float step = speed * Time.fixedDeltaTime;
            if (toward.magnitude <= step) { track = route[next]; next++; return; }
            var direction = toward.normalized;
            track += direction * step;
            track.y = Mathf.MoveTowards(track.y, route[next].y, step);
            var side = Vector3.Cross(Vector3.up, direction) * (Mathf.Sin(age * zigzagRate * Mathf.PI * 2f) * zigzag);
            // Ease from the height of the snatch to the running height over half a second.
            float height = Mathf.Lerp(startLift, runHeight + climbRate * age, Mathf.Clamp01(age * 2f)) + Mathf.Sin(age * bobRate) * bobHeight;
            MoveTo(track + side + Vector3.up * height, Quaternion.LookRotation(direction));
        }

        private void Escape()
        {
            if (!Running) return;
            bool dropped = session != null && session.TryDropStolenFood(transform);
            if (session != null && !dropped) session.RequireReplacement(transform);
            Stop(false);
        }

        private void Stop(bool recovered)
        {
            Running = false;
            if (stolenFood != null) stolenFood.SetActive(false);
            Ended?.Invoke(this, recovered);
        }

        // The food bag is hidden on the next step: switching a child while this object is being switched off is not allowed.
        private void OnDisable()
        {
            if (!Running) return;
            Running = false;
            if (session != null) session.RequireReplacement(transform);
        }
    }
}
