using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: what a day effect's parts may touch, handed over by DayEffectDirector (scene references are
    // wired on the director, so effect prefabs stay free of scene links).
    public sealed class DayContext
    {
        public DeliverySession Session;
        public RiderMotor Rider;
        public DaySky Sky;
        public NeighborhoodEveningLights EveningLights;
        public PedestrianNetwork Pedestrians;
        public TrafficNetwork Traffic;
        public Camera View;
        public int Day;
        public System.Random Random;
    }

    // A component on a day effect prefab. Begin runs once right after the prefab is spawned; a part puts back whatever
    // global state it changed in OnDisable (the director disables an effect before replacing it).
    public interface IDayEffectPart
    {
        void Begin(DayContext context);
    }

    // Remembers each day's effect for the run (scenes reload every day), so tomorrow never repeats today.
    public static class DayEffectHistory
    {
        private static readonly Dictionary<int, string> byDay = new Dictionary<int, string>();

        public static bool TryGet(int day, out string id) => byDay.TryGetValue(day, out id);
        public static string Before(int day) => byDay.TryGetValue(day - 1, out var id) ? id : null;
        public static void Remember(int day, string id) => byDay[day] = id ?? "";
        public static void StartRun() => byDay.Clear();
    }
}
