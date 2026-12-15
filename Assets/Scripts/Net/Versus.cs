using UnityEngine;

namespace Titanica
{
    /// <summary>The rules of the online match: what the mage can buy, what it costs, and the upgrades on offer.</summary>
    public static class Versus
    {
        public const int Rounds = 10;
        public const int BaseSlots = 8;
        public const int SlotsPerRound = 5;
        /// <summary>The mage takes this many of the four upgrade cards each round.</summary>
        public const int PicksPerRound = 2;
        public const int OfferCount = 4;
        /// <summary>The most units on the field at once. A cursed round queues the rest at the gate.</summary>
        public const int MaxAlive = 40;
        public const float DraftSeconds = 30f;
        public const float FirstDraftSeconds = 45f;
        public const float RespawnSeconds = 5f;
        public const float FireballStun = 2.5f;
        public const float FireballDamage = 6f;
        /// <summary>Lightning does no damage. It blinds the titan for a moment instead.</summary>
        public const float BoltDamage = 0f;
        public const float BoltBlind = 0.32f;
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
            /// <summary>Iron Plates (not Thick Skulls) adds to its armour.</summary>
            public bool Heavy;
            /// <summary>Bursts into bones when it dies.</summary>
            public bool Skeleton;

            public Unit(string name, string blurb, int cost, float scale, float speed, float damage, int armor, bool heavy = false, bool skeleton = true)
            {
                Heavy = heavy;
                Skeleton = skeleton;
                Name = name;
                Blurb = blurb;
                Cost = cost;
                Scale = scale;
                Speed = speed;
                Damage = damage;
                Armor = armor;
            }
        }

        // Index matches NetGame.unitPrefabs: minion, rogue, warrior, brute (a big warrior), werewolf, golem.
        // Speed and damage multiply the prefab's own numbers.
        public static readonly Unit[] Units =
        {
            new Unit("MINION", "Cheap and quick. Dies to anything.", 1, 1f, 1f, 1f, 0),
            new Unit("ROGUE", "Fast. Hard to catch.", 1, 0.95f, 1.35f, 0.8f, 0),
            new Unit("WARRIOR", "Slow, but shrugs off one slam.", 2, 1.1f, 0.72f, 1.3f, 1, true),
            new Unit("BRUTE", "Huge. Hits like a cart. Two slams.", 4, 1.8f, 0.6f, 2.6f, 2, true),
            new Unit("WEREWOLF", "Sprints in, latches on, bleeds the titan.", 3, 1.1f, 1f, 1f, 0, false, false),
            new Unit("GOLEM", "Living rock. Three slams. Crushing blows.", 5, 1.5f, 1f, 1f, 3, true, false)
        };

        public const int Werewolf = 4;
        public const int Golem = 5;

        public enum Upgrade
        {
            BiggerArmy,
            IronPlates,
            ForcedMarch,
            SharperSteel,
            HotterHead,
            ThickSkulls,
            CheapBrutes,
            BoltStorm,
            BlindingLight,
            PackHunters,
            FullMoon
        }

        public const int UpgradeCount = 11;

        public static readonly string[] UpgradeNames =
        {
            "BIGGER ARMY",
            "IRON PLATES",
            "FORCED MARCH",
            "SHARPER STEEL",
            "HOTTER HEAD",
            "THICK SKULLS",
            "CHEAP BRUTES",
            "BOLT STORM",
            "BLINDING LIGHT",
            "PACK HUNTERS",
            "FULL MOON"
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
            "Bolts fire 40% faster.",
            "Lightning blinds the titan longer.",
            "Werewolves bleed 50% harder.",
            "Two free werewolves every round."
        };

        /// <summary>Levels are packed four bits per upgrade into one long, so one network variable carries them all.</summary>
        public static int Level(long packed, Upgrade upgrade) => (int)((packed >> ((int)upgrade * 4)) & 0xF);

        public static long AddLevel(long packed, Upgrade upgrade)
        {
            long level = Mathf.Min(15, Level(packed, upgrade) + 1);
            int shift = (int)upgrade * 4;
            return (packed & ~(0xFL << shift)) | (level << shift);
        }

        public static int Cost(int unit, long upgrades)
        {
            int cost = Units[unit].Cost;
            if (unit == 3)
                cost = Mathf.Max(2, cost - Level(upgrades, Upgrade.CheapBrutes));
            return cost;
        }

        public static int Slots(int round, long upgrades) => BaseSlots + SlotsPerRound * (round - 1) + 4 * Level(upgrades, Upgrade.BiggerArmy);

        public static int Armor(int unit, long upgrades)
        {
            int armor = Units[unit].Armor;
            if (Units[unit].Heavy)
                armor += Level(upgrades, Upgrade.IronPlates);
            else
                armor += Level(upgrades, Upgrade.ThickSkulls);
            return armor;
        }

        public static float SpeedScale(int unit, long upgrades) => Units[unit].Speed * (1f + 0.2f * Level(upgrades, Upgrade.ForcedMarch));
        public static float DamageScale(int unit, long upgrades) => Units[unit].Damage * (1f + 0.35f * Level(upgrades, Upgrade.SharperSteel));
        public static float Stun(long upgrades) => FireballStun + 1.5f * Level(upgrades, Upgrade.HotterHead);
        public static float BoltDelay(long upgrades) => BoltCooldown / (1f + 0.4f * Level(upgrades, Upgrade.BoltStorm));
        public static float Blind(long upgrades) => BoltBlind * (1f + 0.5f * Level(upgrades, Upgrade.BlindingLight));
        public static float Bleed(long upgrades) => 1f + 0.5f * Level(upgrades, Upgrade.PackHunters);
        public static int FreeWolves(long upgrades) => 2 * Level(upgrades, Upgrade.FullMoon);

        /// <summary>Army counts packed a byte per unit kind, for one network message.</summary>
        public static ulong PackArmy(int[] counts)
        {
            ulong packed = 0;
            for (int i = 0; i < counts.Length && i < 8; i++)
                packed |= (ulong)Mathf.Clamp(counts[i], 0, 255) << (i * 8);
            return packed;
        }

        public static int UnpackArmy(ulong packed, int kind) => (int)((packed >> (kind * 8)) & 0xFF);

        public static int DraftCost(int[] counts, long upgrades)
        {
            int total = 0;
            for (int i = 0; i < counts.Length && i < Units.Length; i++)
                total += counts[i] * Cost(i, upgrades);
            return total;
        }
    }
}
