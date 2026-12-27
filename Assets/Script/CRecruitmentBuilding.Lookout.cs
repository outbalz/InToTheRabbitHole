using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    internal COutpostOption LookoutSettings { get; set; }
    private CUnitShotEffects _lookout;
    private CLookoutPose _lookoutPose;
    private Animator _lookoutAnimator;
    private int _lookoutLayer;
    private CUnitManager _lookoutTarget;
    private STargetReview _guardReview, _towerReview;

    private void ReviewDefenseTargets()
    {
        if (IsRuined || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        CPathableGridHandler grid = CPathableGridHandler.Instance;
        CUnitManager guard = _guardReview.Pick(transform.position, DefenseTarget, _detectionRadius,
            AssignedGuards > 0 && grid.AllyTargets.Guards, grid);

        if (guard != null && IsDefenseTargetValid(guard, guard.SpawnVersion))
        {
            CGameplayStats.Active?.Retarget(_defenseTarget, CGameplayStats.ERetarget.Guards);
            _defenseTarget = guard;
            _defenseTargetVersion = guard.SpawnVersion;
        }

        CUnitManager current = CanEngage(_lookoutTarget, _lookoutVersion) ? _lookoutTarget : null;
        CUnitManager tower = _towerReview.Pick(transform.position, current, LookoutRange,
            grid.AllyTargets.Tower && Time.timeAsDouble >= _nextShot, grid, true);

        if (tower != null && CanEngage(tower, tower.SpawnVersion))
        {
            CGameplayStats.Active?.Retarget(current, CGameplayStats.ERetarget.Tower);
            _lookoutTarget = null;
            AcceptLookoutTarget(tower, tower.SpawnVersion);
        }
    }
    internal bool InCombat => IsOutpost && isActiveAndEnabled && !IsRuined &&
        (DefenseTarget != null || CanEngage(_lookoutTarget, _lookoutVersion) || Time.time < _underFireUntil);
    private float _underFireUntil;
    private int _lookoutVersion;
    internal float CoverFireUntil;
    private double _nextShot;
    private float _returnToAim;
    private static readonly int LookoutAim = Animator.StringToHash("Weapon.Aim");
    private static readonly int LookoutAttack = Animator.StringToHash("Weapon.Attack");
    private static readonly int LookoutHold = Animator.StringToHash("Weapon.Hold");

    internal float LookoutRange => LookoutSettings == null ? 0 : CServiceOption.At(LookoutSettings.AttackRange, Level);
    internal float LookoutPower => LookoutWeapon(Level).AttackPower;

    internal SUnitWeaponSettings LookoutWeapon(int level)
    {
        if (LookoutSettings?.LookoutDefinition == null)
        {
            return default;
        }

        SProductionBonus bonus = _bonus;
        bonus.Attack += Settlement?.Policy[3] ?? 0;
        return LookoutSettings.LookoutDefinition.Weapon.WithOutpostStats(
            CServiceOption.At(LookoutSettings.AttackPower, level),
            CServiceOption.At(LookoutSettings.AttackRange, level), bonus);
    }

    internal bool NeedsDefenseScan => !ConstructionLocked && ((AssignedGuards > 0 && DefenseTarget == null) ||
        (_lookout != null && LookoutRange > 0 && LookoutPower > 0 && !CanEngage(_lookoutTarget, _lookoutVersion)));

    private bool CanEngage(CUnitManager target, int version) =>
        target != null && target.isActiveAndEnabled && target.IsAlive && target.IsRegistered &&
        target.TeamId != DefenseTeam && target.SpawnVersion == version &&
        CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position) <= LookoutRange * LookoutRange;

    private void AcceptLookoutTarget(CUnitManager target, int version)
    {
        if (_lookout == null || !CanEngage(target, version) || CanEngage(_lookoutTarget, _lookoutVersion))
        {
            return;
        }

        _lookoutTarget = target;
        _lookoutVersion = version;
        _lookoutPose.Track(target);
        _nextShot = System.Math.Max(_nextShot, Time.timeAsDouble + 0.2);
        _returnToAim = 0;
        PlayLookoutPose(LookoutAim);
    }

    private void PositionLookout()
    {
        if (_lookoutPose != null)
        {
            _lookoutPose.Equip(Level);

            if (Level >= COutpostOption.MgLevel && _lookoutTarget != null)
            {
                _nextShot = System.Math.Min(_nextShot, Time.timeAsDouble + 1.0 / EffectiveRate(Level));
                _returnToAim = 0;
                PlayLookoutPose(LookoutAim);
            }
        }

        if (_lookout == null || LookoutSettings.LookoutPose.Length == 0)
        {
            return;
        }

        Vector4 pose = LookoutSettings.LookoutPose[Mathf.Min(Level, LookoutSettings.LookoutPose.Length) - 1];
        _lookout.transform.localPosition = new Vector3(pose.x, pose.y, pose.z) * _scale;
        _lookout.transform.localScale = Vector3.one * (pose.w * _scale);
        PreparePartner();
    }

    private void PlayLookoutPose(int pose)
    {
        if (_lookoutAnimator != null && _lookoutAnimator.isInitialized && _lookoutLayer >= 0)
        {
            _lookoutAnimator.CrossFadeInFixedTime(pose, 0.05f, _lookoutLayer, 0f);
        }
    }

    private void UpdateLookout()
    {
        if (LookoutSettings?.LookoutPrefab == null || LookoutSettings.LookoutDefinition == null)
        {
            return;
        }

        if (_lookout == null)
        {
            // Visual only. No navigation, health or recruitment slot on the tower.
            _lookout = Instantiate(LookoutSettings.LookoutPrefab, transform, false);
            _lookoutPose = _lookout.GetComponent<CLookoutPose>();
            _lookout.transform.localRotation = Quaternion.Euler(0, 180, 0);

            _lookout.gameObject.SetActive(true);

            if (_underDust || _previewHidden)
            {
                ApplyModelVisibility();
            }

            _lookoutAnimator = _lookout.GetComponent<Animator>();
            _lookoutLayer = _lookoutAnimator != null ? _lookoutAnimator.GetLayerIndex("Weapon") : -1;
            PositionLookout();
        }

        if (Granted(EFacilityReward.Twin) && Level >= Rules.TwinLevel && (_partner == null || !_partner.gameObject.activeSelf))
        {
            PreparePartner();
        }

        if (!CanEngage(_lookoutTarget, _lookoutVersion))
        {
            if (!ReferenceEquals(_lookoutTarget, null))
            {
                _lookoutTarget = null;
                _lookoutPose.Track(null);
                _partnerPose?.Track(null);
                _partnerTarget = null;
                PlayLookoutPose(LookoutHold);
            }

            return;
        }

        if (_returnToAim > 0 && Time.time >= _returnToAim)
        {
            PlayLookoutPose(LookoutAim);
            _returnToAim = 0;
        }

        double now = Time.timeAsDouble;

        if (now < _nextShot || LookoutPower <= 0 || Time.timeScale <= 0)
        {
            return;
        }

        double interval = (Time.time < CoverFireUntil ? .8 : 1.0) / EffectiveRate(Level);
        bool automatic = Level >= COutpostOption.MgLevel;

        if (!automatic)
        {
            _returnToAim = Time.time + Mathf.Min(0.35f, LookoutSettings.AttackInterval * 0.7f);
            PlayLookoutPose(LookoutAttack);
        }

        TrackPartner();
        (automatic ? CSoundManager.Bank?.Automatic : CSoundManager.Bank?.Rifle)?.PlayAt(transform.position);
        _lookoutPose.AlignForShot();
        float distance = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position, _lookoutTarget.transform.position));
        SUnitWeaponSettings settings = LookoutWeapon(Level);
        SUnitHit hit = new(settings, distance, DefenseTeam, post: this);

        // Keep fractional frame time between rounds, but bound catch-up after a stall.
        int rounds = automatic ? 1 + (int)System.Math.Min(2, (now - _nextShot) / interval) : 1;
        _nextShot += rounds * interval;

        if (_nextShot <= now)
        {
            _nextShot = now + interval;
        }

        for (int i = 0; i < rounds; i++)
        {
            PartnerShot(settings);

            if (!_lookout.QueueShot(_lookoutTarget, hit))
            {
                hit.Apply(_lookoutTarget);

                if (!CanEngage(_lookoutTarget, _lookoutVersion))
                {
                    break;
                }
            }
        }
    }
}
