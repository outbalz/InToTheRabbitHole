using UnityEngine;

public sealed partial class CUnitStats
{
    private float StudyCooldown(EBossSkill kind) => _hall == null ? 0 : kind switch
    {
        EBossSkill.Burst => 3 * _hall.Rank(44),
        EBossSkill.Survival => 7 * _hall.Rank(44),
        EBossSkill.Treatment => 3 * _hall.Rank(42),
        EBossSkill.Adaptation => _hall.Rank(39) <= 3 ? _hall.Value(39, .4f, .6f, .8f) : 3 - 2.2f / (1 + (_hall.Rank(39) - 3) * .02f),
        EBossSkill.Escort => _hall.Value(36, 2, 3, 4),
        EBossSkill.Suppression or EBossSkill.Rally => _hall.Value(38, 1, 1.6f, 2.2f),
        EBossSkill.Spores => _hall.Value(41, .8f, 1.2f, 1.6f),
        EBossSkill.Grenade => _hall.Value(38, .8f, 1.2f, 1.6f),
        _ => 0
    };

    internal float StudyArea(EBossSkill kind) => _hall == null ? 0 : kind switch
    {
        EBossSkill.Rally or EBossSkill.Adaptation => _hall.Value(36, 1, 1.5f, 2, .2f),
        EBossSkill.Treatment => _hall.Value(37, 1, 1.5f, 2),
        EBossSkill.Spores => _hall.Value(38, .5f, .8f, 1.1f),
        EBossSkill.Grenade => _hall.Value(37, .5f, .8f, 1.1f),
        _ => 0
    };

    private float StudyReach(EBossSkill kind) => _hall == null ? 0 : kind switch
    {
        EBossSkill.Burst => _hall.Rank(39)>0 ? _hall.Value(39,7.5f,8,9) - _owner.Definition.BossSkill.Range : 0,
        EBossSkill.Rally => _hall.Value(36, 1.5f, 2, 3),
        EBossSkill.Suppression => _hall.Value(37, .5f, 1, 1.5f),
        EBossSkill.Grenade => _hall.Value(41, 1, 1.5f, 2),
        _ => 0
    };

    private float StudyAttack(SOBossSkill skill) => _hall == null ? skill.AttackPercent : skill.Kind switch
    {
        EBossSkill.Grenade => skill.AttackPercent + _hall.Value(36, 20, 40, 60),
        EBossSkill.Suppression => skill.AttackPercent + _hall.Value(36, 20, 35, 50),
        EBossSkill.Burst => skill.AttackPercent * (1 + _hall.Value(36, 10, 16, 22) * .01f),
        _ => skill.AttackPercent
    };
}
