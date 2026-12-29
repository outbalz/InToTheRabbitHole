using UnityEngine;

public sealed partial class CTutorial
{
    private GameObject _stage;
    private Animator _red, _blue, _fox;
    private Vector3 _savedPosition, _from, _to;
    private float _travel;
    private bool _returning, _revealed;
    private Renderer[] _sisters;
    private MaterialPropertyBlock _fade;

    private static Vector3 Ground(float x, float z)
    {
        Vector3 point = new(x, 1, z);

        if (CPathableGridHandler.HasInstance && CPathableGridHandler.Grid != null)
        {
            point.y = CPathableGridHandler.Grid.GetSurfaceHeight(point);
        }

        return point;
    }

    private Animator ActorModel(GameObject prefab, Vector3 point, float yaw)
    {
        GameObject model = Instantiate(prefab, point, Quaternion.Euler(0, yaw, 0), _stage.transform);
        model.SetActive(true);
        Animator animator = model.GetComponent<Animator>();
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
        animator.fireEvents = false;

        foreach (LODGroup group in model.GetComponentsInChildren<LODGroup>())
        {
            group.ForceLOD(0);
        }

        return animator;
    }

    private void SetShot(string id)
    {
        if (View == null || id is not ("T01" or "T02"))
        {
            return;
        }

        _stage = new GameObject("Tutorial cast");
        _savedPosition = View.transform.position;
        _fade ??= new MaterialPropertyBlock();
        _revealed = false;
        _returning = false;

        if (id == "T01")
        {
            _red = ActorModel(Script.Red, Ground(1.3f, 20), 180);
            _blue = ActorModel(Script.Blue, Ground(-1.3f, 20.5f), 180);
            _sisters = _stage.GetComponentsInChildren<Renderer>(true);
            _fox = ActorModel(Script.Fox, Ground(-.3f, 17), 180);
            _fox.gameObject.SetActive(false);
            Pan(Ground(0, 8) + Vector3.up * 1.65f - View.transform.forward * 16);
        }
        else
        {
            Vector3 entry = Waves.OpeningEntry.position;
            Vector3 point = Ground(entry.x, entry.z - 5);
            ActorModel(Script.Rat, point + Vector3.right, 155);
            ActorModel(Script.Rat, point - Vector3.right, 205);
            Pan(point - View.transform.forward * 8);
        }
    }

    private void Pan(Vector3 destination)
    {
        _from = View.transform.position;
        _to = destination;
        _travel = 0;
    }

    private void ReturnShot()
    {
        _returning = true;
        Dialogue.SetActive(false);
        Pan(_savedPosition);
    }

    private void RestoreCamera()
    {
        if (_stage != null)
        {
            if (View != null)
            {
                View.transform.position = _savedPosition;
            }

            _stage.SetActive(false);
            Destroy(_stage);
        }

        _stage = null;
        _sisters = null;
        _returning = false;
    }

    private static void Walk(Animator actor, Vector3 point, Vector3 look, float speed, float dt)
    {
        Transform body = actor.transform;
        Vector3 delta = point - body.position;
        bool moving = delta.sqrMagnitude > .001f;
        actor.SetFloat("Speed", moving ? speed : 0);
        Vector3 heading = moving ? delta : look - body.position;
        heading.y = 0;

        if (heading.sqrMagnitude > .001f)
        {
            body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(heading), dt * 330);
        }

        body.position = Vector3.MoveTowards(body.position, point, dt * speed);
    }

    private static void Aim(Animator actor)
    {
        int layer = actor.GetLayerIndex("Weapon");
        int aim = Animator.StringToHash("Weapon.Aim");

        if (layer >= 0 && actor.HasState(layer, aim))
        {
            actor.SetLayerWeight(layer, 1);
            actor.CrossFadeInFixedTime(aim, .22f, layer);
        }
    }

    private void UpdateShot()
    {
        if (_stage == null || CExpeditionMenu.Blocking)
        {
            return;
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, .06f);
        _travel = Mathf.Clamp01(_travel + dt / Mathf.Max(.1f, Script.CameraSeconds));
        View.transform.position = Vector3.Lerp(_from, _to, Mathf.SmoothStep(0, 1, _travel));

        if (_returning)
        {
            if (_sisters != null)
            {
                if (_fox.gameObject.activeSelf)
                {
                    Walk(_fox, Ground(-.3f, 28), Vector3.forward, 5, dt);
                }

                foreach (Renderer part in _sisters)
                {
                    part.GetPropertyBlock(_fade);
                    _fade.SetFloat("_StoryFade", _travel);
                    part.SetPropertyBlock(_fade);

                    if (_travel > .82f)
                    {
                        part.enabled = false;
                    }
                }
            }

            if (_travel >= 1)
            {
                End();
            }

            return;
        }

        if (_scene.Id != "T01")
        {
            return;
        }

        if (!_revealed && _index >= 6)
        {
            _revealed = true;
            _fox.gameObject.SetActive(true);
            Pan(Ground(0, 16) + Vector3.up * .35f - View.transform.forward * 12);
        }

        Vector3 target = _revealed ? _fox.transform.position : Shrine.transform.position;
        Walk(_red, Ground(1.3f, 10), target, 4, dt);
        Walk(_blue, Ground(-1.3f, 10.5f), target, 4, dt);
    }
}
