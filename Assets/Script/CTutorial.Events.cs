using System;
using UnityEngine;
using static SOTutorial;

public sealed partial class CTutorial
{
    private Vector3 _savedPosition;
    private bool _shot;
    private string _goal;
    private int _goalButton = -1;
    private bool _lost, _broken, _demoted, _reserve, _patch;
    private CRecruitmentBuilding _fallenHall;
    private bool _selectedOnce;

    private void SetShot(string id)
    {
        if (View == null || id != "T01" && id != "T02" && id != "X05")
        {
            return;
        }

        _savedPosition = View.transform.position;
        _shot = true;
        Vector3 focus = Shrine.transform.position;
        if (id == "T02" && Waves.OpeningEntry != null)
        {
            focus = Vector3.Lerp(Waves.OpeningEntry.position, focus, .22f);
        }

        View.transform.position = focus + Vector3.up * 3 - View.transform.forward * (id == "T02" ? 26 : 34);
    }

    private void RestoreCamera()
    {
        if (_shot && View != null)
        {
            View.transform.position = _savedPosition;
        }
        _shot = false;
    }

    private bool Visible()
    {
        if (!EnemyAlive || View == null)
        {
            return false;
        }

        Vector3 p = View.WorldToViewportPoint(_enemy.transform.position);
        return p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1;
    }

    private void ShowTip(string id, int anchor)
    {
        if (!_shown.Add("tip" + id))
        {
            return;
        }

        _tip = Array.Find(Script.Tips, t => t.Id == id);
        if (_tip == null)
        {
            return;
        }

        Title.text = _tip.Title;
        Detail.text = _tip.Text;
        _tipTime = _tip.Seconds;
        Hint.transform.position = Anchors[anchor].position;
        if (id == "E06")
        {
            foreach (CLeaderPortrait portrait in Hud.GetComponentsInChildren<CLeaderPortrait>())
            {
                if (portrait.Hall == _fallenHall)
                {
                    RectTransform box = (RectTransform)Hint.transform;
                    Vector3 p = portrait.Root.TransformPoint(portrait.Root.rect.center);
                    RectTransform parent = (RectTransform)box.parent;
                    float margin = box.rect.width * .5f + 14;
                    box.localPosition = new Vector3(Mathf.Clamp(parent.InverseTransformPoint(p).x,
                        parent.rect.xMin + margin, parent.rect.xMax - margin), box.localPosition.y);
                    break;
                }
            }
        }
        Hint.SetActive(true);
    }

    private void LateUpdate()
    {
        // Also cover a pointer already on the button when the guide appears.
        if (_goalButton >= 0 && _tipTime > 0 && _tip?.Id == _goal && Hud.IsHovering(Targets[_goalButton]))
        {
            _tipTime = 0;
            Hint.SetActive(false);
        }
    }

    private void Goal(string id, int button, int anchor)
    {
        _goalButton = button;
        if (_goal != id)
        {
            End();
            _goal = id;
            Play(id);
        }

        SkipGuide.SetActive(true);
        Highlight.gameObject.SetActive(button >= 0 && Village.SelectedOption != button);
        if (Highlight.gameObject.activeSelf)
        {
            RectTransform target = Targets[button];
            Highlight.position = target.TransformPoint(target.rect.center);
            Highlight.sizeDelta = target.rect.size + Vector2.one * 4;
        }

        if (_tip == null)
        {
            ShowTip(id, anchor);
        }
        else if (_tipTime <= 0)
        {
            string extra = id switch { "T03" => "Camera", "T06" => "Order", "T07" => "Plot", _ => "" };
            if (extra != "")
            {
                // Keep the construction menu's hover tooltip clear while explaining the camera.
                ShowTip(extra, extra is "Camera" or "Plot" ? 2 : anchor);
            }
        }
    }

    private void Observe()
    {
        if (Shrine.Level < _level)
        {
            _demoted = true;
        }
        _level = Shrine.Level;
        _reserve = false;
        foreach (CRecruitmentBuilding building in Village.Buildings)
        {
            if (building == null)
            {
                continue;
            }

            if (!_lost && building.WaitingBoss)
            {
                _fallenHall = building;
                _lost = true;
            }

            if (building.IsOutpost)
            {
                _broken |= building.IsRuined;
                if (!_patch && !building.IsRuined)
                {
                    _patch = Village.NextPatch(building, out _) != null;
                }
            }

            if (building.BossDefinition != null && !_shown.Contains("E03") && !_reserve &&
                CPathableGridHandler.HasInstance)
            {
                _reserve = building.HasGatheredReserve(CPathableGridHandler.Instance.Navigation);
            }
        }
    }

    private void Tick()
    {
        if (PlayOpening())
        {
            return;
        }

        if (_guided)
        {
            Observe();
        }
        if (_scene != null && (_scene.Id == "E12" || _scene.Id == "X03" || _scene.Id == "X04") && !EnemyAlive)
        {
            End();
        }

        if (Shrine.AtMaximum && !_shown.Contains("X05"))
        {
            End();
            Play("X05");
            return;
        }

        if (_scene != null && _scene.Mode == EMode.반응 &&
            ((_demoted && !_shown.Contains("E09")) || (_broken && !_shown.Contains("E07")) ||
            (Waves.AssaultCount > 0 && _scene.Id == "E11")))
        {
            End();
        }

        if (_lost && !_shown.Contains("tipE06"))
        {
            ShowTip("E06", 1);
        }

        if (_scene != null || _tip != null && _tipTime > 0)
        {
            return;
        }

        if (_demoted && Play("E09") || _broken && Play("E07") || _kingDefeated && Play("X02"))
        {
            return;
        }

        if (Waves.AssaultCount > 0 && Shrine.Level is 5 or 10 or 15)
        {
            _enemy = Waves.GetAssaultBoss(0, out _);
            if (_enemy != null)
            {
                _version = _enemy.SpawnVersion;
                _offscreen = _guided && !Visible();
                if (Play(Shrine.Level == 5 ? "E12" : Shrine.Level == 10 ? "X03" : "X04"))
                {
                    return;
                }
            }
        }

        if (!_guided)
        {
            return;
        }

        if (Waves.ForecastCount > 0 && !_shown.Contains("E11"))
        {
            Waves.ForecastAt(0, out _direction);
            Play("E11");
            return;
        }

        if (!_firstBattle && _opening.Count > 0 && _openingWave == Waves.OpeningWave &&
            !Shrine.Withdrawing && Shrine.Respite <= 0 && (Shrine.WavesStarted > _openingWave || !Waves.Sending) &&
            !_opening.Exists(slot => slot.Unit != null && slot.Unit.SpawnVersion == slot.Version &&
                slot.Unit.isActiveAndEnabled && slot.Unit.IsAlive && !slot.Unit.Retreating) && CPathableGridHandler.HasInstance)
        {
            _injury = "";
            Waves.OpeningSpawned -= TrackOpening;
            _opening.Clear();
            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (!unit.IsAlive || unit.Role == EUnitNavigationRole.Enemy)
                {
                    continue;
                }


                if (unit.Health.CurrentHealth < unit.Health.MaximumHealth)
                {
                    if (unit.CanBeSelected && unit.Definition.DisplayName == _captain &&
                        _captain is "열정적인 토끼" or "게으른 토끼")
                    {
                        _injury = _captain;
                    }
                    else if (_injury == "")
                    {
                        _injury = "other";
                    }
                }
            }

            _firstBattle = true;
            Play("X01");
            return;
        }

        if (Shrine.Ready && !_shown.Contains("T12") && !Waves.Sending)
        {
            if (CPathableGridHandler.HasInstance)
            {
                foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (unit.Role == EUnitNavigationRole.Enemy && unit.IsAlive)
                    {
                        return;
                    }
                }
            }
            Play("T12");
            return;
        }

        if (Shrine.Progress > 0 && !_shown.Contains("tipProgress"))
        {
            ShowTip("Progress", 2);
            return;
        }

        if (Shrine.CanReachBuildingLevel(2) && Village.Buildings.Count > 0 && Play("E01") ||
            _reserve && Play("E03"))
        {
            return;
        }

        if (!_shown.Contains("tipSettlement") && Village.Towns.Count > 1)
        {
            if (CInputDispatcher.Held("Tab"))
            {
                _shown.Add("tipSettlement");
            }
            else
            {
                ShowTip("Settlement", 2);
                return;
            }
        }

        if (_patch)
        {
            Play("E05");
        }
    }

    internal bool BeforeUpgrade()
    {
        if (!_guided || _shown.Contains("T12"))
        {
            return false;
        }

        End();
        return Play("T12");
    }

    private bool PlayOpening()
    {
        if (!_guided || !Waves.HoldOpening)
        {
            return false;
        }

        if (Play("T02"))
        {
            return true;
        }

        CRecruitmentBuilding hall = null;
        bool joined = false;
        foreach (CRecruitmentBuilding b in Village.Buildings)
        {
            if (b == null)
            {
                continue;
            }

            if (b.BossDefinition != null)
            {
                hall ??= b;
            }
            else if (b.IsHouse)
            {
                b.CountResidents(out int followers, out _, out _);
                joined |= followers > 0;
            }
        }

        if (hall == null || hall.LiveBoss == null)
        {
            Goal("T03", 0, 0);
            return true;
        }

        _captain = hall.BossName.Contains("착해") ? "그 토끼... 애는 착해" : hall.BossName;
        _selectedOnce |= Selection.SelectedUnits.Count > 0;
        _moved |= hall.LiveBoss.transform.position.z > Shrine.transform.position.z + Script.SouthDistance;
        if (!_selectedOnce)
        {
            Goal("T05", -1, 1);
        }
        else if (!_moved)
        {
            Goal("T06", -1, 1);
        }
        else if (!joined)
        {
            Goal("T07", 1, 0);
        }
        else
        {
            End();
            Play("T08");
        }
        return true;
    }
}
