using UnityEngine;
using F = EFacilityReward;

public sealed partial class CRecruitmentBuilding
{
    internal CFacilityRewards Rules => _wallet.Shrine.FacilityValues;
    internal bool Granted(F id) => _village != null && _village.Granted(id);
    private float _distanceFactor = 1;
    private float _nextBellCheck, _lastContact = float.NegativeInfinity;
    private bool _rang;
    private int _emergencyTicks;
    private float _nextEmergency, _nextHeal;
    private CUnitShotEffects _partner;
    private CLookoutPose _partnerPose;
    private CUnitManager _partnerTarget;
    private int _partnerVersion;
    private float _nextPartnerScan;

    private float DistanceFactor()
    {
        if (!Granted(F.Remote))
        {
            return 1;
        }

        float distance = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position, _village.ShrineCenter));
        float steps = Mathf.Max(0, Mathf.Floor((distance - Rules.RemoteStart) / Rules.RemoteStep));
        return 1 + Mathf.Min(Rules.RemoteCap, steps * Rules.RemoteHealth) * 0.01f;
    }

    internal void RefreshDistance()
    {
        float ratio = Durability / MaxDurability;
        _distanceFactor = DistanceFactor();
        Durability = MaxDurability * ratio;
    }

    internal float EffectiveRate(int level)
    {
        float rate = LookoutSettings.FireRate(level);

        if (!Granted(F.Shift) || IsRuined)
        {
            return rate;
        }

        int count = 0;

        foreach (CUnitManager guard in _guards)
        {
            if (guard != null && guard.AssignedOutpost == this && guard.IsAlive &&
                CNavigationScheduler.PlanarDistanceSquared(transform.position, guard.transform.position) <= Rules.ShiftRadius * Rules.ShiftRadius)
            {
                count++;
            }
        }

        return rate * (1 + Mathf.Min(count, Rules.ShiftCount) * Rules.ShiftSpeed * 0.01f);
    }

    internal static float FortReduction(CUnitManager unit)
    {
        float reduction = 0;

        foreach (CRecruitmentBuilding post in ActiveOutposts)
        {
            if (post == null || post.IsRuined || post.DefenseTeam != unit.TeamId || !post.Granted(F.Fort))
            {
                continue;
            }

            CFacilityRewards rules = post.Rules;

            if (CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, post.transform.position) <= rules.FortRadius * rules.FortRadius)
            {
                reduction = Mathf.Max(reduction, post.Durability * 100 < post.MaxDurability * rules.FortThreshold ?
                    rules.FortWeak : rules.FortReduction);
            }
        }

        return Mathf.Clamp01(reduction * 0.01f);
    }

    private void OnPostHit(float before)
    {
        if (Granted(F.Bell) && CPathableGridHandler.HasInstance)
        {
            if (!_rang || Time.time - _lastContact >= Rules.BellReset)
            {
                foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (unit.TeamId == DefenseTeam && unit.IsAlive &&
                        CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, transform.position) <= Rules.BellRadius * Rules.BellRadius)
                    {
                        unit.Stats.FacilityBuff(F.Bell, EStatType.AttackSpeed, Rules.BellSpeed, Rules.BellDuration);
                    }
                }

                _rang = true;
            }

            _lastContact = Time.time;
        }

        if (Granted(F.Repair) && AssignedGuards > 0 && Durability > 0 && Time.time >= _nextEmergency)
        {
            float trigger = MaxDurability * Rules.RepairThreshold * 0.01f;

            if (before > trigger && Durability <= trigger)
            {
                _emergencyTicks = Rules.RepairTicks;
                _nextEmergency = Time.time + Rules.RepairCooldown;
                _nextHeal = Time.time + 1;
            }
        }
    }

    private void TickPostRewards()
    {
        if (_emergencyTicks > 0 && Time.time >= _nextHeal)
        {
            _emergencyTicks--;
            _nextHeal++;
            float previous = Durability;
            Durability = Mathf.Min(MaxDurability, Durability + MaxDurability * Rules.RepairHeal * 0.01f);

            if (PostStats != null)
            {
                PostStats.EmergencyRepair += Durability - previous;
            }

            RefreshFire();
        }

        if (_rang && Time.time >= _nextBellCheck && CPathableGridHandler.HasInstance)
        {
            _nextBellCheck = Time.time + 0.25f;

            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (unit.TeamId != DefenseTeam && unit.IsAlive && !unit.Retreating &&
                    CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, transform.position) <= Rules.BellContact * Rules.BellContact)
                {
                    _lastContact = Time.time;
                    return;
                }
            }

            if (Time.time - _lastContact >= Rules.BellReset)
            {
                _rang = false;
            }
        }
    }

    private void PreparePartner()
    {
        if (!Granted(F.Twin) || Level < Rules.TwinLevel || _lookout == null)
        {
            return;
        }

        if (_partner == null)
        {
            _partner = Instantiate(LookoutSettings.LookoutPrefab, transform, false);
            _partnerPose = _partner.GetComponent<CLookoutPose>();
            _partner.transform.localRotation = _lookout.transform.localRotation;
        }

        _partner.gameObject.SetActive(true);
        _partnerPose.Equip(Level);

        if (_underDust || _previewHidden)
        {
            ApplyModelVisibility();
        }

        Vector4 pose = LookoutSettings.LookoutPose[Mathf.Min(Level, LookoutSettings.LookoutPose.Length) - 1];
        Vector3 center = new Vector3(pose.x, pose.y, pose.z) * _scale;
        Vector3 offset = Vector3.right * (Rules.TwinOffset * _scale);
        _lookout.transform.localPosition = center - offset;
        _partner.transform.localPosition = center + offset;
        _partner.transform.localScale = _lookout.transform.localScale;
    }

    private void TrackPartner()
    {
        if (_partner == null || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        if (Time.time < _nextPartnerScan && _partnerTarget != _lookoutTarget && CanEngage(_partnerTarget, _partnerVersion))
        {
            return;
        }

        _nextPartnerScan = Time.time + 0.25f;
        CUnitManager next = _lookoutTarget;
        float nearest = float.PositiveInfinity;

        foreach (CUnitManager enemy in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (enemy == _lookoutTarget || !CanEngage(enemy, enemy.SpawnVersion))
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, enemy.transform.position);

            if (distance < nearest)
            {
                next = enemy;
                nearest = distance;
            }
        }

        _partnerTarget = next;
        _partnerVersion = next.SpawnVersion;
        _partnerPose.Track(next);
        Animator animator = _partner.GetComponent<Animator>();

        if (animator != null && animator.isInitialized && _lookoutLayer >= 0 &&
            !animator.GetCurrentAnimatorStateInfo(_lookoutLayer).IsName("Weapon.Aim"))
        {
            animator.CrossFadeInFixedTime(LookoutAim, 0.05f, _lookoutLayer, 0f);
        }
    }

    private void PartnerShot(SUnitWeaponSettings settings)
    {
        if (_partner == null || !CanEngage(_partnerTarget, _partnerVersion))
        {
            return;
        }

        _partnerPose.AlignForShot();
        float distance = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position, _partnerTarget.transform.position));
        SUnitHit hit = new(settings, distance, DefenseTeam, post: this, power: Rules.TwinPower * 0.01f);

        if (!_partner.QueueShot(_partnerTarget, hit))
        {
            hit.Apply(_partnerTarget);
        }
    }
}
