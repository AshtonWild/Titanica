using UnityEngine;

namespace Titanica
{
    /// <summary>The rules of the online match: what the mage can buy, what it costs, and the upgrades on offer.</summary>
    public static class Versus
    {
        public const int Rounds = 8;
        public const int BaseSlots = 8;
        public const int SlotsPerRound = 3;
        public const float DraftSeconds = 30f;
        public const float FirstDraftSeconds = 45f;
        public const float RespawnSeconds = 5f;
        public const float FireballStun = 2.5f;
        public const float FireballDamage = 6f;
        public const float BoltDamage = 1.5f;
        public const float BoltCooldown = 0.45f;
        public const float RoundHeal = 10f;

        public struct Unit
        {
            public string Name;
            public string Blurb;
            public int Cost;
            public float Scale;
            public float Speed;
            public float Damage;
            public int Armor;

            public Unit(string name, string blurb, int cost, float scale, float speed, float damage, int armor)
            {
                Name = name;
                Blurb = blurb;
                Cost = cost;
                Scale = scale;
                Speed = speed;
                Damage = damage;
                Armor = armor;
            }
        }

        // Index matches NetGame.unitPrefabs: minion, rogue, warrior, brute (a big warrior).
        public static readonly Unit[] Units =
        {
            new Unit("MINION", "Cheap and quick. Dies to anything.", 1, 1f, 1f, 1f, 0),
            new Unit("ROGUE", "Fast. Hard to catch.", 1, 0.95f, 1.35f, 0.8f, 0),
            new Unit("WARRIOR", "Slow, but shrugs off one slam.", 2, 1.1f, 0.72f, 1.3f, 1),
            new Unit("BRUTE", "Huge. Hits like a cart. Two slams.", 4, 1.8f, 0.6f, 2.6f, 2)
        };

        public enum Upgrade
        {
            BiggerArmy,
            IronPlates,
            ForcedMarch,
            SharperSteel,
            HotterHead,
            ThickSkulls,
            CheapBrutes,
            BoltStorm
        }

        public const int UpgradeCount = 8;

        public static readonly string[] UpgradeNames =
        {
            "BIGGER ARMY",
            "IRON PLATES",
            "FORCED MARCH",
            "SHARPER STEEL",
            "HOTTER HEAD",
            "THICK SKULLS",
            "CHEAP BRUTES",
            "BOLT STORM"
        };

        public static readonly string[] UpgradeBlurbs =
        {
            "+4 slots every round.",
            "Warriors and brutes take one more slam.",
            "Everyone marches 20% faster.",
            "Units hit 35% harder.",
            "Fireball stuns 1.5s longer.",
            "Minions and rogues survive one slam.",
            "Brutes cost 1 less (min 2).",
            "Bolts fire 40% faster."
        };

        /// <summary>Levels are packed four bits per upgrade into one int, so one network variable carries them all.</summary>
        public static int Level(int packed, Upgrade upgrade) => (packed >> ((int)upgrade * 4)) & 0xF;

        public static int AddLevel(int packed, Upgrade upgrade)
        {
            int level = Mathf.Min(15, Level(packed, upgrade) + 1);
            int shift = (int)upgrade * 4;
            return (packed & ~(0xF << shift)) | (level << shift);
        }

        public static int Cost(int unit, int upgrades)
        {
            int cost = Units[unit].Cost;
            if (unit == 3)
                cost = Mathf.Max(2, cost - Level(upgrades, Upgrade.CheapBrutes));
            return cost;
        }

        public static int Slots(int round, int upgrades) => BaseSlots + SlotsPerRound * (round - 1) + 4 * Level(upgrades, Upgrade.BiggerArmy);

        public static int Armor(int unit, int upgrades)
        {
            int armor = Units[unit].Armor;
            if (unit >= 2)
                armor += Level(upgrades, Upgrade.IronPlates);
            else
                armor += Level(upgrades, Upgrade.ThickSkulls);
            return armor;
        }

        public static float SpeedScale(int unit, int upgrades) => Units[unit].Speed * (1f + 0.2f * Level(upgrades, Upgrade.ForcedMarch));
        public static float DamageScale(int unit, int upgrades) => Units[unit].Damage * (1f + 0.35f * Level(upgrades, Upgrade.SharperSteel));
        public static float Stun(int upgrades) => FireballStun + 1.5f * Level(upgrades, Upgrade.HotterHead);
        public static float BoltDelay(int upgrades) => BoltCooldown / (1f + 0.4f * Level(upgrades, Upgrade.BoltStorm));

        public static int DraftCost(int[] counts, int upgrades)
        {
            int total = 0;
            for (int i = 0; i < counts.Length && i < Units.Length; i++)
                total += counts[i] * Cost(i, upgrades);
            return total;
        }
    }
}
