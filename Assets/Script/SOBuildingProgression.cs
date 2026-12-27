using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Village/Building Progression")]
public sealed class SOBuildingProgression : ScriptableObject
{
    public enum EFacility { BossHall, RecruitHouse, WatchPost, Greenhouse, Infirmary, ArmouryForge }
    public EFacility Facility;

    [Serializable]
    public abstract class CSettings { }

    [Serializable]
    public sealed class CHall : CSettings
    {
        [Min(1), InspectorName("대장 기본 부대 정원")] public int SupportCapacity = 6;
        [Min(0)] public float RespawnDelay = 8;
        [Min(0)] public float TownBonusPerLevel = 10;
        [Min(0), InspectorName("대장 재교환 대기시간 (초)")] public float ExchangeCooldown = 60;
    }

    [Serializable]
    public sealed class CHouse : CSettings
    {
        [Min(1)] public int Limit = 45;
        [Min(0)] public int BuildCost = 50;
        [Min(0)] public float RefillDelay = 5;
        [Min(0)] public int RefillCost = 10;
    }

    [Serializable]
    public sealed class CWatchPost : CSettings
    {
        [Min(1)] public float[] Durability = { 500, 700, 950, 1250, 1600 };
        [Min(0)] public float[] SunpatchIncome = { 1, 2, 4, 7, 12 };
        [Min(0), InspectorName("자생지 한 곳 개척 비용")] public int CultivationCost = 240;
        [Min(1)] public int RepairCost = 60;
        [Min(0.1f)] public float RestoreSeconds = 20f;
        [Min(1)] public float RepairSafetyRadius = 10;
        [Min(0)] public float BaseRepairPercent = 1;
        [Min(0)] public float FullGuardRepairPercent = 3;
        [Range(0, 100)] public float CombatRepairEfficiency = 50;
        [Range(0, 100)] public float HitRepairEfficiency = 20;

        internal float RepairRate(int assigned, int capacity, bool combat, bool hit)
        {
            float occupancy = capacity > 0 ? Mathf.Clamp01((float)assigned / capacity) : 0;
            float efficiency = hit ? HitRepairEfficiency : combat ? CombatRepairEfficiency : 100;
            return (BaseRepairPercent + FullGuardRepairPercent * occupancy) * 0.01f * Mathf.Clamp01(efficiency * 0.01f);
        }

        [Min(0)] public float RepairDelay = 3;
        [Range(0.05f, 1)] public float FireThreshold = 0.7f;
        public ParticleSystem FireEffect;
        public COutpostStatus StatusPrefab;
        public Vector3[] Roof = {
            new(-0.72f, 3.42f, 0.7f), new(0, 4.77f, 0), new(-0.88f, 7.42f, 0.75f),
            new(-1.01f, 10.06f, 0.86f), new(-1.01f, 10.06f, 0.86f)
        };
        [Min(1), InspectorName("전초기지 기본 주둔 정원")] public int Capacity = 3;
        [Min(1)] public float DefenseRadius = 4, DetectionRadius = 12;
        [Min(0)] public float[] AttackPower = { 22, 27, 9, 10, 11 };
        [Min(0)] public float[] AttackRange = { 10, 11, 12, 13, 14 };
        [Min(0.1f)] public float AttackInterval = 1f;
        [Min(1)] public float[] MgShotsPerSecond = { 10, 12, 14 };
        [Tooltip("단계별 탑 내부 위치와 토끼 크기 (건물 배율 적용 전)")]
        public Vector4[] LookoutPose =
        {
            new(-0.707f, 1.643f, 0.7f, 2f),
            new(0, 2.744f, 0, 2f),
            new(-0.86f, 4.945f, 0.75f, 2f),
            new(-0.99f, 7.235f, 0.86f, 2f),
            new(-0.99f, 7.235f, 0.86f, 2f)
        };
    }

    [Serializable]
    public abstract class CService : CSettings
    {
        [Min(0)] public float[] Radius = { 8, 9, 10, 11, 12 };
    }

    [Serializable]
    public sealed class CGreenhouse : CService
    {
        [Min(0)] public float[] IncomePerSecond = { 0.4f, 1.3f, 3.5f, 8, 17 };
        [Min(0)] public float[] HealthPercent = { 5, 7, 9, 12, 15 };
    }

    [Serializable]
    public sealed class CClinic : CService
    {
        [Min(0)] public float[] HealPerSecond = { 1, 1.5f, 2, 3, 5 };
        public SOUnitDefinition MedicUnit;
        [Min(0)] public int[] MedicCapacity = { 1, 1, 2, 2, 3 };
        [Min(0)] public float[] SquadHealing = { 1, 1.5f, 2, 3, 4 };
        [Min(0)] public float[] MedicRadius = { 6, 6, 6, 6, 6 };
        [Min(0)] public float[] MedicDelay = { 5, 5, 5, 5, 5 };

        internal int MedicsAt(int level) => MedicCapacity == null || MedicCapacity.Length == 0 ? 0 :
            Mathf.Max(0, MedicCapacity[Mathf.Clamp(level - 1, 0, MedicCapacity.Length - 1)]);
        [Min(0)] public float[] RegenPercent = { 0.25f, 0.4f, 0.6f, 0.8f, 1 };
    }

    [Serializable]
    public sealed class CArmory : CService
    {
        [Min(0)] public float AttackPercent = 10, AttackPerResearch = 5, PenetrationPerResearch = 4;
        [Tooltip("2~5레벨 강화 시 직전 단계의 기본 공격력 보너스에 더하는 값 (%p)")]
        [Min(0)] public float[] AttackIncrease = { 5, 5, 5, 5 };
        [Min(0)] public int MagazinePerResearch = 2;
        [Min(1)] public int ResearchLevelsPerLevel = 1;
        [Min(1)] public int[] ResearchCosts = { 100, 130, 170, 220, 280, 350, 430, 520, 620, 730, 850, 980, 1120, 1270, 1430, 1430, 1430 };
        [Min(0)] public float DiscountRadius = 8;
        [Range(0, 100)] public int DiscountPercent = 20;
    }

    public static CSettings CreateSettings(EFacility facility) => facility switch
    {
        EFacility.BossHall => new CHall(),
        EFacility.RecruitHouse => new CHouse(),
        EFacility.WatchPost => new CWatchPost(),
        EFacility.Greenhouse => new CGreenhouse(),
        EFacility.Infirmary => new CClinic(),
        EFacility.ArmouryForge => new CArmory(),
        _ => throw new ArgumentOutOfRangeException(nameof(facility))
    };

    [SerializeReference] public CSettings Settings;

    [Serializable]
    public sealed class CStep
    {
        public GameObject Model;
        [Min(0)] public int Cost = 50;
        [Min(0)] public float DelayMultiplier = 0.85f;
        [Min(0), InspectorName("추가 부대 정원 / 주택 인원")] public int ExtraSupport;
        public int RefillChange;
        [Min(0)] public float ResidentHealthPercent;
        [Min(0)] public float ResidentArmor;
        [Min(0), InspectorName("추가 주둔 정원")] public int ExtraGuards = 1;
        [Min(0)] public float ExtraDefenseRadius;
        [Min(0)] public float ExtraDetectionRadius;
    }

    public struct SHouseStats
    {
        public int Residents, Cost;
        public float Delay, HealthPercent, Armor;
    }

    public SHouseStats HouseAt(int level)
    {
        CHouse house = (CHouse)Settings;
        SHouseStats stats = new SHouseStats
        {
            Residents = StartingResidents,
            Cost = house.RefillCost,
            Delay = house.RefillDelay
        };

        for (int i = 2; i <= level && i <= 5; i++)
        {
            CStep step = Step(i);
            stats.Residents += step.ExtraSupport;
            stats.Cost = Mathf.Max(0, stats.Cost + step.RefillChange);
            stats.Delay *= step.DelayMultiplier;
            stats.HealthPercent += step.ResidentHealthPercent;
            stats.Armor += step.ResidentArmor;
        }

        return stats;
    }

    public GameObject Level1;
    [Min(1)] public int StartingResidents = 1;
    public CStep Level2 = new CStep();
    public CStep Level3 = new CStep { Cost = 100 };
    public CStep Level4 = new CStep { Cost = 150 };
    public CStep Level5 = new CStep { Cost = 200 };

    public CStep Step(int level) => level switch
    {
        2 => Level2,
        3 => Level3,
        4 => Level4,
        5 => Level5,
        _ => null
    };
}
