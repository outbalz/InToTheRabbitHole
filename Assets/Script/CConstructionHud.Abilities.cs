using System.Text;
using UnityEngine;

public sealed partial class CConstructionHud
{
    private static (string passive, string auto) AbilityIds(SOBossSkill skill) => skill == null ? ("K40", "K34") : skill.Kind switch
        {
            EBossSkill.Suppression => ("B01", "B02"),
            EBossSkill.Survival => ("B04", "B05"),
            EBossSkill.Burst => ("B07", "B08"),
            EBossSkill.Spores => ("B10", "B11"),
            EBossSkill.Adaptation => ("B13", "B14"),
            EBossSkill.Treatment => ("B16", "B17"),
            EBossSkill.Rally => ("B19", "B20"),
            EBossSkill.Grenade => ("B22", "B23"),
            EBossSkill.Escort => ("B25", "B26"),
            _ => ("K40", "K34")
        };

    private string AbilityDetails(SOUnitDefinition unit, CUnitStats live, CRecruitmentBuilding hall)
    {
        SOBossSkill skill = unit.BossSkill;
        bool researched = hall != null && hall.HallSettings != null;
        float passive = live?.PassivePower ?? (researched ? hall.PassivePower : 1);
        float power = live?.SkillPower ?? (researched ? hall.SkillPower : 1);
        string Level(int index) => researched ? $"  연구 {hall.BranchCount(index)}회" : "";
        StringBuilder text = new(320);
        (string passiveId, string autoId) = AbilityIds(skill);
        text.Append($"<color=#FFE5AC>[{passiveId}|패시브 효과]{Level(1)}</color>\n{unit.PassiveDescription}");

        foreach (SOUnitEffect aura in unit.PassiveEffects)
        {
            if (aura == null)
            {
                continue;
            }

            bool squad = aura.Target == EEffectTarget.Squad;
            string scope = squad ? "소속 부대" : $"패시브 효과 범위 {aura.Radius + (live?.StudyRadius ?? 0):0.##}m";
            text.Append($"\n{scope}  {ModifierText(aura, squad ? 1 : passive)}");
        }

        if (skill != null && skill.Kind == EBossSkill.Survival)
        {
            text.Append($"\n단독 행동 판정 반경 {skill.IsolationRadius:0.##}m  {ModifierText(skill.Isolated, passive)}");
        }

        if (skill != null && skill.Kind == EBossSkill.Escort && _construction.ResearchSettings is CArmoryOption settings)
        {
            int discount = Mathf.Min(100, Mathf.RoundToInt(settings.DiscountPercent * passive));
            text.Append($"\n패시브 효과 범위 {settings.DiscountRadius:0.##}m  연구 비용 −{discount}%");
        }

        text.Append($"\n\n<color=#FFE5AC>자동시전  ·  [{autoId}|{unit.AutoSkillName}]{Level(2)}</color>\n{unit.AutoSkillDescription}");

        if (skill == null)
        {
            return text.ToString();
        }

        bool Owned(ELeaderReward id) => researched && live != null && live.Has(id);
        float radius = live?.Calculate(EStatType.AreaRadius, skill.Radius + live.StudyArea(skill.Kind)) ?? skill.Radius;
        float cooldown = live?.CooldownFor(skill) ?? Mathf.Max(0.25f, skill.Cooldown);
        text.Append($"\n재사용 대기시간 {cooldown:0.##}초");

        if (live != null && live.CooldownLeft > 0)
        {
            text.Append($" (남은 대기시간 {Mathf.CeilToInt(live.CooldownLeft)}초)");
        }

        if (skill.Kind != EBossSkill.Survival && skill.Kind != EBossSkill.Escort)
        {
            if (skill.Kind != EBossSkill.Treatment)
            {
                text.Append($"  ·  시전 거리 {skill.Range:0.##}m");
            }

            text.Append(skill.IsFan ? $"  ·  부채꼴 {skill.Spread(live):0.##}°" : $"  ·  효과 반경 {radius:0.##}m");
        }

        if (skill.Kind == EBossSkill.Escort)
        {
            text.Append($"  ·  {CResourceText.Carrot} {skill.CarrotCost}개");
        }
        else if (skill.Kind == EBossSkill.Survival)
        {
            text.Append($"  ·  체력 {skill.HealthThreshold:0.#}% 이하");
        }
        else if (skill.Kind == EBossSkill.Spores)
        {
            text.Append($"  ·  지속시간 {skill.FieldSeconds:0.##}초");
        }
        else if (skill.Kind == EBossSkill.Adaptation)
        {
            float wait = Owned(ELeaderReward.Warmup) ? _shrine.Values.WarmupWait : skill.Cooldown;
            text.Append($"  ·  교전 {wait:0.##}초 후");
        }

        if (skill.AttackPercent > 0)
        {
            float percent = skill.AttackPercent * power;
            float attack = live?.Get(EStatType.AttackPower) ?? unit.Weapon.AttackPower;
            text.Append($"\n공격력 계수 {percent:0.##}% (방어 전 {attack * percent / 100:0.##})");

            if (skill.Kind != EBossSkill.Grenade)
            {
                text.Append(Owned(ELeaderReward.Fourth) ? " × 4회" : " × 3회");
            }
        }

        if (skill.HealAmount > 0)
        {
            text.Append($"\n체력 회복 +{skill.HealAmount * power:0.##}");
        }

        SOUnitEffect effect = skill.Effect;

        if (effect != null)
        {
            text.Append("\n").Append(ModifierText(effect, power));

            if (effect.Duration > 0)
            {
                float seconds = effect.Duration + (Owned(ELeaderReward.Experience) ? _shrine.Values.ExperienceExtra : 0);
                text.Append($"  ·  {seconds:0.##}초");
            }

            if (effect.Stacking == EStackPolicy.Stack)
            {
                int extra = Owned(ELeaderReward.Journal) ?
                    Mathf.Min(_shrine.Values.JournalCount, hall.Completed / 6) : 0;
                text.Append($"  ·  최대 {effect.MaxStacks + extra}중첩");
            }
        }

        if (researched && _shrine != null && !string.IsNullOrEmpty(_shrine.RewardNames(skill.Kind)))
        {
            text.Append($"\n<color=#FFE5AC>신단</color>  {_shrine.RewardNames(skill.Kind)}");
        }

        return text.ToString();
    }

    private static string ModifierText(SOUnitEffect effect, float power)
    {
        if (effect == null)
        {
            return "";
        }

        StringBuilder text = new();

        foreach (SStatModifier mod in effect.Modifiers)
        {
            string label = mod.Stat switch
            {
                EStatType.MaximumHealth => "최대 체력",
                EStatType.AttackPower => "공격력",
                EStatType.Armor => "방어력",
                EStatType.MoveSpeed => effect.IsDebuff && mod.Value < 0 ? "둔화 · 이동 속도" : "이동 속도",
                EStatType.ArmorPenetration => "관통력",
                EStatType.StatusDamage => "상태이상인 적에게 주는 피해",
                EStatType.DamageReduction => "받는 피해 감소",
                EStatType.AreaRadius => "효과 반경",
                _ => mod.Stat.ToString()
            };

            if (mod.Stat == EStatType.Stun)
            {
                return "경직";
            }

            if (text.Length > 0)
            {
                text.Append(" · ");
            }

            float value = mod.Value * power;

            if (mod.Type == EModifierType.Multiply)
            {
                text.Append($"{label} ×{Mathf.Pow(Mathf.Max(0, mod.Value), power):0.##}");
                continue;
            }

            bool percent = mod.Type == EModifierType.AddPercent ||
                mod.Stat is EStatType.StatusDamage or EStatType.DamageReduction;

            if (mod.Stat == EStatType.DamageReduction)
            {
                value = Mathf.Clamp(value, -100, 100);
            }

            text.Append($"{label} {value:+0.##;-0.##;0}");

            if (mod.Stat == EStatType.ArmorPenetration && mod.Type == EModifierType.Flat)
            {
                text.Append("%p");
            }
            else if (percent)
            {
                text.Append('%');
            }
        }

        return text.ToString();
    }
}
