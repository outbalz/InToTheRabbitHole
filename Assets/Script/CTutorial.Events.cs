using System;
using System.Collections.Generic;
using UnityEngine;
using static SOTutorial;

public sealed partial class CTutorial
{
    private string _goal;
    private int _goalButton = -1;
    private bool _lost, _broken, _demoted, _reserve, _patch;
    private CRecruitmentBuilding _fallenHall;
    private bool _selectedOnce;

    private bool Visible()
    {
        if (!EnemyAlive || View == null)
        {
            return false;
        }

        Vector3 p = View.WorldToViewportPoint(_enemy.transform.position);
        return p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1;
    }

    private float _nextTip;
    private readonly HashSet<string> _seenTips = new();
    private int _expansionLevel;
    private CRecruitmentBuilding _post;
    private bool HallOpen => Selection.SelectedBuilding != null && Selection.SelectedBuilding.TypeIndex == 0 &&
        Selection.VisibleBuilding == Selection.SelectedBuilding;

    private void CloseTip()
    {
        if (_tipTime <= 0)
        {
            return;
        }

        _nextTip = Time.unscaledTime + Script.TipInterval;
        _tipTime = 0;
        Hint.SetActive(false);

        if (!Waves.HoldOpening)
        {
            Highlight.gameObject.SetActive(false);
        }
    }

    private void UsedTip(string id)
    {
        if (_tip?.Id == id)
        {
            CloseTip();
        }

        _seenTips.Add(id);
    }

    private void CheckTipActions()
    {
        if (Hud.UsedPause)
        {
            UsedTip("Pause");
        }

        if (Village.StudiesOpen)
        {
            UsedTip("Study");
        }

        if (Village.HasManualRally)
        {
            UsedTip("Rally");
        }

        if (!Busy && CInputDispatcher.Held("Tab"))
        {
            UsedTip("Settlement");

            if (Village.Towns.Count > 1)
            {
                UsedTip("Outpost");
            }
        }

        if (_tipTime <= 0)
        {
            return;
        }

        if ((_tip.Id == "Rally" && !HallOpen) ||
            (_tip.Id == "Expansion" && (Shrine.Level != _expansionLevel || Hud.ExpansionNotice.Length == 0)) ||
            (_tip.Id == "Progress" && Shrine.Level > 1) ||
            (_tip.Id == "Outpost" && (_post == null || Selection.SelectedBuilding == _post)))
        {
            CloseTip();
        }
    }

    private bool ShowTip(string id, int anchor)
    {
        // The first move can finish before the previous hint's cooldown expires.
        if (_tipTime > 0 || (id != "T06" && Time.unscaledTime < _nextTip) || !_seenTips.Add(id))
        {
            return false;
        }

        CTip tip = Array.Find(Script.Tips, t => t.Id == id);

        if (tip == null)
        {
            return false;
        }

        _tip = tip;
        Title.text = _tip.Title;
        Detail.text = id == "Expansion" ? _tip.Text.Replace("{방향}", Hud.ExpansionNotice) : _tip.Text;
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
        return true;
    }

    private void AlignHint()
    {
        RectTransform target = _tip.Id switch
        {
            "Pause" => Hud.PauseTarget,
            "Study" => Hud.StudyTargetButton,
            "Refill" => Hud.BalanceTarget,
            "Expansion" => Hud.ShrineTarget,
            _ => null
        };
        RectTransform box = (RectTransform)Hint.transform;
        RectTransform parent = (RectTransform)box.parent;
        Vector3 point;

        if (target != null && target.gameObject.activeInHierarchy)
        {
            point = target.TransformPoint(target.rect.center);
            Highlight.position = point;
            Highlight.sizeDelta = target.rect.size + Vector2.one * 6;
            Highlight.gameObject.SetActive(true);
        }
        else if (_tip.Id == "Outpost" && _post != null)
        {
            Vector3 viewport = View.WorldToViewportPoint(_post.InformationAnchor);

            if (viewport.z <= 0 || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1)
            {
                box.position = Anchors[2].position;
                return;
            }

            point = View.WorldToScreenPoint(_post.InformationAnchor);
        }
        else
        {
            return;
        }

        Vector3 local = parent.InverseTransformPoint(point);
        float margin = box.rect.width * .5f + 14;
        local.x = Mathf.Clamp(local.x, parent.rect.xMin + margin, parent.rect.xMax - margin);
        local.y = _tip.Id switch
        {
            "Outpost" => Mathf.Clamp(local.y + box.rect.height, parent.rect.yMin + 200, parent.rect.yMax - 260),
            "Pause" or "Study" => local.y + box.rect.height,
            _ => box.localPosition.y
        };
        local.z = 0;
        box.localPosition = local;
    }

    private void LateUpdate()
    {
        UpdateShot();

        // The HUD resolves its hover panel in LateUpdate before the tutorial.
        if (_tipTime > 0 && !Busy && !Modal && !_returning && !CExpeditionMenu.Blocking)
        {
            UpdateHint();
        }

        if (_tipTime > 0 && Hint.activeInHierarchy && !Waves.HoldOpening && !CExpeditionMenu.Blocking)
        {
            AlignHint();
        }

        UpdateCompass();

        // Also cover a pointer already on the button when the guide appears.
        if (_goalButton >= 0 && _tipTime > 0 && _tip?.Id == _goal && Hud.IsHovering(Targets[_goalButton]))
        {
            CloseTip();
        }
    }

    private CUnitManager _guideLeader;

    private void UpdateCompass()
    {
        bool allowed = !Busy && !Modal && !CExpeditionMenu.Blocking;
        bool move = allowed && _guided && _goal == "T06" && !_moved && !Southbound();
        bool portrait = allowed && !move && TryPlaceCompass();
        Quaternion spin = Quaternion.Euler(0, 0, -Time.unscaledTime * CompassDegreesPerSecond);
        Compass.gameObject.SetActive(portrait);
        GroundCompass.gameObject.SetActive(move);

        if (move)
        {
            Rect pass = Script.SouthPass;
            // Anchor inside the near end of the pass so the opening camera sees the whole ring.
            GroundCompass.position = Ground(pass.center.x, pass.yMin + pass.height * .18f) + Vector3.up * .06f;
            GroundCompass.rotation = Quaternion.Euler(90, 0, 0) * spin;
        }
        else if (portrait)
        {
            Compass.localRotation = spin;
        }
    }

    private bool TryPlaceCompass()
    {
        RectTransform target;
        float padding;

        if (_scene?.Id == "E12" && _index is 2 or 3 && EnemyAlive && Reaction.activeInHierarchy && Hud.BossHud != null)
        {
            target = Hud.BossHud.PortraitTarget(_enemy, _index == 3);
            padding = 14;
        }
        else if (_guided && _scene?.Id == "T05" && _index == _scene.Lines.Length - 1)
        {
            target = Hud.LeaderFace(_guideLeader);
            padding = -22;
        }
        else
        {
            return false;
        }

        if (target == null || !target.gameObject.activeInHierarchy)
        {
            return false;
        }

        // Keep the ring above the portrait backdrop but below the character artwork.
        if (Compass.parent != target.parent)
        {
            Compass.SetParent(target.parent, false);
            Compass.SetSiblingIndex(target.GetSiblingIndex());
        }

        Compass.position = target.TransformPoint(target.rect.center);
        float scale = target.lossyScale.x / Compass.parent.lossyScale.x;
        // The shader's inner ring is at 77.8% of the quad's radius.
        Compass.sizeDelta = Vector2.one * ((Mathf.Min(target.rect.width, target.rect.height) + padding) * scale / .778f);
        return true;
    }

    private bool Southbound()
    {
        if (_guideLeader == null || !_guideLeader.Navigation.HasPriorityMove)
        {
            return false;
        }

        Vector3 goal = _guideLeader.Navigation.CommandPoint;
        return Script.SouthPass.Contains(new Vector2(goal.x, goal.z));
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

        if (id == "T05")
        {
            return;
        }

        if (_tip == null)
        {
            ShowTip(id, anchor);
        }
        else if (_tipTime <= 0)
        {
            string extra = id switch { "T03" => "Camera", "T07" => "Plot", _ => "" };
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
                if (_post == null)
                {
                    _post = building;
                }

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

        if (_scene != null)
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
            bool hasEnemy = false;

            if (CPathableGridHandler.HasInstance)
            {
                foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (unit.Role == EUnitNavigationRole.Enemy && unit.IsAlive)
                    {
                        hasEnemy = true;
                        break;
                    }
                }
            }
            if (!hasEnemy)
            {
                Play("T12");
                return;
            }
        }

        if (Shrine.CanReachBuildingLevel(2) && Village.Buildings.Count > 0 && Play("E01") ||
            _reserve && Play("E03") || _patch && Play("E05"))
        {
            return;
        }

        if (_tipTime > 0 || Time.unscaledTime < _nextTip || Shrine.Withdrawing)
        {
            return;
        }

        if (Hud.ExpansionNotice.Length > 0 && ShowTip("Expansion", 2))
        {
            _expansionLevel = Shrine.Level;
            return;
        }

        if (_lost && ShowTip("E06", 1) ||
            Village.HasReturnedLeader && HallOpen && ShowTip("Rally", 2) ||
            _firstBattle && ShowTip("Pause", 1) ||
            Shrine.Level > 1 && ShowTip("Study", 1) ||
            Shrine.Level == 1 && Shrine.Progress > 0 && ShowTip("Progress", 2) ||
            Village.HasPaidRefill && ShowTip("Refill", 2))
        {
            return;
        }

        if (_post != null && Village.Towns.Count > 1 && !ShowTip("Outpost", 2))
        {
            ShowTip("Settlement", 2);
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
        foreach (CRecruitmentBuilding b in Village.Buildings)
        {
            if (b == null)
            {
                continue;
            }

            if (b.BossDefinition != null)
            {
                hall = b;
                break;
            }
        }

        if (hall == null || hall.LiveBoss == null)
        {
            Goal("T03", 0, 0);
            return true;
        }

        _captain = hall.BossName.Contains("착해") ? "그 토끼... 애는 착해" : hall.BossName;
        CUnitManager leader = hall.LiveBoss;
        _guideLeader = leader;

        foreach (CUnitManager selected in Selection.SelectedUnits)
        {
            _selectedOnce |= selected == leader;
        }

        Vector3 position = leader.transform.position;

        if (_goal == "T06" && Script.SouthPass.Contains(new Vector2(position.x, position.z)) &&
            leader.Navigation.IsSettled && !leader.Movement.IsMoving && !leader.Navigation.HasPriorityMove)
        {
            _moved = true;
        }

        if (!_selectedOnce)
        {
            Goal("T05", -1, 1);
        }
        else if (!_moved)
        {
            Goal("T06", -1, 1);
        }
        else if (_goal != "T07" || _scene?.Id == "T07" && _index < _scene.Lines.Length - 1)
        {
            Goal("T07", 1, 0);
        }
        else
        {
            // Sprint expiry also clears Joining, so check the actual squad and distance.
            float radius = hall.FrontLine?.Arrival ?? 5f;

            foreach (CRecruitmentBuilding house in Village.Buildings)
            {
                if (house != null && house.IsHouse && house.HasArrivedFollower(leader, radius))
                {
                    End();
                    Play("T08");
                    return true;
                }
            }

            Goal("T07", 1, 0);
        }
        return true;
    }
}
