using System;

namespace Titanica
{
    /// <summary>
    /// One place that announces what the player just did. The hands and bodies raise these,
    /// and the dragon helper listens so it can teach and heckle without knowing how any move works.
    /// Static events outlive a scene reload, so listeners must unsubscribe in OnDisable.
    /// </summary>
    public static class CombatEvents
    {
        public static event Action<int> Slammed;
        public static event Action HandSwapped;
        public static event Action<Enemy> Grabbed;
        public static event Action<Enemy> Crushed;
        public static event Action<Enemy> Thrown;
        public static event Action<Enemy> Flicked;
        public static event Action<Enemy> SpinThrown;
        public static event Action<Enemy> Poked;
        public static event Action<int> Clapped;
        public static event Action<int> JuggleHit;
        public static event Action<int> JuggleDropped;
        /// <summary>A flying body took down another enemy. First is the projectile, second the one it hit.</summary>
        public static event Action<Enemy, Enemy> Bowled;
        public static event Action<Enemy> WolfLatched;
        public static event Action<Enemy> WolfShaken;
        public static event Action Roared;
        public static event Action<int> Leapt;
        public static event Action BoulderThrown;

        public static void RaiseSlammed(int kills) => Slammed?.Invoke(kills);
        public static void RaiseHandSwapped() => HandSwapped?.Invoke();
        public static void RaiseGrabbed(Enemy enemy) => Grabbed?.Invoke(enemy);
        public static void RaiseCrushed(Enemy enemy) => Crushed?.Invoke(enemy);
        public static void RaiseThrown(Enemy enemy) => Thrown?.Invoke(enemy);
        public static void RaiseFlicked(Enemy enemy) => Flicked?.Invoke(enemy);
        public static void RaiseSpinThrown(Enemy enemy) => SpinThrown?.Invoke(enemy);
        public static void RaisePoked(Enemy enemy) => Poked?.Invoke(enemy);
        public static void RaiseClapped(int kills) => Clapped?.Invoke(kills);
        public static void RaiseJuggleHit(int count) => JuggleHit?.Invoke(count);
        public static void RaiseJuggleDropped(int count) => JuggleDropped?.Invoke(count);
        public static void RaiseBowled(Enemy projectile, Enemy hit) => Bowled?.Invoke(projectile, hit);
        public static void RaiseWolfLatched(Enemy wolf) => WolfLatched?.Invoke(wolf);
        public static void RaiseWolfShaken(Enemy wolf) => WolfShaken?.Invoke(wolf);
        public static void RaiseRoared() => Roared?.Invoke();
        public static void RaiseLeapt(int kills) => Leapt?.Invoke(kills);
        public static void RaiseBoulderThrown() => BoulderThrown?.Invoke();
    }
}
