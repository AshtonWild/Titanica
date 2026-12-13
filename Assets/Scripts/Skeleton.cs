namespace Titanica
{
    /// <summary>Slow, and they arrive in clumps. Same joint layout as a soldier, thinner bones.</summary>
    public class Skeleton : Enemy
    {
        void Reset()
        {
            speed = 2.25f;
            maxHealth = 22f;
            damage = 6f;
            attackRange = 3.8f;
            attackInterval = 1.05f;
        }
    }
}
