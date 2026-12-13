using System;
using UnityEngine;

public enum CharacterIdleAction
{
    None,
    Reading,
    Cleaning
}

/// <summary>Shared sprite playback for home behaviour and exploration movement.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class CharacterSpriteAnimation : MonoBehaviour
{
    public const float FramesPerSecond = 12f;

    private SpriteRenderer spriteRenderer;
    private Sprite[] walkFront = Array.Empty<Sprite>();
    private Sprite[] walkBack = Array.Empty<Sprite>();
    private Sprite[] walkSide = Array.Empty<Sprite>();
    private Sprite[] reading = Array.Empty<Sprite>();
    private Sprite[] cleaning = Array.Empty<Sprite>();
    private Sprite[] activeFrames = Array.Empty<Sprite>();
    private string resourceRoot;
    private bool isPlaying;
    private int frameIndex;
    private float frameTimer;

    private void Awake()
    {
        EnsureComponents();
    }

    public bool LoadAppearance(Character character)
    {
        EnsureComponents();
        if (character == null) return false;

        string folder = character.gender == "소녀" ? "Female" : "Male";
        string nextRoot = "Character/Player/" + folder + "/" +
                          CharacterAppearence.GetResourceAppearanceName(character);
        if (resourceRoot == nextRoot) return walkFront.Length > 0;

        resourceRoot = nextRoot;
        walkFront = LoadFrames(resourceRoot + "WalkFront");
        walkBack = LoadFrames(resourceRoot + "WalkBack");
        walkSide = LoadFrames(resourceRoot + "WalkSide");
        reading = LoadFrames(resourceRoot + "Reading");
        cleaning = LoadFrames(resourceRoot + "Cleaning");
        // Do not keep displaying the previous character if a resource is missing.
        activeFrames = Array.Empty<Sprite>();
        spriteRenderer.sprite = null;
        PlayIdle(CharacterIdleAction.None);
        return walkFront.Length > 0;
    }

    public void PlayMovement(Vector2 direction)
    {
        if (direction.sqrMagnitude <= 0.0001f)
        {
            isPlaying = false;
            ResetFrame();
            return;
        }

        spriteRenderer.flipX = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) && direction.x > 0f;
        SelectFrames(Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? walkSide : direction.y > 0f ? walkBack : walkFront);
        isPlaying = true;
    }

    public void PlayIdle(CharacterIdleAction action)
    {
        spriteRenderer.flipX = false;
        SelectFrames(action == CharacterIdleAction.Reading ? reading :
            action == CharacterIdleAction.Cleaning ? cleaning : walkFront);
        isPlaying = action != CharacterIdleAction.None;
        if (!isPlaying) ResetFrame();
    }

    public void Advance(float deltaTime)
    {
        if (!isPlaying || activeFrames.Length == 0 || deltaTime <= 0f ||
            float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return;

        // Advance once, even after a long frame, without an unbounded catch-up loop.
        float accumulatedFrames = frameTimer + deltaTime * FramesPerSecond;
        float wholeFrames = Mathf.Floor(accumulatedFrames);
        frameTimer = accumulatedFrames - wholeFrames;
        frameIndex = (frameIndex + (int)(wholeFrames % activeFrames.Length)) % activeFrames.Length;
        spriteRenderer.sprite = activeFrames[frameIndex];
    }

    private void EnsureComponents()
    {
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        Animator controller = GetComponent<Animator>();
        // The legacy controller contains only the adult-female animation clips.
        if (controller != null) controller.enabled = false;
    }

    private static Sprite[] LoadFrames(string path)
    {
        Sprite[] frames = Resources.LoadAll<Sprite>(path);
        Array.Sort(frames, (left, right) => GetFrameIndex(left).CompareTo(GetFrameIndex(right)));
        return frames;
    }

    private static int GetFrameIndex(Sprite sprite)
    {
        if (sprite == null) return int.MaxValue;
        int separator = sprite.name.LastIndexOf('_');
        int index;
        return separator >= 0 && int.TryParse(sprite.name.Substring(separator + 1), out index)
            ? index : int.MaxValue;
    }

    private void SelectFrames(Sprite[] frames)
    {
        if (frames.Length == 0) frames = walkFront;
        if (ReferenceEquals(activeFrames, frames)) return;
        activeFrames = frames;
        ResetFrame();
    }

    private void ResetFrame()
    {
        frameIndex = 0;
        frameTimer = 0f;
        if (activeFrames.Length > 0) spriteRenderer.sprite = activeFrames[0];
    }
}
