using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CEntry = SOKeywordCatalog.CEntry;
using EStyle = SOKeywordCatalog.EStyle;
using EPanel = SOKeywordCatalog.EPanel;

public sealed class CKeywordTooltips
{
    private sealed class CSource
    {
        public TMP_Text Label;
        public RectTransform Panel;
        public bool Group;
        public EPanel Kind;
        public object Section;
        public string Raw, Rich, Current, Next, Context;
        public readonly List<CEntry> Links = new();
    }

    // [K29], [경직], [K29|경직 효과]. Keep existing TMP tags intact.
    private const string Explicit = @"<[^>]*>|\[([^\[\]\r\n|]+)(?:\|([^\]\r\n]+))?\]";
    private static readonly Regex CardTokens = new(Explicit);
    private readonly Regex _tokens;
    private readonly Dictionary<string, CEntry> _entries = new();
    private readonly List<CSource> _sources = new();
    private readonly List<CKeywordCard> _cards = new();
    private readonly Vector3[] _corners = new Vector3[4];
    private readonly Canvas _canvas;
    private readonly RectTransform _root;
    private readonly SOKeywordCatalog _catalog;
    private readonly RectTransform _portraitPanel;
    private CSource _shown;
    private CEntry _single;
    private int _count;
    private readonly List<CEntry> _ordered = new();
    private readonly Dictionary<TMP_Text, System.Action<TMP_Text>> _shortcuts = new();
    private System.Action<TMP_Text> _activeShortcut;
    public void RegisterTooltip(TMP_Text label, System.Action<TMP_Text> setShortcut) => _shortcuts[label] = setShortcut;
    private RectTransform _hint;
    private RectTransform _frame;
    private TMP_Text _footer;
    private readonly List<CKeywordCard> _rows = new();
    private bool _merged;
    public string Title(string id, string fallback) => _entries.TryGetValue(id, out CEntry entry) ? entry.Title : fallback;
    private bool _expanded;
    private Vector2 _screen;
    private int _limit, _percent;


    public CKeywordTooltips(Canvas canvas, SOKeywordCatalog catalog, RectTransform portraitPanel = null)
    {
        _canvas = canvas;
        _root = (RectTransform)canvas.transform;
        _catalog = catalog;
        _portraitPanel = portraitPanel;

        List<string> names = new();

        if (catalog == null || catalog.Prefab == null)
        {
            _tokens = new Regex(Explicit);
            return;
        }

        foreach (CEntry entry in catalog.Entries)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.Id) && !string.IsNullOrEmpty(entry.Title))
            {
                _entries[entry.Id] = entry;
                _entries[entry.Title] = entry;

                if (entry.AutoLink)
                {
                    names.Add(Regex.Escape(entry.Title));
                }
            }
        }

        names.Sort((a, b) => b.Length.CompareTo(a.Length));
        _tokens = new Regex(names.Count == 0 ? Explicit : Explicit + "|" + string.Join("|", names));
    }

    public string Format(TMP_Text label, RectTransform panel, string raw, bool group = false,
        string current = null, string next = null, string context = null,
        EPanel kind = EPanel.Building, object section = null)
    {
        CSource source = null;

        foreach (CSource candidate in _sources)
        {
            if (candidate.Label == label)
            {
                source = candidate;
                break;
            }
        }

        if (source == null)
        {
            source = new CSource { Label = label };
            _sources.Add(source);
        }

        if (source.Panel == panel && source.Kind == kind && source.Section == section && source.Raw == raw && source.Current == current &&
            source.Next == next && source.Group == group && source.Context == context && source.Rich != null)
        {
            return source.Rich;
        }

        if (_shown == source || (section != null && section == _shown?.Section))
        {
            Hide();
        }

        source.Raw = raw;
        source.Panel = panel;
        source.Kind = kind;
        source.Section = section;
        source.Current = current;
        source.Next = next;
        source.Context = context;
        source.Group = group;
        source.Links.Clear();
        source.Rich = _tokens.Replace(raw ?? "", match => Mark(source, match));
        return source.Rich;
    }

    private string Mark(CSource source, Match match)
    {
        bool token = match.Groups[1].Success;
        string key = token ? match.Groups[1].Value : match.Value;
        string alias = match.Groups[2].Value;

        if (!_entries.TryGetValue(key, out CEntry entry))
        {
            return alias.Length > 0 ? alias : match.Value;
        }

        string caption = alias.Length > 0 ? alias : entry.Title;
        if (source == null)
        {
            // References inside a tooltip are visual only, never another hover target.
            return entry.Style == EStyle.Hidden ? caption : Highlight(entry, caption);
        }

        bool needsValue = entry.Style == EStyle.Number || (entry.Description?.Contains("{현재}") ?? false) ||
            (entry.Description?.Contains("{연구 후}") ?? false);

        if (entry.Style == EStyle.Hidden || (source.Group && (!entry.ShowInGroup || entry.Style == EStyle.Number)) ||
            (needsValue && source.Current == null))
        {
            return caption;
        }

        if (!source.Links.Contains(entry))
        {
            source.Links.Add(entry);
        }

        string text = Highlight(entry, caption);
        return source.Group ? text : $"<link=\"{entry.Id}\">{text}</link>";
    }

    private string Highlight(CEntry entry, string caption) =>
        $"<color=#{ColorUtility.ToHtmlStringRGB(_catalog.Accent(entry.Style))}>{caption}</color>";

    public void Tick(Vector2 pointer, RectTransform modal = null, bool detailed = false, bool allowGroups = true)
    {
        Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;

        foreach (CSource source in _sources)
        {
            if (allowGroups && source.Group && source.Label != null && source.Label.isActiveAndEnabled)
            {
                Present(source, null, detailed);
                return;
            }
        }

        for (int i = _sources.Count - 1; i >= 0; i--)
        {
            CSource source = _sources[i];
            TMP_Text label = source.Label;

            if (source.Group || source.Links.Count == 0 || label == null || !label.isActiveAndEnabled ||
                !source.Panel.gameObject.activeInHierarchy || (modal != null && !label.transform.IsChildOf(modal)) ||
                !RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, pointer, camera))
            {
                continue;
            }

            if (label.havePropertiesChanged)
            {
                label.ForceMeshUpdate();
            }

            int index = TMP_TextUtilities.FindIntersectingLink(label, pointer, camera);

            if (index >= 0 && _entries.TryGetValue(label.textInfo.linkInfo[index].GetLinkID(), out CEntry entry))
            {
                Present(source, entry, detailed);
                return;
            }

            if (detailed && (source.Section != null || source.Links.Count > 0))
            {
                Present(source, null, true);
                return;
            }
        }

        Hide();
    }

    public void Hide()
    {
        if (_footer != null)
        {
            _footer.gameObject.SetActive(false);
        }
        for (int i = 0; i < _count; i++)
        {
            (_merged ? _rows : _cards)[i].gameObject.SetActive(false);
        }
        if (_frame != null)
        {
            _frame.gameObject.SetActive(false);
        }

        _activeShortcut?.Invoke(null);
        _activeShortcut = null;
        _shown = null;
        _count = 0;

        if (_hint != null && _hint.gameObject.activeSelf)
        {
            _hint.gameObject.SetActive(false);
        }
    }

    private void Collect(CSource source, CEntry single)
    {
        _ordered.Clear();

        if (single != null)
        {
            _ordered.Add(single);
        }

        foreach (CSource related in _sources)
        {
            if (related != source && (source.Section == null || related.Section != source.Section ||
                related.Label == null || !related.Label.isActiveAndEnabled))
            {
                continue;
            }

            foreach (CEntry entry in related.Links)
            {
                if (_ordered.Contains(entry) || (!source.Group && (!entry.ShowInGroup || entry.Style == EStyle.Number)))
                {
                    continue;
                }

                // Keep the hovered word first and preserve reading order for ties.
                int pos = _ordered.Count;

                while (pos > (single == null ? 0 : 1) && _ordered[pos - 1].Importance < entry.Importance)
                {
                    pos--;
                }

                _ordered.Insert(pos, entry);
            }
        }
    }

    public void TickChoice(Vector2 pointer, RectTransform target, RectTransform profile, object reward, bool detailed)
    {
        Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        CSource source = null;
        CEntry single = null;
        foreach (CSource candidate in _sources)
        {
            if (candidate.Label == null || !candidate.Label.isActiveAndEnabled ||
                (profile != null ? candidate.Panel != profile : candidate.Section != reward))
            {
                continue;
            }
            source ??= candidate;
            if (profile != null)
            {
                break;
            }
            TMP_Text label = candidate.Label;
            if (label.havePropertiesChanged)
            {
                label.ForceMeshUpdate();
            }
            int index = TMP_TextUtilities.FindIntersectingLink(label, pointer, camera);
            if (index >= 0 && _entries.TryGetValue(label.textInfo.linkInfo[index].GetLinkID(), out single))
            {
                source = candidate;
                break;
            }
        }
        if (source != null)
        {
            Present(source, single, detailed, true);
        }
        else
        {
            Hide();
        }

        RectTransform keywords = _count > 0 ? (_merged ? _frame : _cards[0].Rect) :
            _hint != null && _hint.gameObject.activeSelf ? _hint : null;
        if (profile == null && keywords == null)
        {
            return;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, pointer, camera, out Vector2 mouse);
        target.GetWorldCorners(_corners);
        float left = _root.InverseTransformPoint(_corners[0]).x;
        float right = _root.InverseTransformPoint(_corners[2]).x;
        float margin = _catalog.Margin;
        float gap = _catalog.Gap;
        Rect bounds = _root.rect;
        float spaceLeft = left - bounds.xMin - margin - gap;
        float spaceRight = bounds.xMax - right - margin - gap;
        float width = (profile != null ? profile.rect.width : 0) + (keywords != null ? keywords.rect.width : 0);
        float height = Mathf.Max(profile != null ? profile.rect.height : 0, keywords != null ? keywords.rect.height : 0);
        bool pair = profile != null && keywords != null;
        float available = Mathf.Max(spaceLeft, spaceRight);
        bool stack = pair && available < (width + gap) * 0.8f;
        if (stack)
        {
            width = Mathf.Max(profile.rect.width, keywords.rect.width);
            height = profile.rect.height + gap + keywords.rect.height;
        }
        else if (pair)
        {
            width += gap;
        }
        float scale = Mathf.Clamp01(Mathf.Min(available / width, (bounds.height - 2 * margin) / height));
        bool flip = spaceLeft > spaceRight;
        float edge = flip ? left - gap : right + gap;
        float top = Mathf.Clamp(mouse.y + height * scale * 0.35f, bounds.yMin + margin + height * scale, bounds.yMax - margin);

        void Position(RectTransform rect)
        {
            float x = edge + (rect.pivot.x - (flip ? 1 : 0)) * rect.rect.width * scale;
            float y = top - (1 - rect.pivot.y) * rect.rect.height * scale;
            rect.localScale = Vector3.one * (scale * _root.lossyScale.x / rect.parent.lossyScale.x);
            rect.position = _root.TransformPoint(new Vector3(x, y, 0));
        }
        if (profile != null)
        {
            Position(profile);
            if (stack)
            {
                top -= (profile.rect.height + gap) * scale;
            }
            else
            {
                edge += (flip ? -1 : 1) * (profile.rect.width + gap) * scale;
            }
        }
        if (keywords != null)
        {
            Position(keywords);
        }
    }

    private void Present(CSource source, CEntry single, bool detailed, bool choice = false)
    {
        if (source.Links.Count == 0 && source.Section == null)
        {
            Hide();
            return;
        }

        SOKeywordCatalog.CLimit limit = _catalog.Limit(source.Kind);

        if (_shown != source || _single != single || _expanded != detailed || _screen != _root.rect.size ||
            _limit != limit.Count || _percent != limit.HeightPercent)
        {
            Hide();
            _shown = source;
            _single = single;
            _expanded = detailed;
            _screen = _root.rect.size;
            _limit = limit.Count;
            _percent = limit.HeightPercent;
            Collect(source, single);
            _merged = _catalog.GroupFrame != null && _catalog.GroupRow != null && _ordered.Count > 1;
            if (_merged && _frame == null)
            {
                _frame = Object.Instantiate(_catalog.GroupFrame, _root, false);
            }
            List<CKeywordCard> pool = _merged ? _rows : _cards;
            VerticalLayoutGroup layout = _merged ? _frame.GetComponent<VerticalLayoutGroup>() : null;
            float used = _merged ? layout.padding.vertical : 0;
            float gap = _merged ? layout.spacing : _catalog.Gap;
            if (_merged)
            {
                _frame.gameObject.SetActive(true);
                _frame.SetAsLastSibling();
            }
            bool profile = source.Kind is EPanel.Portrait or EPanel.Appointment;

            foreach (CEntry entry in _ordered)
            {
                if (!detailed && _count >= _limit)
                {
                    break;
                }

                if (!detailed && entry != single && (entry.Importance == SOKeywordCatalog.EImportance.Detail ||
                    profile && entry.ExplainedInProfile))
                {
                    continue;
                }

                if (_count == pool.Count)
                {
                    pool.Add(_merged ? Object.Instantiate(_catalog.GroupRow, _frame, false) :
                        Object.Instantiate(_catalog.Prefab, _root, false));
                }

                CKeywordCard card = pool[_count];
                if (_merged)
                {
                    card.Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _frame.rect.width - layout.padding.horizontal);
                    card.Stripe.gameObject.SetActive(_count > 0);
                }
                card.transform.SetAsLastSibling();
                string body = entry.Description ?? "";
                string subtitle = entry.Subtitle;

                if (source.Current != null && entry == single)
                {
                    body = body.Replace("{현재}", source.Current).Replace("{연구 후}", source.Next ?? source.Current);
                    subtitle = entry.Style == EStyle.Number ? source.Context ?? subtitle : subtitle;
                }

                body = CardTokens.Replace(body, match => Mark(null, match));
                card.Show(entry, _catalog.Accent(entry.Style), body, subtitle);
                float height = card.Rect.rect.height + (_count > 0 ? gap : 0);

                if (!detailed && used + height > _screen.y * _percent * 0.01f)
                {
                    card.gameObject.SetActive(false);
                    continue;
                }

                used += height;
                _count++;
            }

            if (_merged)
            {
                _frame.gameObject.SetActive(_count > 0);
                _frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, used);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_frame);
            }
            if (!detailed && source.Kind != EPanel.Portrait && _count < _ordered.Count && _catalog.DetailHint != null)
            {
                if (_count == 0 && _shortcuts.TryGetValue(source.Label, out _activeShortcut))
                {
                    _activeShortcut(_catalog.DetailHint.GetComponentInChildren<TMP_Text>(true));
                }
                else if (_count == 0)
                {
                    if (_hint == null)
                    {
                        _hint = Object.Instantiate(_catalog.DetailHint, _root, false);
                    }
                    _hint.SetAsLastSibling();
                    _hint.gameObject.SetActive(true);
                }
                else
                {
                    RectTransform parent = _merged ? _frame : pool[0].Rect;
                    if (_footer == null)
                    {
                        _footer = Object.Instantiate(_catalog.DetailHint.GetComponentInChildren<TMP_Text>(true), parent, false);
                    }
                    _footer.transform.SetParent(parent, false);
                    _footer.transform.SetAsLastSibling();
                    _footer.gameObject.SetActive(true);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
                    parent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, LayoutUtility.GetPreferredHeight(parent));
                }
            }
        }

        if (!choice)
        {
            Place(source);
        }
    }

    private void Place(CSource source)
    {
        RectTransform panel = source.Panel;
        panel.GetWorldCorners(_corners);
        Vector3 left = _root.InverseTransformPoint(_corners[1]);
        Vector3 right = _root.InverseTransformPoint(_corners[2]);
        Rect bounds = _root.rect;
        float gap = _catalog.Gap;
        float margin = _catalog.Margin;
        bool hint = _hint != null && _hint.gameObject.activeSelf;
        int total = _merged && _count > 0 ? 1 : _count + (hint ? 1 : 0);

        if (total == 0)
        {
            return;
        }

        float height = gap * (total - 1) + (hint ? _hint.rect.height : 0);
        float width = hint ? _hint.rect.width : 0;

        for (int i = 0; i < total && i < _count; i++)
        {
            Rect rect = _merged ? _frame.rect : _cards[i].Rect.rect;
            height += rect.height;
            width = Mathf.Max(width, rect.width);
        }

        float roomRight = bounds.xMax - right.x - gap - margin;
        float roomLeft = left.x - bounds.xMin - gap - margin;
        bool flip = roomRight < width - 0.5f && roomLeft > roomRight;
        if (source.Group && roomRight >= width * 0.7f && panel.parent != _root)
        {
            flip = false;
        }
        float bottom = bounds.yMin + margin;

        // Keep the entire row of portrait buttons accessible while reading a long list.
        if (panel == _portraitPanel || source.Kind == EPanel.Portrait)
        {
            bottom = Mathf.Max(bottom, _root.InverseTransformPoint(_corners[0]).y);
        }

        float scale = Mathf.Min(1, Mathf.Min((bounds.yMax - margin - bottom) / height, (bounds.width - 2 * margin) / width));
        float room = flip ? roomLeft : roomRight;

        if (room > width * 0.7f)
        {
            scale = Mathf.Min(scale, Mathf.Max(1, room) / width);
        }

        float x = flip ? left.x - gap - width * scale : right.x + gap;
        x = Mathf.Clamp(x, bounds.xMin + margin, bounds.xMax - margin - width * scale);
        RectTransform label = source.Label.rectTransform;
        float center = _root.InverseTransformPoint(label.TransformPoint(label.rect.center)).y;
        float top = source.Group ? left.y : center + height * scale / 2;
        float y = Mathf.Clamp(top, bottom + height * scale, bounds.yMax - margin);

        for (int i = 0; i < total; i++)
        {
            RectTransform rect = i == _count ? _hint : _merged ? _frame : _cards[i].Rect;
            rect.localScale = Vector3.one * scale;
            rect.localPosition = new Vector3(x + rect.pivot.x * rect.rect.width * scale,
                y - (1 - rect.pivot.y) * rect.rect.height * scale, 0);
            y -= (rect.rect.height + gap) * scale;
        }
    }
}
