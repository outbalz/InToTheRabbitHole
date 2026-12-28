using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The opaque midpoint can last any number of loading frames.
internal sealed class CSceneFlight
{
    private readonly struct SShot
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly float Fov;

        internal SShot(Vector3 position, Quaternion rotation, float fov)
        {
            Position = position;
            Rotation = rotation;
            Fov = fov;
        }

        internal SShot(Camera view) : this(view.transform.position, view.transform.rotation, view.fieldOfView) { }

        internal Matrix4x4 Projection(float aspect)
        {
            Matrix4x4 worldToView = Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                Matrix4x4.TRS(Position, Rotation, Vector3.one).inverse;
            return Matrix4x4.Perspective(Fov, aspect, .1f, 700f) * worldToView;
        }
    }

    private sealed class CBlur : ScriptableRenderPass
    {
        internal readonly Material Material;

        internal CBlur(Shader shader)
        {
            Material = CoreUtils.CreateEngineMaterial(shader);
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            UniversalResourceData data = frameData.Get<UniversalResourceData>();

            if (data.isActiveTargetBackBuffer)
            {
                return;
            }

            TextureHandle source = data.activeColorTexture;
            TextureDesc desc = graph.GetTextureDesc(source);
            desc.name = "Expedition camera motion";
            desc.clearBuffer = false;
            TextureHandle target = graph.CreateTexture(desc);
            RenderGraphUtils.BlitMaterialParameters parameters = new(source, target, Material, 0);
            graph.AddBlitPass(parameters, passName: desc.name);
            data.cameraColor = target;
        }
    }

    private static CSceneFlight _flight;
    internal static bool Active => _flight != null;
    private readonly string _destination;
    private readonly bool _restart;
    private readonly SShot _from;
    private SShot _to;
    private Camera _camera;
    private CBlur _blur;
    private Image _cover;
    private CMenuLoading _loading;
    private double _origin;
    private double _tipAt = double.PositiveInfinity;
    private string _tip;
    private CConstructionHud _deferredHud;
    private readonly List<(CanvasGroup group, float alpha, bool interactable)> _ui = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        SceneManager.sceneLoaded -= ResumeScene;
        _flight?.ReleaseBlur();
        _flight = null;
    }

    private CSceneFlight(CMenuBase menu, string destination)
    {
        _destination = destination;
        _restart = menu.gameObject.scene.name == destination;
        _from = new SShot(menu.Sound.View);
        // First departure uses the authored poses. Match the live destination exactly on arrival.
        _to = destination == "Title"
            ? new SShot(new Vector3(-.09f, 1.61f, 10.94f), Quaternion.Euler(-5, 173, 0), 76)
            : new SShot(new Vector3(0, 34.7f, 59.7778f), Quaternion.Euler(33.1f, 180, 0), 60);
    }

    internal static void Depart(CMenuBase menu, string destination)
    {
        _flight = new CSceneFlight(menu, destination);
        menu.StartCoroutine(_flight.Travel(menu, false));
    }

    internal static void Arrive(CMenuBase menu)
    {
        if (_flight != null && menu.gameObject.scene.name == _flight._destination)
        {
            menu.StartCoroutine(_flight.Travel(menu, true));
        }
    }

    // The expedition menu is enabled before the construction canvas and tutorial.
    // Keep the world independent of the expensive first HUD layout during scene activation.
    internal static void DeferHud(CExpeditionMenu menu)
    {
        if (_flight != null && menu.gameObject.scene.name == _flight._destination &&
            menu.Hud && menu.Hud.gameObject.activeInHierarchy && !menu.transform.IsChildOf(menu.Hud.transform))
        {
            _flight._deferredHud = menu.Hud;
            menu.Hud.gameObject.SetActive(false);
        }
    }

    private static void ResumeScene(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= ResumeScene;
        Time.timeScale = 1;
    }

    private void Enqueue(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _camera)
        {
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_blur);
        }
    }

    private void ReleaseBlur()
    {
        RenderPipelineManager.beginCameraRendering -= Enqueue;

        if (_blur != null)
        {
            CoreUtils.Destroy(_blur.Material);
            _blur = null;
        }
    }

    private SShot Sample(float progress)
    {
        float t = Mathf.SmoothStep(0, 1, progress);
        float arc = 4 * t * (1 - t);
        Vector3 position = Vector3.Lerp(_from.Position, _to.Position, t) + new Vector3(4, 2, 0) * arc;
        Quaternion rotation = Quaternion.Euler(0, 6 * arc, 0) *
            Quaternion.Slerp(_from.Rotation, _to.Rotation, t) * Quaternion.Euler(9 * arc, 0, 0);
        return new SShot(position, rotation, Mathf.Lerp(_from.Fov, _to.Fov, t));
    }

    private void Animate(float progress, bool arriving)
    {
        float edge = Mathf.Min(progress, 1 - progress) * 2;
        float opacity = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, .97f, edge));
        float ui = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .37f, edge));
        _cover.color = new Color(0, 0, 0, opacity);
        _loading.Content.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.68f, 1f, edge));

        foreach ((CanvasGroup group, float alpha, bool _) in _ui)
        {
            group.alpha = alpha * ui;
        }

        if (_restart)
        {
            return;
        }

        SShot pose = Sample(progress);
        _camera.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
        _camera.fieldOfView = pose.Fov;

        if (_blur != null)
        {
            // Project a plane through the shrine into a neighbouring pose. No history
            // texture or stale motion vectors are needed across the scene cut.
            float shutter = Mathf.SmoothStep(0, .052f, Mathf.InverseLerp(.1f, .82f, edge));
            SShot adjacent = Sample(progress + (arriving ? shutter : -shutter));
            Matrix4x4 projection = pose.Projection(_camera.aspect);
            Vector4 clip = projection * new Vector4(0, 3, 0, 1);
            _blur.Material.SetFloat("_FocusZ", clip.z / Mathf.Max(.5f, clip.w));
            _blur.Material.SetMatrix("_Reproject", adjacent.Projection(_camera.aspect) * projection.inverse);
        }
    }

    private void FadeWithMenu(Transform target)
    {
        if (!target.TryGetComponent(out CanvasGroup group))
        {
            group = target.gameObject.AddComponent<CanvasGroup>();
        }

        _ui.Add((group, group.alpha, group.interactable));
        group.interactable = false;
    }

    // Defer the first TMP rebuild until the HUD has assigned its actual prices and icons.
    private static Dictionary<TMP_FontAsset, List<TextMeshProUGUI>> CollectHudLabels(CConstructionHud hud)
    {
        Dictionary<TMP_FontAsset, List<TextMeshProUGUI>> groups = new();

        foreach (TextMeshProUGUI label in hud.GetComponentsInChildren<TextMeshProUGUI>())
        {
            if (!label.enabled || !label.font || label.font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
            {
                continue;
            }

            if (!groups.TryGetValue(label.font, out List<TextMeshProUGUI> labels))
            {
                labels = new List<TextMeshProUGUI>();
                groups.Add(label.font, labels);
            }

            labels.Add(label);
            label.enabled = false;
        }

        return groups;
    }

    private static IEnumerator WarmHud(Dictionary<TMP_FontAsset, List<TextMeshProUGUI>> groups)
    {
        System.Text.StringBuilder glyphs = new();

        foreach (KeyValuePair<TMP_FontAsset, List<TextMeshProUGUI>> group in groups)
        {
            glyphs.Clear();

            foreach (TextMeshProUGUI label in group.Value)
            {
                if (label)
                {
                    glyphs.Append(label.text);
                    label.enabled = true;
                }
            }

            if (glyphs.Length > 0)
            {
                group.Key.TryAddCharacters(glyphs.ToString());
            }

            yield return null;
        }
    }

    private IEnumerator Travel(CMenuBase menu, bool arriving)
    {
        _camera = menu.Sound.View;
        _cover = menu.Loading.GetComponent<Image>();
        Color original = _cover.color;
        // Keep the last displayed opacity across activation, even if the main thread stalled.
        float tipOpacity = arriving ? _loading.TipOpacity : 0;
        _loading = menu.Loading.GetComponent<CMenuLoading>();

        if (!arriving)
        {
            _origin = Time.realtimeSinceStartupAsDouble;
            _tip = _loading.ChooseTip();
        }

        _loading.Content.alpha = arriving ? 1 : 0;
        _loading.Show(_destination == "Title", _origin, _tip, _tipAt, !arriving, tipOpacity);
        _cover.color = arriving ? Color.black : Color.clear;
        menu.Loading.SetActive(true);

        if (arriving)
        {
            _to = new SShot(_camera);
            if (_deferredHud != null)
            {
                // Let the world render under cover, then run the tutorial's Start with
                // the normal clock so its pause/resume bookkeeping remains intact.
                float worldSpeed = Time.timeScale;
                Time.timeScale = 0;
                yield return null;
                Time.timeScale = worldSpeed;
                _deferredHud.gameObject.SetActive(true);
                Dictionary<TMP_FontAsset, List<TextMeshProUGUI>> labels = CollectHudLabels(_deferredHud);
                yield return null;

                float initialSpeed = Time.timeScale;
                Time.timeScale = 0;
                yield return WarmHud(labels);
                Time.timeScale = initialSpeed;
            }
            else
            {
                yield return null;
            }
        }

        float speed = Time.timeScale;
        Time.timeScale = 0;

        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas || canvas.gameObject.scene != menu.gameObject.scene ||
                canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                continue;
            }

            // The tutorial dialogue renders independently of the hidden construction HUD.
            if (canvas.transform != _cover.transform.parent)
            {
                FadeWithMenu(canvas.transform);

                foreach (CanvasGroup nested in canvas.GetComponentsInChildren<CanvasGroup>())
                {
                    if (nested.transform != canvas.transform && nested.ignoreParentGroups)
                    {
                        FadeWithMenu(nested.transform);
                    }
                }

                continue;
            }

            // Fade siblings only, keeping the loading image fully independent.
            foreach (Transform child in canvas.transform)
            {
                if (child != _cover.transform && child.gameObject.activeSelf)
                {
                    FadeWithMenu(child);
                }
            }
        }

        Shader shader = Resources.Load<Shader>("ExpeditionMotion");

        if (!_restart && shader != null && shader.isSupported)
        {
            _blur = new CBlur(shader);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        float duration = _restart ? .36f : 1.05f;
        float start = arriving ? .5f : 0;

        for (float elapsed = 0; elapsed < duration; elapsed += Mathf.Min(.05f, Time.unscaledDeltaTime))
        {
            Animate(start + .5f * elapsed / duration, arriving);
            yield return null;
        }

        Animate(start + .5f, arriving);
        ReleaseBlur();

        if (!arriving)
        {
            _ui.Clear();
            yield return null;
            menu.Sound.CarryMusic();
            _tipAt = Time.realtimeSinceStartupAsDouble + _loading.TipDelay;
            _loading.Show(_destination == "Title", _origin, _tip, _tipAt, true);
            SceneManager.sceneLoaded += ResumeScene;
            SceneManager.LoadSceneAsync(_destination);
            yield break;
        }

        foreach ((CanvasGroup group, float _, bool interactable) in _ui)
        {
            group.interactable = interactable;
        }

        menu.Loading.SetActive(false);
        _cover.color = original;
        Time.timeScale = speed;
        _flight = null;
    }
}
