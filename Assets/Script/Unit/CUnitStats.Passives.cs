using System.Collections;
using UnityEngine;

public sealed partial class CUnitStats
{
    private Coroutine _auras;

    internal void Activate()
    {
        if (_owner.Definition.BossSkill != null)
        {
            _skill = _owner.StartCoroutine(RunSkill(_owner.Definition.BossSkill));
        }

        bool hasAura = false;

        foreach (SOUnitEffect data in _owner.Definition.PassiveEffects)
        {
            if (data == null)
            {
                continue;
            }

            if (data.Target == EEffectTarget.Self || (data.IncludeSelf &&
                data.Target is EEffectTarget.AlliedAura or EEffectTarget.Squad))
            {
                ApplyEffect(data, _owner);
            }

            hasAura |= data.Target is EEffectTarget.AlliedAura or EEffectTarget.EnemyAura;
        }

        if (hasAura)
        {
            _auras = _owner.StartCoroutine(PulseAuras());
        }
    }

    internal void SetSquad(CUnitManager leader, bool joined)
    {
        if (leader == null || leader.Definition == null)
        {
            return;
        }

        foreach (SOUnitEffect data in leader.Definition.PassiveEffects)
        {
            if (data == null || data.Target != EEffectTarget.Squad)
            {
                continue;
            }

            if (joined)
            {
                ApplyEffect(data, leader);
            }
            else
            {
                RemoveEffect(data, leader);
            }
        }
    }

    private IEnumerator PulseAuras()
    {
        WaitForSeconds interval = new WaitForSeconds(0.25f);

        while (!_owner.BattleEnded)
        {
            if (CPathableGridHandler.HasInstance && CPathableGridHandler.Instance.Navigation != null)
            {
                RefreshAuras(CPathableGridHandler.Instance.Navigation);
            }

            yield return interval;
        }
    }

    private void RefreshAuras(CNavigationScheduler navigation)
    {
        Vector3 origin = _owner.transform.position;

        foreach (SOUnitEffect data in _owner.Definition.PassiveEffects)
        {
            if (data == null || data.Target is not (EEffectTarget.AlliedAura or EEffectTarget.EnemyAura))
            {
                continue;
            }

            bool allied = data.Target == EEffectTarget.AlliedAura;

            if (_hall != null && _hall.Kind == EBossSkill.Burst && _hall.Rank(21) > 0 && Find(data, _owner) == null)
            {
                ApplyEffect(data, _owner);
            }

            foreach (CUnitManager target in navigation.RegisteredUnits)
            {
                if (target == _owner || target.Definition == null || !target.IsAlive ||
                    (target.TeamId == _owner.TeamId) != allied ||
                    (target.Role == EUnitNavigationRole.Leader && !data.IncludeLeaders) ||
                    (target.Role == EUnitNavigationRole.Support && !data.IncludeSupports))
                {
                    continue;
                }

                CEffect existing = target.Stats.Find(data, _owner);
                float radius = data.Radius + StudyRadius + (existing == null ? 0 : data.ExitMargin);
                float distance = CNavigationScheduler.PlanarDistanceSquared(origin, target.transform.position);

                if (distance <= radius * radius)
                {
                    if (existing == null)
                    {
                        target.Stats.ApplyEffect(data, _owner);
                    }
                }
                else if (existing != null)
                {
                    target.Stats.Remove(existing);
                }
            }
        }
    }

    internal void Clear()
    {
        _readyAt = CooldownLength = 0;
        ResetRewards();
        ClearTrails();

        if (_castEffect != null)
        {
            Object.Destroy(_castEffect.gameObject);
            _castEffect = null;
        }

        if (_skill != null)
        {
            _owner.StopCoroutine(_skill);
            _targets.Clear();
            _skill = null;
        }

        if (_particles != null)
        {
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        if (_auras != null)
        {
            _owner.StopCoroutine(_auras);
            _auras = null;
        }

        if (_expiry != null)
        {
            _owner.StopCoroutine(_expiry);
            _expiry = null;
        }

        uint changed = 0;

        foreach (CEffect effect in _effects)
        {
            effect.Source.Deactivated -= RemoveSource;
            changed |= Mask(effect.Data);
        }

        _effects.Clear();
        SetAppearance(null);
        _dirty |= changed;

        if (changed != 0)
        {
            _owner.RefreshStats(changed);
        }
    }
}
