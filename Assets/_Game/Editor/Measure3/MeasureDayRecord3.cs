using System.Collections.Generic;
using System.Linq;

namespace DeliveryRider.Editor
{
    // One call from accept to deliver, in game seconds.
    internal sealed class MeasureCall3
    {
        public int number;
        public double acceptAt, pickupAt = -1, deliverAt = -1, acceptDayElapsed;
        public float distance, timeLimit;
        public int onTimeReward, lateReward, reward, stars;
        public bool late, overtime;
        public string pickupZone, destinationZone;
        public int accidents, foodDrops, thefts, phoneDrops, stuckEvents, safeRecoveries;
        public double accidentSeconds, slipSeconds, carriedSeconds;

        public double PickupLeg => pickupAt >= 0 ? pickupAt - acceptAt : -1;
        public double DeliveryLeg => deliverAt >= 0 && pickupAt >= 0 ? deliverAt - pickupAt : -1;
        public double Total => deliverAt >= 0 ? deliverAt - acceptAt : -1;

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["n"] = number, ["acceptDayT"] = acceptDayElapsed, ["distance"] = distance, ["limit"] = timeLimit,
            ["pickupLeg"] = PickupLeg, ["deliveryLeg"] = DeliveryLeg, ["total"] = Total,
            ["late"] = late, ["reward"] = reward, ["stars"] = stars, ["overtime"] = overtime,
            ["from"] = pickupZone, ["to"] = destinationZone,
            ["accidents"] = accidents, ["accidentSec"] = accidentSeconds, ["slipSec"] = slipSeconds, ["carriedSec"] = carriedSeconds,
            ["foodDrops"] = foodDrops, ["thefts"] = thefts, ["phoneDrops"] = phoneDrops,
            ["stuck"] = stuckEvents, ["safeRecoveries"] = safeRecoveries,
        };
    }

    // Everything measured for one (start day, seed) run. Seconds are game seconds unless named real.
    internal sealed class MeasureDayRecord3
    {
        public int day, seed, hazardSeed;
        public bool inlineRequested, inlineApplied, realtime, jumpDogs, fight;
        public string plan;
        public float riderSpeed, riderSpeedEnd, limitRunSpeed, timeScale;
        public string[] openZones = new string[0];
        public double dayLength, dayElapsed, gameSeconds, realSeconds;
        public bool settled;
        public string aborted;
        public int completed, onTime, late, accepted, callOpens, noCandidateFrames;
        public long money, moneyOnTime, moneyLate, livingCost, debtAdded, stars;
        // 퇴치·체공·위험 수당 paid today (inside money).
        public int bonusMoney;
        public bool police;
        public int policeCatches, policeInspections, policeAppearances;
        public int dogJumps, aheadPunches;
        // Growth build of the run (-growthStars / -growthPreset) and the tree actions the bot used.
        public string growthPreset = "", growthBuild = "", growthProblems = "", star = "";
        public long growthStars;
        public int growthPointsSpent, growthPointsTotal, starUses, breakFrees, breakFreePresses;
        public int accidents, slips, carries, zoneHops, foodDrops, thefts, phoneDrops, pigeonFlocks, punches;
        public double accidentSeconds, slipSeconds, carriedSeconds, zoneHopSeconds, foodDroppedSeconds, theftSeconds, phoneMissingSeconds, idleSeconds;
        public double distance, carriedDistance;
        public int stuckEvents, safeRecoveries, noProgressRecoveries;
        public double stuckSeconds;
        public readonly List<string> stuckNotes = new List<string>();
        public readonly SortedDictionary<string, int> hits = new SortedDictionary<string, int>();
        public readonly SortedDictionary<string, int> mishaps = new SortedDictionary<string, int>();
        public readonly SortedDictionary<string, int> carriedBy = new SortedDictionary<string, int>();
        public readonly SortedDictionary<string, int> placed = new SortedDictionary<string, int>();
        public readonly List<MeasureCall3> calls = new List<MeasureCall3>();

        public double Overtime => System.Math.Max(0, dayElapsed - dayLength);
        private IEnumerable<MeasureCall3> Done => calls.Where(c => c.deliverAt >= 0);

        public static void Count(IDictionary<string, int> bag, string key) => bag[key] = bag.TryGetValue(key, out int n) ? n + 1 : 1;

        public double MeanCallSeconds => Done.Any() ? Done.Average(c => c.Total) : 0;

        public string Summary()
        {
            string variant = $"plan={plan}{(jumpDogs ? " jumpDogs" : "")}{(fight ? " fight" : "")}{(realtime ? " realtime" : "")} ";
            double perCall = completed > 0 ? accidentSeconds / completed : accidentSeconds;
            return $"[Measure3] day{day} seed{seed} {variant}speed={riderSpeed:0.#}{(inlineRequested ? (inlineApplied ? " inline" : " inline(n/a)") : "")} settled={settled}{(aborted != null ? " aborted=" + aborted : "")} " +
                   $"calls={completed} meanCall={MeanCallSeconds:0.0}s late={late}/{completed} stars={stars} money={money:N0} (onTime {moneyOnTime:N0}, late {moneyLate:N0}, bonus {bonusMoney:N0}) " +
                   $"living={livingCost:N0} net={money - livingCost:N0} accidents={accidents} accidentSec={accidentSeconds:0.0} ({perCall:0.0}/call) slips={slips} carried={carries} dogJumps={dogJumps} " +
                   $"overtime={Overtime:0.0}s food={foodDrops} phone={phoneDrops} theft={thefts} dist={distance:0}m stuck={stuckEvents} R={safeRecoveries} " +
                   $"star={(star.Length > 0 ? star : "-")} starUses={starUses} breakFrees={breakFrees} build={growthBuild} points={growthPointsSpent}/{growthPointsTotal}{(growthProblems.Length > 0 ? " PROBLEMS=" + growthProblems : "")} " +
                   $"game={gameSeconds:0}s real={realSeconds:0}s";
        }

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["tool"] = "measure3", ["plan"] = plan, ["jumpDogs"] = jumpDogs, ["fight"] = fight, ["aheadPunches"] = aheadPunches,
            ["police"] = police, ["policeCatches"] = policeCatches, ["policeInspections"] = policeInspections, ["policeAppearances"] = policeAppearances,
            ["startDay"] = day, ["seed"] = seed, ["hazardSeed"] = hazardSeed,
            ["inlineRequested"] = inlineRequested, ["inlineApplied"] = inlineApplied, ["riderSpeed"] = riderSpeed, ["riderSpeedEnd"] = riderSpeedEnd, ["limitRunSpeed"] = limitRunSpeed, ["timeScale"] = timeScale, ["realtime"] = realtime,
            ["openZones"] = openZones,
            ["settled"] = settled, ["aborted"] = aborted,
            ["dayLength"] = dayLength, ["dayElapsed"] = dayElapsed, ["overtimeSeconds"] = Overtime,
            ["callsCompleted"] = completed, ["callsAccepted"] = accepted, ["onTime"] = onTime, ["late"] = late,
            ["callSeconds"] = Done.Select(c => c.Total).ToList(),
            ["pickupLegSeconds"] = Done.Select(c => c.PickupLeg).ToList(),
            ["deliveryLegSeconds"] = Done.Select(c => c.DeliveryLeg).ToList(),
            ["callDistances"] = Done.Select(c => (double)c.distance).ToList(),
            ["callLimits"] = Done.Select(c => (double)c.timeLimit).ToList(),
            ["meanCallSeconds"] = MeanCallSeconds,
            ["starsGained"] = stars,
            ["money"] = money, ["moneyOnTime"] = moneyOnTime, ["moneyLate"] = moneyLate, ["bonusMoney"] = bonusMoney,
            ["livingCost"] = livingCost, ["debtAdded"] = debtAdded, ["net"] = money - livingCost,
            ["accidents"] = accidents, ["accidentSeconds"] = accidentSeconds,
            ["slips"] = slips, ["slipSeconds"] = slipSeconds,
            ["carries"] = carries, ["carriedSeconds"] = carriedSeconds, ["carriedBy"] = carriedBy,
            ["zoneHops"] = zoneHops, ["zoneHopSeconds"] = zoneHopSeconds,
            ["foodDrops"] = foodDrops, ["foodDroppedSeconds"] = foodDroppedSeconds,
            ["phoneDrops"] = phoneDrops, ["phoneMissingSeconds"] = phoneMissingSeconds,
            ["thefts"] = thefts, ["theftSeconds"] = theftSeconds, ["pigeonFlocks"] = pigeonFlocks,
            ["hits"] = hits, ["mishaps"] = mishaps, ["placed"] = placed,
            ["distanceMeters"] = distance, ["carriedMeters"] = carriedDistance,
            ["growthPreset"] = growthPreset, ["growthBuild"] = growthBuild, ["growthStars"] = growthStars,
            ["growthPointsSpent"] = growthPointsSpent, ["growthPointsTotal"] = growthPointsTotal, ["growthProblems"] = growthProblems,
            ["star"] = star, ["starUses"] = starUses, ["breakFrees"] = breakFrees, ["breakFreePresses"] = breakFreePresses,
            ["dogJumps"] = dogJumps, ["punches"] = punches, ["callScreenOpens"] = callOpens, ["noCandidateFrames"] = noCandidateFrames,
            ["idleSeconds"] = idleSeconds,
            ["stuckEvents"] = stuckEvents, ["stuckSeconds"] = stuckSeconds,
            ["safeRecoveries"] = safeRecoveries, ["noProgressRecoveries"] = noProgressRecoveries, ["stuckNotes"] = stuckNotes,
            ["gameSeconds"] = gameSeconds, ["realSeconds"] = realSeconds,
            ["calls"] = calls.Select(c => (object)c.ToJson()).ToList(),
        };
    }
}
