namespace Titanica
{
    /// <summary>Faster and meaner. The rig is a horse with a rider on the back.</summary>
    public class HorseRider : Enemy
    {
        void Reset()
        {
            speed = 6.4f;
            maxHealth = 50f;
            damage = 16f;
            attackRange = 5.1f;
            attackInterval = 1.25f;
        }
    }
}
