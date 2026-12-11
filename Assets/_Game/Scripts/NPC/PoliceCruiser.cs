using UnityEngine;

namespace DeliveryRider
{
    // On the police car prefab (a TrafficCar with the police model). Patrols in traffic with the siren on; the crackdown
    // event makes it leave the lane and ram the rider (TrafficCar.Police.cs). The rider hitting it counts: a punch (this
    // is IPunchable), running into it, a thrown walker or car the rider sent, the bulldozer or 차 받아치기 (TrafficCar.RiderStruck).
    [RequireComponent(typeof(TrafficCar))]
    public sealed class PoliceCruiser : MonoBehaviour, IPunchable
    {
        [SerializeField] private AudioSource siren;
        [SerializeField] private AudioSource impact;
        [Tooltip("The model's red and blue light bar parts (the model is made at runtime by TrafficCar, so found by name).")]
        [SerializeField] private string redLight = "Siren_Red", blueLight = "Siren.Blue";
        [Tooltip("Running into the car or something the rider threw hitting it counts from this speed.")]
        [SerializeField, Min(0f)] private float hitSpeed = 4f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private Renderer red, blue;

        public TrafficCar Car { get; private set; }
        public PoliceCrackdownEvent Owner { get; private set; }
        public bool Chasing { get; private set; }
        public bool Leaving { get; private set; }
        public Vector3 Goal { get; private set; }
        public float DriveSpeed { get; private set; }
        public float TurnDegrees { get; private set; } = 110f;
        public bool SirenOn => siren != null && siren.isPlaying;

        private void Awake()
        {
            Car = GetComponent<TrafficCar>();
            Car.BecomePolice(this);
        }

        public void Join(PoliceCrackdownEvent owner)
        {
            Owner = owner;
            // The traffic paint (TrafficCar.Paint) is for ordinary cars: the police colours are the model's own.
            red = blue = null;
            foreach (var part in GetComponentsInChildren<Renderer>())
            {
                if (part.name == "Body" || part.name == "SideMirror") part.SetPropertyBlock(null);
                if (part.name == redLight) red = part;
                if (part.name == blueLight) blue = part;
            }
            if (siren != null && !siren.isPlaying) siren.Play();
        }

        public bool Parked { get; private set; }
        public Quaternion ParkRotation { get; private set; }

        // Across the street at the checkpoint: stays on its lane for the traffic (cars behind it wait), turned sideways.
        public void Park(Quaternion rotation)
        {
            Parked = true;
            ParkRotation = rotation;
            transform.rotation = rotation;
        }

        // Back to its lane as ordinary traffic (a reported crackdown's car driving off).
        public void Unpark() => Parked = false;

        public void Drive(Vector3 goal, float speed, float turnDegrees, bool leaving)
        {
            Parked = false;
            Chasing = true;
            Leaving = leaving;
            Goal = goal;
            DriveSpeed = speed;
            TurnDegrees = turnDegrees;
        }

        public void StopSiren() { if (siren != null) siren.Stop(); }

        public bool ReceivePunch(Vector3 direction) => Report();

        // Touching the rider while ramming is the catch, not a bonnet bounce. False lets the usual hit run.
        public bool Contact(RiderMotor rider) => Owner != null && Chasing && !Leaving && Owner.CatchByCar(this);

        public bool Report()
        {
            if (Owner == null) return false;
            if (impact != null) impact.Play();
            Owner.CruiserHit(this);
            return true;
        }

        private void OnCollisionEnter(Collision collision)
        {
            var other = collision.rigidbody;
            if (Owner == null || other == null || Car.IsWrecked) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < hitSpeed) return;
            if (other.TryGetComponent<RiderMotor>(out var rider))
            {
                // The rider ran into it (a ramming car's own push is the catch above).
                if (!Chasing && Vector3.Dot(rider.Velocity, transform.position - rider.transform.position) > 0f) Report();
                return;
            }
            var person = other.GetComponent<TrafficPedestrian>();
            if (person == null && other.TryGetComponent<RagdollBody>(out var proxy)) person = proxy.Owner as TrafficPedestrian;
            if (person != null) { if (person.IsRiderFlight) Report(); return; }
            var car = other.GetComponent<TrafficCar>();
            if (car != null && car.IsWrecked && car.ThrownByRider) Report();
        }

        // Red and blue in turn while the siren sounds.
        private DistanceAnimation distanceVisual;
        private void LateUpdate()
        {
            if (distanceVisual == null && Car != null) distanceVisual = Car.GetComponent<DistanceAnimation>();
            if (distanceVisual != null && distanceVisual.VisualsSuspended) return;
            bool redTurn = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            Flash(red, new Color(1f, 0.12f, 0.1f), SirenOn && redTurn);
            Flash(blue, new Color(0.15f, 0.4f, 1f), SirenOn && !redTurn);
        }

        private void Flash(Renderer part, Color color, bool on)
        {
            if (part == null) return;
            block ??= new MaterialPropertyBlock();
            part.GetPropertyBlock(block);
            block.SetColor(BaseColor, on ? Color.Lerp(color, Color.white, 0.35f) : color * 0.35f);
            block.SetColor(EmissionColor, on ? color * 3f : Color.black);
            part.SetPropertyBlock(block);
        }

        public void Configure(AudioSource sirenSource, AudioSource impactSource)
        {
            siren = sirenSource;
            impact = impactSource;
        }
    }
}
