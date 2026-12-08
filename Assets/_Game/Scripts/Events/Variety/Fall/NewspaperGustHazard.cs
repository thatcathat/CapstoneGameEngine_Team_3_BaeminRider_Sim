using UnityEngine;

namespace DeliveryRider
{
    // #59 newspaper gust: a gust lifts a bundle of newspapers into a whirl that drifts at the rider; the lead page flies
    // into their face. Mashing (Space/F/click) rips it off; until then the screen is a flapping page.
    public sealed class NewspaperGustHazard : FallHazard
    {
        [SerializeField] private Transform[] sheets = System.Array.Empty<Transform>();
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float whirlSpeed = 6f;
        [SerializeField, Min(0.1f)] private float whirlSeconds = 2.4f;
        [SerializeField, Min(0.1f)] private float leadSpeed = 11f;
        [SerializeField, Min(0.1f)] private float slapRadius = 0.9f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 3f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.4f;
        [SerializeField] private string gustSound = "pigeon_swoop", slapSound = "chicken_attach";
        private MashEscape mash;
        private PaperCover cover;
        private Vector3[] homes;
        private Quaternion[] rests;
        private Vector3 whirl;
        private float whirlTime;
        private bool whirling, leadFlying, stuck;

        protected override void Begin()
        {
            homes = new Vector3[sheets.Length];
            rests = new Quaternion[sheets.Length];
            for (int i = 0; i < sheets.Length; i++) { homes[i] = sheets[i].localPosition; rests[i] = sheets[i].localRotation; }
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
            cover = CoverOverlay.Create<PaperCover>(transform, session);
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
            if (!whirling && !stuck && CanStrike && RiderWithin(home, triggerRadius))
            {
                Rearm();
                whirling = leadFlying = true;
                whirlTime = 0f;
                whirl = sheets.Length > 0 ? sheets[0].position : home;
                Sound(gustSound, whirl);
            }
            if (!whirling) return;
            whirlTime += dt;
            whirl = Vector3.MoveTowards(whirl, RiderCenter, whirlSpeed * dt);
            for (int i = leadFlying || stuck ? 1 : 0; i < sheets.Length; i++)
            {
                float a = whirlTime * 5f + i * Mathf.PI * 2f / sheets.Length;
                sheets[i].position = whirl + new Vector3(Mathf.Cos(a) * 1.4f, 0.8f + Mathf.Sin(whirlTime * 3f + i) * 0.7f + whirlTime * 0.4f, Mathf.Sin(a) * 1.4f);
                sheets[i].rotation = Quaternion.Euler(whirlTime * 300f + i * 40f, a * Mathf.Rad2Deg, whirlTime * 170f);
            }
            if (leadFlying && sheets.Length > 0) FlyLead(dt);
            if (whirlTime >= whirlSeconds && !stuck) Settle();
        }

        private void LateUpdate()
        {
            if (!stuck || sheets.Length == 0) return;
            var face = RiderHead - Vector3.up * 0.35f + rider.transform.forward * 0.55f;
            sheets[0].position = face;
            sheets[0].rotation = rider.transform.rotation * Quaternion.Euler(-90f + Mathf.Sin(Time.time * 11f) * 10f, 0f, Mathf.Sin(Time.time * 7f) * 8f);
        }

        private void FlyLead(float dt)
        {
            var lead = sheets[0];
            lead.position = Vector3.MoveTowards(lead.position, RiderHead, leadSpeed * dt);
            lead.Rotate(new Vector3(400f, 250f, 120f) * dt, Space.Self);
            if (Vector3.Distance(lead.position, RiderHead) > slapRadius) return;
            leadFlying = false;
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, holdSeconds, secondsPerPress, 1f)) return;
            stuck = true;
            cover.Show(holdSeconds + 0.3f);
            Sound(slapSound, RiderHead);
        }

        private void OnPressed(Object source) { if (source == this && stuck) cover.Press(); }

        private void OnReleased(Object source)
        {
            if (source != this || !stuck || cover == null) return;
            stuck = false;
            cover.Hide();
            if (!whirling) Settle();
        }

        // The pages drop back onto the bundle (the gust is over).
        private void Settle()
        {
            whirling = leadFlying = false;
            for (int i = stuck ? 1 : 0; i < sheets.Length; i++)
            {
                sheets[i].localPosition = homes[i];
                sheets[i].localRotation = rests[i];
            }
        }
    }
}
