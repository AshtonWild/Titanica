using System;
using UnityEngine;

namespace Titanica
{
    public enum PlayMode
    {
        Menu,
        Solo,
        Host,
        Client,
        Practice
    }

    /// <summary>Which game is running. Solo is the wave game with Pip; Host is the titan online; Client is the mage;
    /// Practice is the mage offline, against a computer giant.</summary>
    public static class GameMode
    {
        public static PlayMode Mode { get; private set; } = PlayMode.Menu;
        public static bool InMenu => Mode == PlayMode.Menu;
        public static bool Versus => Mode == PlayMode.Host || Mode == PlayMode.Client || Mode == PlayMode.Practice;
        public static bool IsMage => Mode == PlayMode.Client || Mode == PlayMode.Practice;
        /// <summary>The giant is driven by TitanBot, not by this player's keys.</summary>
        public static bool TitanIsBot => Mode == PlayMode.Practice;

        /// <summary>A screen with buttons is up (the end card). The titan must not grab the mouse back.</summary>
        public static bool CursorFree { get; set; }

        /// <summary>Raised once a mode is picked from the menu.</summary>
        public static event Action<PlayMode> Changed;

        public static void Set(PlayMode mode)
        {
            Mode = mode;
            Changed?.Invoke(mode);
        }

        // Domain reload can be off in the editor. Each play session starts at the menu.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Mode = PlayMode.Menu;
            Changed = null;
            CursorFree = false;
        }
    }
}
