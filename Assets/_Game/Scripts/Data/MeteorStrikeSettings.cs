using TMPro;
using UnityEngine;

namespace DeliveryRider
{
    // Meteor strikes (design doc 8.9). Every number here is a test value.
    [CreateAssetMenu(menuName = "Delivery Rider/Meteor Strike Settings", fileName = "MeteorStrikeSettings")]
    public sealed class MeteorStrikeSettings : ScriptableObject
    {
        [SerializeField, Min(1)] private int unlockDay = 2;
        [Tooltip("Chance for each day from the unlock day; the last value repeats.")]
        [SerializeField] private float[] chancePerDay = { 0.10f, 0.25f, 0.45f, 0.65f, 0.85f, 1f };
        [SerializeField, Min(1)] private int maxPerDay = 5;
        [Tooltip("Chance of a second strike for each day from the unlock day. Each further chance is halved.")]
        [SerializeField] private float[] followUpChancePerDay = { 0f, 0f, 0.15f, 0.30f, 0.50f, 0.70f };
        [SerializeField, Min(20f)] private float minimumStrikeGap = 20f;
        [Tooltip("Share of the working day when the strike may happen.")]
        [SerializeField] private Vector2 strikeWindow = new Vector2(0f, 0.5f);
        [Tooltip("No candidate within this distance of the active order's pickup or delivery point.")]
        [SerializeField, Min(0f)] private float orderPointClearance = 15f;
        [Tooltip("Minimum pedestrian width on each side of a meteor junction; imported road routes may store zero sidewalk width.")]
        [SerializeField, Min(0f)] private float minimumSidewalkWidth = 3f;
        [Tooltip("Extra room beyond the carriageway and sidewalks, shared by the fence, wall, warning and map.")]
        [SerializeField, Min(0f)] private float footprintMargin = 1.5f;
        [Tooltip("Off: always use the seed below, to reproduce a schedule.")]
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 23;
        [Tooltip("CPU time per rendered frame for preparing the cloud pool, crater and fence; mesh copying/cooking waits run separately.")]
        [SerializeField, Range(0.25f, 5f)] private float preparationFrameMilliseconds = 2f;

        [Header("Site (test values)")]
        [Tooltip("Curved Lit material assigned by Apply Meteor Strikes; the asset keeps the shader and its variants in builds.")]
        [SerializeField] private Material siteMaterial;
        [Tooltip("Seconds between the impact and the debris/barricade becoming solid.")]
        [SerializeField, Min(0f)] private float revealSeconds = 1.5f;
        [Tooltip("Distance along the closest edge or corner's outward normal where the rider, phone and food are put.")]
        [SerializeField, Min(0f)] private float relocateClearance = 1.5f;
        [Tooltip("How often a grounded rider or loose item inside the site is checked.")]
        [SerializeField, Min(0.02f)] private float returnCheckSeconds = 0.25f;
        [SerializeField, Min(0.1f)] private float wallHeight = 2f;
        [SerializeField, Min(0.02f)] private float wallThickness = 0.2f;
        [SerializeField, Min(0.5f)] private float craterRadius = 10f;
        [Tooltip("How far the ground and road meshes are dug down at the crater centre.")]
        [SerializeField, Min(0.1f)] private float craterDepth = 1.8f;
        [Tooltip("Width of the raised, broken rim around the dirt bowl.")]
        [SerializeField, Min(0f)] private float craterRimWidth = 1.2f;
        [SerializeField, Min(0f)] private float craterRimHeight = 0.35f;
        [Header("Crater appearance (test values)")]
        [SerializeField, Range(0f, 0.5f)] private float craterRimRoughness = 0.22f;
        [SerializeField, Min(0f)] private float craterScorchWidth = 2f;
        [Tooltip("Radius of the partly buried meteor, capped to fit inside the bowl. Zero hides it.")]
        [SerializeField, Min(0f)] private float craterEmbeddedRadius = 2.2f;
        [SerializeField, Min(0f)] private float craterEmbeddedEmission = 0.9f;
        [SerializeField, Min(0.1f)] private float craterCoolingSeconds = 10f;
        [SerializeField, Min(0)] private int debrisCount = 24;
        [SerializeField] private LayerMask groundMask = 1;

        [Header("Warning and hit (test values)")]
        [Tooltip("Seconds between the phone warning and the impact.")]
        [SerializeField, Min(0f)] private float warningSeconds = 6f;
        [Tooltip("Walkers run away and vehicles seek escape roads from the start of the warning.")]
        [SerializeField, Min(1f)] private float evacuationRadius = 45f;
        public float EvacuationRadius => evacuationRadius;
        [Header("Warning visuals (test values)")]
        [Tooltip("How high above the junction the warning meteor starts.")]
        [SerializeField, Min(1f)] private float warningSkyHeight = 55f;
        [Tooltip("Horizontal distance north-west of the junction where the warning meteor starts.")]
        [SerializeField, Min(1f)] private float warningSkyApproach = 42f;
        [Tooltip("Radius of the low-poly warning rock, before its cracks.")]
        [SerializeField, Min(0.1f)] private float warningMeteorRadius = 3.2f;
        [Header("Warning rock appearance (test values)")]
        [SerializeField, Range(0f, 0.35f)] private float warningRockRoughness = 0.22f;
        [SerializeField] private Color warningRockColor = new Color(0.19f, 0.16f, 0.14f, 1f);
        [SerializeField, Range(0, 12)] private int warningRockCrackCount = 6;
        [Tooltip("Fissure width on each face, as a share of the rock radius.")]
        [SerializeField, Range(0.005f, 0.08f)] private float warningRockCrackWidth = 0.035f;
        [SerializeField] private Color warningCrackEdgeColor = new Color(0.65f, 0.075f, 0.008f, 1f);
        [SerializeField] private Color warningCrackCoreColor = new Color(1f, 0.72f, 0.24f, 1f);
        [SerializeField, Min(0f)] private float warningRockEmission = 2.2f;
        [ColorUsage(false, true)]
        [SerializeField] private Color warningRockLeadingHeat = new Color(0.35f, 0.055f, 0.008f, 1f);
        [Header("Warning ground and trail (test values)")]
        [Tooltip("Width of the orange warning line around the tested blocked footprint.")]
        [SerializeField, Min(0.01f)] private float warningLineWidth = 0.28f;
        [Tooltip("How far above the road the warning line floats.")]
        [SerializeField, Min(0f)] private float warningLineLift = 0.08f;
        [Tooltip("Seconds for one warning-line pulse before the last two seconds.")]
        [SerializeField, Min(0.05f)] private float warningPulseSeconds = 1f;
        [Tooltip("Seconds for one warning-line pulse during the last two seconds.")]
        [SerializeField, Min(0.05f)] private float warningFastPulseSeconds = 0.35f;
        [Tooltip("Length of the meteor's warning trail.")]
        [SerializeField, Min(0f)] private float warningTrailLength = 26f;
        [Tooltip("Height of the orange beacon column at the strike site, so the fall is visible across the map.")]
        [SerializeField, Min(1f)] private float warningBeaconHeight = 90f;
        [SerializeField, Min(0.1f)] private float warningBeaconWidth = 3.2f;
        [Tooltip("Diameter of the glowing halo around the warning meteor.")]
        [SerializeField, Min(0.1f)] private float warningGlowSize = 18f;
        [Header("Warning fall and wake (test values)")]
        [Tooltip("Final warning seconds spent accelerating into the impact. Total warning time is unchanged.")]
        [SerializeField, Min(0.1f)] private float warningFinalDiveSeconds = 1f;
        [Tooltip("Share of the flight completed before the final dive.")]
        [SerializeField, Range(0.05f, 0.75f)] private float warningApproachShare = 0.35f;
        [SerializeField, Min(0.1f)] private float warningTrailWidth = 3.8f;
        [SerializeField, Min(0f)] private float warningTrailWobble = 0.9f;
        [SerializeField, Min(1f)] private float warningDiveTrailScale = 1.6f;
        [SerializeField, Min(0.1f)] private float warningSmokeTrailSeconds = 0.9f;
        [SerializeField, Min(0f)] private float warningSmokePerMetre = 0.3f;
        [Tooltip("Base width of the smoke heap, independent of the fire trail's width.")]
        [SerializeField, Min(0.1f)] private float warningSmokeWidth = 2.65f;
        [Tooltip("Shared world-space wind velocity for flight smoke, in metres per second.")]
        [SerializeField] private Vector3 warningSmokeWind = new Vector3(0.7f, 0.35f, 0.25f);
        [Tooltip("Variation in sideways drift as each flight puff ages (metres per second squared).")]
        [SerializeField, Min(0f)] private float warningSmokeSpread = 0.6f;
        [SerializeField, Min(0f)] private float warningSparksPerSecond = 18f;
        [Header("Warning visibility across the map (test values)")]
        [SerializeField] private Material skyMaterial;
        [SerializeField, Min(250f)] private float warningViewDistance = 600f;
        [Tooltip("Share of world curvature applied while the meteor is high in the sky.")]
        [SerializeField, Range(0f, 1f)] private float warningSkyCurveShare = 0.1f;
        [Tooltip("Blend to the ground's full curvature during these final warning seconds.")]
        [SerializeField, Min(0.1f)] private float warningGroundBlendSeconds = 1.5f;
        [SerializeField] private bool warningDirectionGuide = true;
        [SerializeField] private TMP_FontAsset warningGuideFont;
        [SerializeField] private Sprite warningGuideCard;
        [Header("Mesh dust and smoke (test values)")]
        [Tooltip("Existing Cloud material and walking-dust meshes; assigned by Update Meteor Visibility Assets.")]
        [SerializeField] private Material cloudMaterial;
        [SerializeField] private Mesh[] cloudPuffShapes;
        [Tooltip("Rounded airborne meshes used only by the flight trail; ground dust keeps the walking-dust meshes.")]
        [SerializeField] private Mesh[] warningSmokeShapes;
        [Tooltip("Shared hard limit for trail, impact cover, rising dust and lingering smoke. Prepared during the warning.")]
        [SerializeField, Range(8, 32)] private int cloudPuffCapacity = 32;
        [SerializeField, Range(1, 24)] private int impactCoverPuffs = 16;
        [SerializeField, Range(0, 16)] private int impactRisingPuffs = 8;
        [SerializeField, Range(0, 12)] private int aftermathLivePuffs = 8;
        [SerializeField] private Color cloudDustTint = new Color(0.66f, 0.57f, 0.46f, 1f);
        [SerializeField] private Color cloudSmokeTint = new Color(0.48f, 0.45f, 0.41f, 1f);
        [SerializeField] private Color cloudTrailTint = new Color(0.37f, 0.34f, 0.30f, 1f);
        [SerializeField, Range(0f, 0.1f)] private float cloudBillow = 0.045f;
        [Header("Impact visuals (test values)")]
        [Tooltip("Seconds the orange impact light stays on.")]
        [SerializeField, Min(0.01f)] private float impactFlashSeconds = 0.28f;
        [Tooltip("Peak brightness of the impact point light.")]
        [SerializeField, Min(0f)] private float impactLightIntensity = 2500f;
        [Tooltip("Reach of the impact point light, in metres.")]
        [SerializeField, Min(0.1f)] private float impactLightRange = 32f;
        [Tooltip("How far the ground shockwave ring expands.")]
        [SerializeField, Min(0.5f)] private float impactShockwaveRadius = 16f;
        [SerializeField, Min(0.05f)] private float impactShockwaveSeconds = 0.6f;
        [SerializeField, Min(0.01f)] private float impactShockwaveWidth = 0.55f;
        // Retained for existing serialized assets; the mesh controller uses impactCoverPuffs instead.
        [SerializeField, HideInInspector] private int impactDustParticles = 64;
        [Tooltip("Seconds the dust stays after the site walls switch on, before it fades out.")]
        [SerializeField, Min(0.05f)] private float impactDustClearSeconds = 1f;
        [Header("Impact sequence and flying debris (test values)")]
        [SerializeField, Min(0.1f)] private float impactFlashSize = 10f;
        [Tooltip("Delay before the footprint dust. The shockwave starts at one quarter, ejecta at half this delay.")]
        [SerializeField, Min(0f)] private float impactDustDelay = 0.12f;
        [SerializeField, HideInInspector] private int impactEjectaParticles = 18;
        [Tooltip("Initial upward speed of the rising dust, in metres per second.")]
        [SerializeField, Min(0f)] private float impactEjectaLift = 7f;
        [SerializeField, Range(0, 96)] private int impactFlyingDebrisCount = 26;
        [SerializeField, Min(0f)] private float impactFlyingDebrisSpeed = 12f;
        [SerializeField, Min(0.1f)] private float impactFlyingDebrisSeconds = 1.6f;
        [Header("Warning sound (test values)")]
        [Tooltip("GameAudioSettings SFX id; the installer assigns the existing explosion.wav at a low pitch.")]
        [SerializeField] private string warningSoundId = "meteor_warning";
        [Tooltip("Seconds between warning pulses while the phone warning runs.")]
        [SerializeField, Min(0.1f)] private float warningSoundIntervalSeconds = 2f;
        [Header("Aftermath (test values)")]
        [Tooltip("Seconds of thin smoke after the impact; no particles stay for the rest of the day.")]
        [SerializeField, Min(0.5f)] private float impactSmokeSeconds = 12f;
        [Tooltip("Smoke puffs spread over the smoke's life.")]
        [SerializeField, Min(0)] private int impactSmokeParticles = 24;
        [Tooltip("Embers thrown out at impact.")]
        [SerializeField, Min(0)] private int impactEmberParticles = 18;
        [SerializeField, Min(0.1f)] private float impactEmberSeconds = 1.6f;
        [Header("Screen edge flash (test values)")]
        [Tooltip("Only a rider within this distance gets the short orange edge flash.")]
        [SerializeField, Min(0f)] private float impactEdgeFlashDistance = 20f;
        [SerializeField, Min(0.05f)] private float impactEdgeFlashSeconds = 0.45f;
        [SerializeField, Range(0f, 1f)] private float impactEdgeFlashAlpha = 0.45f;
        [Header("Impact shake by distance (test values)")]
        [SerializeField, Min(0f)] private float impactShakeStrongDistance = 12f;
        [SerializeField, Min(0f)] private float impactShakeMediumDistance = 30f;
        [SerializeField, Min(0f)] private float impactShakeWeakDistance = 60f;
        [Tooltip("Camera shake impulse up to the strong distance (the camera's full impulse is 25).")]
        [SerializeField, Min(0f)] private float impactShakeStrong = 35f;
        [SerializeField, Min(0f)] private float impactShakeMedium = 18f;
        [SerializeField, Min(0f)] private float impactShakeWeak = 8f;
        [SerializeField, Min(0.01f)] private float impactShakeSeconds = 0.55f;
        [Tooltip("GameAudioSettings SFX id; the installer assigns the existing explosion.wav.")]
        [SerializeField] private string impactSoundId = "meteor_impact";
        [Tooltip("Horizontal radius around the site centre that knocks the rider down at impact.")]
        [SerializeField, Min(0f)] private float damageRadius = 10f;
        [Tooltip("How long the rider stays down after the impact.")]
        [SerializeField, Min(0.1f)] private float crashRecoverySeconds = 1.1f;
        [Tooltip("Horizontal launch speed away from the site centre.")]
        [SerializeField, Min(0f)] private float hitSpeed = 9f;
        [Tooltip("Upward launch speed at impact.")]
        [SerializeField, Min(0f)] private float hitLift = 5f;

        public int UnlockDay => Mathf.Max(1, unlockDay);
        public int MaxPerDay => Mathf.Max(1, maxPerDay);
        public float MinimumStrikeGap => Mathf.Max(20f, minimumStrikeGap);
        public float FollowUpChanceForDay(int day)
            => DayChance(day, followUpChancePerDay);
        public float OrderPointClearance => Mathf.Max(0f, orderPointClearance);
        public float MinimumSidewalkWidth => Mathf.Max(0f, minimumSidewalkWidth);
        public float FootprintMargin => Mathf.Max(0f, footprintMargin);
        public bool RandomEachRun => randomEachRun;
        public int Seed => seed;
        public float PreparationFrameMilliseconds => Mathf.Clamp(preparationFrameMilliseconds, 0.25f, 5f);
        public Material SiteMaterial => siteMaterial;
        public float RevealSeconds => Mathf.Max(0f, revealSeconds);
        public float RelocateClearance => Mathf.Max(0f, relocateClearance);
        public float ReturnCheckSeconds => Mathf.Max(0.02f, returnCheckSeconds);
        public float WallHeight => Mathf.Max(0.1f, wallHeight);
        public float WallThickness => Mathf.Max(0.02f, wallThickness);
        public float CraterRadius => Mathf.Max(0.5f, craterRadius);
        public float CraterDepth => Mathf.Max(0.1f, craterDepth);
        public float CraterRimWidth => Mathf.Max(0f, craterRimWidth);
        public float CraterRimHeight => Mathf.Max(0f, craterRimHeight);
        public float CraterRimRoughness => Mathf.Clamp(craterRimRoughness, 0f, 0.5f);
        public float CraterScorchWidth => Mathf.Max(0f, craterScorchWidth);
        public float CraterEmbeddedRadius => Mathf.Max(0f, craterEmbeddedRadius);
        public float CraterEmbeddedEmission => Mathf.Max(0f, craterEmbeddedEmission);
        public float CraterCoolingSeconds => Mathf.Max(0.1f, craterCoolingSeconds);
        public int DebrisCount => Mathf.Max(0, debrisCount);
        public LayerMask GroundMask => groundMask;
        public float WarningSeconds => Mathf.Max(0f, warningSeconds);
        public float WarningSkyHeight => Mathf.Max(1f, warningSkyHeight);
        public float WarningSkyApproach => Mathf.Max(1f, warningSkyApproach);
        public float WarningMeteorRadius => Mathf.Max(0.1f, warningMeteorRadius);
        public float WarningRockRoughness => Mathf.Clamp(warningRockRoughness, 0f, 0.35f);
        public Color WarningRockColor => warningRockColor;
        public int WarningRockCrackCount => Mathf.Clamp(warningRockCrackCount, 0, 12);
        public float WarningRockCrackWidth => Mathf.Clamp(warningRockCrackWidth, 0.005f, 0.08f);
        public Color WarningCrackEdgeColor => warningCrackEdgeColor;
        public Color WarningCrackCoreColor => warningCrackCoreColor;
        public float WarningRockEmission => Mathf.Max(0f, warningRockEmission);
        public Color WarningRockLeadingHeat => warningRockLeadingHeat;
        public float WarningLineWidth => Mathf.Max(0.01f, warningLineWidth);
        public float WarningLineLift => Mathf.Max(0f, warningLineLift);
        public float WarningPulseSeconds => Mathf.Max(0.05f, warningPulseSeconds);
        public float WarningFastPulseSeconds => Mathf.Max(0.05f, warningFastPulseSeconds);
        public float WarningTrailLength => Mathf.Max(0f, warningTrailLength);
        public float WarningBeaconHeight => Mathf.Max(1f, warningBeaconHeight);
        public float WarningBeaconWidth => Mathf.Max(0.1f, warningBeaconWidth);
        public float WarningGlowSize => Mathf.Max(0.1f, warningGlowSize);
        public float WarningFinalDiveSeconds => Mathf.Max(0.1f, warningFinalDiveSeconds);
        public float WarningApproachShare => Mathf.Clamp(warningApproachShare, 0.05f, 0.75f);
        public float WarningTrailWidth => Mathf.Max(0.1f, warningTrailWidth);
        public float WarningTrailWobble => Mathf.Max(0f, warningTrailWobble);
        public float WarningDiveTrailScale => Mathf.Max(1f, warningDiveTrailScale);
        public float WarningSmokeTrailSeconds => Mathf.Max(0.1f, warningSmokeTrailSeconds);
        public float WarningSmokePerMetre => Mathf.Max(0f, warningSmokePerMetre);
        public float WarningSmokeWidth => Mathf.Max(0.1f, warningSmokeWidth);
        public Vector3 WarningSmokeWind => warningSmokeWind;
        public float WarningSmokeSpread => Mathf.Max(0f, warningSmokeSpread);
        public float WarningSparksPerSecond => Mathf.Max(0f, warningSparksPerSecond);
        public Material SkyMaterial => skyMaterial;
        public float WarningViewDistance => Mathf.Max(250f, warningViewDistance);
        public float WarningSkyCurveShare => Mathf.Clamp01(warningSkyCurveShare);
        public float WarningGroundBlendSeconds => Mathf.Max(0.1f, warningGroundBlendSeconds);
        public bool WarningDirectionGuide => warningDirectionGuide;
        public TMP_FontAsset WarningGuideFont => warningGuideFont;
        public Sprite WarningGuideCard => warningGuideCard;
        public Material CloudMaterial => cloudMaterial;
        public System.Collections.Generic.IReadOnlyList<Mesh> CloudPuffShapes => cloudPuffShapes;
        public System.Collections.Generic.IReadOnlyList<Mesh> WarningSmokeShapes => warningSmokeShapes;
        public int CloudPuffCapacity => Mathf.Clamp(cloudPuffCapacity, 8, 32);
        public int ImpactCoverPuffs => Mathf.Clamp(impactCoverPuffs, 1, CloudPuffCapacity);
        public int ImpactRisingPuffs => Mathf.Clamp(impactRisingPuffs, 0, CloudPuffCapacity - ImpactCoverPuffs);
        public int AftermathLivePuffs => Mathf.Clamp(aftermathLivePuffs, 0, CloudPuffCapacity - ImpactCoverPuffs);
        public Color CloudDustTint => cloudDustTint;
        public Color CloudSmokeTint => cloudSmokeTint;
        public Color CloudTrailTint => cloudTrailTint;
        public float CloudBillow => Mathf.Clamp(cloudBillow, 0f, 0.1f);
        public float ImpactFlashSeconds => Mathf.Max(0.01f, impactFlashSeconds);
        public float ImpactLightIntensity => Mathf.Max(0f, impactLightIntensity);
        public float ImpactLightRange => Mathf.Max(0.1f, impactLightRange);
        public float ImpactShockwaveRadius => Mathf.Max(0.5f, impactShockwaveRadius);
        public float ImpactShockwaveSeconds => Mathf.Max(0.05f, impactShockwaveSeconds);
        public float ImpactShockwaveWidth => Mathf.Max(0.01f, impactShockwaveWidth);
        public int ImpactDustParticles => Mathf.Max(0, impactDustParticles);
        public float ImpactDustClearSeconds => Mathf.Max(0.05f, impactDustClearSeconds);
        public float ImpactFlashSize => Mathf.Max(0.1f, impactFlashSize);
        public float ImpactDustDelay => Mathf.Max(0f, impactDustDelay);
        public float ImpactDustStartSeconds => Mathf.Min(ImpactDustDelay, Mathf.Max(RevealSeconds, 0.1f) * 0.25f);
        public int ImpactEjectaParticles => Mathf.Clamp(impactEjectaParticles, 0, 64);
        public float ImpactEjectaLift => Mathf.Max(0f, impactEjectaLift);
        public int ImpactFlyingDebrisCount => Mathf.Clamp(impactFlyingDebrisCount, 0, 96);
        public float ImpactFlyingDebrisSpeed => Mathf.Max(0f, impactFlyingDebrisSpeed);
        public float ImpactFlyingDebrisSeconds => Mathf.Max(0.1f, impactFlyingDebrisSeconds);
        public float ImpactShakeSeconds => Mathf.Max(0.01f, impactShakeSeconds);
        public string ImpactSoundId => string.IsNullOrEmpty(impactSoundId) ? "meteor_impact" : impactSoundId;
        public string WarningSoundId => string.IsNullOrEmpty(warningSoundId) ? "meteor_warning" : warningSoundId;
        public float WarningSoundIntervalSeconds => Mathf.Max(0.1f, warningSoundIntervalSeconds);
        public float ImpactSmokeSeconds => Mathf.Max(0.5f, impactSmokeSeconds);
        public int ImpactSmokeParticles => Mathf.Max(0, impactSmokeParticles);
        public int ImpactEmberParticles => Mathf.Max(0, impactEmberParticles);
        public float ImpactEmberSeconds => Mathf.Max(0.1f, impactEmberSeconds);
        public float ImpactEdgeFlashDistance => Mathf.Max(0f, impactEdgeFlashDistance);
        public float ImpactEdgeFlashSeconds => Mathf.Max(0.05f, impactEdgeFlashSeconds);
        public float ImpactEdgeFlashAlpha => Mathf.Clamp01(impactEdgeFlashAlpha);
        public float ImpactShakeAt(float distance)
        {
            if (distance <= Mathf.Max(0f, impactShakeStrongDistance)) return Mathf.Max(0f, impactShakeStrong);
            if (distance <= Mathf.Max(0f, impactShakeMediumDistance)) return Mathf.Max(0f, impactShakeMedium);
            if (distance <= Mathf.Max(0f, impactShakeWeakDistance)) return Mathf.Max(0f, impactShakeWeak);
            return 0f;
        }
        public float DamageRadius => Mathf.Max(0f, damageRadius);
        public float CrashRecoverySeconds => Mathf.Max(0.1f, crashRecoverySeconds);
        public float HitSpeed => Mathf.Max(0f, hitSpeed);
        public float HitLift => Mathf.Max(0f, hitLift);
        public Vector2 StrikeWindow
        {
            get
            {
                float from = Mathf.Clamp01(Mathf.Min(strikeWindow.x, strikeWindow.y));
                float to = Mathf.Clamp01(Mathf.Max(strikeWindow.x, strikeWindow.y));
                return new Vector2(from, to);
            }
        }

        public float ChanceForDay(int day) => DayChance(day, chancePerDay);

        private float DayChance(int day, float[] chances)
        {
            if (day < UnlockDay || chances == null || chances.Length == 0) return 0f;
            return Mathf.Clamp01(chances[Mathf.Min(day - UnlockDay, chances.Length - 1)]);
        }
    }
}
