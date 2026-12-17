using System.Collections.Generic;
using UnityEngine;

namespace CaliSkills.Abilities.Wrath;

/// <summary>
/// God's Wrath's look and sounds (visual/audio only, LateUpdate; reads <see cref="WrathAbility"/>'s state):
/// - charging: the slime is drawn with the Gust's slime animation ("castAir", held on its last frame; no cloud), a
///   thunderbolt lying flat over its head, growing with the charge (the ability icons move under the slime meanwhile),
///   and the loading sound loops;
/// - released: the Gust's "exit" animation;
/// - each bolt: a copy of the Tesla coil's lightning look (its renderers, material and animation, never its hitbox),
///   standing from the top of the screen down to where the bolt ends (a platform or the bottom), as wide as the bolt; a new bolt restarts the clap sound.
/// </summary>
internal sealed class WrathVisuals : MonoBehaviour
{
    private WrathAbility _ability;
    private readonly Dictionary<string, SpriteFrame[]> _frames = new();

    private SpriteRenderer _form;
    private SpriteRenderer _hand;
    private SpriteRenderer _hiddenSlime;
    private AudioSource _loading;
    private AudioSource _clap;

    private bool _wasCharging;
    private float _castTime;
    private int _releaseCount;
    private float _exitTime = -1f;
    private int _boltCount;

    /// <summary>One drawn bolt: the lightning copy's renderers and their animations.</summary>
    private sealed class BoltLook
    {
        public GameObject Root;
        public readonly List<(SpriteRenderer Renderer, SpriteFrame[] Frames, Vector3 BaseScale)> Parts = new();
        public float Time;
        public bool Drawn;
    }

    private readonly Dictionary<int, BoltLook> _bolts = new();
    private readonly List<int> _gone = new();

    private void Awake()
    {
        _ability = GetComponent<WrathAbility>();
    }

    private void Ensure()
    {
        if (_form != null)
            return;
        _form = new GameObject("CaliSkills.WrathCaster").AddComponent<SpriteRenderer>();
        _hand = new GameObject("CaliSkills.WrathHandBolt").AddComponent<SpriteRenderer>();
        _hand.sprite = WrathSkill.BoltSprite;
        _form.enabled = _hand.enabled = false;
        _loading = gameObject.AddComponent<AudioSource>();
        _loading.clip = WrathSkill.LoadingSound;
        _loading.loop = true;
        _loading.playOnAwake = false;
        _clap = gameObject.AddComponent<AudioSource>();
        _clap.clip = WrathSkill.ClapSound;
        _clap.playOnAwake = false;
    }

    private void LateUpdate()
    {
        if (_ability == null)
            return;
        Ensure();
        bool paused = GameSessionHandler.GameIsPaused;
        float dt = paused ? 0f : Time.deltaTime;
        SlimeController slime = _ability.Caster;
        bool slimeOk = slime != null && !slime.IsDestroyed && slime.isActiveAndEnabled && slime.spriteRen != null;
        bool charging = _ability.Charging && slimeOk;

        if (charging && !_wasCharging)
            _castTime = 0f;
        _wasCharging = charging;
        if (_ability.ReleaseCount != _releaseCount)
        {
            _releaseCount = _ability.ReleaseCount;
            _exitTime = 0f;
        }

        // The caster.
        Sprite sprite = null;
        if (slimeOk && WrathSkill.CastAnimations != null)
        {
            if (charging)
            {
                _castTime += dt;
                float cast = Duration("castAir");
                sprite = Frame("castAir", cast > 0f ? _castTime / cast : 1f); // held on the last frame
            }
            else if (_exitTime >= 0f)
            {
                _exitTime += dt;
                float exit = Duration("exit");
                if (_exitTime < exit)
                    sprite = Frame("exit", _exitTime / Mathf.Max(0.001f, exit));
                else
                    _exitTime = -1f;
            }
        }
        if (sprite != null)
            DrawForm(slime, sprite);
        else
            ShowSlime();
        _form.enabled = sprite != null;
        DrawHand(charging ? slime : null);
        // The icons go under the slime while the bolt is over its head (like Chad mode).
        if (slime != null)
            Core.IconsBelow.Set(slime, charging);

        UpdateSounds(charging, paused);
        DrawBolts(dt);
    }

    private void DrawForm(SlimeController slime, Sprite sprite)
    {
        SpriteRenderer slimeRen = slime.spriteRen;
        if (slimeRen.enabled)
        {
            slimeRen.enabled = false;
            _hiddenSlime = slimeRen;
        }
        float scale = (float)slime.body.fixtrans.Scale;
        _form.sprite = sprite;
        _form.sharedMaterial = slimeRen.sharedMaterial;
        _form.color = new Color(1f, 1f, 1f, slimeRen.color.a);
        _form.sortingLayerID = slimeRen.sortingLayerID;
        _form.sortingOrder = slimeRen.sortingOrder;
        Transform t = _form.transform;
        t.position = (Vector2)slime.body.position + WrathSkill.CastOffset * scale;
        t.rotation = slime.playerPhysics.IsGrounded() ? slime.transform.rotation : Quaternion.identity;
        float s = scale * WrathSkill.CastScale;
        t.localScale = new Vector3(s, s, 1f);
    }

    private void ShowSlime()
    {
        if (_hiddenSlime == null)
            return;
        _hiddenSlime.enabled = true;
        _hiddenSlime = null;
    }

    /// <summary>A thunderbolt lying flat over the slime's head, growing with the charge, crackling.</summary>
    private void DrawHand(SlimeController slime)
    {
        if (slime == null)
        {
            _hand.enabled = false;
            return;
        }
        float radius = (float)slime.playerPhysics.radius;
        bool grounded = slime.playerPhysics.IsGrounded();
        Quaternion rotation = grounded ? slime.transform.rotation : Quaternion.identity;
        float side = slime.isFacingRight() ? 1f : -1f;
        float grow = Mathf.Lerp(1.8f, 5.2f, (float)_ability.Charge01);
        float size = radius * grow * (1f + 0.06f * Mathf.Sin(Time.time * 40f));
        // On top of what's drawn: the Gust pose's sprite (taller than the slime) if shown, else the slime's round body.
        Vector2 up = rotation * Vector2.up;
        Vector2 head = (Vector2)slime.body.position + up * radius;
        if (_form.enabled && _form.sprite != null)
        {
            Bounds b = _form.sprite.bounds;
            head = _form.transform.TransformPoint(new Vector3(b.center.x, b.max.y, 0f));
        }
        // The drawn bolt stands up; turned 90° it lies flat, about 0.45 × size tall: its bottom just above the head.
        _hand.transform.SetPositionAndRotation(head + up * (size * 0.25f), rotation * Quaternion.Euler(0f, 0f, side * 90f));
        _hand.transform.localScale = new Vector3(size, size, 1f);
        _hand.color = new Color(1f, 1f, 1f, slime.spriteRen.color.a);
        _hand.sortingLayerID = slime.spriteRen.sortingLayerID;
        _hand.sortingOrder = slime.spriteRen.sortingOrder + 1;
        _hand.enabled = true;
    }

    private void UpdateSounds(bool charging, bool paused)
    {
        AudioManager audio = AudioManager.Get();
        float volume = audio != null ? audio.currentMasterVolume * audio.sfxVolume : 1f;
        _loading.volume = _clap.volume = volume;

        if (charging && _loading.clip != null)
        {
            if (paused)
            {
                if (_loading.isPlaying)
                    _loading.Pause();
            }
            else if (!_loading.isPlaying)
            {
                if (_loading.time > 0f)
                    _loading.UnPause();
                else
                    _loading.Play();
            }
        }
        else if (_loading.isPlaying || _loading.time > 0f)
        {
            _loading.Stop();
            _loading.time = 0f;
        }

        // A new bolt cuts the previous clap off.
        if (_ability.BoltCount != _boltCount)
        {
            bool newer = _ability.BoltCount > _boltCount;
            _boltCount = _ability.BoltCount;
            if (newer && _clap.clip != null)
            {
                _clap.Stop();
                _clap.time = 0f;
                _clap.Play();
            }
        }
    }

    // --- Bolts ---

    private void DrawBolts(float dt)
    {
        float top = (float)WrathAbility.Top;

        _gone.Clear();
        foreach (int index in _bolts.Keys)
            _gone.Add(index);
        foreach (WrathAbility.Bolt bolt in _ability.Bolts)
        {
            _gone.Remove(bolt.Index);
            if (!_bolts.TryGetValue(bolt.Index, out BoltLook look))
            {
                look = Build();
                _bolts[bolt.Index] = look;
            }
            look.Time += dt;
            float bottom = (float)bolt.Bottom;
            float length = Mathf.Max(0.01f, top - bottom);
            Place(look, (float)bolt.X, (top + bottom) / 2f, length, (float)bolt.Width);
            if (Core.Hitboxes.Enabled && look.Parts.Count > 0)
                Core.Hitboxes.Box(new Vector2((float)bolt.X, (top + bottom) / 2f), Vector2.up, (float)bolt.Width, length,
                    look.Parts[0].Renderer);
        }
        foreach (int index in _gone)
        {
            Destroy(_bolts[index].Root);
            _bolts.Remove(index);
        }
    }

    /// <summary>A copy of the Tesla coil's lightning renderers (or the drawn bolt), not its physics.</summary>
    private static BoltLook Build()
    {
        var look = new BoltLook { Root = new GameObject("CaliSkills.WrathBolt") };
        GameObject prefab = WrathSkill.LightningPrefab;
        if (prefab != null)
        {
            CopyPart(look, prefab.transform, look.Root.transform, root: true);
            for (int i = 0; i < prefab.transform.childCount; i++)
            {
                Transform child = prefab.transform.GetChild(i);
                var go = new GameObject(child.name);
                go.transform.SetParent(look.Root.transform, worldPositionStays: false);
                go.transform.localPosition = child.localPosition;
                go.transform.localRotation = child.localRotation;
                CopyPart(look, child, go.transform, root: false);
            }
        }
        if (look.Parts.Count == 0)
        {
            SpriteRenderer drawn = look.Root.AddComponent<SpriteRenderer>();
            drawn.sprite = WrathSkill.BoltSprite;
            look.Parts.Add((drawn, null, Vector3.one));
            look.Drawn = true;
        }
        return look;
    }

    private static void CopyPart(BoltLook look, Transform source, Transform target, bool root)
    {
        SpriteRenderer ren = source.GetComponent<SpriteRenderer>();
        if (ren == null)
            return;
        SpriteRenderer copy = target.gameObject.AddComponent<SpriteRenderer>();
        copy.sprite = ren.sprite;
        if (ren.sharedMaterial != null)
            copy.material = new Material(ren.sharedMaterial);
        copy.color = ren.color;
        copy.sortingLayerID = ren.sortingLayerID;
        copy.sortingOrder = ren.sortingOrder;
        SpriteFrame[] frames = null;
        StretchableLightning lightning = source.GetComponent<StretchableLightning>();
        if (lightning != null && lightning.animData != null && !string.IsNullOrEmpty(lightning.AnimationToPlay))
        {
            try
            {
                frames = lightning.animData.GetAnimation(lightning.AnimationToPlay);
            }
            catch (System.Exception)
            {
                frames = null;
            }
        }
        Vector3 scale = source.localScale;
        if (!root)
            target.localScale = scale;
        look.Parts.Add((copy, frames, root ? scale : Vector3.one));
    }

    /// <summary>Stands the bolt from top to bottom at x, as wide as the bolt.</summary>
    private static void Place(BoltLook look, float x, float y, float length, float width)
    {
        Transform t = look.Root.transform;
        t.position = new Vector3(x, y, 0f);
        if (look.Drawn)
        {
            // The drawn bolt: stretched to the column.
            t.rotation = Quaternion.identity;
            t.localScale = new Vector3(width * 1.6f, length, 1f);
            return;
        }

        // The Tesla lightning lies along +x: turn it to point down, stretch x to the length (its own length at scale 1
        // is the coil's line length), scale y so its drawn thickness is the bolt's width.
        (SpriteRenderer first, SpriteFrame[] firstFrames, Vector3 baseScale) = look.Parts[0];
        Sprite reference = firstFrames is { Length: > 0 } ? firstFrames[0].sprite : first.sprite;
        float drawnThickness = reference != null ? reference.bounds.size.y * Mathf.Abs(baseScale.y) : 1f;
        float thickness = Mathf.Abs(baseScale.y) * width / Mathf.Max(0.01f, drawnThickness);
        t.rotation = Quaternion.Euler(0f, 0f, -90f);
        t.localScale = new Vector3(length / WrathSkill.LightningBaseLength, thickness, 1f);

        foreach ((SpriteRenderer renderer, SpriteFrame[] frames, _) in look.Parts)
        {
            if (frames is { Length: > 0 })
                renderer.sprite = LoopFrame(frames, look.Time);
            Sprite s = renderer.sprite;
            if (s == null || renderer.material == null)
                continue;
            // What StretchableLightning.Update does: its shader tiles the sprite along the length.
            Material m = renderer.material;
            m.SetFloat("_Scale", renderer.transform.lossyScale.x);
            m.SetFloat("_UVYMin", s.textureRect.min.y / s.texture.height);
            m.SetFloat("_UVYMax", s.textureRect.max.y / s.texture.height);
        }
    }

    // --- Animation frames (60-a-second ticks) ---

    private static Sprite LoopFrame(SpriteFrame[] frames, float seconds)
    {
        int total = 0;
        foreach (SpriteFrame frame in frames)
            total += Mathf.Max(1, Mathf.Abs(frame.frameDuration));
        int tick = Mathf.FloorToInt(seconds * 60f) % Mathf.Max(1, total);
        foreach (SpriteFrame frame in frames)
        {
            tick -= Mathf.Max(1, Mathf.Abs(frame.frameDuration));
            if (tick < 0)
                return frame.sprite;
        }
        return frames[frames.Length - 1].sprite;
    }

    private SpriteFrame[] Frames(string name)
    {
        if (_frames.TryGetValue(name, out SpriteFrame[] frames))
            return frames;
        try
        {
            frames = WrathSkill.CastAnimations.GetAnimation(name);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogWarning($"God's Wrath: animation {name} not found ({e.Message}).");
            frames = null;
        }
        _frames[name] = frames;
        return frames;
    }

    private float Duration(string name)
    {
        SpriteFrame[] frames = Frames(name);
        if (frames == null)
            return 0f;
        int total = 0;
        foreach (SpriteFrame frame in frames)
            total += Mathf.Max(1, Mathf.Abs(frame.frameDuration));
        return total / 60f;
    }

    private Sprite Frame(string name, float progress01)
    {
        SpriteFrame[] frames = Frames(name);
        if (frames == null || frames.Length == 0)
            return null;
        int total = 0;
        foreach (SpriteFrame frame in frames)
            total += Mathf.Max(1, Mathf.Abs(frame.frameDuration));
        int tick = Mathf.Min(total - 1, Mathf.FloorToInt(Mathf.Clamp01(progress01) * total));
        foreach (SpriteFrame frame in frames)
        {
            tick -= Mathf.Max(1, Mathf.Abs(frame.frameDuration));
            if (tick < 0)
                return frame.sprite;
        }
        return frames[frames.Length - 1].sprite;
    }

    private void OnDestroy()
    {
        ShowSlime();
        if (_ability != null && _ability.Caster != null)
            Core.IconsBelow.Set(_ability.Caster, false);
        if (_form != null)
            Destroy(_form.gameObject);
        if (_hand != null)
            Destroy(_hand.gameObject);
        foreach (BoltLook look in _bolts.Values)
        {
            if (look.Root != null)
                Destroy(look.Root);
        }
    }
}
