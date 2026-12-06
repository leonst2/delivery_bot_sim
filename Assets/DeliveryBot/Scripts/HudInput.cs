using System.Collections.Generic;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Keyboard gate for the HUD. An overlay that needs the keyboard (for example the mission setup
    /// overlay) calls <see cref="Block"/> while it is visible and <see cref="Unblock"/> when it hides.
    /// Robot driving and the panel hotkeys read <see cref="KeyboardBlocked"/> and treat a blocked gate
    /// like "no key held". The gate is owner-keyed, so several overlays can't unblock each other: it is
    /// open only when no owner holds it. Esc (mission cancel) is deliberately not gated.
    /// </summary>
    public static class HudInput
    {
        static readonly HashSet<object> s_Owners = new HashSet<object>();

        /// <summary>True while at least one owner holds the gate.</summary>
        public static bool KeyboardBlocked => s_Owners.Count > 0;

        /// <summary>Closes the gate for <paramref name="owner"/>. Repeated calls with the same owner count once.</summary>
        public static void Block(object owner)
        {
            if (owner != null) s_Owners.Add(owner);
        }

        /// <summary>Releases the gate for <paramref name="owner"/>; it opens when no other owner holds it.</summary>
        public static void Unblock(object owner)
        {
            if (owner != null) s_Owners.Remove(owner);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Owners.Clear();
    }
}
