namespace Titanica
{
    /// <summary>The regular infantry. Replace Placeholders with a person model when you have one.</summary>
    public class Soldier : Enemy
    {
        void Reset()
        {
            speed = 3.5f;
            maxHealth = 30f;
            damage = 8f;
            attackRange = 4.2f;
            attackInterval = 1.15f;
        }
    }
}
