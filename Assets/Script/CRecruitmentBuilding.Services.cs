using UnityEngine;

internal struct SProductionBonus
{
    internal float Health, Regen, Attack, Penetration;
    internal float ArmorPercent, FlatArmor, MovePercent, UnattendedReduction;
    internal int Magazine;

    internal bool Matches(SProductionBonus other) => Health == other.Health && Regen == other.Regen &&
        Attack == other.Attack && Penetration == other.Penetration && Magazine == other.Magazine &&
        ArmorPercent == other.ArmorPercent && FlatArmor == other.FlatArmor && MovePercent == other.MovePercent &&
        UnattendedReduction == other.UnattendedReduction;
}

public sealed partial class CRecruitmentBuilding
{
    private CVillageConstruction _village;
    private SProductionBonus _bonus;
    private CRecruitmentBuilding _supply;
    private SOUnitDefinition _shotgun;
    private float _shotgunAttack;
    internal CSettlement Settlement { get; set; }
    internal float HallScale => HallScaleAt(Level);
    internal float HallScaleAt(int level) =>
        (HallSettings?.Progression == null ? 1 : 1 + Mathf.Max(0, level - 1) * HallSettings.TownBonusPerLevel * .01f) *
        (Granted(EFacilityReward.Local) ? 1 + Rules.LocalBonus * .01f : 1);
    internal int HallDiscount => Mathf.Clamp(Mathf.RoundToInt((Hall?.CostDiscount ?? 0) * HallScale), 0, 100);
    internal SOUnitDefinition.CHallBonus Hall => BossDefinition?.HallBonus;

    private SOUnitDefinition NextRecruit()
    {
        if (!IsHouse)
        {
            return _definition;
        }

        bool supplied = _supply != null && _supply.isActiveAndEnabled;

        if (_shotgun != null && (!supplied || !_supply.Settlement.WeaponSelected))
        {
            return _shotgun;
        }

        return supplied ? _supply.Armory.Recruit(_supply.WeaponChoice) ?? _definition : _definition;
    }

    private SProductionBonus ProductionFor(SOUnitDefinition definition)
    {
        SProductionBonus total = _bonus;

        if (_shotgun != null && definition == _shotgun)
        {
            total.Attack += _shotgunAttack;
        }

        return total;
    }

    private void ApplyProduction(CUnitManager unit)
    {
        SProductionBonus total = ProductionFor(unit.Definition);

        if (HallSettings != null)
        {
            unit.SetSquadResearch(0);
            unit.Stats.BindHall(this, _wallet.Shrine, _village);
            unit.Stats.SetResearch(PassivePower, SkillPower);
        }

        unit.Stats.Home = this;
        unit.Stats.SetProduction(total);
    }

    internal SProductionBonus NextRecruitInfo(out string weapon)
    {
        SOUnitDefinition recruit = NextRecruit();
        CArmoryOption armory = _supply != null ? _supply.Armory : null;
        weapon = recruit != null && (recruit == _shotgun || recruit == armory?.Shotgun) ? "산탄총" :
            recruit != null && recruit == armory?.Automatic ? "자동소총" : "소총";
        return ProductionFor(recruit);
    }

    private int[] ResearchLevels => _village.ArmoryResearch;
    internal CServiceOption Service { get; private set; }
    internal CArmoryOption Armory => Service as CArmoryOption;
    internal float Radius => CServiceOption.At(Service.Radius, Level);
    internal int WeaponChoice => Settlement.Weapon;
    internal int ResearchCap => _village.ArmoryCap;
    internal int LimitFor(int index) => _village.ResearchLimit(index);
    internal float ResearchAttack => ResearchLevels[0] * Armory.AttackPerResearch * _village.ResearchMultiplier;
    internal bool Supplied => _supply != null && _supply.isActiveAndEnabled;
    internal CArmoryOption Equipment => Supplied ? _supply.Armory : null;
    internal int ResearchLevel(int index) => ResearchLevels[index];

    internal void ConfigureService(CServiceOption service)
    {
        Service = service;
        _teamId = service.TeamId;
    }

    internal void ChooseWeapon(int index)
    {
        if (Armory != null && index >= 0 && index < 3 && Armory.Recruit(index) != null)
        {
            Settlement.Weapon = index;
            Settlement.WeaponSelected = true;
            _village.RefreshServices();
        }
    }

    private bool _sponsored;
    private SStudyTag _sponsorTag;
    internal int Discount
    {
        get
        {
            CArmoryOption settings = Armory ?? _village.ResearchSettings;
            int discount = 0;
            _sponsored = false;
            _sponsorTag = default;

            if (settings?.DiscountLeader != null && CPathableGridHandler.HasInstance &&
                CPathableGridHandler.Instance.Navigation != null)
            {
                foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (unit.IsAlive && unit.TeamId == _teamId && unit.Definition == settings.DiscountLeader &&
                        (CNavigationScheduler.PlanarDistanceSquared(transform.position, unit.transform.position)
                            <= settings.DiscountRadius * settings.DiscountRadius ||
                            unit.Stats.Home is CRecruitmentBuilding home && home.Settlement == Settlement && home.Rank(18) > 0))
                    {
                        CRecruitmentBuilding sponsor = unit.Stats.Home;
                        if (sponsor != null && sponsor != this && sponsor.Rank(35) > 0)
                        {
                            _sponsored = true;
                            _sponsorTag = new SStudyTag(sponsor, 35);
                        }
                        float extra = sponsor == null ? 0 : Armory != null ? sponsor.Value(19, 5, 9, 13) :
                            sponsor == this ? sponsor.Value(20, 5, 9, 13) : sponsor.Rank(35) * 10;
                        discount = Mathf.Max(discount, Mathf.RoundToInt(settings.DiscountPercent + extra));
                    }
                }
            }

            return Mathf.Min(100, discount);
        }
    }

    internal int ResearchCost(int discount) => Mathf.CeilToInt(
        Armory.ResearchCost(_village.CompletedArmoryResearch) * ((100 - discount) / 100f));

    internal void Research(int index)
    {
        if (!isActiveAndEnabled || Armory == null || index < 0 || index >= 3 ||
            ResearchLevels[index] >= LimitFor(index) || !_wallet.TrySpend(ResearchCost(Discount), "무기고 연구"))
        {
            return;
        }

        _village.Invest(index);
    }

    internal void RefreshProduction(System.Collections.Generic.IReadOnlyList<CRecruitmentBuilding> buildings)
    {
        if (BossDefinition != null)
        {
            SyncMedics(buildings);
        }

        SProductionBonus bonus = default;
        SProductionBonus halls = default;
        SOUnitDefinition shotgun = null;
        float shotgunAttack = 0;
        _supply = null;
        float closest = float.PositiveInfinity;

        for (int i = 0; i < buildings.Count; i++)
        {
            CRecruitmentBuilding source = buildings[i];

            if (source == null || !source.isActiveAndEnabled || source._teamId != _teamId ||
                (IsOutpost && source.Armory == null))
            {
                continue;
            }

            float d = CNavigationScheduler.PlanarDistanceSquared(transform.position, source.transform.position);

            if (source.Service is CGreenhouseOption
                ? d > source.Radius * source.Radius
                : source.Settlement != Settlement)
            {
                continue;
            }

            if ((IsHouse || Service is CClinicOption) && source.Hall is SOUnitDefinition.CHallBonus hall)
            {
                halls.Health = Mathf.Max(halls.Health, hall.HealthPercent * source.HallScale);
                halls.Attack = Mathf.Max(halls.Attack, hall.AttackPercent * source.HallScale);
                halls.ArmorPercent = Mathf.Max(halls.ArmorPercent, hall.ArmorPercent * source.HallScale);
                halls.FlatArmor = Mathf.Max(halls.FlatArmor, hall.FlatArmor * source.HallScale);
                halls.MovePercent = Mathf.Max(halls.MovePercent, hall.MovePercent * source.HallScale);

                halls.UnattendedReduction = Mathf.Max(halls.UnattendedReduction,
                    Mathf.Min(100, hall.UnattendedReduction * source.HallScale));

                if (IsHouse && hall.Shotgun != null && hall.ShotgunAttackPercent * source.HallScale >= shotgunAttack)
                {
                    shotgun = hall.Shotgun;
                    shotgunAttack = hall.ShotgunAttackPercent * source.HallScale;
                }

                continue;
            }

            switch (source.Service)
            {
                case CClinicOption clinic:
                    bonus.Regen = Mathf.Max(bonus.Regen, CServiceOption.At(clinic.RegenPercent, source.Level));
                    break;
                case CGreenhouseOption farm:
                    bonus.Health = Mathf.Max(bonus.Health, CServiceOption.At(farm.HealthPercent, source.Level));
                    break;
                case CArmoryOption armory:
                    float leaderBonus = HallSettings != null ? 5 * Mathf.Clamp(source.Level - 1, 0, 4) : 0;
                    bonus.Attack = Mathf.Max(bonus.Attack, source.ArmoryAttack(source.Level) + leaderBonus);
                    if (IsOutpost && Granted(EFacilityReward.Support))
                    {
                        bonus.Attack += armory.BaseAttackPercent(source.Level) * Rules.SupportRatio * 0.01f;
                    }

                    bonus.Magazine = Mathf.Max(bonus.Magazine, source.ResearchLevels[1] * armory.MagazinePerResearch);
                    bonus.Penetration = Mathf.Max(bonus.Penetration, source.ResearchLevels[2] * armory.PenetrationPerResearch);

                    if (d < closest)
                    {
                        closest = d;
                        _supply = source;
                    }

                    break;
            }
        }

        bonus.Health += halls.Health;
        bonus.Attack += halls.Attack;
        bonus.ArmorPercent = halls.ArmorPercent;
        bonus.FlatArmor = halls.FlatArmor;
        bonus.MovePercent = halls.MovePercent;
        bonus.UnattendedReduction = halls.UnattendedReduction;

        if (IsHouse)
        {
            SOBuildingProgression.SHouseStats stats = HouseStats(Level);
            bonus.Health += stats.HealthPercent;
            bonus.FlatArmor += stats.Armor;
        }

        if (_bonus.Matches(bonus) && _shotgun == shotgun && _shotgunAttack == shotgunAttack)
        {
            return;
        }

        _bonus = bonus;
        _shotgun = shotgun;
        _shotgunAttack = shotgunAttack;

        foreach (CRecruit slot in _recruits)
        {
            if (slot.Alive)
            {
                ApplyProduction(slot.Unit);
            }
        }
    }

    private float ArmoryAttack(int level) => Armory.BaseAttackPercent(level) + ResearchAttack;

    internal string ServiceDescription(int level)
    {
        string range = $"{CServiceOption.At(Service.Radius, level):0.#}m";

        return Service switch
        {
            CGreenhouseOption farm => $"공급 범위 {range}  ·  {CResourceText.Carrot} +{CServiceOption.At(farm.IncomePerSecond, level) * _wallet.Shrine.GreenhouseMultiplier:0.##}/초\n출신 유닛 최대 체력 +{CServiceOption.At(farm.HealthPercent, level):0.#}%",
            CClinicOption clinic => $"[K54|반경] {range} · 체력 회복 {CServiceOption.At(clinic.HealPerSecond, level) * (1 + Settlement.Policy[4] * 0.01f):0.#}/초\n의무병 {clinic.Stats.MedicsAt(level)}명 · {CServiceOption.At(clinic.Stats.MedicRadius, level):0.#}m · 총 {CServiceOption.At(clinic.Stats.SquadHealing, level):0.##}/초\n무료 충원 {CServiceOption.At(clinic.Stats.MedicDelay, level):0.#}초 · 체력 재생 +{CServiceOption.At(clinic.RegenPercent, level):0.##}%/초",
            CArmoryOption armory => $"[K52|정착지] 공격력 +{ArmoryAttack(level):0.##}% · 대장 추가 +{5 * Mathf.Clamp(level - 1, 0, 4)}% · 연구 상한 Lv.{Mathf.Max(ResearchCap, level * armory.ResearchLevelsPerLevel)}\n" +
                $"기본 +{armory.BaseAttackPercent(level):0.##}% · 공유 연구 +{ResearchAttack:0.##}%",
            _ => ""
        };
    }
}
