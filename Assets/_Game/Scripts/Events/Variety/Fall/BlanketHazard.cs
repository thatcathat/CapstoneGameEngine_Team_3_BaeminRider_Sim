using UnityEngine;

namespace DeliveryRider
{
    // #56 blanket: a gust tears a blanket off a roadside clothesline and it flaps after the rider. Caught, the rider
    // rides on under it like a sheet ghost, unable to see; mashing tugs it down until it flies off.
    public sealed class BlanketHazard : FallHazard
    {
        [SerializeField] private Transform blanket, drape;
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float flySpeed = 8f;
        [SerializeField, Min(0.5f)] private float flySeconds = 2.4f;
        [SerializeField, Min(0.1f)] private float catchRadius = 1.1f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 3.5f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.35f;
        [SerializeField, Range(0f, 1f)] private float blindSpeedScale = 0.85f;
        [SerializeField] private string gustSound = "pigeon_swoop", wrapSound = "chicken_attach";
        private MashEscape mash;
        private BlanketCover cover;
        private Vector3 lineLocal;
        private Quaternion lineRotation;
        private float flyTime, shake;
        private bool flying, worn, down;

        protected override void Begin()
        {
            lineLocal = blanket.localPosition;
            lineRotation = blanket.localRotation;
            drape.gameObject.SetActive(false);
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
            cover = CoverOverlay.Create<BlanketCover>(transform, session);
            cover.Configure(Mathf.CeilToInt(holdSeconds / Mathf.Max(0.05f, secondsPerPress)));
        }

        private void OnDestroy()
        {
            if (mash == null) return;
            mash.Pressed -= OnPressed;
            mash.Released -= OnReleased;
        }

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            if (!flying && !worn && !down)
            {
                blanket.localRotation = lineRotation * Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 6f, 0f, 0f);
                if (CanStrike && RiderWithin(home, triggerRadius)) { Rearm(); flying = true; flyTime = 0f; Sound(gustSound, blanket.position); }
            }
            if (flying) Fly(dt);
            if (down && CanStrike && !RiderWithin(home, triggerRadius + 3f)) Rehang();
        }

        private void LateUpdate()
        {
            if (!worn) return;
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 50f);
            drape.position = RiderFeet;
            drape.rotation = rider.transform.rotation * Quaternion.Euler(Mathf.Sin(Time.time * 25f) * shake, Mathf.Sin(Time.time * 2f) * 6f, 0f);
        }

        private void Fly(float dt)
        {
            flyTime += dt;
            var target = RiderHead + Vector3.up * 0.2f;
            blanket.position = Vector3.MoveTowards(blanket.position, target, flySpeed * dt);
            var heading = target - blanket.position;
            if (heading.sqrMagnitude > 0.01f)
                blanket.rotation = Quaternion.LookRotation(heading) * Quaternion.Euler(-60f + Mathf.Sin(flyTime * 14f) * 25f, 0f, Mathf.Sin(flyTime * 9f) * 20f);
            if (Vector3.Distance(blanket.position, target) < catchRadius && Wrap()) return;
            if (flyTime < flySeconds) return;
            flying = false;
            Drop(blanket.position);
        }

        private bool Wrap()
        {
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, holdSeconds, secondsPerPress, blindSpeedScale)) return false;
            flying = false;
            worn = true;
            blanket.gameObject.SetActive(false);
            drape.gameObject.SetActive(true);
            cover.Show(holdSeconds + 0.5f);
            Sound(wrapSound, RiderHead);
            return true;
        }

        private void OnPressed(Object source)
        {
            if (source != this || !worn) return;
            shake = 14f;
            cover.Press();
        }

        private void OnReleased(Object source)
        {
            if (source != this || !worn || cover == null) return;
            worn = false;
            cover.Hide();
            drape.gameObject.SetActive(false);
            blanket.gameObject.SetActive(true);
            Drop(RiderHead + Flat(-rider.transform.forward) * 1.2f);
        }

        // Lies on the ground until the rider has gone, then it is back on the line.
        private void Drop(Vector3 near)
        {
            down = true;
            blanket.position = Ground(near) + Vector3.up * 0.05f;
            blanket.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Quaternion.Euler(90f, 0f, 0f);
        }

        private void Rehang()
        {
            down = false;
            blanket.localPosition = lineLocal;
            blanket.localRotation = lineRotation;
        }
    }
}
