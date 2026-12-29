using System.Collections.Generic;
using UnityEngine;
using F = EFacilityReward;

public sealed partial class CUnitStats
{
    internal CRecruitmentBuilding Home;
    private float _lastAttack = float.NegativeInfinity, _nextReload, _captainEnd;
    private float _nextTrainingSlow, _nextTrainingPush, _volleyEnd;
    private float _guardAttack, _guardArmor;
    private Dictionary<CSettlement, CFocus> _focus;
    private Dictionary<(int, int), Queue<float>> _series;

    private sealed class CFocus
    {
        internal readonly List<(int Id, int Version, float At)> Hits = new();
        internal float Until;
    }

    private void ResetFacilities()
    {
        Home = null;
        _residentBorn = Time.time;
        _reserveTime = _veteranPower = _jointSpeed = 0;
        _trained = _firstArrival = false;
        _lastAttack = float.NegativeInfinity;
        _nextReload = _captainEnd = _nextTrainingSlow = _nextTrainingPush = _volleyEnd = 0;
        _guardAttack = _guardArmor = 0;
        _focus?.Clear();
        _series?.Clear();
    }

    internal void RefreshGuard()
    {
        CRecruitmentBuilding post = _owner.AssignedOutpost;
        bool active = post != null && !post.IsRuined && post.Granted(F.Guard) &&
            Distance(post.transform.position, _owner) <= post.Rules.GuardRadius * post.Rules.GuardRadius;
        float attack = active ? post.Rules.GuardAttack : 0;
        float armor = active ? post.Rules.GuardArmor : 0;

        if (_guardAttack != attack || _guardArmor != armor)
        {
            _guardAttack = attack;
            _guardArmor = armor;
            Invalidate(EStatType.AttackPower);
            Invalidate(EStatType.Armor);
        }
    }

    internal void TickFacilities(float now)
    {
        TickStudyEffects(now);
        if (_owner.AssignedOutpost != null || _guardArmor != 0 || _guardAttack != 0)
        {
            RefreshGuard();
        }

        if (Home == null || !Home.Supplied || !Home.Granted(F.Reload) || now < _nextReload ||
            now - _lastAttack < Home.Rules.ReloadWait || _owner.Combat.State == EUnitCombatState.Reload)
        {
            return;
        }

        _nextReload = now + 1;
        _owner.Combat.Refill(Home.Rules.ReloadRate);
    }

    internal void StartAttack(float now)
    {
        if (_assault && now >= _nextRally)
        {
            InspireTeam(false);
            _nextRally = now + 20;
            _assault = false;
        }

        if (Home != null && Home.Supplied && _owner.Role == EUnitNavigationRole.Support &&
            Home.Granted(F.Supply) && now - _lastAttack >= Home.Rules.SupplyWait)
        {
            FacilityBuff(F.Supply, EStatType.AttackSpeed, Home.Rules.SupplySpeed, Home.Rules.SupplyDuration);
        }

        _lastAttack = now;
    }

    private void AfterCast()
    {
        if (Home != null && Home.Supplied && Home.Granted(F.Captain))
        {
            _captainEnd = Time.time + Home.Rules.CaptainDuration;
        }
    }

    internal float CaptainPower => Time.time < _captainEnd && Home != null && Home.Supplied ?
        1 + Home.Rules.CaptainDamage * 0.01f : 1;

    internal float FocusMultiplier(CRecruitmentBuilding home, CUnitManager attacker)
    {
        if (home == null || !home.Supplied || !home.Granted(F.Volley) || home.Settlement == null ||
            (attacker == null && !home.IsOutpost))
        {
            return 1;
        }

        _focus ??= new();

        if (!_focus.TryGetValue(home.Settlement, out CFocus focus))
        {
            focus = new();
            _focus.Add(home.Settlement, focus);
        }

        float now = Time.time;
        CFacilityRewards rules = home.Rules;

        if (now >= focus.Until)
        {
            int id = attacker == null ? home.GetInstanceID() : attacker.GetInstanceID();
            int version = attacker == null ? 0 : attacker.SpawnVersion;

            for (int i = focus.Hits.Count - 1; i >= 0; i--)
            {
                (int hit, int spawn, float at) = focus.Hits[i];

                if (now - at > rules.VolleyWindow || (hit == id && spawn == version))
                {
                    focus.Hits.RemoveAt(i);
                }
            }

            focus.Hits.Add((id, version, now));

            if (focus.Hits.Count < rules.VolleyCount)
            {
                return 1;
            }

            focus.Hits.Clear();
            focus.Until = now + rules.VolleyDuration;

            if (rules.VolleyDamage > 0)
            {
                _volleyEnd = Mathf.Max(_volleyEnd, focus.Until);
            }
        }

        return 1 + rules.VolleyDamage * 0.01f;
    }

    internal float Training(CUnitManager attacker, float distance)
    {
        CRecruitmentBuilding home = attacker.Stats.Home;

        if (home == null || !home.Supplied || attacker.Role != EUnitNavigationRole.Support || !home.Granted(F.Training))
        {
            return 0;
        }

        CArmoryOption equipment = home.Equipment;
        CFacilityRewards rules = home.Rules;
        float now = Time.time;

        if (attacker.Definition == equipment.Rifle)
        {
            return distance >= rules.TrainingRifleRange ? rules.TrainingRifleDamage * 0.01f : 0f;
        }

        if (attacker.Definition == equipment.Shotgun && !Milestone && distance <= rules.TrainingRange &&
            now >= _nextTrainingPush)
        {
            _nextTrainingPush = now + rules.TrainingLock;
            _owner.Navigation.PushAway(attacker.transform.position, rules.TrainingPush);
        }

        if (attacker.Definition != equipment.Automatic || now < _nextTrainingSlow)
        {
            return 0;
        }

        _series ??= new();
        (int, int) key = (attacker.GetInstanceID(), attacker.SpawnVersion);

        if (!_series.TryGetValue(key, out Queue<float> hits))
        {
            hits = new();
            _series.Add(key, hits);
        }

        while (hits.Count > 0 && now - hits.Peek() > rules.TrainingWindow)
        {
            hits.Dequeue();
        }

        hits.Enqueue(now);

        if (hits.Count >= rules.TrainingCount)
        {
            _series.Clear();
            _nextTrainingSlow = now + rules.TrainingCooldown;
            FacilityBuff(F.Training, EStatType.MoveSpeed, -(Milestone ? rules.TrainingBoss : rules.TrainingSlow),
                rules.TrainingDuration);
        }

        return 0;
    }
}
