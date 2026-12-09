using System;
using UnityEngine.LowLevel;

namespace DeliveryRider.Editor
{
    // Hooks the bot into the player loop: one call per physics step before ScriptRunBehaviourFixedUpdate (so the rider
    // reads the bot's input in the same step, like the old bot's early FixedUpdate) and one per frame before Update.
    internal static class MeasureLoop3
    {
        private struct FixedStep { }
        private struct Frame { }

        public static void Install(Action fixedStep, Action frame)
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            Remove(ref loop);
            Insert(ref loop, typeof(UnityEngine.PlayerLoop.FixedUpdate), typeof(UnityEngine.PlayerLoop.FixedUpdate.ScriptRunBehaviourFixedUpdate),
                new PlayerLoopSystem { type = typeof(FixedStep), updateDelegate = () => fixedStep() });
            Insert(ref loop, typeof(UnityEngine.PlayerLoop.Update), typeof(UnityEngine.PlayerLoop.Update.ScriptRunBehaviourUpdate),
                new PlayerLoopSystem { type = typeof(Frame), updateDelegate = () => frame() });
            PlayerLoop.SetPlayerLoop(loop);
        }

        public static void Uninstall()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Remove(ref loop)) PlayerLoop.SetPlayerLoop(loop);
        }

        private static void Insert(ref PlayerLoopSystem loop, Type phase, Type before, PlayerLoopSystem system)
        {
            var phases = loop.subSystemList;
            for (int i = 0; i < phases.Length; i++)
            {
                if (phases[i].type != phase) continue;
                var list = phases[i].subSystemList;
                int at = Array.FindIndex(list, s => s.type == before);
                if (at < 0) throw new InvalidOperationException($"player loop has no {before.Name}");
                var grown = new PlayerLoopSystem[list.Length + 1];
                Array.Copy(list, 0, grown, 0, at);
                grown[at] = system;
                Array.Copy(list, at, grown, at + 1, list.Length - at);
                phases[i].subSystemList = grown;
                loop.subSystemList = phases;
                return;
            }
            throw new InvalidOperationException($"player loop has no {phase.Name}");
        }

        private static bool Remove(ref PlayerLoopSystem loop)
        {
            bool removed = false;
            var phases = loop.subSystemList;
            if (phases == null) return false;
            for (int i = 0; i < phases.Length; i++)
            {
                var list = phases[i].subSystemList;
                if (list == null) continue;
                var kept = Array.FindAll(list, s => s.type != typeof(FixedStep) && s.type != typeof(Frame));
                if (kept.Length == list.Length) continue;
                phases[i].subSystemList = kept;
                removed = true;
            }
            loop.subSystemList = phases;
            return removed;
        }
    }
}
