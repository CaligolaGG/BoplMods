using System.Collections.Generic;
using CaliSkills.Core;
using UnityEngine;

namespace CaliSkills.Abilities.Slipper;

/// <summary>
/// Mom slipper's look (visual only, LateUpdate; reads <see cref="SlipperAbility"/>'s state):
/// - while held, the slime is drawn with the grenade throw's animation (enter, then the loop; grounded or aerial set
///   by where the slime is), the slipper in its hand in the tier's color (blue, green, yellow, orange, red), flashing
///   white faster and faster until the next tier (not in tier 1 nor in tier 5, the last), and a grey aura circle;
/// - after the release, the throw's exit animation;
/// - the thrown slipper, toe first, flying or stuck in the wall.
/// </summary>
internal sealed class SlipperVisuals : MonoBehaviour
{
    private SlipperAbility _ability;
    private readonly Dictionary<string, SpriteFrame[]> _frames = new();

    private SpriteRenderer _form;
    private SpriteRenderer _hand;
    private SpriteRenderer _handFlash;
    private SpriteRenderer _aura;
    private SpriteRenderer _thrown;
    private SpriteRenderer _hiddenSlime;

    private bool _wasHolding;
    private float _holdAnim;
    private int _throwCount;
    private float _exitTime = -1f;
    private int _flashTier;
    private float _flashPhase;

    private void Awake()
    {
        _ability = GetComponent<SlipperAbility>();
    }

    private static SpriteRenderer NewRenderer(string name)
    {
        var go = new GameObject(name);
        return go.AddComponent<SpriteRenderer>();
    }

    private void EnsureRenderers()
    {
        if (_form != null)
            return;
        _form = NewRenderer("CaliSkills.SlipperThrower");
        _hand = NewRenderer("CaliSkills.SlipperHand");
        _handFlash = NewRenderer("CaliSkills.SlipperFlash");
        _handFlash.transform.SetParent(_hand.transform, worldPositionStays: false);
        Shader shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
        _handFlash.material = new Material(shader);
        _aura = NewRenderer("CaliSkills.SlipperAura");
        _aura.sprite = SlipperSkill.AuraSprite;
        _thrown = NewRenderer("CaliSkills.SlipperThrown");
        _form.enabled = _hand.enabled = _handFlash.enabled = _aura.enabled = _thrown.enabled = false;
    }

    private void LateUpdate()
    {
        if (_ability == null)
            return;
        EnsureRenderers();
        SlimeController slime = _ability.Caster;
        bool slimeOk = slime != null && !slime.IsDestroyed && slime.isActiveAndEnabled && slime.spriteRen != null;

        bool holding = _ability.Holding && slimeOk;
        if (holding && !_wasHolding)
        {
            _holdAnim = 0f;
            _flashTier = 0;
            _flashPhase = 0f;
        }
        _wasHolding = holding;
        if (_ability.ThrowCount != _throwCount)
        {
            _throwCount = _ability.ThrowCount;
            _exitTime = 0f;
        }

        bool paused = GameSessionHandler.GameIsPaused;
        float dt = paused ? 0f : Time.deltaTime;
        bool showForm = false;
        if (slimeOk && SlipperSkill.ThrowAnimations != null)
        {
            bool grounded = slime.playerPhysics.IsGrounded();
            string set = grounded ? "g" : "a";
            Sprite sprite = null;
            if (holding)
            {
                _holdAnim += dt;
                float enter = Duration(set + "Enter");
                sprite = _holdAnim < enter
                    ? Frame(set + "Enter", _holdAnim / Mathf.Max(0.001f, enter))
                    : LoopFrame(set + "Loop", _holdAnim - enter);
            }
            else if (_exitTime >= 0f)
            {
                _exitTime += dt;
                float exit = Duration(set + "Exit");
                if (_exitTime < exit)
                    sprite = Frame(set + "Exit", _exitTime / Mathf.Max(0.001f, exit));
                else
                    _exitTime = -1f;
            }
            if (sprite != null)
            {
                showForm = true;
                DrawForm(slime, sprite, grounded);
            }
        }
        if (!showForm)
            ShowSlime();
        _form.enabled = showForm;

        DrawHand(holding ? slime : null, dt);
        DrawAura(holding ? slime : null);
        DrawThrown(slimeOk ? slime.spriteRen : null);
    }

    // --- The throwing slime ---

    private void DrawForm(SlimeController slime, Sprite sprite, bool grounded)
    {
        SpriteRenderer slimeRen = slime.spriteRen;
        if (slimeRen.enabled)
        {
            slimeRen.enabled = false;
            _hiddenSlime = slimeRen;
        }
        _form.sprite = sprite;
        _form.sharedMaterial = slimeRen.sharedMaterial;
        _form.color = new Color(1f, 1f, 1f, slimeRen.color.a);
        _form.sortingLayerID = slimeRen.sortingLayerID;
        _form.sortingOrder = slimeRen.sortingOrder;
        Transform t = _form.transform;
        t.position = (Vector2)slime.body.position;
        t.rotation = grounded ? slime.transform.rotation : Quaternion.identity;
        // The throw's sprites face left (ThrowItem2 mirrors its form when facing right).
        float s = (float)slime.body.fixtrans.Scale * SlipperSkill.ThrowerScale;
        t.localScale = new Vector3(slime.isFacingRight() ? -s : s, s, 1f);
    }

    private void ShowSlime()
    {
        if (_hiddenSlime == null)
            return;
        _hiddenSlime.enabled = true;
        _hiddenSlime = null;
    }

    // --- The slipper in the hand ---

    private void DrawHand(SlimeController slime, float dt)
    {
        if (slime == null)
        {
            _hand.enabled = _handFlash.enabled = false;
            return;
        }
        // Held like the Wooden Bat ready to swing: its bottom at half the slime's radius from the center, raised half
        // the bat's swing arc (100°) from the aim towards the slime's up side, so it stands over the slime.
        Vector2 dir = HeldDirection(slime);
        float length = (float)_ability.SlipperLength;
        float radius = (float)slime.playerPhysics.radius;
        Vector2 position = (Vector2)slime.body.position + dir * (radius * 0.5f + length * 0.5f);
        Quaternion rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);

        float held = (float)_ability.HoldTime;
        int tier = SlipperAbility.TierAt(_ability.HoldTime);
        Sprite sprite = SlipperSkill.SpriteFor(tier);
        _hand.sprite = sprite;
        Place(_hand, sprite, position, rotation);
        float alpha = slime.spriteRen.color.a;
        _hand.color = new Color(1f, 1f, 1f, alpha);
        _hand.sortingLayerID = slime.spriteRen.sortingLayerID;
        _hand.sortingOrder = slime.spriteRen.sortingOrder + 1;
        _hand.enabled = sprite != null;

        // Flashing: faster and faster until the next tier, reset when it's reached.
        if (tier != _flashTier)
        {
            _flashTier = tier;
            _flashPhase = 0f;
        }
        float rate = 0f;
        SlipperAbility.TierSpan(tier, out float start, out float end);
        // Tiers 2-4 only: tier 1 doesn't flash, and tier 5 (the last) stays still.
        if (tier >= 2 && tier <= 4 && end > start)
            rate = Mathf.Lerp(1.5f, 12f, Mathf.Clamp01((held - start) / (end - start)));
        _flashPhase += rate * dt;
        bool flash = rate > 0f && Mathf.Repeat(_flashPhase, 1f) < 0.5f;
        _handFlash.sprite = sprite;
        _handFlash.color = new Color(1f, 1f, 1f, 0.75f * alpha);
        _handFlash.sortingLayerID = _hand.sortingLayerID;
        _handFlash.sortingOrder = _hand.sortingOrder + 1;
        _handFlash.enabled = flash && sprite != null;
    }

    /// <summary>
    /// Where the held slipper points from the slime (unit): like the Wooden Bat's raised pose, the aim (else the facing
    /// along the slime's platform / own right) turned 100° towards the slime's up, i.e. over its head.
    /// </summary>
    private Vector2 HeldDirection(SlimeController slime)
    {
        PlayerPhysics physics = slime.playerPhysics;
        StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
        Vector2 up = ground != null && !ground.IsDestroyed ? (Vector2)ground.currentNormal(slime.body) : (Vector2)slime.body.up;
        up = up.sqrMagnitude > 0.0001f ? up.normalized : Vector2.up;
        var forward = new Vector2(up.y, -up.x); // the slime's right
        bool facingRight = slime.isFacingRight();
        Player player = _ability.Owner;
        Vector2 aim = player != null ? ((Vector2)player.AimVector()) : Vector2.zero;
        aim = aim.sqrMagnitude > 0.01f ? aim.normalized : (facingRight ? forward : -forward);
        float cross = aim.x * up.y - aim.y * up.x;
        bool clockwise = cross > 0f || (cross == 0f && facingRight);
        float turn = (clockwise ? 1f : -1f) * 100f; // back towards up: against the swing
        return Quaternion.Euler(0f, 0f, turn) * aim;
    }

    /// <summary>Puts a slipper sprite (toe up) at a position with a rotation, at the slipper's length.</summary>
    private void Place(SpriteRenderer renderer, Sprite sprite, Vector2 position, Quaternion rotation)
    {
        float length = (float)_ability.SlipperLength;
        float height = sprite != null ? Mathf.Max(0.001f, sprite.bounds.size.y) : 1f;
        float s = length / height;
        renderer.transform.SetPositionAndRotation(position, rotation);
        renderer.transform.localScale = new Vector3(s, s, 1f);
    }

    // --- The aura ---

    private void DrawAura(SlimeController slime)
    {
        if (slime == null)
        {
            _aura.enabled = false;
            return;
        }
        float radius = (float)_ability.AuraRadius;
        _aura.transform.position = (Vector2)slime.body.position;
        _aura.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
        _aura.color = new Color(0.45f, 0.45f, 0.48f, 0.45f * slime.spriteRen.color.a);
        _aura.sortingLayerID = slime.spriteRen.sortingLayerID;
        _aura.sortingOrder = slime.spriteRen.sortingOrder - 2;
        _aura.enabled = true;
        if (Hitboxes.Enabled)
            Hitboxes.Circle((Vector2)slime.body.position, radius, slime.spriteRen);
    }

    // --- The thrown slipper ---

    private void DrawThrown(SpriteRenderer sortingReference)
    {
        SlipperAbility.Where where = _ability.Slipper;
        if (where != SlipperAbility.Where.Flying && where != SlipperAbility.Where.Stuck)
        {
            _thrown.enabled = false;
            return;
        }
        Sprite sprite = SlipperSkill.SpriteFor(_ability.ThrownTier);
        _thrown.sprite = sprite;
        Vector2 dir = ((Vector2)_ability.SlipperDirection).normalized;
        if (dir.sqrMagnitude < 0.01f)
            dir = Vector2.down;
        float length = (float)_ability.SlipperLength;
        // Toe first; stuck, the toe sinks a little into the wall.
        Vector2 position = (Vector2)_ability.SlipperPosition -
                           dir * (where == SlipperAbility.Where.Stuck ? length * 0.3f : 0f);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
        Place(_thrown, sprite, position, Quaternion.Euler(0f, 0f, angle));
        if (sortingReference != null)
        {
            _thrown.sortingLayerID = sortingReference.sortingLayerID;
            _thrown.sortingOrder = sortingReference.sortingOrder + 1;
        }
        _thrown.enabled = sprite != null;
        if (Hitboxes.Enabled)
            Hitboxes.Circle(where == SlipperAbility.Where.Stuck ? position : (Vector2)_ability.SlipperPosition,
                length * 0.35f, _thrown);
    }

    // --- Animation frames (60-a-second ticks) ---

    private SpriteFrame[] Frames(string name)
    {
        if (_frames.TryGetValue(name, out SpriteFrame[] frames))
            return frames;
        try
        {
            frames = SlipperSkill.ThrowAnimations.GetAnimation(name);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogWarning($"Mom slipper: animation {name} not found ({e.Message}).");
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

    private Sprite LoopFrame(string name, float seconds)
    {
        float duration = Duration(name);
        if (duration <= 0f)
            return null;
        return Frame(name, Mathf.Repeat(seconds, duration) / duration);
    }

    private void OnDestroy()
    {
        ShowSlime();
        foreach (SpriteRenderer r in new[] { _form, _hand, _aura, _thrown })
        {
            if (r != null)
                Destroy(r.gameObject);
        }
    }
}
