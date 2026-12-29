using TMPro;
using UnityEngine;

public sealed class CEnemyBossHud : MonoBehaviour
{
    [System.Serializable]
    private sealed class CSlot
    {
        public RectTransform Card, Marker, Arrow, Local;
        public TMP_Text Name, Percent, State, Health;
        public CEnemyBossGraphic Portrait, Gauge, Ring, SmallGauge, Icon;
        [System.NonSerialized] public int LastSeconds = -1, LastHp = -1, LastMax = -1;
        [System.NonSerialized] public SOUnitDefinition Definition;
        [System.NonSerialized] public CUnitManager Unit;

        private int _version;

        public void Connect(Camera view)
        {
            void Focus()
            {
                if (Unit != null && Unit.SpawnVersion == _version && Unit.isActiveAndEnabled &&
                    Unit.IsAlive && !Unit.Retreating && view != null &&
                    view.TryGetComponent(out CRTSCameraController controller))
                {
                    controller.FocusOn(Unit);
                }
            }

            Portrait.GetComponentInParent<CHudHover>(true).DoubleClick = Focus;
            Marker.GetComponent<CHudHover>().DoubleClick = Focus;
        }

        public void Preview(SOUnitDefinition definition, string direction)
        {
            if (Unit == null && Definition == definition && Card.gameObject.activeSelf)
            {
                return;
            }

            Bind(null, 0, false);
            Card.gameObject.SetActive(true);
            Definition = definition;
            Name.text = definition.DisplayName;
            Portrait.SetPortrait(definition.Portrait);
            Icon.SetPortrait(definition.Portrait);
            State.text = direction + " 예정";
            Health.gameObject.SetActive(false);
            Percent.text = "예고";
            Gauge.SetRatio(0);
            LastSeconds = LastHp = LastMax = -1;
        }

        public void Bind(CUnitManager unit, int seconds, bool compact)
        {
            Unit = unit;
            Card.gameObject.SetActive(unit != null);

            if (unit == null)
            {
                Marker.gameObject.SetActive(false);
                Local.gameObject.SetActive(false);
                return;
            }

            _version = unit.SpawnVersion;

            if (Definition != unit.Definition)
            {
                Definition = unit.Definition;
                Name.text = Definition.DisplayName;
                Portrait.SetPortrait(Definition.Portrait);
                Icon.SetPortrait(Definition.Portrait);
            }

            Health.gameObject.SetActive(!compact);

            if (LastSeconds != seconds)
            {
                LastSeconds = seconds;
                State.text = seconds > 0 ? $"집결 {seconds}초" : "공세 중";
            }

            int hp = Mathf.CeilToInt(unit.Health.CurrentHealth);
            int max = Mathf.Max(1, Mathf.CeilToInt(unit.Health.MaximumHealth));

            if (LastHp != hp || LastMax != max)
            {
                LastHp = hp;
                LastMax = max;
                float ratio = Mathf.Clamp01((float)hp / max);
                Percent.text = $"{Mathf.CeilToInt(100f * ratio)}%";
                Health.text = $"{hp:N0} / {max:N0}";
                Gauge.SetRatio(ratio);
                SmallGauge.SetRatio(ratio);
                Ring.SetRatio(ratio);
            }
        }
    }

    [SerializeField] private Camera _view;
    [SerializeField] private RectTransform _area;
    [SerializeField] private CSlot[] _slots;
    [SerializeField] private Vector2 _edgePadding = new Vector2(64, 68);
    [SerializeField] private float _headHeight = 2.6f;

    private void Awake()
    {
        foreach (CSlot slot in _slots)
        {
            slot.Connect(_view);
        }
    }

    internal float PartyWidth { get; set; }

    internal RectTransform PortraitTarget(CUnitManager unit, bool marker)
    {
        foreach (CSlot slot in _slots)
        {
            if (slot.Unit == unit)
            {
                return (marker ? slot.Icon : slot.Portrait).rectTransform;
            }
        }

        return null;
    }

    internal void Show(CEnemyWaveSpawner waves, bool visible)
    {
        int count = visible && waves != null ? waves.AssaultCount : 0;
        int preview = visible && waves != null ? waves.ForecastCount : 0;

        if (gameObject.activeSelf != (count + preview > 0))
        {
            gameObject.SetActive(count + preview > 0);
        }

        if (count + preview == 0)
        {
            return;
        }

        int active = 0;

        for (int i = 0; i < count && active < _slots.Length; i++)
        {
            CUnitManager unit = waves.GetAssaultBoss(i, out int seconds);

            if (unit != null)
            {
                _slots[active++].Bind(unit, seconds, count >= 3);
            }
        }

        for (int i = 0; i < preview && active < _slots.Length; i++)
        {
            SOUnitDefinition boss = waves.ForecastAt(i, out string direction);
            _slots[active++].Preview(boss, direction);
        }

        for (int i = active; i < _slots.Length; i++)
        {
            _slots[i].Bind(null, 0, false);
        }
    }

    private void LateUpdate()
    {
        Vector2 half = _area.rect.size * .5f;
        Vector2 limit = Vector2.Max(Vector2.one, half - _edgePadding);

        for (int i = 0; i < _slots.Length; i++)
        {
            CSlot slot = _slots[i];

            if (slot.Unit == null)
            {
                continue;
            }

            Vector3 world = slot.Unit.transform.position;
            Vector3 point = _view.WorldToViewportPoint(world);
            Vector2 delta = Vector2.Scale((Vector2)point * 2 - Vector2.one, half);
            bool inside = point.z > 0 && Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y;
            slot.Local.gameObject.SetActive(inside);
            slot.Marker.gameObject.SetActive(!inside);

            if (inside)
            {
                Vector2 head = _view.WorldToViewportPoint(world + Vector3.up * _headHeight);
                Vector2 pos = Vector2.Scale(head * 2 - Vector2.one, half);
                slot.Local.anchoredPosition = Vector2.Max(-half + slot.Local.sizeDelta * .5f,
                    Vector2.Min(half - slot.Local.sizeDelta * .5f, pos));
                continue;
            }

            if (point.z <= 0)
            {
                delta = -delta;
            }

            float x = Mathf.Abs(delta.x) / limit.x;
            float y = Mathf.Abs(delta.y) / limit.y;
            Vector2 edge = delta / Mathf.Max(.001f, Mathf.Max(x, y));
            // Leave room for the build menu, shrine, party portraits and command buttons.
            bool horizontal = y >= x;
            float span = horizontal ? limit.x * (edge.y > 0 ? .32f : .22f) : limit.y * .62f;

            if (horizontal && edge.y > 0)
            {
                edge.y -= 110;
            }

            float center = horizontal ? half.x * (edge.y > 0 ? -.15f : .12f) : 0;
            float axis = horizontal ? edge.x : edge.y;
            float place = Mathf.Clamp(axis - center, -span, span);

            if (horizontal && edge.y < 0 && PartyWidth > half.x + center - span)
            {
                edge.y += 216;
            }

            for (int attempt = 0; attempt <= i; attempt++)
            {
                bool overlap = false;

                for (int j = 0; j < i; j++)
                {
                    RectTransform other = _slots[j].Marker;
                    Vector2 candidate = horizontal ? new Vector2(place + center, edge.y) : new Vector2(edge.x, place + center);

                    if (other.gameObject.activeSelf && (other.anchoredPosition - candidate).sqrMagnitude < 90 * 90)
                    {
                        overlap = true;
                        break;
                    }
                }

                if (!overlap)
                {
                    break;
                }

                float step = 100 * (attempt + 1);
                float direction = axis > center ? -1 : 1;
                place = Mathf.Clamp(axis - center, -span, span) + direction * step;
            }

            slot.Marker.anchoredPosition = horizontal ? new Vector2(place + center, edge.y) : new Vector2(edge.x, place + center);
            slot.Arrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90);
            Vector2 directionToBoss = delta.normalized;
            float clearance = Mathf.InverseLerp(.56f, .94f, directionToBoss.y);
            slot.Arrow.anchoredPosition = directionToBoss * (17f * clearance);
        }
    }
}
