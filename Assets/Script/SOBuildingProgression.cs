using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Village/Building Progression")]
public sealed class SOBuildingProgression : ScriptableObject
{
    public enum EFacility { BossHall, RecruitHouse, WatchPost, Greenhouse, Infirmary, ArmouryForge }
    public EFacility Facility;
    [Serializable]
    public sealed class CStep
    {
        public GameObject Model;
        [Min(0)] public int Cost = 50;
        [Min(0)] public float DelayMultiplier = 0.85f;
        [Min(0)] public int ExtraSupport;
        [Min(0)] public int RefillDiscount;
        [Min(0)] public int ExtraGuards = 1;
        [Min(0)] public float ExtraDefenseRadius;
        [Min(0)] public float ExtraDetectionRadius;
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
