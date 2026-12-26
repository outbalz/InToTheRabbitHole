using System.Collections.Generic;
using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    // Separate from residents, reserve transfers and combat formation slots.
    private readonly List<CRecruit> _medics = new();
    private CRecruitmentBuilding _clinic;
    private CRecruitHouseOption _medicTemplate;
    private Vector3 _previousCaptain, _march;
    private bool _following, _deployed;
    private float _medicRadius, _healShare, _medicDelay;
    private SProductionBonus _medicBonus;

    internal static CRecruitmentBuilding MedicOwner(CUnitManager unit) =>
        unit.MedicHall ?? unit.WaitingHall ?? (unit.Role == EUnitNavigationRole.Leader ? unit.Stats.Home : unit.Leader?.Stats.Home);

    internal bool HasMedicDetail => _medics.Count > 0;

    private void ClearMedics()
    {
        if (_medics.Count > 0)
        {
            CGameplayStats.Active?.MedicStandDown(this);
        }

        ResizeMedics(0);
        _clinic = null;
        _following = _deployed = false;
    }

    private void ResizeMedics(int count)
    {
        while (_medics.Count > count)
        {
            CRecruit slot = _medics[^1];
            _medics.RemoveAt(_medics.Count - 1);

            if (slot.Alive && slot.Unit.MedicHall == this && _factory != null)
            {
                _factory.Despawn(slot.Unit);
            }
        }

        while (_medics.Count < count)
        {
            _medics.Add(new CRecruit());
        }
    }

    private void SyncMedics(IReadOnlyList<CRecruitmentBuilding> buildings)
    {
        CRecruitmentBuilding source = null;

        foreach (CRecruitmentBuilding building in buildings)
        {
            if (building != null && building.isActiveAndEnabled && building.Service is CClinicOption &&
                building.Settlement == Settlement && building._teamId == _teamId &&
                (source == null || building.Level > source.Level))
            {
                source = building;
            }
        }

        if (source == null)
        {
            ClearMedics();
            return;
        }

        _medicTemplate ??= _village.MedicTemplate;
        _clinic = source;
        SOBuildingProgression.CClinic settings = ((CClinicOption)source.Service).Stats;
        int level = source.Level;
        int count = settings.MedicsAt(level);
        ResizeMedics(count);
        _medicRadius = CServiceOption.At(settings.MedicRadius, level);
        _medicDelay = CServiceOption.At(settings.MedicDelay, level);
        _healShare = count > 0 ? CServiceOption.At(settings.SquadHealing, level) / count : 0;
        SOBuildingProgression.SHouseStats stats = _medicTemplate?.Progression?.HouseAt(level) ?? default;
        _medicBonus = new SProductionBonus
        {
            Health = stats.HealthPercent, FlatArmor = stats.Armor,
            Regen = CServiceOption.At(((CClinicOption)source.Service).RegenPercent, level)
        };

        foreach (CRecruit slot in _medics)
        {
            if (slot.Alive)
            {
                BindMedic(slot.Unit);
            }
        }
    }

    private void BindMedic(CUnitManager unit)
    {
        unit.MedicHall = this;
        unit.Stats.Home = _clinic;

        if (!unit.Stats.Production.Matches(_medicBonus))
        {
            unit.Stats.SetProduction(_medicBonus);
        }
    }

    private void RefillMedic(CRecruit slot, CNavigationScheduler map)
    {
        if (slot.ReadyAt < 0)
        {
            slot.ReadyAt = Time.time + (slot.Spawned ? _medicDelay : 0);
            slot.NextAttempt = slot.ReadyAt;
        }

        if (Time.time < slot.NextAttempt)
        {
            return;
        }

        slot.NextAttempt = Time.time + .5f;
        SOUnitDefinition definition = _medicTemplate?.Support;

        if (!_clinic.TryRecruitExit(map, false, definition, out Vector3 exit, out Quaternion facing))
        {
            return;
        }

        CUnitManager unit = _factory.SpawnFromBuilding(definition, exit, facing, null);

        if (unit == null)
        {
            return;
        }

        if (CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, exit) > 4f * map.CellSize * map.CellSize)
        {
            _factory.Despawn(unit);
            return;
        }

        BindMedic(unit);
        CUnitMedicView view = unit.GetComponent<CUnitMedicView>();

        if (view == null)
        {
            view = unit.gameObject.AddComponent<CUnitMedicView>();
        }

        view.Show(unit, ((CClinicOption)_clinic.Service).Stats.MedicSign);
        CGameplayStats.Active?.MedicSpawn(this, slot.Spawned);
        slot.Unit = unit;
        slot.Version = unit.SpawnVersion;
        slot.ReadyAt = -1;
        slot.NextAttempt = 0;
        slot.Spawned = true;
    }

    private void TickMedics(CNavigationScheduler map)
    {
        if (_clinic == null || !_clinic.isActiveAndEnabled || _medics.Count == 0)
        {
            return;
        }

        CUnitManager leader = LiveBoss;
        bool follow = leader != null;

        if (!follow && !_deployed)
        {
            return;
        }

        Vector3 center = follow ? leader.transform.position : AssemblyPoint;
        Vector3 delta = center - _previousCaptain;
        delta.y = 0;
        Vector3 lead = Vector3.zero;

        if (!_deployed || follow != _following)
        {
            _march = center - _village.ShrineCenter;
            _march.y = 0;
            _march = _march.sqrMagnitude > .01f ? _march.normalized : Vector3.forward;
        }
        else if (follow && delta.sqrMagnitude > .000001f && delta.sqrMagnitude < 4f)
        {
            lead = Vector3.ClampMagnitude(delta * (.32f / Time.deltaTime), 1.8f);
            Vector3 toward = delta.normalized;
            _march = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(_march, toward, Vector3.up),
                -Time.deltaTime * 285, Time.deltaTime * 285), Vector3.up) * _march;
        }

        _previousCaptain = center;
        _deployed = true;
        Vector3 rear = center + lead - _march * 2;
        Vector3 right = Vector3.Cross(Vector3.up, _march);
        int alive = 0, near = 0, formed = 0;
        float distances = 0, farthest = 0;

        for (int i = 0; i < _medics.Count; i++)
        {
            CRecruit slot = _medics[i];

            if (!slot.Alive)
            {
                RefillMedic(slot, map);

                if (!slot.Alive)
                {
                    continue;
                }
            }

            CUnitManager unit = slot.Unit;
            Vector3 goal = rear + right * ((i - (_medics.Count - 1) * .5f) * 1.5f);
            float offset = CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, goal);
            float gap = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, center));
            alive++;
            distances += gap;
            farthest = Mathf.Max(farthest, gap);
            near += gap <= _medicRadius ? 1 : 0;
            formed += offset <= 2.25f ? 1 : 0;

            if (follow)
            {
                unit.Stats.SetSquadSpeed(leader.Definition.MoveSpeed, leader.SquadResearch);
            }

            unit.Movement.MarchMultiplier = !follow ? 1 : gap >= 6 ? 1.5f : gap >= 4 ? 1.25f : 1;

            if (!unit.Navigation.ConstructionDestination.HasValue &&
                (follow != _following || (offset > (follow ? .81f : 2.25f) && Time.time >= slot.NextAttempt &&
                (unit.Navigation.IsSettled || offset > 9))))
            {
                slot.NextAttempt = Time.time + (follow ? .25f : .65f);
                unit.Navigation.RequestMove(goal);
            }
        }

        CGameplayStats.Active?.MedicFrame(this, leader, _medics.Count, alive, near, formed, distances, farthest, Time.deltaTime);
        _following = follow;
    }

    internal void MedicSnapshot(List<(CUnitManager unit, int version)> members, CUnitManager leader,
        out int survived, out int close, out int fresh)
    {
        survived = close = fresh = 0;

        foreach (CRecruit slot in _medics)
        {
            if (!slot.Alive)
            {
                continue;
            }

            if (leader == null)
            {
                members.Add((slot.Unit, slot.Version));
                continue;
            }

            bool same = members.Contains((slot.Unit, slot.Version));
            survived += same ? 1 : 0;

            if (CNavigationScheduler.PlanarDistanceSquared(slot.Unit.transform.position, leader.transform.position) <= _medicRadius * _medicRadius)
            {
                close += same ? 1 : 0;
                fresh += same ? 0 : 1;
            }
        }
    }

    private void TreatSquad(CUnitManager unit, float elapsed)
    {
        if (_medics.Count == 0 || _clinic == null || !_clinic.isActiveAndEnabled || _healShare <= 0)
        {
            return;
        }

        int near = 0;

        foreach (CRecruit slot in _medics)
        {
            if (slot.Alive && CNavigationScheduler.PlanarDistanceSquared(unit.transform.position,
                slot.Unit.transform.position) <= _medicRadius * _medicRadius)
            {
                near++;
            }
        }

        float before = unit.Health.CurrentHealth;
        unit.Health.Heal(_healShare * near * elapsed);
        CGameplayStats.Active?.MedicHeal(this, unit, unit.Health.CurrentHealth - before, elapsed, near);
    }
}
