using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: picks today's whole-day effect (list #88-96) and runs it. Awake sets the pool bias before
    // VarietyEventPlanner draws in its Start; Start spawns the effect prefab and shows the one-line banner. Yesterday's
    // effect is never picked again. Execution order 10: after DeliverySession.Awake (run progress), before the planner (50).
    [DefaultExecutionOrder(10)]
    public sealed class DayEffectDirector : MonoBehaviour
    {
        [SerializeField] private DayEffectSet effects;
        [SerializeField] private DeliverySession session;
        [SerializeField] private DaySky sky;
        [SerializeField] private NeighborhoodEveningLights eveningLights;
        [SerializeField] private PedestrianNetwork pedestrians;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private Camera view;
        [SerializeField] private DayBanner banner;
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 88;
        [Tooltip("Developer override: always run this effect id (empty = draw one).")]
        [SerializeField] private string forceEffect = "";
        [Tooltip("Play check only: seconds each effect runs in the start-up self test.")]
        [SerializeField, Min(0.1f)] private float selfTestSeconds = 0.45f;

        private DayContext context;
        private GameObject running;
        private int day = 1;

        public DayEffectSet.Effect Today { get; private set; }

        private void Awake()
        {
            day = session != null && session.Progress != null ? session.Progress.Day : 1;
            VarietyWeights.ClearBias();
            if (effects == null) { Debug.LogWarning("Day effects need a DayEffectSet (Apply Event Pack).", this); enabled = false; return; }
            Today = Pick();
            DayEffectHistory.Remember(day, Today?.id);
            if (Today == null) return;
            foreach (var bias in Today.archetypeBias) if (!string.IsNullOrEmpty(bias.key)) VarietyWeights.SetArchetypeBias(bias.key, bias.factor);
            foreach (var bias in Today.typeBias) if (!string.IsNullOrEmpty(bias.key)) VarietyWeights.SetTypeBias(bias.key, bias.factor);
            Debug.Log($"Day {day} effect: {Today.id} ({Today.label})", this);
        }

        private void Start()
        {
            context = new DayContext
            {
                Session = session,
                Rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null,
                Sky = sky,
                EveningLights = eveningLights,
                Pedestrians = pedestrians,
                Traffic = traffic,
                View = view,
                Day = day,
                Random = randomEachRun ? new System.Random() : new System.Random(seed * 31 + day),
            };
            Run(Today);
            if (banner != null && Today != null) banner.Show(Today.banner, effects.BannerSeconds);
#if UNITY_EDITOR
            if (SelfTestRequested()) StartCoroutine(SelfTest());
#endif
        }

        private DayEffectSet.Effect Pick()
        {
            var forced = effects.Find(forceEffect);
            if (forced != null) return forced;
            if (day <= 1) DayEffectHistory.StartRun();
            else if (DayEffectHistory.TryGet(day, out var remembered)) return effects.Find(remembered);
            if (day < effects.FirstEffectDay) return null;
            string yesterday = DayEffectHistory.Before(day);
            var usable = new List<DayEffectSet.Effect>();
            float total = effects.PlainDayWeight;
            foreach (var effect in effects.Effects)
                if (effect != null && effect.weight > 0f && effect.unlockDay <= day && effect.id != yesterday) { usable.Add(effect); total += effect.weight; }
            if (total <= 0f) return null;
            var random = randomEachRun ? new System.Random() : new System.Random(seed + day);
            double roll = random.NextDouble() * total;
            foreach (var effect in usable) { roll -= effect.weight; if (roll < 0) return effect; }
            return null;
        }

        // Disabling the old effect first lets its parts put global state back before the new one changes it.
        private void Run(DayEffectSet.Effect effect)
        {
            if (running != null) { running.SetActive(false); Destroy(running); running = null; }
            if (effect == null || effect.prefab == null || context == null) return;
            running = Instantiate(effect.prefab, transform);
            running.name = "DayEffect_" + effect.id;
            foreach (var part in running.GetComponentsInChildren<IDayEffectPart>(true)) part.Begin(context);
        }

#if UNITY_EDITOR
        // EventPackPlayCheck (batch smoke test) runs every effect for a moment at start-up so all of them meet the scene.
        private static bool SelfTestRequested()
        {
            if (!UnityEditor.SessionState.GetBool("EventPlayCheck.Running", false)) return false;
            string only = UnityEditor.SessionState.GetString("EventPlayCheck.Only", "");
            return string.IsNullOrEmpty(only) || only == "day";
        }

        private IEnumerator SelfTest()
        {
            foreach (var effect in effects.Effects)
            {
                if (effect == null) continue;
                Run(effect);
                if (banner != null) banner.Show(effect.banner, selfTestSeconds);
                yield return new WaitForSeconds(selfTestSeconds);
                Debug.Log($"[DayEffect] self test {effect.id}: {Readout()}", this);
            }
            Run(Today);
            yield return new WaitForSeconds(selfTestSeconds);
            Debug.Log($"[DayEffect] self test done, back to {(Today != null ? Today.id : "plain day")}: {Readout()}", this);
        }

        // What the running effect has changed, for the play check log.
        private string Readout()
        {
            var rider = context?.Rider;
            int extra = running != null ? running.GetComponentsInChildren<TrafficPedestrian>().Length : 0;
            int umbrellas = 0;
            if (pedestrians != null)
                foreach (var walker in pedestrians.Pedestrians)
                    if (walker != null && walker.transform.Find("Umbrella") != null) umbrellas++;
            var fog = Shader.GetGlobalVector("_DayFog");
            return $"gravity {Physics.gravity.y:0.00}, sun {(sky != null && sky.Sun != null ? sky.Sun.intensity : -1f):0.00}, "
                + $"fog start {fog.x:0.0} end {(fog.y > 0f ? fog.x + 1f / fog.y : 0f):0}, extra walkers {extra}, umbrellas {umbrellas}, "
                + $"street lights {(eveningLights != null ? eveningLights.enabled.ToString() : "none")}, "
                + $"rider accel {(rider != null ? rider.GroundAcceleration : -1f):0.0} speed x{(rider != null ? rider.VarietySpeedScale : -1f):0.00}, "
                + $"headlamp {(rider != null && rider.transform.Find("DayHeadlamp") != null)}";
        }
#endif
    }
}
